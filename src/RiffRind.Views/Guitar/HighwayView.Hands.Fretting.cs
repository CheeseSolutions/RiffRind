using System.Numerics;
using RiffRind.Body;
using RiffRind.Charts;
using RiffRind.Charts.Guitar;
using RiffRind.Charts.Guitar.Hands;
using RiffRind.Music.Guitar;
using RiffRind.Render;
using RiffRind.Songs;
using RiffRind.Views.Body;

namespace RiffRind.Views.Guitar;

/// <summary>The fretting hand as it is drawn: its palm placed for the fingertips it was laid out with (<see cref="NeckHand"/>), barres.</summary>
public sealed partial class HighwayView
{
    /// <summary>The height of a (fractional) string index at <paramref name="x"/>.</summary>
    private float RowHeight(float s, int strings, float x) =>
        _shape.RowY(Options.LowStringOnTop ? strings - 1 - s : s, Mirror * x);

    /// <summary>How far the fingers lean away from the player as they leave the knuckles (radians), where the knuckles
    /// are from the highest string: past its edge and toward the player (millimetres of hand), and how far toward the
    /// player the neck's back is, where the thumb lies.</summary>
    private const float PalmTilt = 1.0f, KnucklesPast = 10f, KnucklesNear = -2f;
    /// <summary>How many steps the palm's placement is improved over: going on from the frame before, and from scratch.</summary>
    private const int PlacementSteps = 40;
    /// <summary>The neck's back from the strings, in millimetres of hand: the neck's thickness less what the strings stand off it.</summary>
    /// <summary>The thumb on the neck's back: how far to the nut's side of the index's tip (millimetres of hand), and
    /// where across the back (0 the middle, 1 the edge away from the palm, −1 the palm's edge) it rests, hooks over
    /// for a bend, and lies at the nearest when it can't reach further.</summary>
    private const float ThumbBehind = 22f, ThumbRests = 0.3f, ThumbHooked = 0.97f, ThumbNearest = 0.75f;
    /// <summary>A heavy bend is pushed from the wrist, the fingers locked, against the thumb hooked over the neck; a
    /// light one by the fingers alone, the hand still. How much of the push is the wrist's is how far the plan has
    /// the thumb over (<see cref="HandPose.Over"/>: by the string's force, docs/string-forces.md). Of that share the
    /// palm itself goes this much of the way the
    /// string is pushed (the pivot gives a little), held to it this firmly (against a fingertip a millimetre out of
    /// reach). [EST; held firmly (0.8) a vibrato shook the whole hand: Hurricane's lead 1235 → 1386 jerks.]</summary>
    private const float BendFromWrist = 0.3f, BendHolds = 0.25f;
    /// <summary>The rest of a bend is the forearm's turn about the neck's edge at the index's knuckle: the fingertips
    /// are this far from that pivot (millimetres; a curled finger's knuckle to its tip), and the forearm turns at
    /// most this far for one (radians). [EST: Guitar World, Premier Guitar and JustinGuitar describe the turn
    /// (docs/fingering.md, section 4b); no angles are published.]</summary>
    private const float BendLever = 55f, BendTurnMost = 0.45f;
    /// <summary>A string pushed this far (world units) is a bend the whole hand is in.</summary>
    private const float BendFelt = 0.08f;
    /// <summary>A fingertip holding a string against its pull leans into it: its last bone tilts this far against
    /// the push (a share of its arch) from half an easy effort, fully at one and a half
    /// (<see cref="Music.Guitar.HandStrength.Easy"/>), and
    /// the joint gives. [EST]</summary>
    private const float LoadLean = 0.45f;
    /// <summary>A barre that takes most of what the finger has (<see cref="HandPose.Squeeze"/>): the thumb comes
    /// right behind the barring finger to squeeze against it, and the wrist drops this far (millimetres of hand).
    /// [EST: "the arm pulls back", docs/fingering.md, section 4b]</summary>
    private const float SqueezeDrop = 5f;
    /// <summary>How much further down the camera looks with the hands (the look-at point drops by this, times the zoom), and
    /// how much further toward the player the board in front of the strings then reaches.</summary>
    private const float HandRoom = 1.9f, HandBoard = 1.1f;
    /// <summary>
    /// How much wider the highway's frets are than a real neck's around <paramref name="fret"/>, measured against the
    /// fretting hand (a real neck's scale length; the hand is <see cref="FrettingScale"/>). The fretting hand is posed
    /// on a neck squeezed back to real proportions and then stretched along the neck by this much, so that it reaches
    /// the highway's frets as a hand reaches a real neck's (low on the neck about 1.6, at the 12th fret 1.9: the
    /// highway's frets narrow less than a real neck's).
    /// </summary>
    private float Stretch(float fret) => _fretScale.Width(fret) / ((float)Music.Guitar.HandReach.FretWidth(Options.Neck.ScaleLengthMm, fret) * FrettingScale);

    /// <summary>How much of the stretch the fingers' width is spared (0: they widen with the whole hand, 1: they
    /// keep their width while the palm and the gaps between them widen).</summary>
    private const float StretchedFingers = 0.6f;

    /// <summary>This frame's <see cref="Stretch"/> at the fretting hand.</summary>
    private float _handStretch = 1.6f;

    /// <summary>
    /// The fretting hand, seen from the player's side: its fingertips at <paramref name="tips"/> (index to pinky). It
    /// comes around the highest string's edge (the bottom of the strings with the low string on top, else the top),
    /// its thumb on the neck's back.
    /// </summary>
    /// <remarks>Its palm's place by itself, for the hand as laid out (<see cref="Lay"/>), is given back
    /// (<paramref name="palmAt"/> on the highway, <paramref name="palmTurn"/>); without <paramref name="draw"/> that is
    /// all (a moment around the frame's: <see cref="PalmSample"/>).</remarks>
    private void NeckHand(BodyBatch hand, int strings, scoped ReadOnlySpan<Vector3> tips, scoped ReadOnlySpan<Vector3> nears, ReadOnlySpan<float> presses,
        bool draw, out Vector3 palmAt, out float palmTurn)
    {
        Span<Vector3> joints = _joints;
        var there0 = _frettingThere;
        var scale = FrettingScale;
        var anatomy = _hand;
        // What each finger has a claim on: its string while it presses, and its place already while it is over it,
        // about to (a hand is where its next notes are before they sound; it doesn't leap when a finger lands).
        Span<float> claims = stackalloc float[4];
        for (var f = 0; f < 4; f++) claims[f] = MathF.Max(presses[f], (float)Easing.Smooth(_handPose[f].Placed));
        // The hand is posed on the neck squeezed along its length to a real neck's proportions about the hand's place
        // (fingertips and all), and stretched back at the end (Stretch): its fingers spread over the highway's wide
        // frets as a hand's do over a real neck's.
        var stretch = _handStretch;
        var centre = Mirror * _fretScale.Middle(MathF.Max(1, _handPose.Position) + 1.5f);
        Span<Vector3> squeezed = stackalloc Vector3[8];
        for (var f = 0; f < 4; f++)
        {
            squeezed[f] = tips[f] with { X = centre + (tips[f].X - centre) / stretch };
            squeezed[4 + f] = nears[f] with { X = centre + (nears[f].X - centre) / stretch };
        }
        tips = squeezed[..4];
        nears = squeezed[4..];
        var edge = new Vector3(0, Options.LowStringOnTop ? -1 : 1, 0); // from the strings past the hand's edge
        // A bend's push, as the fingers have it: how far across the neck the pressing fingers' strings are pushed
        // (millimetres of hand, toward past the edge).
        float pushed = 0f, pushing = 0f;
        for (var f = 0; f < 4; f++)
        {
            var on = Math.Clamp((int)MathF.Round(_handPose[f].String), 0, strings - 1);
            var push = presses[f] * _handPulls[on].Y * edge.Y / scale;
            if (MathF.Abs(push) > MathF.Abs(pushed)) pushed = push;
            pushing = MathF.Max(pushing, presses[f] * MathF.Min(1, MathF.Abs(_handPulls[on].Y) / BendFelt));
        }
        // The forearm turns for it (as one turns a door knob), about where the index's knuckle lies against the
        // neck's edge: the fingers keep their shape and go across with the string, the wrist goes the other way.
        // (As much of it as the wrist has: with the thumb behind the neck the fingers push a light bend alone.)
        var fromWrist = _handPose.Over;
        pushed *= fromWrist;
        pushing *= fromWrist;
        var tilt = PalmTilt + Math.Clamp(pushed / BendLever, -BendTurnMost, BendTurnMost);
        float cos = MathF.Cos(tilt), sin = MathF.Sin(tilt);
        var forward = -edge * cos - Front * sin; // from the wrist to the fingers: along the strings' plane and away
        var volar = -edge * sin + Front * cos;   // where the palm faces: the player (and the neck beside it)
        var across = new Vector3(Mirror, 0, 0);          // index to pinky: toward the higher frets
        Vector3 straightForward = forward, straightAcross = across;

        // The hand is under its fingers: the pressing ones say where (one sliding on ahead takes the hand along).
        float middleX = 0f, said = 0f;
        for (var f = 0; f < 4; f++)
        {
            var say = 0.2f + 0.8f * claims[f];
            middleX += say * (tips[f].X - Mirror * (anatomy.KnuckleAt(f).X - anatomy.Row.X) * scale);
            said += say;
        }
        middleX /= said;
        var edgeY = StringY(strings - 1, strings, middleX);
        var knuckles = new Vector3(middleX, edgeY, LineZ(middleX, edgeY)) + edge * (KnucklesPast * scale) + Front * (KnucklesNear * scale);
        // (Each knuckle from the middle of their row, as the palm has them.)
        Vector3 Knuckle(int f, Vector3 middle)
        {
            var from = (anatomy.KnuckleAt(f) - anatomy.Row) * scale;
            return middle + across * from.X + forward * from.Y + volar * from.Z;
        }
        // A finger lying across many strings (a full barre) sets the hand, as in a barre chord: its knuckle is at its
        // fret, straight past the neck's edge, and the whole hand turns toward the other pressing fingers' frets, so
        // that they go there side by side, curled, and none has to lean from its knuckle by itself.
        Span<float> over = stackalloc float[4];
        over.Clear();
        var barring = -1;
        var whole = 0f;
        for (var f = 0; f < 4; f++)
        {
            var w = Lying(nears[f] - tips[f]) * WholeFinger(nears[f] - tips[f], anatomy.Bones(f), scale) * claims[f];
            if (w > whole) (whole, barring) = (w, f);
        }
        // Where the palm is: one answer to everything it has to get right (FrettingFit). It is where the fingers reach
        // their places ON the strings: a finger over its string, about to play, is lifted from its knuckle, and comes
        // down from there. The hand doesn't come down with it.
        Span<Vector3> landed = stackalloc Vector3[8];
        for (var f = 0; f < 4; f++)
        {
            var down = _face * _fingerOff[f];
            (landed[f], landed[4 + f]) = (tips[f] + new Vector3(0, 0, down), nears[f] + new Vector3(0, 0, down));
        }
        Span<float> lies = stackalloc float[4], wholeFinger = stackalloc float[4], mayPass = stackalloc float[4];
        Span<Vector3> lastEnds = stackalloc Vector3[4], middleEnds = stackalloc Vector3[4];
        for (var f = 0; f < 4; f++)
        {
            ref readonly var bones = ref anatomy.Bones(f);
            var flat = nears[f] - tips[f];
            lies[f] = flat.LengthSquared() <= 1e-6f ? 0 : Lying(flat);
            wholeFinger[f] = lies[f] > 0 ? WholeFinger(flat, bones, scale) : 0;
            // (A finger lying across many strings needn't lie on them with its last bone: it goes on past the last
            // string and whatever part of it is over the strings holds them, like a full barre's, whose tip is beyond
            // the neck's far edge. Across two or three its tip is on the last of them and the pad of its last bone
            // holds the others: it doesn't reach past and press with its middle.)
            mayPass[f] = bones.Distal * BarrePast * lies[f] * wholeFinger[f];
            lastEnds[f] = BarrePoint(landed[f], landed[4 + f], bones.Distal * scale);
            middleEnds[f] = BarrePoint(landed[f], landed[4 + f], (bones.Distal + bones.Middle) * scale);
        }
        // The elbow: a forearm's length behind the wrist of a relaxed hand at the hand's position (it goes along the
        // neck with the position, not with the fingers: those the wrist follows).
        var homeBase = new Vector3(centre + Mirror * ElbowBridgeward * scale, edgeY, LineZ(centre, edgeY)) + edge * (KnucklesPast * scale) + Front * (KnucklesNear * scale);
        var homeWrist = homeBase - (across * anatomy.Row.X + forward * anatomy.Row.Y + volar * anatomy.Row.Z) * scale;
        var elbowAt = homeWrist + Vector3.Normalize(-forward + volar * ForearmLift) * (Arm.ForearmLength * scale);
        // (A barre that is hard to hold: how much of the squeeze the hand sets itself up for.)
        var squeeze = MathF.Max(whole, _handPose.Barre) * Math.Clamp(_handPose.Squeeze, 0, 1);
        var thumbRadius = anatomy[HandAnatomy.Thumb].AtTip * scale;
        // (Behind the neck it is opposite the first two fingers, between them (Niedt; docs/fingering.md, section 3);
        // hooked over the top it lies to the nut's side of the index, along the neck's edge.)
        // (Half a knuckle's width up the neck from the index: a free middle finger's wandering doesn't move it.)
        var between = MathF.Abs(anatomy.KnuckleAt(1).X - anatomy.KnuckleAt(0).X) / 2;
        // (Squeezing a barre it is right behind the barring finger.)
        var thumbAlong = Mirror * tips[0].X + float.Lerp(between * (1 - squeeze), -ThumbBehind, _handPose.Over) * scale;
        // (The grip is the plan's, taken ahead of the passage: HandIntent. Past the heel the thumb stays at it.)
        thumbAlong = float.Lerp(thumbAlong, MathF.Min(thumbAlong, _fretScale.Wire(NeckShape.Heel)), _handPose.High);
        var wantedSide = float.Lerp(float.Lerp(ThumbRests, 0, MathF.Max(whole, _handPose.Barre)), ThumbHooked, _handPose.Over);
        // Where the thumb can't get to it lies nearer the palm's edge of the back.
        Vector3 ThumbAt(float side) => this.ThumbAt(thumbAlong, thumbRadius, edge, side);
        // The thumb braces the pushes that need it: the hand closes round the neck ahead of each (the plan's).
        var braces = _handPose.Brace;
        var fit = new FrettingFit
        {
            PastHome = KnucklesPast + BendFromWrist * pushed + SqueezeDrop * squeeze,
            PastHolds = float.Lerp(HomePast, BendHolds, pushing),
            Hand = anatomy,
            Neck = _shape,
            Scale = scale,
            Mirror = Mirror,
            Whole = whole,
            Barring = barring,
            Cup = HandAnatomy.RestCup,
            Base = new Vector3(middleX, edgeY, LineZ(middleX, edgeY)),
            Edge = edge,
            Front = Front,
            Forward = forward,
            Across = across,
            Volar = volar,
            Elbow = elbowAt,
            // (The thumb that braces a bend has to get to its place over the neck: the hand comes in for it. Past
            // the heel it stays where it is.)
            ThumbTip = ThumbAt(wantedSide),
            ThumbBraces = braces,
            Tips = landed[..4],
            Claims = claims,
            Lying = lies,
            WholeFinger = wholeFinger,
            MayPass = mayPass,
            LastEnds = lastEnds,
            MiddleEnds = middleEnds,
        };
        // Between two grips the hand is between the two hands, as far along as the grip is: with the thumb's brace
        // half asked for, the fit has two answers about as good (the braced hand and the open one), and went from
        // one to the other in a frame. So the open hand and the braced hand are both found, and the hand is turned
        // between them by the brace.
        var between2 = braces is > 0 and < 1;
        Span<float> placed = stackalloc float[FrettingFit.Unknowns], braced = stackalloc float[FrettingFit.Unknowns], followed = stackalloc float[FrettingFit.Unknowns];
        var left = 0f;
        for (var grip = 0; grip < (between2 ? 2 : 1); grip++)
        {
            var into = grip == 0 ? placed : braced;
            if (between2) fit.ThumbBraces = grip;
            // From a relaxed hand's place, and from the moment before's answer (StartFrom).
            (into[0], into[1], into[2], into[3]) = (0, KnucklesPast, KnucklesNear, 0);
            var cost = LeastSquares.Minimize(ref fit, into, FrettingFit.Residuals, PlacementSteps);
            if (_fitFollows)
            {
                // (Each grip from its own answer of the moment before: started from the hand between the two, the braced
                // one fell into another answer from frame to frame as the brace let go.)
                var from = grip == 1 || braces >= 1 ? _fitFromBraced : _fitFrom;
                (followed[0], followed[1], followed[2], followed[3]) = (from.X, from.Y, from.Z, from.W);
                var costFollowed = LeastSquares.Minimize(ref fit, followed, FrettingFit.Residuals, PlacementSteps);
                // (Kept unless the cold one is clearly better, the fingers' reach counted over again: one number decides,
                // so that two answers about as good don't take turns.)
                if (cost + FitReach * fit.Short(into) >= FitKept * (costFollowed + FitReach * fit.Short(followed))) { followed.CopyTo(into); cost = costFollowed; }
            }
            left = grip == 0 ? cost : float.Lerp(left, cost, braces);
        }
        // (What each grip's fit goes on from: the open hand's own answer, and the braced one's where there are two.)
        _fitAt = new Vector4(placed[0], placed[1], placed[2], placed[3]);
        _fitAtBraced = between2 ? new Vector4(braced[0], braced[1], braced[2], braced[3]) : _fitAt;
        if (between2)
        {
            // (Its turn is what the two differ by; its place is the one its fingers reach from with that turn.)
            fit.ThumbBraces = braces;
            for (var k = 0; k < placed.Length; k++) placed[k] = float.Lerp(placed[k], braced[k], braces);
            fit.TurnHeld = placed[3];
            left = LeastSquares.Minimize(ref fit, placed, FrettingFit.Residuals, PlacementSteps);
            fit.TurnHeld = null;
        }
        if (draw) HandSolvedCost = left;
        fit.Place(placed, out knuckles, out forward, out across);
        // A lies finger whose knuckle is still too near to lie straight goes on past its last string by that much.
        for (var f = 0; f < 4; f++)
            if (lies[f] > 0) over[f] = Math.Clamp(fit.Lain(f, Knuckle(f, knuckles), 0), 0, mayPass[f] * scale);
        var elbow = fit.Elbow;
        // The palm is on its path through where its fingers want it (PalmPlanned: it has weight; a barre letting go
        // would else swing the hand back within a frame). But never further from where they want it now than its pressing
        // fingers reach from: in a slide the hand goes with the finger, it isn't left behind with the finger
        // stretched after its note.
        var posture = new HandPosture { Cup = HandAnatomy.RestCup };
        Span<Vector3> wanted = stackalloc Vector3[4];
        for (var f = 0; f < 4; f++) wanted[f] = over[f] > 0 ? BarrePoint(tips[f], nears[f], -over[f]) : tips[f];
        var solvedTurn = MathF.Atan2(-Vector3.Dot(across, straightForward), Vector3.Dot(across, straightAcross));
        var solved = knuckles;
        PalmFrame frame = default;
        // How far the pressing fingers are from their strings with the palm this much of the way to its place.
        (palmAt, palmTurn) = (knuckles with { X = centre + (knuckles.X - centre) * stretch }, solvedTurn);
        if (!draw) return;
        HandSolved = palmAt;
        var around = PalmPlanned(_handsTime);
        var (was, wasAt, wasTurn) = (around.There, around.Knuckles with { X = centre + (around.Knuckles.X - centre) / stretch }, around.Turn);
        float Behind(float way, ReadOnlySpan<Vector3> wanted, ReadOnlySpan<float> presses, out PalmFrame frame, ref Vector3 knuckles, ref float turned)
        {
            turned = was ? float.Lerp(wasTurn, solvedTurn, way) : solvedTurn;
            knuckles = was ? Vector3.Lerp(wasAt, solved, way) : solved;
            var ahead = straightForward * MathF.Cos(turned) + straightAcross * MathF.Sin(turned);
            var beside = straightAcross * MathF.Cos(turned) - straightForward * MathF.Sin(turned);
            frame = new PalmFrame(default, ahead, beside, volar, scale);
            frame = frame with { Wrist = knuckles - frame.Direction(anatomy.Row) * scale };
            var miss = 0f;
            for (var f = 0; f < 4; f++)
                if (presses[f] > 0) miss = MathF.Max(miss, presses[f] * HandSolver.Miss(anatomy, f, anatomy.Axes(frame, f, HandAnatomy.RestCup), scale, wanted[f]));
            return miss;
        }
        var turned = 0f;
        var along0 = was ? 0f : 1f;
        // (Counted from how far they are with the palm at its place: a finger that doesn't get to its string even
        // then isn't helped by the palm leaping there, and the leap is a jerk.)
        var allowed = along0 < 1 ? Behind(1, wanted, presses, out frame, ref knuckles, ref turned) + HandFit.PalmShort * scale : 0;
        if (along0 < 1 && Behind(along0, wanted, presses, out frame, ref knuckles, ref turned) > allowed)
        {
            // (As far behind as they still reach, found between where it would be and its place.)
            float tooFar = along0, near = 1;
            for (var i = 0; i < HandFit.CatchUpSteps; i++)
            {
                var mid = (tooFar + near) / 2;
                if (Behind(mid, wanted, presses, out frame, ref knuckles, ref turned) > allowed) tooFar = mid; else near = mid;
            }
            along0 = near;
        }
        Behind(along0, wanted, presses, out frame, ref knuckles, ref turned);
        (HandCaughtUp, HandUnreached) = (was ? along0 : 0, was ? (allowed - HandFit.PalmShort * scale) / scale : 0);
        (forward, across) = (frame.Forward, frame.Across);
        _frettingThere = true;
        (HandKnuckles, HandAcross) = (knuckles with { X = centre + (knuckles.X - centre) * stretch }, Vector3.Normalize(across with { X = across.X * stretch }));
        var lay = new LaidHand
        {
            Strings = strings,
            Scale = scale,
            Centre = centre,
            Stretch = stretch,
            Edge = edge,
            Volar = volar,
            Tips = tips,
            Nears = nears,
            Wanted = wanted,
            Presses = presses,
            Claims = claims,
            Over = over,
        };
        Span<bool> short2 = stackalloc bool[4];
        BendFingers(lay, frame, ref posture, short2, there0);
        OpposeThumb(frame, thumbAlong, thumbRadius, edge, wantedSide, braces, ref posture);
        anatomy.Place(frame, posture, joints);
        PutOnStrings(lay, short2);
        Probe(lay, posture, turned, knuckles - fit.Base, straightAcross);
        // The arm, fading out.
        var armEnd = frame.Wrist + Vector3.Normalize(elbow - frame.Wrist) * (ArmShown * scale);
        HandBody.Emit(hand, anatomy, frame, joints, HandAnatomy.ThumbToward(frame, posture.Thumb), new(HandPlacement.PalmOpacity, KnuckleOpacity, 1, true, armEnd) { Broader = HandAnatomy.Broader / MathF.Pow(stretch, StretchedFingers) });
        hand.Stretch(centre, stretch);
    }

    /// <summary>The fretting hand as <see cref="NeckHand"/> laid it out for one moment, on the neck squeezed to a real
    /// neck's proportions: what the passes after the palm's placement share.</summary>
    private readonly ref struct LaidHand
    {
        public required int Strings { get; init; }
        /// <summary>World units per millimetre of hand.</summary>
        public required float Scale { get; init; }
        /// <summary>The neck is squeezed about <see cref="Centre"/> by <see cref="Stretch"/> (and stretched back at the end).</summary>
        public required float Centre { get; init; }
        public required float Stretch { get; init; }
        /// <summary>From the strings past the hand's edge of the neck, and where the palm faces.</summary>
        public required Vector3 Edge { get; init; }
        public required Vector3 Volar { get; init; }
        /// <summary>Each finger's tip and the last string it covers (a barre), as laid out.</summary>
        public required ReadOnlySpan<Vector3> Tips { get; init; }
        public required ReadOnlySpan<Vector3> Nears { get; init; }
        /// <summary>Where each tip is wanted: its place, or past its last string by <see cref="Over"/> when it lies across many.</summary>
        public required ReadOnlySpan<Vector3> Wanted { get; init; }
        public required ReadOnlySpan<float> Presses { get; init; }
        public required ReadOnlySpan<float> Claims { get; init; }
        public required ReadOnlySpan<float> Over { get; init; }
    }

    /// <summary>The fingers' bends for the palm at <paramref name="frame"/>: each to its place, the free ones with
    /// their neighbours and a little late. <paramref name="short2"/>: the pressing fingers that don't get there.</summary>
    private void BendFingers(in LaidHand lay, in PalmFrame frame, ref HandPosture posture, Span<bool> short2, bool there0)
    {
        var (anatomy, scale, strings, edge, volar) = (_hand, lay.Scale, lay.Strings, lay.Edge, lay.Volar);
        ReadOnlySpan<Vector3> tips = lay.Tips, nears = lay.Nears, wanted = lay.Wanted;
        ReadOnlySpan<float> presses = lay.Presses, claims = lay.Claims, over = lay.Over;
        // A pressing fingertip comes down on its tip, arched: its last bone points at the board, leaning the way the
        // finger came. One lying across strings (a barre) has it flat on them instead.
        var arched = Arched(Front, edge);
        for (var f = 0; f < 4; f++)
        {
            ref readonly var bones = ref anatomy.Bones(f);
            var flat = nears[f] - tips[f];
            // (A finger over its place, about to play, is asked for its place on the string and lifted off it from the
            // knuckle: it has the shape it lands in already, and landing doesn't change it.)
            var off = new Vector3(0, 0, -_face * _fingerOff[f] * claims[f]);
            var tip = wanted[f] - off;
            off.Y += _fingerBack[f];
            var lying = Lying(flat);
            var approach = arched;
            if (lying > 0)
            {
                var lain = tip - BarrePoint(tips[f], nears[f], bones.Distal * scale - over[f]);
                if (lain.LengthSquared() > 1e-10f) approach = Vector3.Normalize(Vector3.Lerp(arched, Vector3.Normalize(lain), lying));
            }
            // (Holding a bent string, the tip leans into the string's pull: as hard as the hold is for it.)
            // (From half an easy effort on: a vibrato's light swings don't rock the joint.)
            var held = (float)Easing.Smooth(_handPose[f].Load / (float)Music.Guitar.HandStrength.Easy - 0.5f) * presses[f];
            if (held > 0)
            {
                var on = Math.Clamp((int)MathF.Round(_handPose[f].String), 0, strings - 1);
                var against = new Vector3(0, -MathF.Sign(_handPulls[on].Y), 0);
                approach = Vector3.Normalize(approach + against * (LoadLean * held));
            }
            // Bent as a real finger bends where that gets it to its string.
            short2[f] = !HandSolver.Touch(anatomy, f, anatomy.Axes(frame, f, posture.Cup), scale, tip, out posture[f], approach, claims[f], lying) && presses[f] > 0;
            posture[f] = HandSolver.Lift(anatomy, f, anatomy.Axes(frame, f, posture.Cup), scale, posture[f], off);
        }
        // A finger with no place to be doesn't hold its tip anywhere: most of its bend is what goes with its neighbours'
        // (fingers share tendons), where that keeps it clear of the strings. And a finger that doesn't press follows
        // what it is asked a little late: it drifts between its places, it doesn't dart.
        Span<float> busy = stackalloc float[4];
        Span<Vector3> own4 = stackalloc Vector3[4];
        for (var f = 0; f < 4; f++) busy[f] = (float)Easing.Smooth(_handPose[f].Placed);
        var asked = posture;
        for (var f = 0; f < 4; f++)
        {
            var free = (1 - busy[f]) * FreeFollows;
            if (free > 0)
            {
                var along = HandSolver.Follow(asked, f, busy);
                var axes = anatomy.Axes(frame, f, posture.Cup);
                HandAnatomy.Bend(axes, anatomy.Bones(f), scale, along, own4);
                // (How far its tip would be off the strings, in hovers.)
                var clear = (LineZ(own4[3].X, own4[3].Y) - own4[3].Z) * _face / HoverFront;
                posture[f] = FingerAngles.Lerp(posture[f], along, free * (float)Easing.Smooth(clear - 0.5f));
            }
            var follow = float.Lerp(_fingerFollow, 1, presses[f]);
            if (there0 && follow < 1) posture[f] = FingerAngles.Lerp(_fingerAngles[f], posture[f], follow);
            _fingerAngles[f] = posture[f];
        }
    }

    /// <summary>Where the thumb lies across the neck's back, <paramref name="along"/> the neck (<paramref name="side"/>:
    /// 0 the middle of the back, toward 1 its far edge, away from the palm).</summary>
    private Vector3 ThumbAt(float along, float radius, in Vector3 edge, float side)
    {
        var (y, z, away) = _shape.Back(along, -edge.Y * side);
        return new Vector3(Mirror * along, y + away.X * radius, z + away.Y * radius);
    }

    /// <summary>The thumb onto the neck's back at <paramref name="wantedSide"/>, or as near to it as it gets.</summary>
    private void OpposeThumb(in PalmFrame frame, float thumbAlong, float thumbRadius, Vector3 edge, float wantedSide, float braces, ref HandPosture posture)
    {
        var anatomy = _hand;
        Vector3 ThumbAt(float side) => this.ThumbAt(thumbAlong, thumbRadius, edge, side);
        // The thumb's pad rests on the neck's back (the neck's own shape: NeckGeometry.Back). Across the back it lies past the middle, away
        // from the palm; behind the middle for a barre, which squeezes the neck; and it comes up to the far edge
        // and hooks over it while a string is bent, the hand's grip for the push.
        HandThumbShort = 0;
        if (!HandSolver.Oppose(anatomy, frame, ThumbAt(wantedSide), out posture.Thumb))
        {
            float can = -ThumbNearest, cannot = wantedSide;
            for (var i = 0; i < 7; i++)
            {
                var mid = (can + cannot) / 2;
                if (HandSolver.Oppose(anatomy, frame, ThumbAt(mid), out _)) can = mid; else cannot = mid;
            }
            HandSolver.Oppose(anatomy, frame, ThumbAt(can), out posture.Thumb);
            HandThumbShort = (wantedSide - can) * braces;
        }
    }

    /// <summary>A pressing finger that would end beside its string is put on it anyway (the knuckle gives): by as much
    /// as it presses. It is out of shape then, and counted (<see cref="HandStrain"/>).</summary>
    private void PutOnStrings(in LaidHand lay, ReadOnlySpan<bool> short2)
    {
        Span<Vector3> joints = _joints, reached = stackalloc Vector3[4];
        var (anatomy, scale, strings, edge, volar) = (_hand, lay.Scale, lay.Strings, lay.Edge, lay.Volar);
        ReadOnlySpan<Vector3> tips = lay.Tips, nears = lay.Nears, wanted = lay.Wanted;
        ReadOnlySpan<float> presses = lay.Presses, claims = lay.Claims, over = lay.Over;
        for (var f = 0; f < 4; f++)
        {
            if (!short2[f]) continue;
            // A pressing finger that would end beside its string is put on it anyway (the knuckle gives): by as much
            // as it presses. It is out of shape then, and counted.
            ref readonly var bones = ref anatomy.Bones(f);
            var own = joints.Slice(HandAnatomy.Knuckle(f), 4);
            if (presses[f] > 0.9f) HandStrain = MathF.Max(HandStrain, Vector3.Distance(own[3], wanted[f]) / (bones.Length * scale));
            HandSolver.Reach(own[0], wanted[f], -volar, bones, scale, reached);
            var by = (float)Easing.Smooth(presses[f]);
            for (var j = 0; j < 4; j++) own[j] = Vector3.Lerp(own[j], reached[j], by);
        }
    }

    /// <summary>What the hand checks read of the placed hand (<see cref="IHandProbe"/>): its bends, how deep the palm
    /// is in the neck, its fingertips on the highway and how far off their frets they are.</summary>
    private void Probe(in LaidHand lay, in HandPosture posture, float turned, Vector3 fromHome, Vector3 straightAcross)
    {
        Span<Vector3> joints = _joints;
        var (anatomy, scale, edge, centre, stretch) = (_hand, lay.Scale, lay.Edge, lay.Centre, lay.Stretch);
        var presses = lay.Presses;
        for (var f = 0; f < 4; f++)
            (_handBends[4 * f], _handBends[4 * f + 1], _handBends[4 * f + 2], _handBends[4 * f + 3]) = (posture[f].Spread, posture[f].Knuckle, posture[f].Middle, posture[f].End);
        (_handBends[16], _handBends[17], _handBends[18], _handBends[19]) = (turned, Vector3.Dot(fromHome, straightAcross) / (scale * HandFit.TurnArm), Vector3.Dot(fromHome, edge) / (scale * HandFit.TurnArm), Vector3.Dot(fromHome, Front) / (scale * HandFit.TurnArm));
        // How deep the palm is in the neck's wood (its knuckles, its middle and its wrist, as thick as they are).
        var inNeck = float.MinValue;
        for (var f = 0; f < 4; f++) inNeck = MathF.Max(inNeck, InNeck(joints[HandAnatomy.Knuckle(f)], anatomy.Bones(f).AtKnuckle * scale));
        inNeck = MathF.Max(inNeck, MathF.Max(InNeck(joints[HandAnatomy.Palm], anatomy.PalmHalf * scale), InNeck(joints[HandAnatomy.Wrist], anatomy.PalmHalf * scale)));
        HandInNeck = inNeck / scale;
        for (var f = 0; f < 4; f++) _handTips[f] = joints[HandAnatomy.Tip(f)] with { X = centre + (joints[HandAnatomy.Tip(f)].X - centre) * stretch };
        // How each pressing fingertip's last bone stands on the board (radians from straight into it): across the
        // strings, positive leaning away from the hand's edge (the way the finger came), and along the neck.
        for (var f = 0; f < 4; f++)
        {
            var bone = joints[HandAnatomy.Tip(f)] - joints[HandAnatomy.Tip(f) - 1];
            var into = Vector3.Dot(bone, Front);
            _handTipLeans[f] = presses[f] > 0.9f && Lying(lay.Nears[f] - lay.Tips[f]) <= 0
                ? new Vector2(TipLean(bone, Front, edge), MathF.Atan2(bone.X * Mirror, into))
                : new Vector2(float.NaN);
        }
        HandOffFret = 0;
        for (var f = 0; f < 4; f++)
        {
            if (presses[f] <= 0.9f || _handPose[f].Wire > 0) continue;
            var at = _fretScale.FretAt(Mirror * _handTips[f].X);
            HandOffFret = MathF.Max(HandOffFret, MathF.Max(_handPose[f].Fret - 1 - at, at - _handPose[f].Fret));
        }
    }

    /// <summary>How much a finger lying across <paramref name="strings"/> more strings than its tip's is a full barre.</summary>
    private static float FullBarre(float strings) => (float)Easing.Smooth((strings - 2) / 2);

    /// <summary>A full barre: how far past the last string the barring finger's tip goes (in its last bone's
    /// lengths), and how close to their knuckles the other fingers' tips then come (in finger lengths;
    /// <see cref="Curled"/> without a barre).</summary>
    private const float BarrePast = 1.3f, BarreCurl = 0.42f;

    /// <summary>
    /// A point on a barring finger's line: <paramref name="along"/> from its <paramref name="tip"/> toward the last
    /// string it covers (<paramref name="near"/>) and on past it, straight across the strings at the tip's fret, as far
    /// off the strings as the tip is (so it follows the board's curve).
    /// </summary>
    private Vector3 BarrePoint(Vector3 tip, Vector3 near, float along)
    {
        var y = tip.Y + MathF.Sign(near.Y - tip.Y) * along;
        return new Vector3(tip.X, y, LineZ(tip.X, y) + tip.Z - LineZ(tip.X, tip.Y));
    }

    /// <summary>How much of a lying finger lies on the strings: 0 while only its last bone does (two or three strings,
    /// the rest arches up to the knuckle), 1 once its middle bone lies on them too (a full barre).</summary>
    private static float WholeFinger(Vector3 flat, in DigitBones bones, float scale) =>
        (float)Easing.Smooth((flat.Length() - bones.Distal * scale) / (bones.Middle * scale));

    /// <summary>How much a finger lies across strings (0: on its tip, 1: flat), from how far its tip is from the last string it covers.</summary>
    private static float Lying(Vector3 flat) => (float)Easing.Smooth(flat.Length() / (StringGap * 0.8f));

    /// <summary>How opaque the fretting hand still is at its knuckles (its fingertips: fully).</summary>
    private const float KnuckleOpacity = 1.6f;
}
