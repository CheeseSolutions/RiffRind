using System.Numerics;
using Fretbuzz.Body;
using Fretbuzz.Music.Guitar;

namespace Fretbuzz.Charts.Guitar.Hands;

/// <summary>A fingertip of a grip: the finger (0 index to 3 little finger), its string (0 the lowest) and its fret.</summary>
public readonly record struct GripTip(int Finger, float String, float Fret);

/// <summary>
/// Whether a hand can hold a grip: the fingertips' places on a real neck in millimetres (the frets of the neck's scale
/// length, the strings <see cref="StringSpacing"/> apart), a palm placed for them (<see cref="LeastSquares"/>: every
/// finger reaches, the knuckles past the neck's edge, near a relaxed hand's place), and what the fingers then still
/// miss their strings by (<see cref="HandSolver.Miss"/>: their joints' ranges decide). The plan's own check of what
/// it asks of a hand; the view fits the drawn palm with more terms (the neck's wood, the wrist, the thumb), so the two
/// agree nearly, not exactly. An experiment: docs/fingering.md, section 17.
/// </summary>
public sealed class GripReach(HandReach reach, int strings)
{
    /// <summary>Between two strings where the fretting hand plays (millimetres; they fan from about 7 at the nut to
    /// 10.5 at the bridge). [EST]</summary>
    public const float StringSpacing = 8.5f;
    /// <summary>The palm's lean and a relaxed hand's place: the knuckles this far past the neck's edge and toward the
    /// board's face (millimetres), as the drawn hand has them.</summary>
    private const float PalmTilt = 1.0f, KnucklesPast = 10f, KnucklesNear = -2f, EdgePast = 4f, TurnArm = 50f;
    private const float MustReach = 2f, HomeAlong = 0.12f, HomePast = 0.2f, HomeNear = 0.3f, HomeTurn = 0.2f, NeckHolds = 1.5f;

    private readonly HandAnatomy _hand = new((float)(HandReach.Stretch(reach.Size) / HandReach.Stretch(HandSize.Medium)));

    /// <summary>The most any finger of <paramref name="grip"/> misses its string by with the palm where it holds
    /// the grip best (millimetres; 0: every finger reaches), and which finger that is.</summary>
    public float Miss(ReadOnlySpan<GripTip> grip, out int worst)
    {
        worst = -1;
        if (grip.Length == 0) return 0;
        // Each fingertip's place: its string, and the stretch of its fret it may stand in (a fingertip's half width
        // from each wire). Fingers on one string in one fret stand behind each other, the highest nearest the wire (a
        // bend's helpers): they share the fret's length.
        Span<Vector3> tips = stackalloc Vector3[4];
        Span<float> room = stackalloc float[4];
        Span<bool> has = stackalloc bool[4];
        var middle = 0f;
        foreach (var tip in grip)
        {
            var (same, before) = (0, 0);
            foreach (var other in grip)
                if (MathF.Abs(other.String - tip.String) < 0.5f && other.Fret == tip.Fret) { same++; if (other.Finger < tip.Finger) before++; }
            float from = (float)reach.Wire(tip.Fret - 1), width = (float)reach.FretWidth(tip.Fret) / same, half = (float)HandReach.FingertipWidth / 2;
            from += width * before;
            var free = MathF.Max(0, width / 2 - half);
            (tips[tip.Finger], room[tip.Finger], has[tip.Finger]) = (new Vector3(from + width / 2, (strings - 1 - tip.String) * StringSpacing, 0), free, true);
            middle += tips[tip.Finger].X / grip.Length;
        }
        var fit = new Fit { Hand = _hand, Tips = tips, Room = room, Has = has, Middle = middle };
        Span<float> x = [0, KnucklesPast, KnucklesNear, 0];
        LeastSquares.Minimize(ref fit, x, Fit.Residuals, 40);
        var most = 0f;
        for (var f = 0; f < 4; f++)
        {
            if (!has[f]) continue;
            var miss = fit.Miss(fit.Frame(x), f);
            if (miss > most) (most, worst) = (miss, f);
        }
        return most;
    }

    private ref struct Fit : IResiduals
    {
        public const int Residuals = 4 + 1 + 4;
        public HandAnatomy Hand;
        public ReadOnlySpan<Vector3> Tips;
        /// <summary>How far either way along its fret each fingertip may stand from <see cref="Tips"/>.</summary>
        public ReadOnlySpan<float> Room;
        public ReadOnlySpan<bool> Has;
        public float Middle;

        /// <summary>The palm at <paramref name="x"/>: along the neck from under the fingers, past the edge, toward the
        /// board's face, and its turn.</summary>
        public readonly PalmFrame Frame(scoped ReadOnlySpan<float> x)
        {
            // (The hand comes from past the highest string's edge: its fingers point across the strings toward the
            // lowest and away from the board, its palm faces the neck.)
            float cos = MathF.Cos(PalmTilt), sin = MathF.Sin(PalmTilt), turn = x[3] / TurnArm;
            Vector3 forward0 = new(0, cos, -sin), volar = new(0, sin, cos), across0 = new(1, 0, 0);
            var forward = forward0 * MathF.Cos(turn) + across0 * MathF.Sin(turn);
            var across = across0 * MathF.Cos(turn) - forward0 * MathF.Sin(turn);
            var knuckles = new Vector3(Middle + x[0], -(EdgePast + x[1]), x[2]);
            return new PalmFrame(knuckles - (across * Hand.Row.X + forward * Hand.Row.Y + volar * Hand.Row.Z), forward, across, volar, 1);
        }

        /// <summary>What finger <paramref name="f"/> misses its place by: it stands in its fret where it is nearest
        /// its own knuckle (fingers in one fret stagger along it, as in an open A chord).</summary>
        public readonly float Miss(in PalmFrame frame, int f)
        {
            var axes = Hand.Axes(frame, f, HandAnatomy.RestCup);
            var tip = Tips[f];
            tip.X = Math.Clamp(axes.Knuckle.X, tip.X - Room[f], tip.X + Room[f]);
            return HandSolver.Miss(Hand, f, axes, 1, tip);
        }

        public readonly void Evaluate(scoped ReadOnlySpan<float> x, scoped Span<float> r)
        {
            var frame = Frame(x);
            var i = 0;
            for (var f = 0; f < 4; f++)
                r[i++] = Has[f] ? MustReach * Miss(frame, f) : 0;
            // (The knuckles stay out of the neck: past its edge.)
            r[i++] = NeckHolds * MathF.Max(0, -x[1]);
            r[i++] = HomeAlong * x[0];
            r[i++] = HomePast * (x[1] - KnucklesPast);
            r[i++] = HomeNear * (x[2] - KnucklesNear);
            r[i++] = HomeTurn * x[3];
        }
    }
}
