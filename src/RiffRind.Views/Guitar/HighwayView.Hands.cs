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

/// <summary>
/// The ghost hands at the now line: translucent hands showing how the notes are played. Described here for the neck
/// facing away (<see cref="NeckFacing.Away"/>), as the player sees their own: the picture looks at the neck from the
/// player's side, through it; facing the player everything is the mirror image in depth (<see cref="Front"/>). The fretting hand's wrist is under
/// the neck and toward the player, its palm faces the player, the thumb lies on the neck's back (nearest), and the
/// fingers go around the highest string's edge to the strings' far side and press them toward the player: one sees
/// their pads. Both are drawn over the picture (ghosts seen through the neck). The picking hand is at the
/// picture's bridge-side edge, in the room the camera keeps for it (the real bridge is rarely in the picture), beyond
/// the strings too, its pick pointing at the viewer; it comes onto the neck to tap. Each hand is one smooth body
/// (<see cref="BodyBatch"/>) with creases at the joints and nails; fingers bend as a real hand's can
/// (<see cref="HandSolver.Touch"/>) wherever that gets them to their strings (a pressing finger is put on its string
/// anyway, a barring finger lies flat).
/// The fretting hand is where the chart's motion plan has it (<see cref="HandMotion"/>: fingers
/// prepare, stay planted, slide, relax; the hand fades out in rests), and a pressing finger goes with its string's bend or
/// vibrato; the picking hand's pick goes through the strings as the chart's picking plan has it
/// (<see cref="Plucking"/>: strokes down and up, strums, tremolo, palm mutes) (docs/ghost-hands.md).
/// </summary>
public sealed partial class HighwayView
{
    /// <summary>World units per millimetre of hand: the neck's own (<see cref="NeckGeometry.UnitsPerMm"/>), so a
    /// hand is as big against a wide classical neck's strings and frets as against a narrow one's.</summary>
    private float HandScale => _shape.UnitsPerMm;
    /// <summary>The fretting hand's size: the neck's own (life-size against the strings). Over frets drawn wider than
    /// a real neck's the whole hand is drawn that much wider along the neck (<see cref="Stretch"/>).</summary>
    private float FrettingScale => HandScale;

    /// <summary>How far a free finger's tip stays off the strings, and how far apart the hand's surfaces melt together.</summary>
    private const float HoverFront = 0.3f, HandBlend = 0.11f;
    /// <summary>A finger's own bones melt together at this share of that distance, the palm's parts at this.</summary>
    private const float HandWithin = 0.45f, HandTrunk = 1.3f;
    /// <summary>A finger changing strings, at the top of its arc: how much further off the strings it is (in hovers) and
    /// how far back toward the hand's edge it curls (in string gaps).</summary>
    private const float LiftOff = 0.8f, LiftBack = 0.9f;
    /// <summary>How much further off the strings a finger with nothing to play is (in hovers).</summary>
    private const float FreeBack = 0.7f;
    /// <summary>A finger cocked for a hammer-on: how much further off the string it is (in hovers).</summary>
    private const float HammerOff = 0.7f;
    /// <summary>How much of a free finger's bend is what goes with its neighbours' (<see cref="HandSolver.Follow"/>)
    /// instead of what puts its tip where the hand has it, and how long a finger that doesn't press takes to follow
    /// (seconds of the song): a free finger drifts, it doesn't dart.</summary>
    private const float FreeFollows = 0.6f;
    private const double FingerLag = 0.08;
    /// <summary>The picking hand comes into the picture (for a palm mute, for the tremolo bar) no nearer to the
    /// fretting hand than this: from that hand's fingertip or knuckle nearest the bridge to the pick (world units
    /// along the neck). [EST: by stills, the two hands' fingers clear of each other.]</summary>
    private const float HandsApart = 1.6f;
    private float _fingerFollow = 1;
    private readonly FingerAngles[] _fingerAngles = new FingerAngles[4];
    /// <summary>A pull-off's flick at its height: how far across toward the floor the fingertip is (strings) and how
    /// far off them (hovers).</summary>
    private const float FlickReach = 0.5f, FlickOff = 0.25f;
    /// <summary>A tapping finger, before it strikes, is this much further off the string (in hovers): it snaps down.</summary>
    private const float TapCock = 2.2f;

    private readonly Vector3[] _fingerTips = new Vector3[4];
    private readonly float[] _fingerPress = new float[4];
    /// <summary>How far each fretting fingertip is asked to be from where it presses (0: there): off its string, and
    /// the string not yet pressed down.</summary>
    private readonly float[] _fingerOff = new float[4];
    /// <summary>How far from the string's line a pressing fingertip's surface is.</summary>
    private const float Touching = 0.01f;
    private readonly Vector3[] _fingerNear = new Vector3[4];
    private Vector3 _pick;
    private readonly int[] _fingerFirst = new int[4], _fingerLast = new int[4]; // the strings each finger presses
    private readonly float[] _fingerBack = new float[4]; // how far each finger is curled back toward the hand's edge on its way to another string
    private HandPose _handPose;
    private PluckPose _pickPose;
    private float _handPresence, _tapping, _restString = 2.5f;
    /// <summary>The hands' skeleton (<see cref="ViewOptions.HandSize"/>).</summary>
    private HandAnatomy _hand = HandAnatomy.Medium;
    /// <summary>The picking hand at the strings and tapping on the neck (the hand drawn is between the two).</summary>
    private HandPlacement _pickPlace, _tapPlace, _pluckPlace;
    private readonly Vector3[] _joints = new Vector3[HandAnatomy.Joints];
    /// <summary>The fretting hand was drawn in the frame before: its free fingers drift on from there (<see cref="FingerLag"/>).</summary>
    private bool _frettingThere;
    private double _handsTime = double.NaN;
    private float _wristFollow = 1;
    /// <summary>Where the picking hand's forearm is across the strings (a string index): it follows the pick slowly,
    /// so that the wrist makes the quick strokes.</summary>
    private float _wristRow = float.NaN;
    /// <summary>How long the forearm takes to follow the pick (seconds of the song).</summary>
    private const double WristLag = 0.2;
    /// <summary>
    /// The palm has weight. Its place is worked out for every <see cref="PalmPath.Step"/> of the song's time
    /// (<see cref="PalmSample"/>: where its fingers want it at that moment), and the palm goes along a path planned
    /// through those places (<see cref="PalmPlanned"/>): it sets off for a place before the fingers must be there.
    /// <see cref="PalmWindow"/>: the string free fingers hover at is the hand's on average over this long before and
    /// after now (a raised cosine). [EST]
    /// </summary>
    private const double PalmWindow = 0.15;
    /// <summary>The palm's place at one moment of the song (<see cref="Index"/> × <see cref="PalmPath.Step"/>), by itself:
    /// its knuckles on the highway and its turn; and the string the hand's fingers were at, and how firmly.</summary>
    private struct PalmSample
    {
        public bool Known, There;
        public long Index;
        public Vector3 Knuckles;
        public float Turn, Rest, Say;
        /// <summary>How firmly its firmest finger pressed then (0 to 1).</summary>
        public float Press;
        /// <summary>The fit's answer then (<see cref="FrettingFit"/>'s unknowns): where the next moment's fit starts (<see cref="StartFrom"/>).</summary>
        public Vector4 Fit;
        /// <summary>The fit with the thumb's brace asked for in full, where the hand is between two grips (else <see cref="Fit"/>).</summary>
        public Vector4 FitBraced;
    }
    private readonly PalmSample[] _palms = new PalmSample[128];
    private GuitarChart? _palmsOf;
    /// <summary>The string pushes the hand being laid out goes by: the frame's, or a moment's of its own.</summary>
    private Vector2[] _handPulls = [], _momentPulls = [];
    private float _laidRest, _laidSay;
    /// <summary>The nearest to the wire behind it, and to its own, that a fingertip comes down in a fret (shares of
    /// the fret's width) when fingers crowd it. [EST]</summary>
    private const float FirstInFret = 0.12f, LastInFret = 0.9f;

    /// <summary>Whether the hands are in the picture this frame (<see cref="LayoutHands"/>).</summary>
    private bool _handsLaid;
    /// <summary>
    /// The hands' places around a new time in the song are worked out over a few frames, the hands out of the picture
    /// until then (<see cref="PalmPath.Allowance"/>): for a song being played. Off: all in the frame that asks, for a
    /// still.
    /// </summary>
    public bool HandsOverFrames { get; set; }
    /// <summary>How many of the palm's places a frame works out beside those the song playing on asks for (one costs
    /// 1 to 2 ms here). [EST]</summary>
    private const int PalmCatchUp = 4;
    /// <summary>How much of itself the hand is back in the picture after its places were worked out (0 to 1).</summary>
    private float _handsBack = 1;
    /// <summary>The space between a relaxed hand's fingertips (along the highway's neck, where the hand is), and a
    /// fretting fingertip's radius.</summary>
    private float TipGap => KnuckleGap * FrettingScale * _handStretch * 1.2f;
    /// <summary>The space between two knuckles, on average (millimetres of hand).</summary>
    private float KnuckleGap => (_hand.KnuckleAt(3).X - _hand.KnuckleAt(0).X) / 3;
    private float TipRadius => _hand.Bones(0).AtTip * FrettingScale * 0.56f;
    /// <summary>Where the picking hand's tapping finger is along the neck (from the nut).</summary>
    private float TapAlong(in FingerPose tap) => _fretScale.Wire(tap.Fret - 1) + 0.72f * _fretScale.Width(tap.Fret);

    /// <summary>
    /// Where the hands are this frame, before anything is drawn: the fretting fingertips (<see cref="_fingerTips"/>)
    /// and what they and the tapping finger press down (<see cref="AddPress"/>), so the strings can be drawn pressed.
    /// Once per frame (the hand's resting string follows its fingers).
    /// </summary>
    private void LayoutHands(GuitarChart chart, double time)
    {
        _handsLaid = false;
        // (A jump in time, back or far ahead: no catching up, the hands are where they are.)
        var (passed, jumped) = PalmPath.Since(_handsTime, time);
        // (A hand that was not in the picture has nowhere to come from either.)
        var afresh = jumped || _handsBack <= 0 || !ReferenceEquals(chart, _palmsOf);
        _wristFollow = afresh ? 1 : (float)(1 - Math.Exp(-passed / WristLag));
        _fingerFollow = afresh ? 1 : (float)(1 - Math.Exp(-passed / FingerLag));
        _handsTime = time;
        // The palm's place at the moments around now, kept while they are this chart's and this hand's. In a song being
        // played across a step too: a step back to a note the song waits for, or a stretch that repeats, finds the
        // places it had. (A still depends on nothing drawn before it: the same chart may come again with another look.)
        var others = !ReferenceEquals(chart, _palmsOf) || (jumped && !HandsOverFrames);
        if (_hand.Size != Options.HandSize) (_hand, others) = (new HandAnatomy(Options.HandSize), true);
        if (others) Array.Clear(_palms);
        _palmsOf = chart;
        if (!Options.Hands || chart.Notes.Length == 0) { _frettingThere = false; return; }
        var allowed = PalmPath.Allowance(passed, PalmCatchUp, HandsOverFrames);
        var (from, to) = PalmPath.Around(time);
        for (var k = from; k <= to; k++)
        {
            ref var palm = ref PalmOf(k);
            if (palm.Known && palm.Index == k) continue;
            // (No more this frame: the hand stays out of the picture until its window is whole.)
            if (allowed-- <= 0)
            {
                (_handsBack, _handPresence, _frettingThere) = (0, 0, false);
                return;
            }
            palm = new PalmSample { Known = true, Index = k };
            if (!Lay(chart, k * PalmPath.Step, moment: true)) continue;
            (palm.Rest, palm.Say) = (_laidRest, _laidSay);
            StartFrom(k - 1);
            NeckHand(_frettingHand, chart.Strings, _fingerTips, _fingerNear, _fingerPress, draw: false, out palm.Knuckles, out palm.Turn);
            palm.Fit = _fitAt;
            palm.FitBraced = _fitAtBraced;
            for (var f = 0; f < 4; f++) palm.Press = MathF.Max(palm.Press, _fingerPress[f]);
            palm.There = true;
        }
        StartFrom((long)Math.Floor(time / PalmPath.Step));
        _handsLaid = Lay(chart, time, moment: false);
        if (!_handsLaid) _frettingThere = false;
        _handsBack = MathF.Min(1, _handsBack + PalmPath.BackAFrame);
        _handPresence *= _handsBack;
    }

    /// <summary>The next fit starts from moment <paramref name="index"/>'s answer, if there is one.</summary>
    private void StartFrom(long index)
    {
        ref readonly var from = ref PalmOf(index);
        _fitFollows = from.Known && from.Index == index && from.There;
        (_fitFrom, _fitFromBraced) = (from.Fit, from.FitBraced);
    }
    private bool _fitFollows;
    private Vector4 _fitFrom, _fitAt, _fitFromBraced, _fitAtBraced;
    /// <summary>A fit started from the moment before is kept unless one started from a relaxed hand leaves this much
    /// less: between two answers about as good the hand stays with the one it has. [EST]</summary>
    private const float FitKept = 0.85f;
    /// <summary>In that comparison the fingers' reach (the reach terms' squares) counts this many times more.</summary>
    private const float FitReach = 4f;

    private ref PalmSample PalmOf(long index) => ref _palms[(int)((index % _palms.Length + _palms.Length) % _palms.Length)];

    /// <summary>How much the palm's place at moment <paramref name="index"/> counts at <paramref name="time"/>.</summary>
    private static float PalmWeight(long index, double time) =>
        Math.Abs(index * PalmPath.Step - time) >= PalmWindow ? 0 : 0.5f * (1 + MathF.Cos(MathF.PI * (float)((index * PalmPath.Step - time) / PalmWindow)));

    /// <summary>The string a free finger hovers at around <paramref name="time"/> (<see cref="PalmWindow"/>): where the
    /// hand's fingers were and will be, <paramref name="middle"/> with none anywhere near.</summary>
    private float HoverAround(double time, float middle)
    {
        var (all, rest, said) = (0f, 0f, 0f);
        for (long k = (long)Math.Ceiling((time - PalmWindow) / PalmPath.Step), to = (long)Math.Floor((time + PalmWindow) / PalmPath.Step); k <= to; k++)
        {
            ref readonly var palm = ref PalmOf(k);
            var w = PalmWeight(k, time);
            all += w;
            if (!palm.Known || palm.Index != k || !palm.There) continue;
            (rest, said) = (rest + w * palm.Say * palm.Rest, said + w * palm.Say);
        }
        var nowhere = RestNowhere * MathF.Max(all, 1e-3f);
        return (rest + nowhere * middle) / (said + nowhere);
    }

    /// <summary>The palm's places of the moments around now, as <see cref="PalmPath"/> asks for them.</summary>
    private readonly struct PalmMoments(PalmSample[] palms) : IPalmMoments
    {
        public bool At(long index, out Vector4 place, out float press)
        {
            ref readonly var palm = ref palms[(int)((index % palms.Length + palms.Length) % palms.Length)];
            var there = palm.Known && palm.Index == index && palm.There;
            (place, press) = (new Vector4(palm.Knuckles, palm.Turn), palm.Press);
            return there;
        }
    }

    /// <summary>The palm's place at <paramref name="time"/> on the path planned through its places of the moments
    /// around (<see cref="PalmPath.Planned"/>): a function of the song's time alone.</summary>
    private (bool There, Vector3 Knuckles, float Turn) PalmPlanned(double time)
    {
        var moments = new PalmMoments(_palms);
        return PalmPath.Planned(ref moments, time, PalmPath.Near * FrettingScale) is { } at ? (true, new Vector3(at.X, at.Y, at.Z), at.W) : default;
    }

    /// <summary>How little say the middle strings have in where free fingers hover (against a finger with a place). [EST]</summary>
    private const float RestNowhere = 0.02f;

    /// <summary>
    /// The fretting hand at <paramref name="time"/>: the plan's pose, and from it the fingertips' places
    /// (<see cref="_fingerTips"/>). For the frame, what they press too; for a <paramref name="moment"/> around it,
    /// only what the palm's place is worked out from. False: no hand there.
    /// </summary>
    private bool Lay(GuitarChart chart, double time, bool moment)
    {
        var n = chart.Strings;

        // Where the plan has the hand now (Game: HandMotion), and where bends and vibrato push the strings.
        chart.Hands.At(time, ref _handPose);
        _handPresence = _handPose.Presence;
        if (_handPresence <= 0.01f) return false;
        _handStretch = Stretch(MathF.Max(1, _handPose.Position) + 1.5f);
        if (moment)
        {
            if (_momentPulls.Length < n) _momentPulls = new Vector2[n];
            if (Options.StringBends) StringPulls(chart, time, _momentPulls.AsSpan(0, n));
            else Array.Clear(_momentPulls);
        }
        _handPulls = moment ? _momentPulls : _pulls; // (the frame's: worked out before, in Draw)
        ReadOnlySpan<Vector2> pulls = _handPulls.AsSpan(0, n);

        // Where each fingertip is along the neck (from the nut). A finger at a fret: just behind its wire; fingers
        // sharing a fret lie side by side in it, the lower finger nearer the nut.
        Span<float> placed = stackalloc float[4], along = stackalloc float[4];
        var tipGap = TipGap;
        var thick = _hand.Bones(0).AtTip * HandAnatomy.Broader * FrettingScale * 2; // fingertips never closer
        float fit = 0, weight = 0, rest = 0;
        // The pressing fingers say where the hand is; while one presses, a finger only on its way has no say (one that
        // slides far along the neck takes the hand with it, the others follow the hand).
        var pressing = 0f;
        for (var f = 0; f < 4; f++) pressing = MathF.Max(pressing, _handPose[f].Press * _handPose[f].Placed);
        for (var f = 0; f < 4; f++)
        {
            ref readonly var finger = ref _handPose[f];
            if (finger.Placed <= 0) continue;
            // (Counted softly: a finger arriving at the fret moves the others over as it comes, not at once.)
            float same = 0, before = 0;
            for (var g = 0; g < 4; g++)
            {
                ref readonly var other = ref _handPose[g];
                var w = g == f ? 1 : MakesRoom(f, g);
                same += w;
                if (g < f) before += w;
            }
            // (Alone in its fret: where that finger comes down, the index furthest behind the wire.)
            var alone = Music.Guitar.FretHand.PlaceInFret(f + 1, Music.Guitar.HandReach.FretWidth(Options.Neck.ScaleLengthMm, MathF.Max(1, finger.Fret)));
            var share = float.Lerp(alone, float.Lerp(0.3f, 0.88f, same > 1 ? Math.Min(before / (same - 1), 1) : 0), Math.Clamp(same - 1, 0, 1));
            // Beside a full barre the hand is bound to the barre's fret: the barring finger lies right behind its wire,
            // the others come down nearer the middle of their frets, as far as they get from there.
            var full = 0f;
            for (var g = 0; g < 4; g++)
                if (g != f) full = MathF.Max(full, (float)Easing.Smooth(_handPose[g].Placed) * _handPose[g].Press * FullBarre(_handPose[g].Barre));
            share = float.Lerp(share, float.Lerp(0.34f, float.Lerp(0.16f, 0.62f, same > 1 ? Math.Min(before / (same - 1), 1) : 0), Math.Clamp(same - 1, 0, 1)), full);
            share = float.Lerp(share, 0.86f, FullBarre(finger.Barre) * Math.Clamp(2 - same, 0, 1));
            placed[f] = _fretScale.Wire(finger.Fret - 1) + share * _fretScale.Width(finger.Fret);
            // A natural harmonic is touched over the fret wire itself, not behind it.
            placed[f] = float.Lerp(placed[f], _fretScale.Wire(finger.Fret), finger.Wire);
            var say = Say(finger, pressing);
            fit += say * (placed[f] - (f - 1.5f) * tipGap);
            rest += say * finger.String;
            weight += say;
        }
        // Within its fret a finger comes down where the hand has it, as near as the fret lets it (between a third of
        // the way in and just behind the wire): low on the neck, where the frets are wider than the hand, the outer
        // fingers meet the hand halfway instead of splaying. (Not beside a full barre, which binds the hand, nor a
        // harmonic, touched over its wire.)
        var barred = 0f;
        for (var g = 0; g < 4; g++) barred = MathF.Max(barred, (float)Easing.Smooth(_handPose[g].Placed) * _handPose[g].Press * FullBarre(_handPose[g].Barre));
        for (var pass = 0; pass < 2 && weight > 0.01f; pass++)
        {
            var centre = fit / weight;
            fit = 0;
            for (var f = 0; f < 4; f++)
            {
                ref readonly var finger = ref _handPose[f];
                if (finger.Placed <= 0) continue;
                float from = _fretScale.Wire(finger.Fret - 1) + 0.3f * _fretScale.Width(finger.Fret), to = _fretScale.Wire(finger.Fret - 1) + 0.88f * _fretScale.Width(finger.Fret);
                var met = Math.Clamp(centre + (f - 1.5f) * tipGap, from, to);
                // (Fingers sharing a fret keep their order and their room.)
                // (Softly: a finger arriving in the fret moves the others over as it comes.)
                for (var g = 0; g < f; g++)
                    met += MathF.Max(0, placed[g] + thick * (f - g) - met) * MakesRoom(f, g);
                // (But never out of its fret: a fingertip past the wire is the picture of another note. Where a fret
                // hasn't the room, the fingers before it move back, and then they lie closer than fingertips are
                // broad: they are on different strings, or stacked on one.)
                met = MathF.Min(met, _fretScale.Wire(finger.Fret - 1) + LastInFret * _fretScale.Width(finger.Fret));
                placed[f] = float.Lerp(placed[f], met, (1 - barred) * (1 - finger.Wire) * (1 - Math.Clamp(finger.Barre, 0, 1)));
            }
            for (var f = 3; f > 0; f--)
            {
                if (_handPose[f].Placed <= 0) continue;
                for (var g = f - 1; g >= 0; g--)
                {
                    ref readonly var other = ref _handPose[g];
                    if (other.Placed <= 0 || other.Wire > 0) continue;
                    var sharing = MakesRoom(g, f) * (1 - barred) * (1 - Math.Clamp(other.Barre, 0, 1));
                    var back = MathF.Max(_fretScale.Wire(other.Fret - 1) + FirstInFret * _fretScale.Width(other.Fret), placed[f] - thick * (f - g));
                    placed[g] -= MathF.Max(0, placed[g] - back) * sharing;
                }
            }
            for (var f = 0; f < 4; f++)
                if (_handPose[f].Placed > 0) fit += Say(_handPose[f], pressing) * (placed[f] - (f - 1.5f) * tipGap);
        }
        // The hand lies where its placed fingers put it (else at its position); a free finger stays where a relaxed
        // hand has it, between its neighbours (never crossing them).
        var hand = _fretScale.Middle(MathF.Max(1, _handPose.Position) + 1.5f);
        if (weight > 0.01f)
        {
            // (A finger over its place holds the hand there as firmly as one that presses: between two notes of a
            // quick passage the hand doesn't wander off to its position and back.)
            var held = 0f;
            for (var f = 0; f < 4; f++) held = MathF.Max(held, (float)Easing.Smooth(_handPose[f].Placed));
            hand = float.Lerp(hand, fit / weight, held);
        }
        // The string a free finger hovers at: where the hand's fingers are, around now.
        (_laidRest, _laidSay) = weight > 0.01f ? (rest / weight, MathF.Min(1, weight)) : (0, 0);
        _restString = moment ? float.Lerp((n - 1) / 2f, _laidRest, _laidSay) : HoverAround(time, (n - 1) / 2f);
        for (var f = 0; f < 4; f++)
        {
            // (Kept to its side of each placed finger, as firmly as that one is placed: nothing switches.)
            var free = hand + (f - 1.5f) * tipGap;
            for (var g = 0; g < 4; g++)
            {
                if (g == f || _handPose[g].Placed <= 0) continue;
                var firm = (float)Easing.Smooth(_handPose[g].Placed);
                var bound = placed[g] + thick * (f - g);
                free += (g < f ? MathF.Max(0, bound - free) : -MathF.Max(0, free - bound)) * firm;
            }
            // No finger further from its place in the hand than fingers spread (a pressing one decides where the hand is).
            var home = hand + (f - 1.5f) * tipGap;
            var reach = tipGap * float.Lerp(0.9f, 3f, _handPose[f].Press);
            along[f] = Math.Clamp(float.Lerp(free, placed[f], _handPose[f].Placed), home - reach, home + reach);
        }
        // A finger on its way doesn't pass through one that presses: it keeps to its own side of it.
        for (var f = 0; f < 4; f++)
        {
            var moving = 1 - _handPose[f].Press * _handPose[f].Placed;
            for (var g = 0; g < 4 && moving > 0; g++)
            {
                if (g == f) continue;
                var firm = _handPose[g].Press * _handPose[g].Placed * moving;
                var bound = along[g] + thick * (f - g);
                if (g < f) along[f] += MathF.Max(0, bound - along[f]) * firm;
                else along[f] -= MathF.Max(0, along[f] - bound) * firm;
            }
        }

        var tipRadius = TipRadius;
        for (var f = 0; f < 4; f++)
        {
            ref readonly var finger = ref _handPose[f];
            var press = finger.Press * finger.Placed;
            var x = Mirror * along[f];
            // (Pulling off, it flicks across toward the floor: the higher strings' side.)
            var y = RowHeight(float.Lerp(_restString, finger.String, finger.Placed) + FlickReach * finger.Flick, n, x);
            // A pressing finger goes with its string where a bend or a vibrato pushes it (a helper finger behind the
            // bending one a little less: the string rises toward the bend).
            var on = (int)MathF.Round(finger.String);
            if ((uint)on < (uint)n) y += Pushed(along[f], Mirror * pulls[on].X, pulls[on].Y) * press;
            // (About to pull off, its tip drags the string along toward the floor, until it lets it snap off.)
            if ((uint)on < (uint)n && finger.Drag > 0 && Options.StringBends && _handPulls[on].Y == 0)
                _handPulls[on] = new Vector2(x, (RowHeight(finger.String + FlickReach * finger.Flick, n, x) - RowHeight(finger.String, n, x)) * finger.Drag * press);
            // The fingertips are on the strings' other side from the board.
            // A free finger hovers lower beside one that presses: the fingers share tendons, the ring and the little
            // finger most of all.
            var beside = MathF.Max(f > 0 ? _handPose[f - 1].Press * _handPose[f - 1].Placed : 0, f < 3 ? _handPose[f + 1].Press * _handPose[f + 1].Placed : 0);
            var hover = float.Lerp(HoverFront * (1 - (f >= 2 ? 0.5f : 0.3f) * beside), Touching, press);
            // A finger with nothing to play leans back, well off the strings: it doesn't look about to press.
            hover += HoverFront * FreeBack * (1 - finger.Placed) * (1 - 0.5f * beside);
            // On its way to another string it comes off in an arc: further off the strings, and curled back toward the
            // hand's edge (seen along the depth, a finger that only lifts looks like it slides over).
            hover += HoverFront * LiftOff * finger.Lift;
            hover += HoverFront * FlickOff * finger.Flick * (1 - finger.Drag);
            hover += HoverFront * HammerOff * finger.Raised;
            // (Not part of its place: the palm is laid for where the finger is over the strings, HandSolver.Lift takes it back.)
            _fingerBack[f] = (Options.LowStringOnTop ? -1 : 1) * LiftBack * GapAt(x) * finger.Lift;
            _fingerPress[f] = press;
            _fingerFirst[f] = Math.Clamp(on, 0, n - 1);
            _fingerLast[f] = Math.Clamp((int)MathF.Round(finger.String + finger.Barre), 0, n - 1);
            // What it presses goes down to the board with it (a harmonic is touched over the wire, a dead note's
            // string only lain on: neither is pressed down); a barre presses every string it lies across.
            var down = Options.StringPress ? press * (1 - finger.Wire) * (1 - finger.Light) : 0;
            var across = down * Math.Clamp(finger.Barre, 0, 1);
            for (int s = Math.Min(_fingerFirst[f], _fingerLast[f]), to = Math.Max(_fingerFirst[f], _fingerLast[f]); s <= to && !moment; s++)
                AddPress(s, along[f], s == _fingerFirst[f] ? down : across);
            var at = along[f];
            float Sunk(int s, float amount) => _face * _shape.BoardDepth(Math.Clamp(s, 0, n - 1), n, at) * amount;
            // (How far it is from where it will be when it presses: off the string, and the string not yet down.)
            var pressed = Options.StringPress ? (1 - finger.Wire) * (1 - finger.Light) : 0;
            _fingerOff[f] = hover - Touching + _face * (Sunk(on, pressed) - Sunk(on, down));
            _fingerTips[f] = new Vector3(x, y, LineZ(x, y) - _face * (tipRadius + hover) + Sunk(on, down));
            // A barre: the finger lies flat from its tip to the last string it covers.
            var last = RowHeight(finger.String + finger.Barre, n, x);
            var lying = Math.Clamp(finger.Barre, 0, 1) * finger.Placed;
            _fingerNear[f] = Vector3.Lerp(_fingerTips[f], new Vector3(x, last, LineZ(x, last) - _face * (tipRadius + hover) + Sunk(_fingerLast[f], across)),
                (float)Easing.Smooth(lying));
        }
        // The picking hand's finger tapping on the neck presses its string too (the pick's edge, scraping, doesn't).
        ref readonly var tapping = ref _handPose.Tap;
        if (tapping.Placed > 0 && !moment)
            AddPress((int)MathF.Round(tapping.String), TapAlong(tapping), tapping.Press * tapping.Placed * (1 - tapping.Pick) * (1 - tapping.Light));
        return true;
    }

    /// <summary>
    /// How far the last frame's hands were from what a hand can do: the furthest a pressing fingertip was from where
    /// a finger bending only as fingers bend gets to (in finger lengths; 0: every finger was a real one). Such a
    /// finger is put on its string anyway and looks bent out of shape. For tools/RiffRind.Shots --check.
    /// </summary>
    public float HandStrain { get; private set; }
    /// <summary>How far outside its fret's wires the worst pressing fingertip is drawn (frets; negative: inside). A
    /// finger drawn in another fret shows a wrong note.</summary>
    public float HandOffFret { get; private set; }
    int IHandProbe.HandDigits => 4;
    float IHandProbe.HandOffPlace => HandOffFret;
    /// <summary>The plucking fingertips as drawn last (thumb, index, middle, ring), and for each one that is on its
    /// string how far its middle is from the string, in tip radii (under 1: the string runs through the pad): for
    /// tools/RiffRind.Shots --check. Only while the hand plays with its fingers (<see cref="PluckingWithFingers"/>).</summary>
    public ReadOnlySpan<Vector3> PluckTips => _pluckTips;
    public ReadOnlySpan<float> PluckOff => _pluckOff;
    public bool PluckingWithFingers => _handsLaid && _pickPose.Pick < 0.01f;
    private readonly Vector3[] _pluckTips = new Vector3[4];
    private readonly float[] _pluckOff = new float[4];
    /// <summary>Where the fretting hand's knuckles were drawn last, and the direction from its index to its little
    /// finger: for tools/RiffRind.Shots --check, which looks for a hand that jumps or twitches.</summary>
    public Vector3 HandKnuckles { get; private set; }
    /// <summary>For Shots --check: how far the palm was brought from its averaged place toward its place of the moment
    /// (0 to 1), and how far short of its string (millimetres of hand) a pressing finger is even with the palm there.</summary>
    public float HandCaughtUp { get; private set; }
    public float HandUnreached { get; private set; }
    /// <summary>For Shots --check: where the palm's fit of this very moment puts the knuckles, and what the fit leaves.</summary>
    public Vector3 HandSolved { get; private set; }
    public float HandSolvedCost { get; private set; }
    /// <summary>For Shots --check: the plan's hand position (fret).</summary>
    public float HandPosition => _handPose.Position;
    public Vector3 HandAcross { get; private set; }
    /// <summary>Where the fretting hand's fingertips were drawn last (index to little finger) and how much each
    /// pressed: for tools/RiffRind.Shots --check, which measures how restless the free fingers are.</summary>
    public ReadOnlySpan<Vector3> HandTips => _handTips;
    public ReadOnlySpan<float> HandPresses => _fingerPress;
    private readonly Vector3[] _handTips = new Vector3[4];
    /// <summary>For Shots --check: how each pressing fingertip's last bone stands on the board (radians from straight
    /// into it: across the strings, positive leaning away from the hand's edge; along the neck, positive toward the
    /// body). NaN for a finger that doesn't press or lies across strings. Past straight toward the edge, the finger
    /// stands on its nail.</summary>
    public ReadOnlySpan<Vector2> HandTipLeans => _handTipLeans;
    private readonly Vector2[] _handTipLeans = new Vector2[4];
    /// <summary>The fretting hand's joints as drawn last (per finger: sideways, knuckle, middle, end; radians), then
    /// the palm's turn and its place as drawn, from under its fingers: along the neck, past the edge and toward the player (in units of
    /// <see cref="TurnArm"/>, so that a shift counts like a turn). For tools/RiffRind.Shots --check, which looks for
    /// joints that snap from one frame to the next.</summary>
    public ReadOnlySpan<float> HandBends => _handBends;
    private readonly float[] _handBends = new float[20];
    /// <summary>How deep the fretting hand's palm was in the neck's wood last (millimetres of hand; negative: clear of
    /// it by that much). For tools/RiffRind.Shots --check.</summary>
    public float HandInNeck { get; private set; }
    /// <summary>How far short of its place over the neck's edge the thumb that braces a bend was last (across the
    /// neck's back: 1 is from its middle to its edge; 0: there, or not hooked). For tools/RiffRind.Shots --check.</summary>
    public float HandThumbShort { get; private set; }
    /// <summary>How deep a ball of the hand is in the neck (world units; the hand is posed on the squeezed neck).</summary>
    private float InNeck(Vector3 at, float radius) => _shape.Within(at.Y, at.Z, Mirror * at.X) + radius;
    /// <summary>How much of the fretting hand is there (0: none).</summary>
    public float HandPresence => _handPresence;

    /// <summary>How much finger <paramref name="f"/> makes room in its fret for finger <paramref name="g"/>: all of
    /// it for one that is over the same fret, as far as that one is there. But a finger that presses makes room only
    /// for one that is there for a note of its own, not for one only kept beside the hand or on its way through
    /// (<see cref="FingerPose.Kept"/>, <see cref="FingerPose.Passing"/>):
    /// a fingertip on its note isn't moved along its fret by fingers passing over it (the free fingers arriving
    /// after a slide pushed the sliding finger back in its fret, and let it go again).</summary>
    private float MakesRoom(int f, int g)
    {
        ref readonly var finger = ref _handPose[f];
        ref readonly var other = ref _handPose[g];
        return (float)Easing.Smooth(other.Placed) * Math.Clamp(1.5f - 2 * MathF.Abs(other.Fret - finger.Fret), 0, 1) * (1 - finger.Press * Math.Clamp(other.Kept + other.Passing, 0, 1) * (1 - other.Press));
    }

    /// <summary>How much a finger says where the hand is: all of it where its own notes have it, pressing or not (the
    /// fingers of a chord come down one after the other, and a finger lifts for a moment between two notes: the
    /// hand's fingertips don't shift for that); one only kept beside the hand (<see cref="FingerPose.Kept"/>) a
    /// little, and that only while no finger presses (<paramref name="pressing"/>: the hand's firmest finger).</summary>
    private static float Say(in FingerPose finger, float pressing) =>
        finger.Placed * (finger.Press + (1 - finger.Press) * float.Lerp(1, 0.15f * (1 - pressing), finger.Kept));

    private void DrawHands(GuitarChart chart)
    {
        HandStrain = 0;
        _frettingHand.Clear();
        _pickingHand.Clear();
        _handMarks.Clear();
        _barBatch.Clear();
        _barPlate.Clear();
        BarGrip = null;
        _tapping = 0;
        _pickShape.Clear();
        _heelPress = 0;
        if (!_handsLaid) return;
        var n = chart.Strings;
        ReadOnlySpan<Vector2> pulls = _pulls.AsSpan(0, n);
        float tipGap = TipGap, tipRadius = TipRadius;
        NeckHand(_frettingHand, n, _fingerTips, _fingerNear, _fingerPress, draw: true, out _, out _);
        if (Options.FingerNumbers) DrawFingerLabels(n);

        // The picking hand: over the string being played, at the very edge of the picture on the bridge's side (the
        // pick just inside it, the hand itself mostly past it). For a tap or a pick scrape it goes onto the neck, one
        // way there and one back (HandMotion's visits).
        chart.Plucking.At(_handsTime, ref _pickPose);
        ref readonly var tap = ref _handPose.Tap;
        var onNeck = tap.Placed;
        var scrape = onNeck * tap.Pick;
        _tapping = onNeck * (1 - tap.Pick); // a finger taps: the hand takes the tapping posture
        // A palm mute: the hand comes down, its heel on the strings toward the bridge; it comes a little into the
        // picture for it, so that one sees the heel lie on them.
        var mute = (float)Easing.Smooth(_pickPose.Mute) * (1 - onNeck);
        // (And for the tremolo bar: its bridge shows at the picture's edge.)
        var barIn = BarIn * (float)Easing.Smooth(_pickPose.BarShown) * (1 - onNeck);
        // (Never onto the fretting hand: in a narrow picture it stays beside it, and the bridge is past the edge.)
        var comesIn = MathF.Max(MuteIn * mute, barIn);
        if (_frettingThere)
        {
            var most = Mirror * HandKnuckles.X;
            for (var f = 0; f < 4; f++) most = MathF.Max(most, Mirror * _handTips[f].X);
            comesIn = MathF.Min(comesIn, MathF.Max(0, _halfView - 1.0f - HandsApart - (most - Mirror * _camX)));
        }
        var pickX = _camX + Mirror * (_halfView - 1.0f - comesIn);
        var pickY = RowHeight(_pickPose.Row, n, pickX);
        // The forearm follows the pick slowly: single notes are picked from the wrist, a strum swings the arm.
        _wristRow = float.IsNaN(_wristRow) ? _pickPose.Row : float.Lerp(_wristRow, _pickPose.Row, _wristFollow);
        var wristY = RowHeight(_wristRow, n, pickX);
        // Through the strings at a stroke, lifted off them in between, further while the hand rests.
        // (On the fretting fingers' side of the strings.)
        var lift = (1 - _pickPose.Through) * (PickThrough + 0.1f) + _pickPose.Rest * PickRest;
        _pick = new Vector3(pickX, pickY, LineZ(pickX, pickY) + _face * (PickThrough - lift));
        var tapAlong = 0f;
        if (onNeck > 0)
        {
            tapAlong = TapAlong(tap);
            float x = Mirror * tapAlong, y = RowHeight(tap.String, n, x);
            _pick = Vector3.Lerp(_pick, new Vector3(x, y, LineZ(x, y) + _face * (PickThrough - (1 - tap.Press) * (PickThrough + 0.1f))), onNeck);
        }
        // (Which way the low strings are; a single string has no fan to tell by.)
        var bass = new Vector3(0, n > 1 ? MathF.Sign(RowHeight(0, n, pickX) - RowHeight(n - 1, n, pickX)) : Options.LowStringOnTop ? 1 : -1, 0);
        // The tremolo bar: where it rests; the hand that reaches for it or holds it swings it and closes on it.
        PlaceBar(n, pickX, bass);
        _barReach = (float)Easing.Smooth(_pickPose.Bar) * (1 - onNeck);
        var heel = DrawPickingHand(bass, _pickPose, (wristY - pickY) * (1 - _pickPose.Arm) * (1 - onNeck), mute, scrape);
        // Playing with the fingers the hand is another one: over the strings, a finger at each. One hand: between
        // the two ways its posture turns from the one into the other.
        if (_pickPose.Pick < 0.99f)
        {
            DrawPluckingHand(n, bass, _pickPose, pickX - Mirror * PluckInside);
            _pickPlace = HandPlacement.Lerp(_pluckPlace, _pickPlace, (float)Easing.Smooth(_pickPose.Pick));
        }
        DrawBar(_pickPose.BarShown);
        if (Options.PluckMarks) DrawPluckMarks(n, pickX, onNeck);
        // Where the hand plays its strings (for the strings it pushes aside, drawn next frame like the heel's).
        _pluckAlong = onNeck > 0.5f ? 0 : Mirror * pickX;
        // The heel pushes the strings in (drawn next frame: the strings are drawn before the hands).
        (_heelAlong, _heelPress) = (Mirror * heel.X, mute * _handPresence);
        if (mute > 0.01f)
        {
            // Where the heel lies, a pale band over the strings it stops.
            var heelX = heel.X;
            float top = RowHeight(-0.3f, n, heelX), bottom = RowHeight(n - 0.7f, n, heelX);
            var color = Colors.PalmMute with { W = Colors.PalmMute.W * mute * _handPresence };
            _handMarks.Add(new Vector3(heelX, top, LineZ(heelX, top) + _face * 0.03f), 0.05f, new Vector3(heelX, bottom, LineZ(heelX, bottom) + _face * 0.03f), 0.05f, color);
        }

        // Tapping: the picking hand comes onto the neck from the bridge's side, pointing along it toward the nut, its
        // index reaching out to the tapped note, and goes back to the strings afterwards. It is one hand: on its way
        // its posture turns from the picking hand's into the tapping hand's and back.
        if (_tapping <= 0.01f) { Emit(_pickingHand, _pickPlace); CheckBar(); return; }
        var press = tap.Press * onNeck;
        var tipX = Mirror * tapAlong + (1 - onNeck) * (pickX - Mirror * tapAlong); // it comes in from the bridge's side
        var tipY = RowHeight(Math.Clamp(tap.String + FlickReach * tap.Flick, 0, n - 0.5f), n, tipX);
        var tappedString = Math.Clamp((int)MathF.Round(tap.String), 0, n - 1);
        tipY += pulls[tappedString].Y * press;
        var sunk = Options.StringPress ? _shape.BoardDepth(tappedString, n, tapAlong) * press * (1 - tap.Light) : 0;
        var hover = HoverFront * (1 + TapCock * (1 - tap.Press) + FlickOff * tap.Flick);
        var tip = new Vector3(tipX, tipY, LineZ(tipX, tipY) - _face * (tipRadius + float.Lerp(hover, 0.01f, press) - sunk));
        DrawTappingHand(tip, n, bass, press, _pickPose.TapFinger);
        Emit(_pickingHand, HandPlacement.Lerp(_pickPlace, _tapPlace, (float)Easing.Smooth(_tapping)));
        // The tapped note is marked like a fretted one, T for tap (the pick's edge scraping isn't a finger).
        var at = new Vector3(tip.X, tipY, LineZ(tip.X, tipY));
        if (Options.FingerNumbers) FingerLabel("T", at, at, LabelRadius(tappedString, n, at.X), (float)Easing.Smooth(press * 1.5f) * _handPresence);
    }

    /// <summary>How much of a forearm is drawn before it has faded out (millimetres of hand).</summary>
    private const float ArmShown = 55f;

    /// <summary>Draws a placed hand into <paramref name="body"/>.</summary>
    private void Emit(BodyBatch body, in HandPlacement place) => place.Emit(body, _hand, _joints);
}
