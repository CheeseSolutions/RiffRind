namespace Fretbuzz.Views.Body;

/// <summary>What a placement has to get right, as numbers that are all 0 when it does (<see cref="LeastSquares"/>).</summary>
internal interface IResiduals
{
    /// <summary>How far <paramref name="x"/> is from right, term by term (a term that is satisfied: 0).</summary>
    void Evaluate(scoped ReadOnlySpan<float> x, scoped Span<float> residuals);
}

/// <summary>
/// Finds the few numbers that satisfy many wishes at once as well as they can be (the least sum of squares):
/// Levenberg-Marquardt with a measured Jacobian, a fixed number of steps from where <c>x</c> starts, nothing
/// allocated. For a hand's place: where the palm is so that every finger reaches, nothing is inside the instrument and
/// the wrist is within its range, instead of corrections applied one after the other.
/// </summary>
internal static class LeastSquares
{
    /// <summary>The most unknowns (a palm's place and turn).</summary>
    public const int MostUnknowns = 6;
    /// <summary>The damping at which steps are too short to matter.</summary>
    private const float Stuck = 1e4f;

    /// <summary>Improves <paramref name="x"/> in place; returns what is left (the sum of the squared residuals).</summary>
    public static float Minimize<T>(ref T problem, Span<float> x, int residuals, int steps, float nudge = 0.05f) where T : IResiduals, allows ref struct
    {
        var n = x.Length;
        Span<float> r = stackalloc float[residuals], tried = stackalloc float[residuals], jacobian = stackalloc float[residuals * n];
        Span<float> a = stackalloc float[n * n], g = stackalloc float[n], step = stackalloc float[n], at = stackalloc float[n];
        r.Clear();
        problem.Evaluate(x, r);
        var cost = Dot(r, r);
        var damping = 1e-2f;
        // (A refused step changes nothing but the damping: the slopes measured are still good. Damped until a step
        // moves nothing: nothing better nearby.)
        var measured = false;
        for (var k = 0; k < steps && cost > 1e-8f && damping < Stuck; k++)
        {
            for (var j = 0; j < n && !measured; j++)
            {
                x.CopyTo(at);
                at[j] += nudge;
                tried.Clear();
                problem.Evaluate(at, tried);
                for (var i = 0; i < residuals; i++) jacobian[i * n + j] = (tried[i] - r[i]) / nudge;
            }
            measured = true;
            for (var p = 0; p < n; p++)
            {
                g[p] = 0;
                for (var i = 0; i < residuals; i++) g[p] -= jacobian[i * n + p] * r[i];
                for (var q = 0; q < n; q++)
                {
                    var sum = 0f;
                    for (var i = 0; i < residuals; i++) sum += jacobian[i * n + p] * jacobian[i * n + q];
                    a[p * n + q] = sum;
                }
            }
            for (var p = 0; p < n; p++) a[p * n + p] = a[p * n + p] * (1 + damping) + 1e-6f;
            if (!Solve(a, g, step, n)) { damping *= 4; continue; }
            for (var j = 0; j < n; j++) at[j] = x[j] + step[j];
            tried.Clear();
            problem.Evaluate(at, tried);
            var next = Dot(tried, tried);
            if (next < cost)
            {
                // (Settled: a step that moves nothing by a hundredth and gains next to nothing is the last.)
                var settled = cost - next < 1e-4f * cost + 1e-7f && Dot(step, step) < 1e-4f;
                at.CopyTo(x);
                tried.CopyTo(r);
                (cost, damping, measured) = (next, MathF.Max(damping * 0.4f, 1e-5f), false);
                if (settled) break;
            }
            else damping *= 4;
        }
        return cost;
    }

    private static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        var sum = 0f;
        for (var i = 0; i < a.Length; i++) sum += a[i] * b[i];
        return sum;
    }

    /// <summary>Solves a·x = b (a: n by n, changed) by elimination with pivoting; false when a has no inverse.</summary>
    private static bool Solve(Span<float> a, Span<float> b, Span<float> x, int n)
    {
        for (var c = 0; c < n; c++)
        {
            var pivot = c;
            for (var row = c + 1; row < n; row++)
                if (MathF.Abs(a[row * n + c]) > MathF.Abs(a[pivot * n + c])) pivot = row;
            if (MathF.Abs(a[pivot * n + c]) < 1e-12f) return false;
            if (pivot != c)
            {
                for (var k = 0; k < n; k++) (a[c * n + k], a[pivot * n + k]) = (a[pivot * n + k], a[c * n + k]);
                (b[c], b[pivot]) = (b[pivot], b[c]);
            }
            for (var row = c + 1; row < n; row++)
            {
                var m = a[row * n + c] / a[c * n + c];
                for (var k = c; k < n; k++) a[row * n + k] -= m * a[c * n + k];
                b[row] -= m * b[c];
            }
        }
        for (var row = n - 1; row >= 0; row--)
        {
            var sum = b[row];
            for (var k = row + 1; k < n; k++) sum -= a[row * n + k] * x[k];
            x[row] = sum / a[row * n + row];
        }
        return true;
    }
}
