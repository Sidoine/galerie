using System.ComponentModel.DataAnnotations;
using System.Threading;
using System.Threading.Tasks;
using GaleriePhotos.Models;
using GaleriePhotos.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GaleriePhotos.Controllers;

[ApiController]
[Route("api/tagging/admin/{galleryId:int}")]
[Authorize(Policy = Policies.Administrator)]
public sealed class PhotoTaggingAdminController(PhotoTaggingService tagging, PhotoService photos) : ControllerBase
{
    [HttpPost("backfill")]
    public async Task<IActionResult> Backfill(int galleryId, CancellationToken cancellationToken,
        [FromQuery, Range(1, 1000)] int count = 500)
        => await tagging.IsEnabled(galleryId, cancellationToken)
            ? Ok(new { added = await tagging.Backfill(galleryId, count, cancellationToken) })
            : NotFound();

    [HttpGet("status")]
    public async Task<ActionResult<PhotoTaggingStatus>> Status(int galleryId, CancellationToken cancellationToken)
        => await tagging.IsEnabled(galleryId, cancellationToken) ? await tagging.Status(galleryId, cancellationToken) : NotFound();

    [HttpGet("recent")]
    public async Task<ActionResult<PhotoTaggingRecentPhoto[]>> Recent(int galleryId, CancellationToken cancellationToken)
    {
        if (!await tagging.IsEnabled(galleryId, cancellationToken)) return NotFound();

        var userId = User.GetUserId();
        if (string.IsNullOrEmpty(userId)) return Unauthorized();
        var galleryMember = await photos.GetGalleryMemberAsync(userId, galleryId);
        if (galleryMember == null) return Forbid();

        return Ok(await tagging.GetRecentPhotos(galleryId, galleryMember, cancellationToken));
    }

    [HttpPost("retry-failed")]
    public async Task<IActionResult> RetryFailed(int galleryId, CancellationToken cancellationToken)
        => await tagging.IsEnabled(galleryId, cancellationToken)
            ? Ok(new { reset = await tagging.RetryFailed(galleryId, cancellationToken) })
            : NotFound();
}
