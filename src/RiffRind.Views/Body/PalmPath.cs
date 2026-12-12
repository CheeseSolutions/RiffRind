using System.Numerics;

namespace RiffRind.Views.Body;

/// <summary>Where a hand's palm wants to be at the moments of a song (<see cref="PalmPath.Step"/> apart), each by
/// itself: what <see cref="PalmPath"/> plans a path through.</summary>
internal interface IPalmMoments
{
    /// <summary>The palm's place at moment <paramref name="index"/> (three coordinates and a turn, in whatever the
    /// instrument's view measures them) and how firmly the hand's firmest finger presses then (0 to 1). False: no
    /// hand then.</summary>
    bool At(long index, out Vector4 place, out float press);
}

/// <summary>
/// The palm has weight: it doesn't jump to where its fingers want it at each moment, it goes along a path planned
/// through those places, setting off for a place before the fingers must be there. The same on every instrument
/// (docs/ghost-hands.md, "The palm's path"); what a moment's place is, is the instrument's.
/// </summary>
internal static class PalmPath
{
    /// <summary>The path looks this far ahead and back, at the palm's places this far apart (seconds of the song).</summary>
    public const double Window = 0.75, Step = 0.025;
    /// <summary>How stiff the planned path is against being at the palm's place of each moment: while a finger presses
    /// (it follows what lasts longer than about a seventh of a second) and while none does (it glides). [EST: tuned on
    /// Shots --check.]</summary>
    private const float Firm = 2f, Loose = 150f;
    /// <summary>Where a finger presses, the planned path is at most this far from the palm's place of that moment
    /// (millimetres of hand: what a finger makes up for by reaching), tightened over at most this many rounds. [EST]</summary>
    public const float Near = 3f;
    private const int Rounds = 6;
    /// <summary>The song going on by this much or more between two frames, or going back, is a jump (a step in the
    /// song, a loop's start): none of the palm's places around the new time are known (seconds of the song).</summary>
    public const double Jump = 0.25;
    /// <summary>A hand that was out of the picture while its places were worked out (<see cref="Allowance"/>) comes
    /// back by this much of itself a frame. [EST]</summary>
    public const float BackAFrame = 0.25f;

    /// <summary>The moments the path at <paramref name="time"/> is planned through (<see cref="Window"/>), first and last.</summary>
    public static (long From, long To) Around(double time) => ((long)Math.Ceiling((time - Window) / Step), (long)Math.Floor((time + Window) / Step));

    /// <summary>The song's time since the frame before as the hands take it (0: a jump, <see cref="Jump"/>). A clock
    /// that was just set may be a hair behind where it was set to: the song stands then, it did not go back.</summary>
    public static (double Passed, bool Jumped) Since(double before, double time) =>
        (time - before) switch
        {
            >= 0 and < Jump and var passed => (passed, false),
            < 0 and > -Step => (0, false),
            _ => (0, true),
        };

    /// <summary>
    /// How many of the palm's places a frame may work out, the song having gone on by <paramref name="passed"/>:
    /// those the song playing on asks for and <paramref name="catchUp"/> more. After a jump a whole window of them is
    /// unknown, and working them all out in one frame holds the picture up (tools/RiffRind.Shots --jumps): they are
    /// worked out over the next frames instead, the hand out of the picture until its window is whole.
    /// <paramref name="overFrames"/> false: all at once (a still).
    /// </summary>
    public static int Allowance(double passed, int catchUp, bool overFrames) =>
        overFrames ? catchUp + (int)Math.Ceiling(passed / Step) : int.MaxValue;

    /// <summary>
    /// The palm's place at <paramref name="time"/> on a path planned through its places of the moments around
    /// (<see cref="Window"/>): the smoothest one (least bending) that is near each moment's place, nearer where a
    /// finger presses then (within <paramref name="near"/>, in the places' own unit). One least-squares problem over
    /// the window; a function of the song's time alone. Null: no hand anywhere near.
    /// </summary>
    public static Vector4? Planned<T>(ref T moments, double time, float near) where T : IPalmMoments, allows ref struct
    {
        var (k0, k1) = Around(time);
        var n = (int)(k1 - k0 + 1);
        if (n < 4) return null;
        Span<float> a = stackalloc float[n * n], weight = stackalloc float[n], press = stackalloc float[n];
        Span<float> x = stackalloc float[n], y = stackalloc float[n], z = stackalloc float[n], turn = stackalloc float[n];
        Span<Vector4> wanted = stackalloc Vector4[n];
        var any = false;
        var last = default(Vector4);
        for (var i = 0; i < n; i++)
        {
            var there = moments.At(k0 + i, out var place, out var pressed);
            if (there) (last, any) = (place, true);
            // (A moment without a hand asks nothing: the path runs on through it.)
            (weight[i], press[i]) = (there ? 1 / float.Lerp(Loose, Firm, pressed) : 0, there ? pressed : 0);
            wanted[i] = last;
        }
        if (!any) return null;
        ReadOnlySpan<float> bend = [1, -2, 1];
        for (var round = 0; ; round++)
        {
            a.Clear();
            for (var i = 0; i < n; i++)
            {
                (x[i], y[i], z[i], turn[i]) = (wanted[i].X * weight[i], wanted[i].Y * weight[i], wanted[i].Z * weight[i], wanted[i].W * weight[i]);
                a[i * n + i] = weight[i] + 1e-6f;
            }
            // (The bending between three moments in a row, squared: the second difference.)
            for (var i = 0; i + 2 < n; i++)
            {
                for (var p = 0; p < 3; p++)
                    for (var q = 0; q < 3; q++) a[(i + p) * n + i + q] += bend[p] * bend[q];
            }
            // Cholesky, in place (the lower triangle; the matrix has two bands beside its diagonal), then the four right-hand sides.
            for (var c = 0; c < n; c++)
            {
                for (var i = c; i < Math.Min(n, c + 3); i++)
                {
                    var sum = a[i * n + c];
                    for (var k = Math.Max(0, i - 2); k < c; k++) sum -= a[i * n + k] * a[c * n + k];
                    a[i * n + c] = i == c ? MathF.Sqrt(MathF.Max(sum, 1e-12f)) : sum / a[c * n + c];
                }
            }

            Solve(x, a, n); Solve(y, a, n); Solve(z, a, n); Solve(turn, a, n);
            if (round == Rounds) break;
            // Where a finger presses and the path is further from the palm's place than the finger makes up for, that
            // moment weighs more the next time round: the path bends toward it, before and after, instead of leaping.
            var tight = true;
            for (var i = 0; i < n; i++)
            {
                var off = Vector3.Distance(new Vector3(x[i], y[i], z[i]), new Vector3(wanted[i].X, wanted[i].Y, wanted[i].Z));
                if (press[i] <= 0 || off <= near) continue;
                // (Growing from nothing at the edge of what the finger makes up for: the path is a smooth function of time.)
                (weight[i], tight) = (weight[i] * (1 + press[i] * 1.5f * (off / near * (off / near) - 1)), false);
            }
            if (tight) break;
        }
        static void Solve(Span<float> b, ReadOnlySpan<float> l, int n)
        {
            for (var i = 0; i < n; i++)
            {
                var sum = b[i];
                for (var k = Math.Max(0, i - 2); k < i; k++) sum -= l[i * n + k] * b[k];
                b[i] = sum / l[i * n + i];
            }
            for (var i = n - 1; i >= 0; i--)
            {
                var sum = b[i];
                for (var k = i + 1; k < Math.Min(n, i + 3); k++) sum -= l[k * n + i] * b[k];
                b[i] = sum / l[i * n + i];
            }
        }
        // Between two moments: a curve through four (Catmull-Rom), so the speed doesn't change at a moment.
        var at = time / Step - k0;
        var i1 = Math.Clamp((int)Math.Floor(at), 1, n - 3);
        var u = (float)(at - i1);
        float At(ReadOnlySpan<float> v) =>
            0.5f * (2 * v[i1] + (v[i1 + 1] - v[i1 - 1]) * u + (2 * v[i1 - 1] - 5 * v[i1] + 4 * v[i1 + 1] - v[i1 + 2]) * u * u + (3 * v[i1] - v[i1 - 1] - 3 * v[i1 + 1] + v[i1 + 2]) * u * u * u);
        return new Vector4(At(x), At(y), At(z), At(turn));
    }
}
