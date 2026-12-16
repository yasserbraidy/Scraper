namespace Scraper.Domain.Documents;

/// <summary>
/// Projects high-dimensional vectors (embeddings) onto their two strongest directions of variation, for a 2D map of the vector space.
/// Power iteration on XᵀX with deflation, so the 1536×1536 covariance matrix is never built.
/// </summary>
public static class Pca
{
    /// <summary>Coordinates of every row on the two principal axes, and the share of the total variance each axis captures.</summary>
    public static (double[] X, double[] Y, double ExplainedX, double ExplainedY) Project2D(IReadOnlyList<float[]> rows, int iterations = 60)
    {
        var n = rows.Count;
        if (n == 0)
        {
            return ([], [], 0, 0);
        }

        var d = rows[0].Length;
        var mean = new double[d];
        foreach (var r in rows)
        {
            for (var j = 0; j < d; j++)
            {
                mean[j] += r[j];
            }
        }

        for (var j = 0; j < d; j++)
        {
            mean[j] /= n;
        }

        var centered = rows.Select(r => Enumerable.Range(0, d).Select(j => r[j] - mean[j]).ToArray()).ToArray();
        var total = centered.Sum(r => r.Sum(v => v * v));
        if (total <= 0)
        {
            return (new double[n], new double[n], 0, 0);
        }

        var first = Axis(centered, null, iterations);
        var second = Axis(centered, first.Vector, iterations);
        return (first.Scores, second.Scores, first.Eigenvalue / total, second.Eigenvalue / total);
    }

    private static (double[] Vector, double[] Scores, double Eigenvalue) Axis(double[][] x, double[]? orthogonalTo, int iterations)
    {
        var n = x.Length;
        var d = x[0].Length;
        // A fixed, non-degenerate starting direction keeps the result deterministic.
        var v = Enumerable.Range(0, d).Select(j => Math.Sin(j + 1.0) + 1.5).ToArray();
        Normalize(Remove(v, orthogonalTo));
        var scores = new double[n];
        for (var it = 0; it < iterations; it++)
        {
            for (var i = 0; i < n; i++)
            {
                scores[i] = Dot(x[i], v);
            }

            var next = new double[d];
            for (var i = 0; i < n; i++)
            {
                var s = scores[i];
                var row = x[i];
                for (var j = 0; j < d; j++)
                {
                    next[j] += s * row[j];
                }
            }

            v = Normalize(Remove(next, orthogonalTo));
        }

        for (var i = 0; i < n; i++)
        {
            scores[i] = Dot(x[i], v);
        }

        return (v, scores, scores.Sum(s => s * s));
    }

    private static double[] Remove(double[] v, double[]? axis)
    {
        if (axis is null)
        {
            return v;
        }

        var p = Dot(v, axis);
        for (var j = 0; j < v.Length; j++)
        {
            v[j] -= p * axis[j];
        }

        return v;
    }

    private static double[] Normalize(double[] v)
    {
        var norm = Math.Sqrt(Dot(v, v));
        if (norm > 0)
        {
            for (var j = 0; j < v.Length; j++)
            {
                v[j] /= norm;
            }
        }

        return v;
    }

    private static double Dot(double[] a, double[] b)
    {
        double s = 0;
        for (var j = 0; j < a.Length; j++)
        {
            s += a[j] * b[j];
        }

        return s;
    }
}
