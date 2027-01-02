using System;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GaleriePhotos.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace GaleriePhotos.Controllers;

[ApiController]
[Route("api/tagging/agent")]
[Authorize(AuthenticationSchemes = PhotoTaggingAuthenticationHandler.SchemeName)]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class PhotoTaggingController(
    PhotoTaggingService tagging, PhotoService photos, IOptions<PhotoTaggingOptions> options) : ControllerBase
{
    [HttpPost("heartbeat")]
    public async Task<IActionResult> Heartbeat(TaggingHeartbeat request, CancellationToken cancellationToken)
    {
        if (!string.Equals(request.PipelineVersion, options.Value.PipelineVersion, StringComparison.Ordinal))
            return Conflict("The agent and the server are configured for different tagging pipelines.");

        await tagging.RecordHeartbeat(cancellationToken);
        return NoContent();
    }

    [HttpPost("claim")]
    public async Task<ActionResult<PhotoTaggingLease[]>> Claim(TaggingClaim request, CancellationToken cancellationToken)
    {
        if (!string.Equals(request.PipelineVersion, options.Value.PipelineVersion, StringComparison.Ordinal))
            return Conflict("The agent and the server are configured for different tagging pipelines.");

        return await tagging.Claim(request.Count, cancellationToken);
    }

    [HttpGet("jobs/{id:long}/{leaseId:guid}/preview")]
    public async Task<IActionResult> Preview(long id, Guid leaseId, CancellationToken cancellationToken)
    {
        var photo = await tagging.GetPreviewPhoto(id, leaseId, cancellationToken);
        if (photo == null)
            return Conflict();

        var stream = await photos.GetThumbnail(photo);
        return stream == null ? NotFound() : File(stream, "image/jpeg");
    }

    [HttpPost("jobs/{id:long}/{leaseId:guid}/complete")]
    public async Task<IActionResult> Complete(long id, Guid leaseId, TaggingCompletion request,
        CancellationToken cancellationToken)
    {
        if (request.Tags.Any(tag => tag == null || string.IsNullOrWhiteSpace(tag.Label) ||
                tag.Label.Length > 64 || tag.Label.Any(char.IsControl) ||
                (tag.Score is double score && (!double.IsFinite(score) || score is < 0 or > 1))))
            return BadRequest("Invalid tag label or score.");

        var tags = request.Tags
            .Select(tag => new PhotoTagResult(tag.Label.Trim().ToLowerInvariant(), tag.Score))
            .GroupBy(tag => tag.Label).Select(group => group.MaxBy(tag => tag.Score)!).ToArray();
        if (tags.Length > 3 && tags.Any(tag => tag.Score == null))
            return BadRequest("At most three unscored tags are allowed per photo.");

        return await tagging.Complete(id, leaseId, tags, cancellationToken) ? NoContent() : Conflict();
    }

    [HttpPost("jobs/{id:long}/{leaseId:guid}/fail")]
    public async Task<IActionResult> Fail(long id, Guid leaseId, TaggingFailure request, CancellationToken cancellationToken)
        => await tagging.Fail(id, leaseId, request.Error, cancellationToken) ? NoContent() : Conflict();

    [HttpPost("jobs/{id:long}/{leaseId:guid}/release")]
    public async Task<IActionResult> Release(long id, Guid leaseId, CancellationToken cancellationToken)
        => await tagging.Release(id, leaseId, cancellationToken) ? NoContent() : Conflict();
}

public sealed record TaggingClaim([Required, MaxLength(80)] string PipelineVersion, [Range(1, 8)] int Count);
public sealed record TaggingHeartbeat([Required, MaxLength(80)] string PipelineVersion);
public sealed record TaggingCompletion([Required, MaxLength(20)] PhotoTagResult[] Tags);
public sealed record TaggingFailure([Required, MaxLength(300)] string Error);
