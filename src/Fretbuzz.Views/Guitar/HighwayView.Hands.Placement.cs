using System.Numerics;
using Fretbuzz.Body;
using Fretbuzz.Views.Body;

namespace Fretbuzz.Views.Guitar;

public sealed partial class HighwayView
{
    /// <summary>
    /// Where the fretting hand's palm is, given where its fingertips are: everything a placement has to get right, as
    /// terms that are 0 when it does (<see cref="LeastSquares"/> finds the palm that leaves the least of them).
    /// The unknowns, in millimetres of hand: the knuckles' row along the neck from under the fingers, how far past
    /// the neck's edge, how far toward the player, and the hand's turn in its own plane (as the way a point
    /// <see cref="TurnArm"/> from the middle moves).
    /// <list type="bullet">
    /// <item><b>Reach</b>: no fingertip further from its knuckle than a finger goes nearly straight
    /// (<see cref="Straight"/> of its length), no pressing one nearer than a curled finger gets
    /// (<see cref="Curled"/>, <see cref="BarreCurl"/> beside a barre), none further to the side than a knuckle
    /// spreads.</item>
    /// <item><b>A barre</b>: the barring finger's knuckle is at its fret, and far enough back that the finger lies
    /// straight (what its tip may go past the last string by is taken off first).</item>
    /// <item><b>The neck</b>: the knuckles, the middle of the palm and the wrist stay out of the wood
    /// (<see cref="NeckGeometry.Within"/>), as thick as they are and <see cref="NeckClear"/> more.</item>
    /// <item><b>The wrist</b>: the forearm comes from the elbow; the wrist bends and leans only as far as a wrist
    /// does (<see cref="WristFlexed"/>, <see cref="WristExtended"/>, <see cref="WristUlnar"/>,
    /// <see cref="WristRadial"/>).</item>
    /// <item><b>Home</b>: among the places that do all that, the one nearest where a relaxed hand holds a neck
    /// (<see cref="KnucklesPast"/>, <see cref="KnucklesNear"/>, unturned, under its fingers). Weak: it only decides
    /// where nothing else does. But in a bend, where the palm goes with the pushed string (<see cref="BendFromWrist"/>).</item>
    /// <item><b>The thumb's brace</b>: a bend heavy enough to be pushed from the wrist turns against the thumb hooked
    /// over the neck (docs/string-forces.md); the hand is where that thumb reaches its place.</item>
    /// </list>
    /// </summary>
    private ref struct FrettingFit : IResiduals
    {
        public const int Unknowns = 4, Residuals = 4 * 4 + 1 + 6 + 2 + 1 + Unknowns;

        public HandAnatomy Hand;
        public NeckGeometry Neck;
        public float Scale, Mirror, Whole, Cup;
        /// <summary>Where past the neck's edge the knuckles are at home, and how firmly: with a bend the palm goes
        /// with the string (the push comes from the wrist, the fingers keep their shape).</summary>
        public float PastHome, PastHolds;
        public int Barring;
        /// <summary>The knuckles' row with every unknown at 0, and the unturned hand's directions.</summary>
        public Vector3 Base, Edge, Front, Forward, Across, Volar, Elbow;
        /// <summary>Where the thumb's tip is wanted on the neck's back, and how much it braces a bend there (0: it
        /// lies where it gets to).</summary>
        public Vector3 ThumbTip;
        public float ThumbBraces;
        public ReadOnlySpan<Vector3> Tips;
        /// <summary>How much each finger has to be where its tip is asked: pressing, or over its place about to.</summary>
        public ReadOnlySpan<float> Claims;
        /// <summary>Per finger: how much it lies across strings and how much of it does; where its last bone ends on
        /// the strings and where its middle bone does; how far its tip may go past the last string.</summary>
        public ReadOnlySpan<float> Lying, WholeFinger, MayPass;
        public ReadOnlySpan<Vector3> LastEnds, MiddleEnds;

        /// <summary>The hand at <paramref name="x"/>: the middle of its knuckles' row and its directions.</summary>
        public readonly void Place(ReadOnlySpan<float> x, out Vector3 knuckles, out Vector3 forward, out Vector3 across)
        {
            var turn = x[3] / TurnArm;
            forward = Forward * MathF.Cos(turn) + Across * MathF.Sin(turn);
            across = Across * MathF.Cos(turn) - Forward * MathF.Sin(turn);
            knuckles = Base + new Vector3(Mirror * x[0], 0, 0) * Scale + Edge * (x[1] * Scale) + Front * (x[2] * Scale);
        }

        /// <summary>How much further back from the strings finger <paramref name="f"/>'s knuckle has to be for the
        /// finger to lie as straight as it lies (world units; negative: room to spare).</summary>
        public readonly float Lain(int f, Vector3 knuckle, float passed)
        {
            ref readonly var bones = ref Hand.Bones(f);
            // (Its last bone lies along the strings from the tip, the other two run on to the knuckle; across many
            // strings its middle bone lies on them too and only the first runs on.)
            var straight = (bones.Proximal + bones.Middle) * Scale * (f is 0 or 3 ? 0.95f : 0.985f);
            var first = bones.Proximal * Scale * 0.97f - Slanted(knuckle - (MiddleEnds[f] + Passed(f, passed)));
            return Lying[f] * float.Lerp(straight - Slanted(knuckle - (LastEnds[f] + Passed(f, passed))), first, WholeFinger[f]);
        }

        /// <summary>How far apart two points of a lying finger are, for how straight it lies: a finger needn't cross the
        /// strings squarely, so what it slants along the neck by (up to <see cref="Slant"/>) doesn't count.</summary>
        private readonly float Slanted(Vector3 between) =>
            (between with { X = MathF.Sign(between.X) * MathF.Max(0, MathF.Abs(between.X) - Slant * Scale) }).Length();

        /// <summary>A lying finger's points with its tip <paramref name="passed"/> further past the last string.</summary>
        private readonly Vector3 Passed(int f, float passed) =>
            passed == 0 ? default : Vector3.Normalize(Tips[f] - LastEnds[f]) * passed;

        public readonly void Evaluate(scoped ReadOnlySpan<float> x, scoped Span<float> r)
        {
            Place(x, out var knuckles, out var forward, out var across);
            var wrist = knuckles - (across * Hand.Row.X + forward * Hand.Row.Y + Volar * Hand.Row.Z) * Scale;
            var (volar, scale) = (Volar, Scale);
            Vector3 At(Vector3 local) => wrist + (across * local.X + forward * local.Y + volar * local.Z) * scale;
            var i = 0;
            for (var f = 0; f < 4; f++)
            {
                ref readonly var bones = ref Hand.Bones(f);
                var length = bones.Length;
                var to = (Tips[f] - At(Hand.KnuckleAt(f))) / Scale;
                var distance = to.Length();
                // (A barring finger isn't reached for with its tip: it lies, below.)
                var own = f == Barring ? 1 - Whole : 1;
                // (Comfortably within reach where that can be had; a pressing finger on its string whatever else gives.)
                // (The finger itself is asked: its joints' ranges say what it reaches, not a rule of thumb.)
                var miss = Claims[f] * own > 0.01f ? HandSolver.Miss(Hand, f, Hand.Axes(new PalmFrame(wrist, forward, across, volar, scale), f, Cup), scale, Tips[f]) / scale : 0;
                r[i++] = own * (Comfort * (0.3f + 0.7f * Claims[f]) * MathF.Max(0, distance - Straight * length) + Claims[f] * MustReach * miss);
                r[i++] = Claims[f] * (Comfort * MathF.Max(0, float.Lerp(Curled, BarreCurl, Whole) * length - distance) + MathF.Max(0, BarreCurl * length - distance));
                var aside = MathF.Atan2(Vector3.Dot(to, across), MathF.Max(Vector3.Dot(to, forward), 0.25f * length));
                r[i++] = Claims[f] * own * MathF.Max(0, MathF.Abs(aside) - bones.Spread) * length;
                // (Only a finger whose middle bone lies on the strings too: a small barre is the last bone's pad laid
                // flat, its end joint giving, with the hand where it is.)
                r[i++] = Lying[f] > 0 ? Claims[f] * WholeFinger[f] * MathF.Max(0, Lain(f, At(Hand.KnuckleAt(f)), 0) / Scale - MayPass[f]) : 0;
            }
            r[i++] = Barring >= 0 ? BarreHolds * Whole * (MiddleEnds[Barring].X - At(Hand.KnuckleAt(Barring)).X) / Scale : 0;

            // Out of the neck's wood.
            for (var f = 0; f < 4; f++) r[i++] = InWood(At(Hand.KnuckleAt(f)), Hand.Bones(f).AtKnuckle);
            r[i++] = InWood(At(new Vector3(0, 0.5f * Hand.PalmLength, 0)), Hand.PalmHalf);
            r[i++] = InWood(wrist, Hand.PalmHalf);

            // The wrist, from where the forearm comes.
            var arm = Vector3.Normalize(wrist - Elbow);
            var flexed = MathF.Atan2(-Vector3.Dot(arm, Volar), Vector3.Dot(arm, forward));
            var ulnar = -MathF.Asin(Math.Clamp(Vector3.Dot(arm, across), -1, 1));
            r[i++] = WristHolds * MathF.Max(MathF.Max(0, flexed - WristFlexed), -WristExtended - flexed) * TurnArm;
            r[i++] = WristHolds * MathF.Max(MathF.Max(0, ulnar - WristUlnar), -WristRadial - ulnar) * TurnArm;

            // The thumb that the wrist turns against: its place over the neck within the thumb's reach.
            ref readonly var thumb = ref Hand[HandAnatomy.Thumb];
            r[i++] = ThumbHolds * ThumbBraces * MathF.Max(0, Vector3.Distance(At(Hand.ThumbBaseAt), ThumbTip) / Scale - ThumbReach * (thumb.Metacarpal + thumb.Length));

            // And where nothing else decides: at home.
            r[i++] = HomeAlong * x[0];
            r[i++] = PastHolds * (x[1] - PastHome);
            r[i++] = HomeNear * (x[2] - KnucklesNear);
            r[i++] = HomeTurn * x[3];
        }

        /// <summary>How far the fingers are from reaching their places with the hand at <paramref name="x"/>: the reach
        /// terms alone, squared and summed.</summary>
        public readonly float Short(scoped ReadOnlySpan<float> x)
        {
            Span<float> r = stackalloc float[Residuals];
            Evaluate(x, r);
            var sum = 0f;
            for (var f = 0; f < 4; f++) sum += r[4 * f] * r[4 * f];
            return sum;
        }

        private readonly float InWood(Vector3 at, float radius) =>
            NeckHolds * MathF.Max(0, Neck.Within(at.Y, at.Z, Mirror * at.X) / Scale + radius + NeckClear);
    }

    /// <summary>The fretting hand's turn is solved as the way a point this far from its middle moves (millimetres):
    /// a turn and a shift then weigh alike.</summary>
    private const float TurnArm = 50f;
    /// <summary>How far from its knuckle a fingertip is at most and, pressing, at least (in finger lengths).</summary>
    private const float Straight = 0.9f, Curled = 0.6f;
    /// <summary>A pressing fingertip on its string (<see cref="HandSolver.Miss"/>) weighs this much; being comfortably
    /// within reach weighs this much.</summary>
    private const float MustReach = 2f, Comfort = 0.4f;
    /// <summary>A thumb reaches this share of its length from its base (as <see cref="HandSolver.Oppose"/> finds), and
    /// the thumb bracing a bend weighs this much against a fingertip a millimetre out of reach: the hand comes in
    /// to hook it, as far as the fingers let it. [EST]</summary>
    private const float ThumbReach = 0.97f, ThumbHolds = 0.6f;
    /// <summary>How far along the neck a finger lying across strings may slant from its knuckle to the strings
    /// (millimetres): a small barre is laid on as the hand has it, it doesn't square the hand up.</summary>
    private const float Slant = 14f;
    /// <summary>How much the palm clears the neck's wood by (millimetres).</summary>
    private const float NeckClear = 1f;
    /// <summary>A wrist's range (radians): bent toward the palm and away from it, leaning toward the little finger
    /// and toward the thumb (docs/hand-anatomy.md).</summary>
    private const float WristFlexed = 1.22f, WristExtended = 1.13f, WristUlnar = 0.61f, WristRadial = 0.35f;
    /// <summary>How the terms weigh against a fingertip a millimetre out of reach: a barre's fret, the neck's wood, the
    /// wrist's range; and the pull home along the neck, past its edge, toward the player and of the turn.</summary>
    private const float BarreHolds = 2f, NeckHolds = 1.5f, WristHolds = 0.8f, HomeAlong = 0.12f, HomePast = 0.2f, HomeNear = 0.3f, HomeTurn = 0.2f;
    /// <summary>The fretting arm: the forearm's length (millimetres), how much it leans from the palm's line toward
    /// the palm's side at rest (the wrist a little bent), and how far toward the bridge from the hand the elbow is.</summary>
    private const float ForearmLength = 255f, ForearmLift = 0.2f, ElbowBridgeward = 30f;
}
