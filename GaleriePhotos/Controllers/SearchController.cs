using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Galerie.Server.ViewModels;
using GaleriePhotos.Data;
using GaleriePhotos.Models;
using GaleriePhotos.Services;
using GaleriePhotos.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GaleriePhotos.Controllers
{
    [Authorize]
    [Route("api/gallery/{galleryId}/search")]
    public class SearchController : Controller
    {
        private static readonly CultureInfo[] DateCultures =
        {
            CultureInfo.InvariantCulture,
            CultureInfo.GetCultureInfo("fr-FR")
        };

        private static readonly string[] DateFormats =
        {
            "yyyy-MM-dd",
            "yyyy/MM/dd",
            "dd/MM/yyyy",
            "dd-MM-yyyy",
            "MM/dd/yyyy",
            "MM-dd-yyyy"
        };

        private readonly ApplicationDbContext applicationDbContext;
        private readonly GalleryService galleryService;
        private readonly PhotoService photoService;
        private readonly PhotoTaggingOptions taggingOptions;

        public SearchController(ApplicationDbContext applicationDbContext, GalleryService galleryService, PhotoService photoService,
            IOptions<PhotoTaggingOptions>? taggingOptions = null)
        {
            this.applicationDbContext = applicationDbContext;
            this.galleryService = galleryService;
            this.photoService = photoService;
            this.taggingOptions = taggingOptions?.Value ?? new PhotoTaggingOptions();
        }

        [HttpGet("recent")]
        public async Task<ActionResult<RecentSearchViewModel[]>> GetRecentSearches(int galleryId)
        {
            var gallery = await galleryService.Get(galleryId);
            if (gallery == null)
            {
                return NotFound();
            }

            if (!User.IsGalleryMember(gallery))
            {
                return Forbid();
            }

            var userId = User.GetUserId();
            if (userId == null)
            {
                return Forbid();
            }

            var recentSearches = await applicationDbContext.GalleryRecentSearches
                .Where(rs => rs.GalleryId == galleryId && rs.UserId == userId)
                .OrderByDescending(rs => rs.CreatedAtUtc)
                .Take(10)
                .Select(rs => new RecentSearchViewModel
                {
                    Query = rs.Query,
                    CreatedAtUtc = rs.CreatedAtUtc,
                })
                .ToArrayAsync();

            return Ok(recentSearches);
        }

        [HttpPost("recent")]
        public async Task<ActionResult<RecentSearchViewModel[]>> AddRecentSearch(int galleryId, [FromBody] RecentSearchCreateViewModel request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.Query))
            {
                return BadRequest("La requête de recherche ne peut pas être vide.");
            }

            var gallery = await galleryService.Get(galleryId);
            if (gallery == null)
            {
                return NotFound();
            }

            if (!User.IsGalleryMember(gallery))
            {
                return Forbid();
            }

            var userId = User.GetUserId();
            if (userId == null)
            {
                return Forbid();
            }

            var user = await applicationDbContext.Users.FindAsync(userId);
            if (user == null)
            {
                return Forbid();
            }

            var normalizedQuery = request.Query.Trim();
            if (normalizedQuery.Length > 256)
            {
                normalizedQuery = normalizedQuery.Substring(0, 256);
            }

            var existing = await applicationDbContext.GalleryRecentSearches
                .FirstOrDefaultAsync(rs => rs.GalleryId == galleryId && rs.UserId == userId && rs.Query == normalizedQuery);

            var now = DateTime.UtcNow;

            if (existing != null)
            {
                existing.CreatedAtUtc = now;
                applicationDbContext.GalleryRecentSearches.Update(existing);
            }
            else
            {
                var recentSearch = new GalleryRecentSearch
                {
                    GalleryId = galleryId,
                    UserId = userId,
                    Query = normalizedQuery,
                    CreatedAtUtc = now,
                    Gallery = gallery,
                    User = user,
                };

                applicationDbContext.GalleryRecentSearches.Add(recentSearch);
            }

            await applicationDbContext.SaveChangesAsync();

            var overflow = await applicationDbContext.GalleryRecentSearches
                .Where(rs => rs.GalleryId == galleryId && rs.UserId == userId)
                .OrderByDescending(rs => rs.CreatedAtUtc)
                .Skip(10)
                .ToListAsync();

            if (overflow.Count > 0)
            {
                applicationDbContext.GalleryRecentSearches.RemoveRange(overflow);
                await applicationDbContext.SaveChangesAsync();
            }

            var recentSearches = await applicationDbContext.GalleryRecentSearches
                .Where(rs => rs.GalleryId == galleryId && rs.UserId == userId)
                .OrderByDescending(rs => rs.CreatedAtUtc)
                .Take(10)
                .Select(rs => new RecentSearchViewModel
                {
                    Query = rs.Query,
                    CreatedAtUtc = rs.CreatedAtUtc,
                })
                .ToArrayAsync();

            return Ok(recentSearches);
        }

        [HttpGet("summary")]
        public async Task<ActionResult<SearchResultFullViewModel>> GetSummary(int galleryId, [FromQuery] string query)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return BadRequest("La requête de recherche ne peut pas être vide.");
            }

            var gallery = await galleryService.Get(galleryId);
            if (gallery == null)
            {
                return NotFound();
            }

            if (!User.IsGalleryMember(gallery))
            {
                return Forbid();
            }

            var userId = User.GetUserId();
            if (string.IsNullOrEmpty(userId)) return Unauthorized();

            var galleryMember = await photoService.GetGalleryMemberAsync(userId, galleryId);
            if (galleryMember == null) return Forbid();

            var photosQuery = BuildSearchQuery(gallery, query, galleryMember);

            var count = await photosQuery.CountAsync();
            if (count == 0)
            {
                return Ok(new SearchResultFullViewModel { NumberOfPhotos = 0, MinDate = null, MaxDate = null, Name = query, CoverPhotoId = null });
            }

            var minDate = await photosQuery.MinAsync(p => p.DateTime);
            var maxDate = await photosQuery.MaxAsync(p => p.DateTime);

            var result = new SearchResultFullViewModel
            {
                NumberOfPhotos = count,
                MinDate = minDate,
                MaxDate = maxDate,
                Name = query,
                CoverPhotoId = null,
                DateJumps = await DateJumpHelper.CalculateDateJumpsAsync(minDate, maxDate, photosQuery)
            };

            return Ok(result);
        }

        [HttpGet("photos")]
        public async Task<ActionResult<PhotoViewModel[]>> GetPhotos(int galleryId, [FromQuery] string query, string sortOrder = "asc", int offset = 0, int count = 25, DateTime? startDate = null)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return BadRequest("La requête de recherche ne peut pas être vide.");
            }

            var gallery = await galleryService.Get(galleryId);
            if (gallery == null)
            {
                return NotFound();
            }

            if (!User.IsGalleryMember(gallery))
            {
                return Forbid();
            }

            var userId = User.GetUserId();
            if (string.IsNullOrEmpty(userId)) return Unauthorized();

            var galleryMember = await photoService.GetGalleryMemberAsync(userId, galleryId);
            if (galleryMember == null) return Forbid();

            var photosQuery = BuildSearchQuery(gallery, query, galleryMember);

            var orderedQuery = photosQuery.ApplySortingAndOffset(sortOrder, offset, count, startDate);
            var photos = await orderedQuery.ToArrayAsync();

            return Ok(photos.Select(p => new PhotoViewModel(p)).ToArray());
        }

        private IQueryable<Photo> BuildSearchQuery(Gallery gallery, string query, GalleryMember galleryMember)
        {
            var photos = applicationDbContext.Photos
                .Include(p => p.Place)
                .Include(p => p.Directory)
                .Where(p => p.Directory.GalleryId == gallery.Id &&
                            p.Directory.PhotoDirectoryType != PhotoDirectoryType.Private &&
                            p.Directory.PhotoDirectoryType != PhotoDirectoryType.Trash)
                .ApplyRights(galleryMember);

            var useTags = taggingOptions.IsEnabled(gallery);
            var pipelineVersion = taggingOptions.PipelineVersion;
            var tokens = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var token in tokens)
            {
                if (TryApplyDateFilter(ref photos, token))
                {
                    continue;
                }

                var pattern = $"%{token}%";
                photos = photos.Where(p =>
                    applicationDbContext.Faces.Any(f => f.PhotoId == p.Id && f.FaceNameId != null && EF.Functions.ILike(f.FaceName!.Name, pattern)) ||
                    (p.Place != null && EF.Functions.ILike(p.Place.Name, pattern)) ||
                    (useTags && applicationDbContext.PhotoTags.Any(tag => tag.Job.PhotoId == p.Id &&
                        tag.Job.Revision == p.TaggingRevision && tag.Job.PipelineVersion == pipelineVersion &&
                        EF.Functions.ILike(tag.Label, pattern))));
            }

            return photos;
        }

        private bool TryApplyDateFilter(ref IQueryable<Photo> query, string token)
        {
            if (token.Length == 4 && int.TryParse(token, out var year))
            {
                var localYear = year;
                query = query.Where(p => p.DateTime.Year == localYear);
                return true;
            }

            if (TryParseYearMonth(token, out var yearMonth))
            {
                var localYear = yearMonth.Year;
                var localMonth = yearMonth.Month;
                query = query.Where(p => p.DateTime.Year == localYear && p.DateTime.Month == localMonth);
                return true;
            }

            if (TryParseFullDate(token, out var date))
            {
                var dateOnly = date.Date;
                query = query.Where(p => p.DateTime.Date == dateOnly);
                return true;
            }

            return false;
        }

        private static bool TryParseYearMonth(string token, out (int Year, int Month) result)
        {
            var formats = new[] { "yyyy-MM", "yyyy/MM", "yyyy.MM" };
            foreach (var format in formats)
            {
                if (DateTime.TryParseExact(token, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                {
                    result = (date.Year, date.Month);
                    return true;
                }
            }

            result = default;
            return false;
        }

        private static bool TryParseFullDate(string token, out DateTime date)
        {
            foreach (var culture in DateCultures)
            {
                if (DateTime.TryParseExact(token, DateFormats, culture, DateTimeStyles.None, out date))
                {
                    return true;
                }

                if (DateTime.TryParse(token, culture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out date))
                {
                    return true;
                }
            }

            date = default;
            return false;
        }
    }
}
