using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using System;
using System.IO;
using System.Linq;

namespace GaleriePhotos.Services.Imaging;

public sealed record PhotoExifInfo(DateTime? DateTaken, double? Latitude, double? Longitude, string? Camera);

public static class PhotoExifReader
{
    public static PhotoExifInfo Read(Stream stream)
    {
        try
        {
            var directories = ImageMetadataReader.ReadMetadata(stream);
            var ifd0 = directories.OfType<ExifIfd0Directory>().FirstOrDefault();
            var gps = directories.OfType<GpsDirectory>().FirstOrDefault()?.GetGeoLocation();

            DateTime? dateTaken = null;
            if (ifd0 != null && ifd0.TryGetDateTime(ExifDirectoryBase.TagDateTime, out var date))
            {
                dateTaken = DateTime.SpecifyKind(date, DateTimeKind.Utc);
            }

            return new PhotoExifInfo(dateTaken, gps?.Latitude, gps?.Longitude, ifd0?.GetString(ExifDirectoryBase.TagModel));
        }
        catch (Exception)
        {
            return new PhotoExifInfo(null, null, null, null);
        }
    }
}
