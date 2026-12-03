using System.Numerics;
using Fretbuzz.Body;

namespace Fretbuzz.Views.Keyboard;

public sealed partial class KeyboardView
{
    /// <summary>
    /// Where a hand's palm is over the keys, given where its fingertips are: what a placement has to get right, as
    /// terms that are 0 when it does (<see cref="LeastSquares"/>; the guitar's <c>FrettingFit</c> on a keyboard).
    /// Everything is in millimetres of a real keyboard: x along the keys, y up from the white keys' tops, z toward
    /// the player from the white keys' front edge. The unknowns: the knuckles' row along the keys from under the
    /// hand's five-finger position, toward the player, up, and the hand's turn about the upright (as the way a point
    /// <see cref="TurnArm"/> from the middle moves).
    /// <list type="bullet">
    /// <item><b>Reach</b>: every finger's tip where its joints get it (<see cref="HandSolver.Miss"/>), not nearly
    /// straight and not curled up; the thumb's tip within the thumb's length of its base.</item>
    /// <item><b>Curved fingers</b>: among the places that reach, the one where the fingers are curved as a pianist
    /// holds them (<see cref="Curved"/> of their length from knuckle to tip). Weak.</item>
    /// <item><b>The wrist</b>: the forearm comes from an elbow in front of the keyboard; the wrist bends and leans
    /// only as far as a wrist does (<see cref="Arm"/>), and is straight where nothing asks otherwise.</item>
    /// <item><b>Home</b>: level over the keys, the knuckles above the white keys' fronts, unturned.</item>
    /// </list>
    /// </summary>
    private ref struct KeyFit : IResiduals
    {
        public const int Unknowns = 4, Residuals = 4 * 3 + 2 + 3 + Unknowns;

        public HandAnatomy Hand;
        public float Side;
        /// <summary>The knuckles' row with every unknown at 0, and the elbow.</summary>
        public Vector3 Base, Elbow;
        /// <summary>The digits' tips (the thumb first) and how much each has to be there.</summary>
        public ReadOnlySpan<Vector3> Tips;
        public ReadOnlySpan<float> Claims;

        private static Vector3 Forward0 => new(0, MathF.Sin(PalmRise), -MathF.Cos(PalmRise));
        private static Vector3 Volar => new(0, -MathF.Cos(PalmRise), -MathF.Sin(PalmRise));

        /// <summary>The palm's place for the unknowns: along the keys, toward the player, up, and its turn.</summary>
        public readonly Vector4 Place(scoped ReadOnlySpan<float> x) => new(Base.X + x[0], Base.Z + x[1], Base.Y + x[2], x[3]);

        /// <summary>The hand at a place (<see cref="Place"/>).</summary>
        public readonly void Frame(Vector4 place, out PalmFrame frame)
        {
            var turn = Side * place.W / TurnArm;
            var across0 = new Vector3(Side, 0, 0);
            var forward = Forward0 * MathF.Cos(turn) + across0 * MathF.Sin(turn);
            var across = across0 * MathF.Cos(turn) - Forward0 * MathF.Sin(turn);
            var knuckles = new Vector3(place.X, place.Z, place.Y);
            frame = new PalmFrame(knuckles - (across * Hand.Row.X + forward * Hand.Row.Y + Volar * Hand.Row.Z), forward, across, Volar, 1);
        }

        public readonly void Evaluate(scoped ReadOnlySpan<float> x, scoped Span<float> r)
        {
            Frame(Place(x), out var frame);
            var i = 0;
            for (var f = 0; f < 4; f++)
            {
                var (tip, claim) = (Tips[f + 1], Claims[f + 1]);
                var length = Hand.Bones(f).Length;
                var distance = Vector3.Distance(tip, frame.At(Hand.KnuckleAt(f)));
                var miss = HandSolver.Miss(Hand, f, Hand.Axes(frame, f, HandAnatomy.RestCup), 1, tip);
                r[i++] = claim * (MustReach * miss + Comfort * MathF.Max(0, distance - Straight * length));
                r[i++] = claim * Comfort * MathF.Max(0, Curled * length - distance);
                r[i++] = claim * Curve * (distance - Curved * length);
            }
            ref readonly var thumb = ref Hand[HandAnatomy.Thumb];
            var reach = Vector3.Distance(frame.At(Hand.ThumbBaseAt), Tips[0]);
            r[i++] = Claims[0] * MustReach * MathF.Max(0, reach - ThumbReach * (thumb.Metacarpal + thumb.Length));
            r[i++] = Claims[0] * Comfort * MathF.Max(0, ThumbNear * (thumb.Metacarpal + thumb.Length) - reach);

            var (flexed, ulnar) = Arm.Wrist(frame.Wrist, Elbow, frame.Forward, frame.Across, frame.Volar);
            r[i++] = WristHolds * Arm.PastBend(flexed) * TurnArm;
            r[i++] = WristHolds * Arm.PastLean(ulnar) * TurnArm;
            r[i++] = WristStraight * ulnar * TurnArm;

            r[i++] = HomeAlong * x[0];
            r[i++] = HomeIn * x[1];
            r[i++] = HomeHigh * x[2];
            r[i++] = HomeTurn * x[3];
        }
    }

    /// <summary>The hand's turn is solved as the way a point this far from its middle moves (millimetres).</summary>
    private const float TurnArm = 50f;
    private const int PlacementSteps = 14;
    /// <summary>How much the palm rises from the wrist to the knuckles (radians): the hand's arch. [EST]</summary>
    private const float PalmRise = 0.16f;
    /// <summary>How far the fingertips' last bones lean forward from straight down as they come onto a key. [EST]</summary>
    private const float FingerSlant = 0.45f;
    /// <summary>At home: the knuckles' row this high over the white keys and this far toward the player from their
    /// front edge (negative: over the keys), the middle finger this far to the thumb's side of the row's middle
    /// (millimetres of a medium hand). [EST]</summary>
    private const float KnucklesHigh = 50f, KnucklesIn = -8f, MiddleFromRow = 9f;
    /// <summary>The hand that is over the other (<see cref="KeyHandPose.Over"/>) is at home this much higher and
    /// this much further in; the one under it this much nearer the player (millimetres). [EST]</summary>
    private const float OverHigh = 32f, OverIn = 30f, UnderOut = 12f;
    /// <summary>The elbow: this far outward from the hand's place and this high over the keys (millimetres), and how
    /// much of the arm's length toward the player from the knuckles. [EST]</summary>
    private const float ElbowOut = 70f, ElbowHigh = 30f, ElbowBack = 0.97f;
    /// <summary>How far from its knuckle a fingertip is at most, at least, and where a pianist's curved finger has it
    /// (in finger lengths); the thumb's from its base at most and at least (in thumb lengths). [EST]</summary>
    private const float Straight = 0.93f, Curled = 0.55f, Curved = 0.8f, ThumbReach = 0.97f, ThumbNear = 0.55f;
    /// <summary>How the terms weigh against a playing fingertip a millimetre out of reach; a finger with nothing to
    /// play counts <see cref="FreeClaim"/> of one that plays. [EST]</summary>
    private const float MustReach = 2f, Comfort = 0.4f, Curve = 0.08f, WristHolds = 0.8f, WristStraight = 0.12f,
        HomeAlong = 0.1f, HomeIn = 0.12f, HomeHigh = 0.5f, HomeTurn = 0.2f, FreeClaim = 0.15f;
}
