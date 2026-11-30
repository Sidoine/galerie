using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace GaleriePhotos.Services.Imaging;

public sealed record DetectedFace(SKRect Box, float Confidence, IReadOnlyList<PointF> Landmarks);

/// <summary>
/// Détecteur de visages SCRFD 2.5G (KPS) en ONNX. Reproduit le pré-traitement et le décodage de FaceAiSharp.
/// </summary>
public sealed class ScrfdFaceDetector : IDisposable
{
    private const float ScoreThreshold = 0.5f;
    private const float NmsThreshold = 0.4f;
    private const int MaximumInputSize = 640;
    private const int DivisibleBy = 32;
    private static readonly int[] Strides = { 8, 16, 32 };
    private const int AnchorsPerLocation = 2;

    private readonly InferenceSession _session;
    private readonly string _inputName;

    public ScrfdFaceDetector(string modelPath)
    {
        _session = new InferenceSession(modelPath);
        _inputName = _session.InputMetadata.Keys.First();
        if (_session.OutputMetadata.Count != 9)
        {
            throw new NotSupportedException("Seule la disposition de sortie SCRFD à 9 tenseurs (scores, bbox, kps) est supportée.");
        }
    }

    public IReadOnlyList<DetectedFace> Detect(SKBitmap image)
    {
        var (targetWidth, targetHeight) = GetTargetSize(image.Width, image.Height);
        var scale = Math.Min(Math.Min((float)targetWidth / image.Width, (float)targetHeight / image.Height), 1f);

        // Redimensionnement proportionnel, placé en haut à gauche ; le reste reste transparent (noir après normalisation).
        using var resized = SkiaImage.Transform(image, SKMatrix.CreateScale(scale, scale), targetWidth, targetHeight);
        var tensor = CreateTensor(resized);

        using var results = _session.Run(new[] { NamedOnnxValue.CreateFromTensor(_inputName, tensor) });
        var outputs = results.Select(r => r.AsEnumerable<float>().ToArray()).ToArray();

        var faces = new List<DetectedFace>();
        for (var s = 0; s < Strides.Length; s++)
        {
            CollectCandidates(outputs[s], outputs[3 + s], outputs[6 + s], Strides[s], targetWidth, targetHeight, faces);
        }

        var kept = NonMaximumSuppression(faces);
        var inverse = 1f / scale;
        return kept.Select(f => new DetectedFace(
            Scale(f.Box, inverse),
            f.Confidence,
            f.Landmarks.Select(p => new PointF(p.X * inverse, p.Y * inverse)).ToList().AsReadOnly()))
            .ToList()
            .AsReadOnly();
    }

    public void Dispose() => _session.Dispose();

    private static (int Width, int Height) GetTargetSize(int width, int height)
    {
        var w = (int)Math.Ceiling(width / (double)DivisibleBy) * DivisibleBy;
        var h = (int)Math.Ceiling(height / (double)DivisibleBy) * DivisibleBy;
        return w > MaximumInputSize || h > MaximumInputSize ? (MaximumInputSize, MaximumInputSize) : (w, h);
    }

    private static DenseTensor<float> CreateTensor(SKBitmap bitmap)
    {
        var width = bitmap.Width;
        var height = bitmap.Height;
        var plane = width * height;
        var tensor = new DenseTensor<float>(new[] { 1, 3, height, width });
        var pixels = bitmap.GetPixelSpan();
        var buffer = tensor.Buffer.Span;
        for (var i = 0; i < plane; i++)
        {
            buffer[i] = pixels[i * 4] / 255f - 0.5f;
            buffer[plane + i] = pixels[i * 4 + 1] / 255f - 0.5f;
            buffer[2 * plane + i] = pixels[i * 4 + 2] / 255f - 0.5f;
        }

        return tensor;
    }

    private static void CollectCandidates(float[] scores, float[] bboxes, float[] keypoints, int stride, int width, int height, List<DetectedFace> faces)
    {
        var featureWidth = width / stride;
        var featureHeight = height / stride;
        var count = featureWidth * featureHeight * AnchorsPerLocation;
        if (scores.Length != count || bboxes.Length != count * 4 || keypoints.Length != count * 10)
        {
            throw new InvalidOperationException("Dimensions de sortie SCRFD inattendues.");
        }

        for (var y = 0; y < featureHeight; y++)
        {
            for (var x = 0; x < featureWidth; x++)
            {
                for (var a = 0; a < AnchorsPerLocation; a++)
                {
                    var idx = (y * featureWidth + x) * AnchorsPerLocation + a;
                    var score = scores[idx];
                    if (score <= ScoreThreshold)
                    {
                        continue;
                    }

                    var cx = x * stride;
                    var cy = y * stride;
                    var b = idx * 4;
                    var box = new SKRect(
                        cx - bboxes[b] * stride,
                        cy - bboxes[b + 1] * stride,
                        cx + bboxes[b + 2] * stride,
                        cy + bboxes[b + 3] * stride);

                    var k = idx * 10;
                    var landmarks = new PointF[5];
                    for (var p = 0; p < 5; p++)
                    {
                        landmarks[p] = new PointF(
                            cx + keypoints[k + 2 * p] * stride,
                            cy + keypoints[k + 2 * p + 1] * stride);
                    }

                    faces.Add(new DetectedFace(box, score, landmarks));
                }
            }
        }
    }

    private static List<DetectedFace> NonMaximumSuppression(List<DetectedFace> faces)
    {
        var sorted = faces.OrderByDescending(f => f.Confidence).ToList();
        var kept = new List<DetectedFace>();
        while (sorted.Count > 0)
        {
            var best = sorted[0];
            kept.Add(best);
            sorted = sorted.Skip(1).Where(f => Iou(best.Box, f.Box) <= NmsThreshold).ToList();
        }

        return kept;
    }

    private static float Iou(SKRect a, SKRect b)
    {
        var interW = Math.Max(0, Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left) + 1);
        var interH = Math.Max(0, Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top) + 1);
        var inter = interW * interH;
        var areaA = (a.Right - a.Left + 1) * (a.Bottom - a.Top + 1);
        var areaB = (b.Right - b.Left + 1) * (b.Bottom - b.Top + 1);
        return inter / (areaA + areaB - inter);
    }

    private static SKRect Scale(SKRect r, float factor) =>
        new(r.Left * factor, r.Top * factor, r.Right * factor, r.Bottom * factor);
}
