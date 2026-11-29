using SkiaSharp;
using System;
using System.IO;

namespace GaleriePhotos.Services.Imaging;

/// <summary>
/// Opérations d'image basées sur SkiaSharp (remplacement de SixLabors.ImageSharp).
/// Les bitmaps retournés sont en Rgba8888 prémultiplié.
/// </summary>
public static class SkiaImage
{
    public static SKBitmap Decode(Stream stream, bool autoOrient)
    {
        using var codec = SKCodec.Create(stream) ?? throw new InvalidDataException("Format d'image non supporté.");
        using var decoded = SKBitmap.Decode(codec) ?? throw new InvalidDataException("Impossible de décoder l'image.");
        return autoOrient ? ApplyOrientation(decoded, codec.EncodedOrigin) : ToRgba8888(decoded);
    }

    public static SKBitmap DecodeFile(string path, bool autoOrient)
    {
        using var stream = File.OpenRead(path);
        return Decode(stream, autoOrient);
    }

    public static SKBitmap ToRgba8888(SKBitmap source) =>
        Transform(source, SKMatrix.CreateIdentity(), source.Width, source.Height);

    /// <summary>Rotation horaire de 90, 180 ou 270 degrés.</summary>
    public static SKBitmap Rotate(SKBitmap source, int degrees)
    {
        var origin = degrees switch
        {
            90 => SKEncodedOrigin.RightTop,
            180 => SKEncodedOrigin.BottomRight,
            270 => SKEncodedOrigin.LeftBottom,
            _ => throw new ArgumentOutOfRangeException(nameof(degrees), "Rotation non supportée."),
        };
        return ApplyOrientation(source, origin);
    }

    /// <summary>Applique l'orientation EXIF et retourne une image dont les pixels sont dans le sens d'affichage.</summary>
    public static SKBitmap ApplyOrientation(SKBitmap source, SKEncodedOrigin origin)
    {
        int w = source.Width, h = source.Height;
        return origin switch
        {
            SKEncodedOrigin.TopRight => Transform(source, new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1), w, h),
            SKEncodedOrigin.BottomRight => Transform(source, new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1), w, h),
            SKEncodedOrigin.BottomLeft => Transform(source, new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1), w, h),
            SKEncodedOrigin.LeftTop => Transform(source, new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1), h, w),
            SKEncodedOrigin.RightTop => Transform(source, new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1), h, w),
            SKEncodedOrigin.RightBottom => Transform(source, new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1), h, w),
            SKEncodedOrigin.LeftBottom => Transform(source, new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1), h, w),
            _ => ToRgba8888(source),
        };
    }

    /// <summary>Redimensionne pour que le plus petit côté soit au moins égal à <paramref name="minSize"/>.</summary>
    public static SKBitmap ResizeMin(SKBitmap source, int minSize)
    {
        var scale = Math.Max((float)minSize / source.Width, (float)minSize / source.Height);
        int w = Math.Max(1, (int)Math.Round(source.Width * scale));
        int h = Math.Max(1, (int)Math.Round(source.Height * scale));
        return Transform(source, SKMatrix.CreateScale(w / (float)source.Width, h / (float)source.Height), w, h);
    }

    /// <summary>Recadre la zone <paramref name="rect"/> au centre pour remplir un carré de <paramref name="size"/> pixels.</summary>
    public static SKBitmap CropCover(SKBitmap source, SKRectI rect, int size)
    {
        var clamped = SKRectI.Intersect(rect, new SKRectI(0, 0, source.Width, source.Height));
        if (clamped.Width <= 0 || clamped.Height <= 0)
        {
            throw new ArgumentException("La zone de recadrage est vide.", nameof(rect));
        }

        var scale = Math.Max((float)size / clamped.Width, (float)size / clamped.Height);
        var tx = -(scale * clamped.Left + (scale * clamped.Width - size) / 2f);
        var ty = -(scale * clamped.Top + (scale * clamped.Height - size) / 2f);
        return Transform(source, new SKMatrix(scale, 0, tx, 0, scale, ty, 0, 0, 1), size, size);
    }

    /// <summary>
    /// Enregistre le bitmap; le format est choisi selon l'extension (PNG, WebP, sinon JPEG).
    /// Pour un JPEG, <paramref name="exifSegment"/> (segment APP1 complet) est réinséré dans le fichier.
    /// </summary>
    public static void Save(SKBitmap bitmap, string path, byte[]? exifSegment = null)
    {
        var (format, quality) = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".png" => (SKEncodedImageFormat.Png, 100),
            ".webp" => (SKEncodedImageFormat.Webp, 75),
            _ => (SKEncodedImageFormat.Jpeg, 75),
        };

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, quality);
        using var stream = File.Create(path);
        if (format == SKEncodedImageFormat.Jpeg && exifSegment != null)
        {
            stream.Write(JpegExif.InsertExifSegment(data.ToArray(), exifSegment));
        }
        else
        {
            data.SaveTo(stream);
        }
    }

    /// <summary>Dessine <paramref name="source"/> transformé par <paramref name="matrix"/> dans une image de taille donnée.</summary>
    public static SKBitmap Transform(SKBitmap source, SKMatrix matrix, int width, int height)
    {
        var result = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(result);
        canvas.SetMatrix(matrix);
        canvas.DrawBitmap(source, 0, 0, new SKSamplingOptions(SKCubicResampler.Mitchell));
        return result;
    }
}
