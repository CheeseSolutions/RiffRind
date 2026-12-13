using System.Numerics;
using RiffRind.Body;
using RiffRind.Views.Body;

using static RiffRind.Views.Body.HandFit;

namespace RiffRind.Views.Guitar;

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
    /// <item><b>On the pad</b>: a pressing fingertip's last bone, as the finger bends to its place
    /// (<see cref="HandSolver.Touch"/>), doesn't lean past upright toward the hand's edge: past that it stands on its
    /// nail (an index on the string nearest the palm, curled to the end of its joints).</item>
    /// <item><b>A barre</b>: the barring finger's knuckle is at its fret, and far enough back that the finger lies
    /// straight (what its tip may go past the last string by is taken off first).</item>
    /// <item><b>The neck</b>: the knuckles, the middle of the palm and the wrist stay out of the wood
    /// (<see cref="NeckGeometry.Within"/>), as thick as they are and <see cref="NeckClear"/> more.</item>
    /// <item><b>The wrist</b>: the forearm comes from the elbow; the wrist bends and leans only as far as a wrist
    /// does (<see cref="Arm"/>).</item>
    /// <item><b>Home</b>: among the places that do all that, the one nearest where a relaxed hand holds a neck
    /// (<see cref="KnucklesPast"/>, <see cref="KnucklesNear"/>, unturned, under its fingers). Weak: it only decides
    /// where nothing else does. But in a bend, where the palm goes with the pushed string (<see cref="BendFromWrist"/>).</item>
    /// <item><b>The thumb's brace</b>: a bend heavy enough to be pushed from the wrist turns against the thumb hooked
    /// over the neck (docs/string-forces.md); the hand is where that thumb reaches its place.</item>
    /// </list>
    /// </summary>
    private ref struct FrettingFit : IResiduals
    {
        public const int Unknowns = 4, PerFinger = 5, Residuals = 4 * PerFinger + 1 + 6 + 2 + 1 + Unknowns;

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
        /// <summary>The hand's turn (the fourth unknown) when it is given, and only its place is asked (between two
        /// grips: <see cref="NeckHand"/>).</summary>
        public float? TurnHeld;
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
            var frame = new PalmFrame(wrist, forward, across, volar, scale);
            Span<Vector3> joints = stackalloc Vector3[4];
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
                // (A finger that stands on its tip is bent to its place once, for both: see "On its pad" below.)
                var stands = Claims[f] * own * (1 - Lying[f]);
                var (miss, nail) = (0f, 0f);
                if (stands > 0.01f)
                {
                    var axes = Hand.Axes(frame, f, Cup);
                    HandSolver.Touch(Hand, f, axes, scale, Tips[f], out var bent, out miss, Arched(Front, Edge), Claims[f]);
                    miss /= scale;
                    HandAnatomy.Bend(axes, bones, scale, bent, joints);
                    nail = MathF.Max(0, -TipLean(joints[3] - joints[2], Front, Edge));
                }
                else if (Claims[f] * own > 0.01f)
                {
                    miss = HandSolver.Miss(Hand, f, Hand.Axes(frame, f, Cup), scale, Tips[f]) / scale;
                }
                r[i++] = own * (Comfort * (0.3f + 0.7f * Claims[f]) * MathF.Max(0, distance - Straight * length) + Claims[f] * MustReach * miss);
                r[i++] = Claims[f] * (Comfort * MathF.Max(0, float.Lerp(Curled, BarreCurl, Whole) * length - distance) + MathF.Max(0, BarreCurl * length - distance));
                var aside = MathF.Atan2(Vector3.Dot(to, across), MathF.Max(Vector3.Dot(to, forward), 0.25f * length));
                r[i++] = Claims[f] * own * MathF.Max(0, MathF.Abs(aside) - bones.Spread) * length;
                // (Only a finger whose middle bone lies on the strings too: a small barre is the last bone's pad laid
                // flat, its end joint giving, with the hand where it is.)
                r[i++] = Lying[f] > 0 ? Claims[f] * WholeFinger[f] * MathF.Max(0, Lain(f, At(Hand.KnuckleAt(f)), 0) / Scale - MayPass[f]) : 0;
                // (On its pad: the finger bent to its place as it will be drawn, its last bone looked at.)
                r[i++] = stands * OnPad * nail * bones.Distal;
            }
            r[i++] = Barring >= 0 ? BarreHolds * Whole * (MiddleEnds[Barring].X - At(Hand.KnuckleAt(Barring)).X) / Scale : 0;

            // Out of the neck's wood.
            for (var f = 0; f < 4; f++) r[i++] = InWood(At(Hand.KnuckleAt(f)), Hand.Bones(f).AtKnuckle);
            r[i++] = InWood(At(new Vector3(0, 0.5f * Hand.PalmLength, 0)), Hand.PalmHalf);
            r[i++] = InWood(wrist, Hand.PalmHalf);

            // The wrist, from where the forearm comes.
            var (flexed, ulnar) = Arm.Wrist(wrist, Elbow, forward, across, Volar);
            r[i++] = WristHolds * Arm.PastBend(flexed) * TurnArm;
            r[i++] = WristHolds * Arm.PastLean(ulnar) * TurnArm;

            // The thumb that the wrist turns against: its place over the neck within the thumb's reach.
            ref readonly var thumb = ref Hand[HandAnatomy.Thumb];
            var thumbShort = MathF.Max(0, Vector3.Distance(At(Hand.ThumbBaseAt), ThumbTip) / Scale - ThumbReach * (thumb.Metacarpal + thumb.Length));
            // (Bounded: the hand comes in for the thumb as far as its fingers let it. A pull that grew with the distance
            // without end took the pressing fingers millimetres off their strings for a thumb place out of reach, and
            // the fit then had several answers about as good and went from one to another within frames.)
            r[i++] = ThumbHolds * ThumbBraces * ThumbPullMost * (1 - MathF.Exp(-thumbShort / ThumbPullMost));

            // And where nothing else decides: at home.
            r[i++] = HomeAlong * x[0];
            r[i++] = PastHolds * (x[1] - PastHome);
            r[i++] = HomeNear * (x[2] - KnucklesNear);
            r[i++] = TurnHeld is { } held ? TurnKept * (x[3] - held) : HomeTurn * x[3];
        }

        /// <summary>How far the fingers are from reaching their places with the hand at <paramref name="x"/>: the reach
        /// terms alone, squared and summed.</summary>
        public readonly float Short(scoped ReadOnlySpan<float> x)
        {
            Span<float> r = stackalloc float[Residuals];
            Evaluate(x, r);
            var sum = 0f;
            for (var f = 0; f < 4; f++) sum += r[PerFinger * f] * r[PerFinger * f];
            return sum;
        }

        private readonly float InWood(Vector3 at, float radius) =>
            NeckHolds * MathF.Max(0, Neck.Within(at.Y, at.Z, Mirror * at.X) / Scale + radius + NeckClear);
    }

    /// <summary>A fingertip's last bone a radian past upright toward the hand's edge (on its nail) weighs this much, per
    /// millimetre of that bone, against a fingertip a millimetre out of reach. [EST]</summary>
    private const float OnPad = 3f;

    /// <summary>
    /// The way a pressing fingertip's last bone is wanted to come down (from <paramref name="front"/>, into the board,
    /// and <paramref name="edge"/>, past the hand's edge of the neck): on its tip, arched, leaning the way the finger
    /// came. The finger bends toward it as far as its joints allow (<see cref="HandSolver.Touch"/>).
    /// </summary>
    private static Vector3 Arched(Vector3 front, Vector3 edge) => Vector3.Normalize(front * 0.8f - edge * 0.6f);

    /// <summary>How a fingertip's last <paramref name="bone"/> (from its end joint to its tip) stands on the board, across
    /// the strings: radians from straight into it, positive leaning away from the hand's edge (the way the finger came),
    /// negative past upright toward the edge (on the nail).</summary>
    private static float TipLean(Vector3 bone, Vector3 front, Vector3 edge) => MathF.Atan2(-Vector3.Dot(bone, edge), Vector3.Dot(bone, front));

    /// <summary>How far from its knuckle a fingertip is at most and, pressing, at least (in finger lengths).</summary>
    private const float Straight = 0.9f, Curled = 0.6f;
    /// <summary>The thumb bracing a bend weighs this much against a fingertip a millimetre out of reach: the hand
    /// comes in to hook it, as far as the fingers let it. [EST] (The weights every hand shares are <see cref="HandFit"/>'s.)</summary>
    private const float ThumbHolds = 0.6f;
    /// <summary>The most the thumb's place pulls by, as millimetres out of reach (it pulls by the millimetre near its
    /// place, and no harder from further than this). [EST: the smallest that keeps the thumb's misses about where
    /// they were on the demo's bends, 221 frames for 182, with no pressing finger short.]</summary>
    private const float ThumbPullMost = 40f;
    /// <summary>A turn that is given (<see cref="FrettingFit.TurnHeld"/>) weighs this much against a fingertip a
    /// millimetre out of reach: it is kept.</summary>
    private const float TurnKept = 20f;
    /// <summary>How far along the neck a finger lying across strings may slant from its knuckle to the strings
    /// (millimetres): a small barre is laid on as the hand has it, it doesn't square the hand up.</summary>
    private const float Slant = 14f;
    /// <summary>How much the palm clears the neck's wood by (millimetres).</summary>
    private const float NeckClear = 1f;
    /// <summary>How the terms weigh against a fingertip a millimetre out of reach: a barre's fret, the neck's wood, the
    /// wrist's range; and the pull home along the neck, past its edge, toward the player and of the turn.</summary>
    private const float BarreHolds = 2f, NeckHolds = 1.5f, HomeAlong = 0.12f, HomePast = 0.2f, HomeNear = 0.3f;
    /// <summary>The fretting arm: how much the forearm leans from the palm's line toward the palm's side at rest (the
    /// wrist a little bent), and how far toward the bridge from the hand the elbow is.</summary>
    private const float ForearmLift = 0.2f, ElbowBridgeward = 30f;
}
