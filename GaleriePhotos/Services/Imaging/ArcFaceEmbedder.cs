using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace GaleriePhotos.Services.Imaging;

/// <summary>
/// Alignement et calcul d'embeddings ArcFace (modèle ResNet100 ONNX, entrée 1x3x112x112, sortie 512 dimensions normalisée L2).
/// Reproduit le pipeline de FaceAiSharp afin de garder les embeddings existants compatibles.
/// </summary>
public sealed class ArcFaceEmbedder : IDisposable
{
    public const int InputSize = 112;

    // Gabarit InsightFace : oeil gauche, oeil droit, nez, coin gauche et coin droit de la bouche.
    private static readonly PointF[] Template =
    {
        new(38.2946f, 51.6963f),
        new(73.5318f, 51.5014f),
        new(56.0252f, 71.7366f),
        new(41.5493f, 92.3655f),
        new(70.7299f, 92.2041f),
    };

    private readonly InferenceSession _session;
    private readonly string _inputName;

    public ArcFaceEmbedder(string modelPath)
    {
        _session = new InferenceSession(modelPath);
        _inputName = _session.InputMetadata.Keys.First();
    }

    /// <summary>Retourne un visage 112x112 aligné sur le gabarit à partir des 5 points de repère.</summary>
    public SKBitmap AlignFace(SKBitmap image, IReadOnlyList<PointF> landmarks)
    {
        return SkiaImage.Transform(image, EstimateAlignment(landmarks), InputSize, InputSize);
    }

    public float[] GenerateEmbedding(SKBitmap alignedFace)
    {
        if (alignedFace.Width != InputSize || alignedFace.Height != InputSize)
        {
            throw new ArgumentException($"Le visage doit faire {InputSize}x{InputSize} pixels.", nameof(alignedFace));
        }

        var tensor = new DenseTensor<float>(new[] { 1, 3, InputSize, InputSize });
        var pixels = alignedFace.GetPixelSpan();
        var buffer = tensor.Buffer.Span;
        var plane = InputSize * InputSize;
        for (var i = 0; i < plane; i++)
        {
            buffer[i] = pixels[i * 4] / 255f;
            buffer[plane + i] = pixels[i * 4 + 1] / 255f;
            buffer[2 * plane + i] = pixels[i * 4 + 2] / 255f;
        }

        using var results = _session.Run(new[] { NamedOnnxValue.CreateFromTensor(_inputName, tensor) });
        var embedding = results.First().AsEnumerable<float>().ToArray();
        return ToUnitLength(embedding);
    }

    public void Dispose() => _session.Dispose();

    /// <summary>Transformation affine (moindres carrés) envoyant les points de repère sur le gabarit.</summary>
    internal static SKMatrix EstimateAlignment(IReadOnlyList<PointF> landmarks)
    {
        if (landmarks.Count != 5)
        {
            throw new ArgumentException("Cinq points de repère sont requis.", nameof(landmarks));
        }

        var normal = new double[3, 3];
        var bx = new double[3];
        var by = new double[3];
        for (var k = 0; k < 5; k++)
        {
            double[] row = { landmarks[k].X, landmarks[k].Y, 1 };
            for (var i = 0; i < 3; i++)
            {
                for (var j = 0; j < 3; j++)
                {
                    normal[i, j] += row[i] * row[j];
                }

                bx[i] += row[i] * Template[k].X;
                by[i] += row[i] * Template[k].Y;
            }
        }

        var px = SolveLinearSystem(normal, bx);
        var py = SolveLinearSystem(normal, by);
        return new SKMatrix((float)px[0], (float)px[1], (float)px[2], (float)py[0], (float)py[1], (float)py[2], 0, 0, 1);
    }

    private static double[] SolveLinearSystem(double[,] a, double[] b)
    {
        var n = b.Length;
        var m = (double[,])a.Clone();
        var x = (double[])b.Clone();

        for (var col = 0; col < n; col++)
        {
            var pivot = col;
            for (var r = col + 1; r < n; r++)
            {
                if (Math.Abs(m[r, col]) > Math.Abs(m[pivot, col])) pivot = r;
            }

            for (var c = 0; c < n; c++)
            {
                (m[col, c], m[pivot, c]) = (m[pivot, c], m[col, c]);
            }

            (x[col], x[pivot]) = (x[pivot], x[col]);

            for (var r = col + 1; r < n; r++)
            {
                var factor = m[r, col] / m[col, col];
                for (var c = col; c < n; c++)
                {
                    m[r, c] -= factor * m[col, c];
                }

                x[r] -= factor * x[col];
            }
        }

        for (var r = n - 1; r >= 0; r--)
        {
            var sum = x[r];
            for (var c = r + 1; c < n; c++)
            {
                sum -= m[r, c] * x[c];
            }

            x[r] = sum / m[r, r];
        }

        return x;
    }

    private static float[] ToUnitLength(float[] vector)
    {
        var norm = (float)Math.Sqrt(vector.Sum(v => v * v));
        return vector.Select(v => v / norm).ToArray();
    }
}
