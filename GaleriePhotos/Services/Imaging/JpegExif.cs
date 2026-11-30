using System;

namespace GaleriePhotos.Services.Imaging;

/// <summary>
/// Lecture et insertion du segment EXIF (APP1) d'un JPEG. SkiaSharp ne conserve pas les métadonnées lors de l'encodage.
/// </summary>
public static class JpegExif
{
    private const byte Marker = 0xFF;
    private const byte Soi = 0xD8;
    private const byte Eoi = 0xD9;
    private const byte App0 = 0xE0;
    private const byte App1 = 0xE1;
    private const byte Sos = 0xDA;

    private static ReadOnlySpan<byte> ExifHeader => "Exif\0\0"u8;

    /// <summary>Retourne le segment APP1 EXIF complet (marqueur et longueur inclus), ou null s'il n'existe pas.</summary>
    public static byte[]? ExtractExifSegment(ReadOnlySpan<byte> jpeg)
    {
        if (!IsJpeg(jpeg))
        {
            return null;
        }

        int pos = 2;
        while (pos + 4 <= jpeg.Length && jpeg[pos] == Marker)
        {
            byte marker = jpeg[pos + 1];
            if (marker == Sos || marker == Eoi)
            {
                break;
            }

            int end = pos + 2 + ReadUInt16(jpeg, pos + 2);
            if (end > jpeg.Length)
            {
                break;
            }

            if (marker == App1 && jpeg.Slice(pos + 4, end - pos - 4).StartsWith(ExifHeader))
            {
                return jpeg.Slice(pos, end - pos).ToArray();
            }

            pos = end;
        }

        return null;
    }

    /// <summary>Insère le segment EXIF après le SOI (et après l'en-tête JFIF APP0 s'il existe).</summary>
    public static byte[] InsertExifSegment(byte[] jpeg, byte[] exifSegment)
    {
        if (!IsJpeg(jpeg))
        {
            return jpeg;
        }

        int insertAt = 2;
        if (jpeg.Length >= 6 && jpeg[2] == Marker && jpeg[3] == App0)
        {
            insertAt = 4 + ReadUInt16(jpeg, 4);
        }

        if (insertAt > jpeg.Length)
        {
            return jpeg;
        }

        var result = new byte[jpeg.Length + exifSegment.Length];
        jpeg.AsSpan(0, insertAt).CopyTo(result);
        exifSegment.CopyTo(result.AsSpan(insertAt));
        jpeg.AsSpan(insertAt).CopyTo(result.AsSpan(insertAt + exifSegment.Length));
        return result;
    }

    private static bool IsJpeg(ReadOnlySpan<byte> data) =>
        data.Length >= 4 && data[0] == Marker && data[1] == Soi;

    private static int ReadUInt16(ReadOnlySpan<byte> data, int offset) =>
        (data[offset] << 8) | data[offset + 1];
}
