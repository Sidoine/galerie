using System.Linq;
using GaleriePhotos.Models;

namespace GaleriePhotos.Services;

public sealed class PhotoTaggingOptions
{
    public string PipelineVersion { get; set; } = "qwen3-vl-fr-v1";
    public int[] GalleryIds { get; set; } = [];
    public string? AgentToken { get; set; }

    public bool IsEnabled(Gallery gallery) => gallery.TaggingEnabled ?? GalleryIds.Contains(gallery.Id);
}
