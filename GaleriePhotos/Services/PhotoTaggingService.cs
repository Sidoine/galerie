using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GaleriePhotos.Data;
using GaleriePhotos.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace GaleriePhotos.Services;

public sealed class PhotoTaggingService(
    ApplicationDbContext db, IOptions<PhotoTaggingOptions> options, IMemoryCache? cache = null)
{
    public const int MaxAttempts = 5;
    private const int AutomaticBackfillPriority = -1;
    private const int AutomaticBackfillBatchSize = 16;
    public const string HeartbeatStateId = "photo-tagging-agent";
    public static readonly TimeSpan HeartbeatTimeout = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(10);
    private static readonly string[] ImageExtensions = PhotoService.MimeTypes
        .Where(pair => pair.Value.StartsWith("image/", StringComparison.Ordinal))
        .Select(pair => pair.Key).ToArray();

    private PhotoTaggingOptions Settings => options.Value;

    public Task<bool> IsEnabled(int galleryId, CancellationToken cancellationToken)
        => EnabledGalleries().AnyAsync(gallery => gallery.Id == galleryId, cancellationToken);

    private IQueryable<Gallery> EnabledGalleries()
    {
        var fallbackIds = Settings.GalleryIds;
        return db.Galleries.Where(gallery => gallery.TaggingEnabled ?? fallbackIds.Contains(gallery.Id));
    }

    public Task RecordHeartbeat(CancellationToken cancellationToken)
    {
        var state = JsonSerializer.Serialize(new PhotoTaggingHeartbeat(Settings.PipelineVersion, DateTime.UtcNow));
        return db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "BackgroundServiceStates" ("Id", "State")
            VALUES ({HeartbeatStateId}, CAST({state} AS jsonb))
            ON CONFLICT ("Id") DO UPDATE SET "State" = EXCLUDED."State"
            """, cancellationToken);
    }

    public void Enqueue(Photo photo)
    {
        if (!Settings.IsEnabled(photo.Directory.Gallery) ||
            photo.Directory.PhotoDirectoryType is PhotoDirectoryType.Private or PhotoDirectoryType.Trash ||
            !ImageExtensions.Contains(System.IO.Path.GetExtension(photo.FileName), StringComparer.OrdinalIgnoreCase))
            return;

        db.PhotoTaggingJobs.Add(new PhotoTaggingJob
        {
            Photo = photo,
            Revision = photo.TaggingRevision,
            PipelineVersion = Settings.PipelineVersion,
            Priority = 1,
            AvailableAt = DateTime.UtcNow
        });
    }

    private IQueryable<Photo> EligiblePhotos()
    {
        var galleries = EnabledGalleries();
        return db.Photos.Where(photo => galleries.Any(gallery => gallery.Id == photo.Directory.GalleryId) &&
            !db.PhotoDirectories.Any(directory =>
                directory.GalleryId == photo.Directory.GalleryId &&
                (directory.PhotoDirectoryType == PhotoDirectoryType.Private ||
                 directory.PhotoDirectoryType == PhotoDirectoryType.Trash) &&
                (directory.Id == photo.DirectoryId ||
                 photo.Directory.Path.StartsWith(directory.Path + "/") ||
                 photo.Directory.Path.StartsWith(directory.Path + "\\"))));
    }

    private IQueryable<PhotoTaggingJob> CurrentJobs()
    {
        var eligible = EligiblePhotos();
        return db.PhotoTaggingJobs.Where(job => job.PipelineVersion == Settings.PipelineVersion &&
            eligible.Any(photo => photo.Id == job.PhotoId && photo.TaggingRevision == job.Revision));
    }

    private IQueryable<Photo> TaggablePhotos()
        => EligiblePhotos().Where(photo =>
            ImageExtensions.Any(extension => photo.FileName.ToLower().EndsWith(extension)));

    public async Task<PhotoTaggingGalleryProgress[]> GetGalleryProgress(CancellationToken cancellationToken)
    {
        var galleries = await EnabledGalleries().OrderBy(gallery => gallery.Name).ThenBy(gallery => gallery.Id)
            .Select(gallery => new { gallery.Id, gallery.Name, gallery.TaggingBackfillEnabled })
            .ToArrayAsync(cancellationToken);
        if (galleries.Length == 0) return [];

        var now = DateTime.UtcNow;
        var jobs = db.PhotoTaggingJobs.Where(job => job.PipelineVersion == Settings.PipelineVersion);
        var counts = await (
            from photo in TaggablePhotos()
            join job in jobs on new { PhotoId = photo.Id, Revision = photo.TaggingRevision }
                equals new { job.PhotoId, job.Revision } into matchedJobs
            from job in matchedJobs.DefaultIfEmpty()
            group job by photo.Directory.GalleryId into gallery
            select new
            {
                GalleryId = gallery.Key,
                Total = gallery.Count(),
                Processed = gallery.Count(job => job != null && job.CompletedAt != null),
                Failed = gallery.Count(job => job != null && job.CompletedAt == null &&
                    job.Attempts >= MaxAttempts && job.AvailableAt <= now)
            }).ToDictionaryAsync(count => count.GalleryId, cancellationToken);

        return galleries.Select(gallery =>
        {
            var count = counts.GetValueOrDefault(gallery.Id);
            var processed = count?.Processed ?? 0;
            return new PhotoTaggingGalleryProgress(gallery.Id, gallery.Name, gallery.TaggingBackfillEnabled,
                processed, (count?.Total ?? 0) - processed, count?.Failed ?? 0);
        }).ToArray();
    }

    public async Task<PhotoTaggingRecentPhoto[]> GetRecentPhotos(
        int galleryId, GalleryMember galleryMember, CancellationToken cancellationToken)
    {
        var visiblePhotoIds = db.Photos.Where(photo => photo.Directory.GalleryId == galleryId)
            .ApplyRights(galleryMember).Select(photo => photo.Id);

        return await CurrentJobs()
            .Where(job => job.Photo.Directory.GalleryId == galleryId && job.CompletedAt != null &&
                visiblePhotoIds.Contains(job.PhotoId))
            .OrderByDescending(job => job.CompletedAt).ThenByDescending(job => job.Id)
            .Take(30)
            .Select(job => new PhotoTaggingRecentPhoto(
                job.Photo.Id, job.Photo.PublicId, job.Photo.FileName, job.CompletedAt!.Value))
            .ToArrayAsync(cancellationToken);
    }

    public Task<string[]> GetPhotoTags(int photoId, CancellationToken cancellationToken)
    {
        var currentJobIds = CurrentJobs().Where(job => job.PhotoId == photoId && job.CompletedAt != null)
            .Select(job => job.Id);
        return db.PhotoTags.Where(tag => currentJobIds.Contains(tag.JobId))
            .OrderByDescending(tag => tag.Score ?? 0)
            .ThenBy(tag => tag.Label)
            .Select(tag => tag.Label)
            .ToArrayAsync(cancellationToken);
    }

    public Task<int> Backfill(int galleryId, int count, CancellationToken cancellationToken)
        => FillBacklog([galleryId], count, priority: 0, cancellationToken);

    private async Task<int> FillBacklog(int[] galleryIds, int count, int priority, CancellationToken cancellationToken)
    {
        var version = Settings.PipelineVersion;
        var existing = db.PhotoTaggingJobs.Where(job => job.PipelineVersion == version &&
            (job.Priority >= priority || job.CompletedAt != null || job.Attempts >= MaxAttempts));
        var ids = await TaggablePhotos()
            .Where(photo => galleryIds.Contains(photo.Directory.GalleryId) &&
                (priority != AutomaticBackfillPriority || photo.Directory.Gallery.TaggingBackfillEnabled) &&
                !existing.Any(job => job.PhotoId == photo.Id && job.Revision == photo.TaggingRevision))
            .OrderBy(photo => photo.Id).Select(photo => photo.Id).Take(count).ToArrayAsync(cancellationToken);

        if (ids.Length == 0) return 0;

        return await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "PhotoTaggingJobs" ("PhotoId", "Revision", "PipelineVersion", "Priority", "Attempts", "AvailableAt")
            SELECT "Id", "TaggingRevision", {version}, {priority}, 0, now()
            FROM "Photos" WHERE "Id" = ANY ({ids})
            ON CONFLICT ("PhotoId", "Revision", "PipelineVersion") DO UPDATE SET "Priority" = EXCLUDED."Priority"
            WHERE "PhotoTaggingJobs"."Priority" < EXCLUDED."Priority"
                AND "PhotoTaggingJobs"."CompletedAt" IS NULL AND "PhotoTaggingJobs"."Attempts" < {MaxAttempts}
            """, cancellationToken);
    }

    private async Task<bool> FillAutomaticBacklog(CancellationToken cancellationToken)
    {
        var galleryIds = await EnabledGalleries().Where(gallery => gallery.TaggingBackfillEnabled)
            .OrderBy(gallery => gallery.Id).Select(gallery => gallery.Id).ToArrayAsync(cancellationToken);
        if (galleryIds.Length == 0) return false;

        var key = ("photo-tagging-backfill", Settings.PipelineVersion, string.Join(",", galleryIds));
        if (cache?.TryGetValue(key, out _) == true) return false;

        var added = await FillBacklog(galleryIds, AutomaticBackfillBatchSize, AutomaticBackfillPriority, cancellationToken);
        if (added == 0)
            cache?.Set(key, true, TimeSpan.FromMinutes(1));
        return added > 0;
    }

    public async Task<PhotoTaggingStatus> Status(int galleryId, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        return await CurrentJobs().Where(job => job.Photo.Directory.GalleryId == galleryId)
            .GroupBy(_ => 1).Select(jobs => new PhotoTaggingStatus(
                jobs.Count(job => job.CompletedAt == null && job.Attempts < MaxAttempts &&
                    (job.LeaseId == null || job.AvailableAt <= now)),
                jobs.Count(job => job.CompletedAt == null && job.LeaseId != null && job.AvailableAt > now),
                jobs.Count(job => job.CompletedAt != null),
                jobs.Count(job => job.CompletedAt == null && job.Attempts >= MaxAttempts && job.AvailableAt <= now)))
            .SingleOrDefaultAsync(cancellationToken) ?? new PhotoTaggingStatus(0, 0, 0, 0);
    }

    public Task<int> RetryFailed(int galleryId, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        return CurrentJobs().Where(job => job.Photo.Directory.GalleryId == galleryId &&
                job.CompletedAt == null && job.Attempts >= MaxAttempts && job.AvailableAt <= now)
            .ExecuteUpdateAsync(update => update
                .SetProperty(job => job.Attempts, 0)
                .SetProperty(job => job.AvailableAt, now)
                .SetProperty(job => job.LeaseId, (Guid?)null)
                .SetProperty(job => job.LastError, (string?)null), cancellationToken);
    }

    public async Task<PhotoTaggingLease[]> Claim(int count, CancellationToken cancellationToken)
    {
        var leases = await ClaimAvailable(count, cancellationToken);
        if (leases.Length != 0) return leases;

        return await FillAutomaticBacklog(cancellationToken)
            ? await ClaimAvailable(count, cancellationToken)
            : [];
    }

    private async Task<PhotoTaggingLease[]> ClaimAvailable(int count, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var expiresAt = now + LeaseDuration;
        var leaseId = Guid.NewGuid();
        var available = CurrentJobs().Where(job =>
            job.CompletedAt == null && job.Attempts < MaxAttempts && job.AvailableAt <= now &&
            (job.Priority != AutomaticBackfillPriority || job.Photo.Directory.Gallery.TaggingBackfillEnabled));
        var ids = await available.OrderByDescending(job => job.Priority).ThenBy(job => job.Id)
            .Select(job => job.Id).Take(count).ToArrayAsync(cancellationToken);
        if (ids.Length == 0)
            return [];

        await available.Where(job => ids.Contains(job.Id)).ExecuteUpdateAsync(update => update
            .SetProperty(job => job.LeaseId, leaseId)
            .SetProperty(job => job.AvailableAt, expiresAt)
            .SetProperty(job => job.Attempts, job => job.Attempts + 1), cancellationToken);

        return await db.PhotoTaggingJobs.Where(job => job.LeaseId == leaseId).OrderBy(job => job.Id)
            .Select(job => new PhotoTaggingLease(job.Id, leaseId, expiresAt)).ToArrayAsync(cancellationToken);
    }

    private IQueryable<PhotoTaggingJob> Leased(long id, Guid leaseId)
    {
        var now = DateTime.UtcNow;
        return CurrentJobs().Where(job => job.Id == id && job.LeaseId == leaseId &&
            job.CompletedAt == null && job.AvailableAt > now);
    }

    public Task<Photo?> GetPreviewPhoto(long id, Guid leaseId, CancellationToken cancellationToken)
    {
        var leased = Leased(id, leaseId).Where(job =>
            job.Priority != AutomaticBackfillPriority || job.Photo.Directory.Gallery.TaggingBackfillEnabled);
        return db.Photos.Include(photo => photo.Directory).ThenInclude(directory => directory.Gallery)
            .AsNoTracking().SingleOrDefaultAsync(photo => leased.Any(job => job.PhotoId == photo.Id), cancellationToken);
    }

    public Task<bool> Complete(long id, Guid leaseId, IReadOnlyList<PhotoTagResult> tags,
        CancellationToken cancellationToken)
        => db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var updated = await Leased(id, leaseId).ExecuteUpdateAsync(update => update
                .SetProperty(job => job.CompletedAt, DateTime.UtcNow)
                .SetProperty(job => job.LastError, (string?)null), cancellationToken);
            if (updated == 0)
                return await CurrentJobs().AnyAsync(job => job.Id == id && job.LeaseId == leaseId &&
                    job.CompletedAt != null, cancellationToken);

            var json = JsonSerializer.Serialize(tags);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "PhotoTags" ("JobId", "Label", "Score")
                SELECT {id}, tag."Label", tag."Score"
                FROM jsonb_to_recordset(CAST({json} AS jsonb)) AS tag("Label" varchar(64), "Score" double precision)
                """, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        });

    public async Task<bool> Fail(long id, Guid leaseId, string error, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        return await Leased(id, leaseId).ExecuteUpdateAsync(update => update
            .SetProperty(job => job.LastError, error)
            .SetProperty(job => job.AvailableAt, job => job.Attempts >= MaxAttempts ? now : now.AddMinutes(2))
            .SetProperty(job => job.LeaseId, (Guid?)null), cancellationToken) != 0;
    }

    public async Task<bool> Release(long id, Guid leaseId, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        return await Leased(id, leaseId).ExecuteUpdateAsync(update => update
            .SetProperty(job => job.AvailableAt, now)
            .SetProperty(job => job.Attempts, job => job.Attempts - 1)
            .SetProperty(job => job.LeaseId, (Guid?)null), cancellationToken) != 0;
    }
}

public sealed record PhotoTaggingLease(long Id, Guid LeaseId, DateTime ExpiresAt);
public sealed record PhotoTaggingStatus(int Pending, int Leased, int Completed, int Failed);
public sealed record PhotoTaggingGalleryProgress(
    int GalleryId, string GalleryName, bool BackfillEnabled, int Processed, int Remaining, int Failed);
public sealed record PhotoTaggingRecentPhoto(int Id, Guid PublicId, string Name, DateTime ProcessedAtUtc);
public sealed record PhotoTaggingHeartbeat(string PipelineVersion, DateTime LastSeenUtc);
public sealed record PhotoTagResult(string Label, double? Score);
