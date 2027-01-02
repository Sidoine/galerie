using System.IO;
using GaleriePhotos.Models;

namespace GaleriePhotos.Services
{
    public abstract class AbstractDataProvider
    {

        protected string GetThumbnailFileName(Photo photo)
        {
            // Version the cache filename so existing thumbnails generated without EXIF
            // orientation are regenerated lazily after the orientation fix.
            return $"{photo.FileName}.oriented-v2.jpg";
        }

        protected string GetFaceThumbnailFileName(Face face)
        {
            return $"face_{face.Id}.jpg";
        }
    }
}
