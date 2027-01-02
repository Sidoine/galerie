using System.Text.Json;
using GaleriePhotos.Controllers;
using GaleriePhotos.Models;
using GaleriePhotos.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GaleriePhotosTest.Services;

[Collection("PostgreSQL")]
public sealed class PhotoTaggingServiceTests(PostgreSqlTestFixture fixture)
{
    [Fact]
    public async Task GalleryProgressCountsUnqueuedPhotosAndOnlyTheCurrentRevisionAndPipeline()
    {
        await using var db = fixture.CreateDbContext();
        var gallery = new Gallery("Progression", "/test", "/thumbs")
        {
            TaggingEnabled = true, TaggingBackfillEnabled = true,
        };
        var empty = new Gallery("Vide", "/test", "/thumbs") { TaggingEnabled = true };
        var root = new PhotoDirectory("", 1, null, null, PhotoDirectoryType.Root) { Gallery = gallery };
        var privateRoot = new PhotoDirectory("Privé", 1, null, null, PhotoDirectoryType.Private) { Gallery = gallery };
        var privateChild = new PhotoDirectory("Privé/Famille", 1, null, null) { Gallery = gallery };
        var processed = new Photo("processed.jpg") { Directory = root, DateTime = DateTime.UtcNow };
        var failed = new Photo("failed.jpg") { Directory = root, DateTime = DateTime.UtcNow };
        var revised = new Photo("revised.jpg") { Directory = root, DateTime = DateTime.UtcNow };
        var oldPipeline = new Photo("pipeline.webp") { Directory = root, DateTime = DateTime.UtcNow };
        var settings = Options.Create(new PhotoTaggingOptions { PipelineVersion = "progress-test" });
        var queue = new PhotoTaggingService(db, settings);
        db.Galleries.Add(empty);
        db.Photos.AddRange(processed, failed, revised, oldPipeline,
            new Photo("unqueued.JPG") { Directory = root, DateTime = DateTime.UtcNow },
            new Photo("private.jpg") { Directory = privateRoot, DateTime = DateTime.UtcNow },
            new Photo("nested.jpg") { Directory = privateChild, DateTime = DateTime.UtcNow },
            new Photo("movie.mp4") { Directory = root, DateTime = DateTime.UtcNow });
        var now = DateTime.UtcNow;
        db.PhotoTaggingJobs.AddRange(
            new PhotoTaggingJob { Photo = processed, PipelineVersion = settings.Value.PipelineVersion, AvailableAt = now, CompletedAt = now },
            new PhotoTaggingJob { Photo = failed, PipelineVersion = settings.Value.PipelineVersion, AvailableAt = now, Attempts = PhotoTaggingService.MaxAttempts },
            new PhotoTaggingJob { Photo = revised, PipelineVersion = settings.Value.PipelineVersion, Revision = Guid.NewGuid(), AvailableAt = now, CompletedAt = now },
            new PhotoTaggingJob { Photo = oldPipeline, PipelineVersion = "old-pipeline", AvailableAt = now, CompletedAt = now });
        await db.SaveChangesAsync();

        var progress = await queue.GetGalleryProgress(default);
        Assert.Equal(new PhotoTaggingGalleryProgress(gallery.Id, "Progression", true, 1, 4, 1),
            Assert.Single(progress, item => item.GalleryId == gallery.Id));
        Assert.Equal(new PhotoTaggingGalleryProgress(empty.Id, "Vide", false, 0, 0, 0),
            Assert.Single(progress, item => item.GalleryId == empty.Id));
    }

    [Fact]
    public async Task AutomaticBackfillYieldsToNewPhotosAndPausesWhenDisabled()
    {
        await using var db = fixture.CreateDbContext();
        var gallery = new Gallery("Rattrapage", "/test", "/thumbs") { TaggingEnabled = true };
        var root = new PhotoDirectory("", 1, null, null, PhotoDirectoryType.Root) { Gallery = gallery };
        var old = new Photo("old.jpg") { Directory = root, DateTime = DateTime.UtcNow };
        var other = new Photo("other.jpg") { Directory = root, DateTime = DateTime.UtcNow };
        var recent = new Photo("recent.jpg") { Directory = root, DateTime = DateTime.UtcNow };
        db.Photos.AddRange(old, other, recent, new Photo("movie.mp4") { Directory = root, DateTime = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var queue = new PhotoTaggingService(db, Options.Create(new PhotoTaggingOptions()));
        Assert.Empty(await queue.Claim(1, default));
        gallery.TaggingBackfillEnabled = true;
        queue.Enqueue(recent);
        await db.SaveChangesAsync();

        var lease = Assert.Single(await queue.Claim(1, default));
        Assert.Equal(recent.Id, (await queue.GetPreviewPhoto(lease.Id, lease.LeaseId, default))?.Id);
        Assert.True(await queue.Complete(lease.Id, lease.LeaseId, [], default));

        var automatic = Assert.Single(await queue.Claim(1, default));
        var automaticPhoto = await queue.GetPreviewPhoto(automatic.Id, automatic.LeaseId, default);
        Assert.Contains(automaticPhoto!.Id, new[] { old.Id, other.Id });
        gallery.TaggingBackfillEnabled = false;
        await db.SaveChangesAsync();
        Assert.Null(await queue.GetPreviewPhoto(automatic.Id, automatic.LeaseId, default));
        Assert.True(await queue.Release(automatic.Id, automatic.LeaseId, default));
        Assert.Empty(await queue.Claim(1, default));

        Assert.Equal(1, await queue.Backfill(gallery.Id, 1, default));
        var manual = Assert.Single(await queue.Claim(1, default));
        Assert.True(await queue.Complete(manual.Id, manual.LeaseId, [], default));
        Assert.Empty(await queue.Claim(1, default));

        gallery.TaggingBackfillEnabled = true;
        await db.SaveChangesAsync();
        var remaining = Assert.Single(await queue.Claim(1, default));
        Assert.NotEqual(manual.Id, remaining.Id);
        Assert.True(await queue.Complete(remaining.Id, remaining.LeaseId, [], default));
        Assert.Empty(await queue.Claim(1, default));
        Assert.Equal(3, (await queue.Status(gallery.Id, default)).Completed);
    }

    [Fact]
    public async Task GallerySettingOverridesFallbackAndStopsClaimingWork()
    {
        await using var db = fixture.CreateDbContext();
        var gallery = new Gallery("Tagging", "/test", "/thumbs");
        var root = new PhotoDirectory("", 1, null, null, PhotoDirectoryType.Root) { Gallery = gallery };
        var photo = new Photo("test.jpg") { Directory = root, DateTime = DateTime.UtcNow };
        db.Photos.Add(photo);
        await db.SaveChangesAsync();

        var settings = Options.Create(new PhotoTaggingOptions { GalleryIds = [gallery.Id] });
        var queue = new PhotoTaggingService(db, settings);
        Assert.True(await queue.IsEnabled(gallery.Id, default));
        queue.Enqueue(photo);
        await db.SaveChangesAsync();

        gallery.TaggingEnabled = false;
        await db.SaveChangesAsync();
        Assert.False(await queue.IsEnabled(gallery.Id, default));
        Assert.Empty(await queue.Claim(1, default));

        settings.Value.GalleryIds = [];
        gallery.TaggingEnabled = true;
        await db.SaveChangesAsync();
        Assert.True(await queue.IsEnabled(gallery.Id, default));
        Assert.Single(await queue.Claim(1, default));
    }

    [Fact]
    public async Task ConnectivityReflectsHeartbeatAgeAndConfiguredPipeline()
    {
        await using var db = fixture.CreateDbContext();
        var settings = Options.Create(new PhotoTaggingOptions { GalleryIds = [1], AgentToken = "test" });
        var controller = new BackgroundServiceController(db);
        Assert.False((await controller.GetTaggingAgent(Options.Create(new PhotoTaggingOptions()), default)).Value!.Enabled);
        Assert.Null((await controller.GetTaggingAgent(settings, default)).Value!.LastSeenUtc);

        await new PhotoTaggingService(db, settings).RecordHeartbeat(default);
        var current = (await controller.GetTaggingAgent(settings, default)).Value!;
        Assert.True(current.Connected);
        Assert.NotNull(current.LastSeenUtc);

        var state = await db.BackgroundServiceStates.SingleAsync(item => item.Id == PhotoTaggingService.HeartbeatStateId);
        state.State = JsonSerializer.Serialize(new PhotoTaggingHeartbeat(settings.Value.PipelineVersion, DateTime.UtcNow.AddMinutes(-2)));
        await db.SaveChangesAsync();
        var expired = (await controller.GetTaggingAgent(settings, default)).Value!;
        Assert.False(expired.Connected);
        Assert.NotNull(expired.LastSeenUtc);

        settings.Value.PipelineVersion = "another-pipeline";
        Assert.Null((await controller.GetTaggingAgent(settings, default)).Value!.LastSeenUtc);
    }

    [Fact]
    public async Task BackfillAndConcurrentClaimsRespectScopeAndRevision()
    {
        await using var db = fixture.CreateDbContext();
        await using var otherDb = fixture.CreateDbContext();
        var gallery = new Gallery("Tagging", "/test", "/thumbs");
        var otherGallery = new Gallery("Unconfigured", "/test", "/thumbs");
        var root = new PhotoDirectory("", 1, null, null, PhotoDirectoryType.Root) { Gallery = gallery };
        var privateRoot = new PhotoDirectory("Privé", 1, null, null, PhotoDirectoryType.Private) { Gallery = gallery };
        var privateChild = new PhotoDirectory("Privé/Enfants", 1, null, null) { Gallery = gallery };
        var otherRoot = new PhotoDirectory("", 1, null, null, PhotoDirectoryType.Root) { Gallery = otherGallery };
        var existing = new Photo("EXISTING.JPG") { Directory = root, DateTime = DateTime.UtcNow };
        db.Photos.AddRange(existing,
            new Photo("private.jpg") { Directory = privateRoot, DateTime = DateTime.UtcNow },
            new Photo("nested.jpg") { Directory = privateChild, DateTime = DateTime.UtcNow },
            new Photo("video.mp4") { Directory = root, DateTime = DateTime.UtcNow },
            new Photo("other.jpg") { Directory = otherRoot, DateTime = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var settings = Options.Create(new PhotoTaggingOptions { GalleryIds = [gallery.Id] });
        var queue = new PhotoTaggingService(db, settings);
        var otherQueue = new PhotoTaggingService(otherDb, settings);
        var imported = new Photo("imported.jpg") { Directory = root, DateTime = DateTime.UtcNow };
        db.Photos.Add(imported);
        queue.Enqueue(imported);
        await db.SaveChangesAsync();
        Assert.Equal(1, await queue.Backfill(gallery.Id, 10, default));
        Assert.Equal(0, await queue.Backfill(gallery.Id, 10, default));
        Assert.Equal(0, await queue.Backfill(otherGallery.Id, 10, default));

        var claims = await Task.WhenAll(queue.Claim(1, default), otherQueue.Claim(1, default));
        var importedJobId = await db.PhotoTaggingJobs.Where(job => job.PhotoId == imported.Id)
            .Select(job => job.Id).SingleAsync();
        var first = Assert.Single(claims.SelectMany(batch => batch), lease => lease.Id == importedJobId);
        Assert.Equal(imported.Id, (await queue.GetPreviewPhoto(first.Id, first.LeaseId, default))?.Id);
        Assert.Null(await queue.GetPreviewPhoto(first.Id, Guid.NewGuid(), default));

        await db.PhotoTaggingJobs.Where(job => job.Id == first.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(job => job.AvailableAt, DateTime.UtcNow.AddSeconds(-1)));
        var reclaimed = Assert.Single(await queue.Claim(1, default));
        Assert.Equal(first.Id, reclaimed.Id);
        Assert.NotEqual(first.LeaseId, reclaimed.LeaseId);
        Assert.False(await queue.Complete(first.Id, first.LeaseId, [new("chien", 0.9)], default));
        Assert.True(await queue.Complete(reclaimed.Id, reclaimed.LeaseId, [new("plage", 0.8)], default));
        Assert.True(await queue.Complete(reclaimed.Id, reclaimed.LeaseId, [new("forêt", 0.7)], default));
        var stored = await db.PhotoTags.SingleAsync(tag => tag.JobId == reclaimed.Id);
        Assert.Equal("plage", stored.Label);
        Assert.Equal(0.8, stored.Score);

        imported.TaggingRevision = Guid.NewGuid();
        queue.Enqueue(imported);
        await db.SaveChangesAsync();
        Assert.False(await queue.Complete(reclaimed.Id, reclaimed.LeaseId, [], default));
        var updated = Assert.Single(await queue.Claim(1, default));
        Assert.NotEqual(reclaimed.Id, updated.Id);
        Assert.True(await queue.Complete(updated.Id, updated.LeaseId, [], default));
        Assert.Equal(1, (await queue.Status(gallery.Id, default)).Completed);
    }

    [Fact]
    public async Task FailedJobsCanBeRetriedByAnAdministrator()
    {
        await using var db = fixture.CreateDbContext();
        var gallery = new Gallery("Tagging", "/test", "/thumbs");
        var root = new PhotoDirectory("", 1, null, null, PhotoDirectoryType.Root) { Gallery = gallery };
        var photo = new Photo("test.jpg") { Directory = root, DateTime = DateTime.UtcNow };
        db.Photos.Add(photo);
        await db.SaveChangesAsync();
        var queue = new PhotoTaggingService(db, Options.Create(new PhotoTaggingOptions { GalleryIds = [gallery.Id] }));
        queue.Enqueue(photo);
        await db.SaveChangesAsync();
        await db.PhotoTaggingJobs.Where(job => job.PhotoId == photo.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(job => job.Attempts, PhotoTaggingService.MaxAttempts - 1));

        var deferred = Assert.Single(await queue.Claim(1, default));
        Assert.False(await queue.Release(deferred.Id, Guid.NewGuid(), default));
        Assert.True(await queue.Release(deferred.Id, deferred.LeaseId, default));
        Assert.False(await queue.Release(deferred.Id, deferred.LeaseId, default));
        var lease = Assert.Single(await queue.Claim(1, default));
        Assert.Equal(deferred.Id, lease.Id);
        Assert.NotEqual(deferred.LeaseId, lease.LeaseId);
        Assert.True(await queue.Fail(lease.Id, lease.LeaseId, "Aperçu illisible", default));
        Assert.Empty(await queue.Claim(1, default));
        Assert.Equal(1, (await queue.Status(gallery.Id, default)).Failed);
        Assert.Equal(1, await queue.RetryFailed(gallery.Id, default));
        var retried = Assert.Single(await queue.Claim(1, default));
        Assert.True(await queue.Complete(retried.Id, retried.LeaseId, [new("tyrolienne", null)], default));
        var stored = await db.PhotoTags.SingleAsync(tag => tag.JobId == retried.Id);
        Assert.Equal("tyrolienne", stored.Label);
        Assert.Null(stored.Score);
    }
}
