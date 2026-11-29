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

    private static string ModelPath(string fileName)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "onnx", fileName);
        Assert.True(File.Exists(path), $"Modèle ONNX introuvable : {path}");
        return path;
    }
}
