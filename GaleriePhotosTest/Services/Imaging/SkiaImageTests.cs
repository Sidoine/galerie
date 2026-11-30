using GaleriePhotos.Services.Imaging;
using SkiaSharp;
using Xunit;

namespace GaleriePhotosTest.Services.Imaging;

public class SkiaImageTests
{
    [Fact]
    public void ResizeMin_ScalesShortestSideToMinSize()
    {
        using var source = new SKBitmap(200, 100);

        using var result = SkiaImage.ResizeMin(source, 50);

        Assert.Equal(100, result.Width);
        Assert.Equal(50, result.Height);
    }

    [Fact]
    public void Rotate90_SwapsDimensions()
    {
        using var source = new SKBitmap(10, 5);

        using var result = SkiaImage.Rotate(source, 90);

        Assert.Equal(5, result.Width);
        Assert.Equal(10, result.Height);
    }

    [Fact]
    public void CropCover_ReturnsRequestedSquareSize()
    {
        using var source = new SKBitmap(100, 100);

        using var result = SkiaImage.CropCover(source, SKRectI.Create(10, 10, 20, 10), 150);

        Assert.Equal(150, result.Width);
        Assert.Equal(150, result.Height);
    }

    [Fact]
    public void ArcFaceEmbedder_ProducesUnitLengthEmbedding()
    {
        using var embedder = new ArcFaceEmbedder(ModelPath("arcfaceresnet100-11-int8.onnx"));
        using var face = new SKBitmap(ArcFaceEmbedder.InputSize, ArcFaceEmbedder.InputSize);

        var embedding = embedder.GenerateEmbedding(face);

        Assert.Equal(512, embedding.Length);
        Assert.Equal(1f, MathF.Sqrt(embedding.Sum(v => v * v)), 3);
    }

    [Fact]
    public void ScrfdFaceDetector_RunsOnBlankImageWithoutFaces()
    {
        using var detector = new ScrfdFaceDetector(ModelPath("scrfd_2.5g_kps.onnx"));
        using var image = new SKBitmap(640, 480);

        var faces = detector.Detect(image);

        Assert.Empty(faces);
    }

    [Fact]
    public void Save_WithExifSegment_KeepsDateTakenInJpeg()
    {
        using var source = new SKBitmap(20, 10);
        var exifSegment = BuildExifSegment("2024:05:06 07:08:09");
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.jpg");
        try
        {
            using var rotated = SkiaImage.Rotate(source, 90);

            SkiaImage.Save(rotated, path, exifSegment);

            using var stream = File.OpenRead(path);
            Assert.Equal(new DateTime(2024, 5, 6, 7, 8, 9), PhotoExifReader.Read(stream).DateTaken);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Construit un segment APP1 EXIF minimal contenant uniquement DateTime dans IFD0 (big-endian).</summary>
    private static byte[] BuildExifSegment(string dateTime)
    {
        byte[] tiff =
        [
            0x4D, 0x4D, 0x00, 0x2A, 0x00, 0x00, 0x00, 0x08, // en-tête, IFD0 à l'offset 8
            0x00, 0x01,                                     // une entrée
            0x01, 0x32, 0x00, 0x02, 0x00, 0x00, 0x00, 0x14, // DateTime, ASCII, 20 octets
            0x00, 0x00, 0x00, 0x1A,                         // valeur à l'offset 26
            0x00, 0x00, 0x00, 0x00,                         // pas d'IFD suivant
        ];
        var value = System.Text.Encoding.ASCII.GetBytes(dateTime + "\0");
        var payload = "Exif\0\0"u8.ToArray().Concat(tiff).Concat(value).ToArray();
        int length = payload.Length + 2;
        return [0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. payload];
    }

    private static string ModelPath(string fileName)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "onnx", fileName);
        Assert.True(File.Exists(path), $"Modèle ONNX introuvable : {path}");
        return path;
    }
}
