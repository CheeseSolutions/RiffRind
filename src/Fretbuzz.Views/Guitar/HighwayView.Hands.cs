using Fretbuzz.Charts.Guitar;
using Fretbuzz.Charts.Guitar.Hands;
using Fretbuzz.Charts;
using Fretbuzz.Songs;
using System.Numerics;
using Fretbuzz.Render;
using Fretbuzz.Body;
using Fretbuzz.Views.Body;

namespace Fretbuzz.Views.Guitar;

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
    /// <summary>World units per millimetre of hand: the highway's string gap is a real neck's 7 mm at the nut.</summary>
    private const float HandScale = StringGap / 7f;
    /// <summary>The fretting hand's size: the neck's own (life-size against the strings). Over frets drawn wider than
    /// a real neck's the whole hand is drawn that much wider along the neck (<see cref="Stretch"/>).</summary>
    private const float FrettingScale = HandScale;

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
    /// The palm has weight: it is where its fingers want it on average over this long before and after now (seconds of
    /// the song; a raised cosine), its place worked out every <see cref="PalmStep"/> of the song's time
    /// (<see cref="PalmSample"/>). So where the hand is depends on the moment alone, not on the frames drawn before:
    /// a still is the hand of the song played, and it sets off for a place before the fingers must be there. [EST]
    /// </summary>
    private const double PalmWindow = 0.15, PalmStep = 0.025;
    /// <summary>The palm's place at one moment of the song (<see cref="Index"/> × <see cref="PalmStep"/>), by itself:
    /// its knuckles on the highway and its turn; and the string the hand's fingers were at, and how firmly.</summary>
    private struct PalmSample
    {
        public bool Known, There;
        public long Index;
        public Vector3 Knuckles;
        public float Turn, Rest, Say;
        /// <summary>How firmly its firmest finger pressed then (0 to 1).</summary>
        public float Press;
        /// <summary>Where along the highway the plan's hand position was then (the knuckles are averaged from it: <see cref="PalmPath.Riding"/>).</summary>
        public float Centre;
        /// <summary>The fit's answer then (<see cref="FrettingFit"/>'s unknowns): where the next moment's fit starts (<see cref="PalmFit.Followed"/>).</summary>
        public Vector4 Fit;
    }
    private readonly PalmSample[] _palms = new PalmSample[128];
    private GuitarChart? _palmsOf;
    /// <summary>The string pushes the hand being laid out goes by: the frame's, or a moment's of its own.</summary>
    private Vector2[] _handPulls = [], _momentPulls = [];
    private float _laidRest, _laidSay;
    /// <summary>How far short of its string a pressing finger may be because the palm is still on its way
    /// (millimetres of hand): further, and the palm is there sooner.</summary>
    private const float PalmShort = 1.5f;
    /// <summary>The nearest to the wire behind it, and to its own, that a fingertip comes down in a fret (shares of
    /// the fret's width) when fingers crowd it. [EST]</summary>
    private const float FirstInFret = 0.12f, LastInFret = 0.9f;

    /// <summary>Whether the hands are in the picture this frame (<see cref="LayoutHands"/>).</summary>
    private bool _handsLaid;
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
        var passed = time - _handsTime;
        var jumped = passed is not (>= 0 and < 0.25) || !ReferenceEquals(chart, _palmsOf);
        _wristFollow = jumped ? 1 : (float)(1 - Math.Exp(-passed / WristLag));
        _fingerFollow = jumped ? 1 : (float)(1 - Math.Exp(-passed / FingerLag));
        _handsTime = time;
        if (_hand.Size != Options.HandSize) (_hand, jumped) = (new HandAnatomy(Options.HandSize), true);
        if (!Options.Hands || chart.Notes.Length == 0) { _frettingThere = false; return; }
        // The palm's place at the moments around now (kept while the song plays on).
        if (jumped) Array.Clear(_palms);
        _palmsOf = chart;
        var around = Options.PalmPath == PalmPath.Planned ? PlanWindow : PalmWindow;
        for (long k = (long)Math.Ceiling((time - around) / PalmStep), to = (long)Math.Floor((time + around) / PalmStep); k <= to; k++)
        {
            ref var palm = ref PalmOf(k);
            if (palm.Known && palm.Index == k) continue;
            palm = new PalmSample { Known = true, Index = k };
            if (!Lay(chart, k * PalmStep, moment: true)) continue;
            (palm.Rest, palm.Say) = (_laidRest, _laidSay);
            StartFrom(k - 1);
            NeckHand(_frettingHand, chart.Strings, _fingerTips, _fingerNear, _fingerPress, draw: false, out palm.Knuckles, out palm.Turn);
            palm.Fit = _fitAt;
            palm.Centre = Mirror * _fretScale.Middle(MathF.Max(1, _handPose.Position) + 1.5f);
            for (var f = 0; f < 4; f++) palm.Press = MathF.Max(palm.Press, _fingerPress[f]);
            palm.There = true;
        }
        StartFrom((long)Math.Floor(time / PalmStep));
        _handsLaid = Lay(chart, time, moment: false);
        if (!_handsLaid) _frettingThere = false;
    }

    /// <summary>The next fit starts from moment <paramref name="index"/>'s answer, if there is one.</summary>
    private void StartFrom(long index)
    {
        ref readonly var from = ref PalmOf(index);
        _fitFollows = Options.PalmFit == PalmFit.Followed && from.Known && from.Index == index && from.There;
        _fitFrom = from.Fit;
    }
    private bool _fitFollows;
    private Vector4 _fitFrom, _fitAt;
    /// <summary>A fit started from the moment before is kept unless one started from a relaxed hand leaves this much
    /// less: between two answers about as good the hand stays with the one it has. [EST]</summary>
    private const float FitKept = 0.85f;
    /// <summary>In that comparison the fingers' reach (the reach terms' squares) counts this many times more.</summary>
    private const float FitReach = 4f;

    private ref PalmSample PalmOf(long index) => ref _palms[(int)((index % _palms.Length + _palms.Length) % _palms.Length)];

    /// <summary>How much the palm's place at moment <paramref name="index"/> counts at <paramref name="time"/>.</summary>
    private static float PalmWeight(long index, double time) =>
        Math.Abs(index * PalmStep - time) >= PalmWindow ? 0 : 0.5f * (1 + MathF.Cos(MathF.PI * (float)((index * PalmStep - time) / PalmWindow)));

    /// <summary>The palm's place around <paramref name="time"/> (<see cref="PalmWindow"/>), and the string a free
    /// finger hovers at there: where the hand's fingers were and will be, <paramref name="middle"/> with none anywhere near.</summary>
    private (bool There, Vector3 Knuckles, float Turn, float Hover) PalmAround(double time, float middle) => PalmAround(time, middle, out _);
    private (bool There, Vector3 Knuckles, float Turn, float Hover) PalmAround(double time, float middle, out float fromCentre)
    {
        var off = 0f;
        var (all, sum, at, turn, rest, said) = (0f, 0f, Vector3.Zero, 0f, 0f, 0f);
        for (long k = (long)Math.Ceiling((time - PalmWindow) / PalmStep), to = (long)Math.Floor((time + PalmWindow) / PalmStep); k <= to; k++)
        {
            ref readonly var palm = ref PalmOf(k);
            var w = PalmWeight(k, time);
            all += w;
            if (!palm.Known || palm.Index != k || !palm.There) continue;
            (sum, at, turn) = (sum + w, at + w * palm.Knuckles, turn + w * palm.Turn);
            off += w * (palm.Knuckles.X - palm.Centre);
            (rest, said) = (rest + w * palm.Say * palm.Rest, said + w * palm.Say);
        }
        fromCentre = off / MathF.Max(sum, 1e-4f);
        var nowhere = RestNowhere * MathF.Max(all, 1e-3f);
        return (sum > 1e-4f, at / MathF.Max(sum, 1e-4f), turn / MathF.Max(sum, 1e-4f), (rest + nowhere * middle) / (said + nowhere));
    }
    /// <summary>The planned path (<see cref="PalmPath.Planned"/>) looks this far ahead and back.</summary>
    private const double PlanWindow = 0.75;
    /// <summary>How stiff the planned path is against being at the palm's place of each moment: while a finger presses
    /// (it follows what lasts longer than about a seventh of a second) and while none does (it glides). [EST: tuned on
    /// Shots --check.]</summary>
    private const float PlanFirm = 2f, PlanLoose = 150f;
    /// <summary>Where a finger presses, the planned path is at most this far from the palm's place of that moment
    /// (millimetres of hand: what a finger makes up for by reaching), tightened over at most this many rounds. [EST]</summary>
    private const float PlanNear = 3f;
    private const int PlanRounds = 6;

    /// <summary>
    /// The palm's place at <paramref name="time"/> on a path planned through its places of the moments around
    /// (<see cref="PlanWindow"/>): the smoothest one (least bending) that is near each moment's place, nearer where a
    /// finger presses then. One least-squares problem over the window; a function of the song's time alone.
    /// </summary>
    private (bool There, Vector3 Knuckles, float Turn) PalmPlanned(double time)
    {
        long k0 = (long)Math.Ceiling((time - PlanWindow) / PalmStep), k1 = (long)Math.Floor((time + PlanWindow) / PalmStep);
        var n = (int)(k1 - k0 + 1);
        if (n < 4) return default;
        Span<float> a = stackalloc float[n * n], weight = stackalloc float[n], press = stackalloc float[n];
        Span<float> x = stackalloc float[n], y = stackalloc float[n], z = stackalloc float[n], turn = stackalloc float[n];
        Span<Vector4> wanted = stackalloc Vector4[n];
        var any = false;
        var last = default(PalmSample);
        for (var i = 0; i < n; i++)
        {
            ref readonly var palm = ref PalmOf(k0 + i);
            var there = palm.Known && palm.Index == k0 + i && palm.There;
            if (there) (last, any) = (palm, true);
            // (A moment without a hand asks nothing: the path runs on through it.)
            (weight[i], press[i]) = (there ? 1 / float.Lerp(PlanLoose, PlanFirm, palm.Press) : 0, there ? palm.Press : 0);
            wanted[i] = new Vector4(last.Knuckles, last.Turn);
        }
        if (!any) return default;
        ReadOnlySpan<float> bend = [1, -2, 1];
        var near = PlanNear * FrettingScale;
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
                for (var p = 0; p < 3; p++)
                    for (var q = 0; q < 3; q++) a[(i + p) * n + i + q] += bend[p] * bend[q];
            // Cholesky, in place (the lower triangle; the matrix has two bands beside its diagonal), then the four right-hand sides.
            for (var c = 0; c < n; c++)
                for (var i = c; i < Math.Min(n, c + 3); i++)
                {
                    var sum = a[i * n + c];
                    for (var k = Math.Max(0, i - 2); k < c; k++) sum -= a[i * n + k] * a[c * n + k];
                    a[i * n + c] = i == c ? MathF.Sqrt(MathF.Max(sum, 1e-12f)) : sum / a[c * n + c];
                }
            Solve(x, a, n); Solve(y, a, n); Solve(z, a, n); Solve(turn, a, n);
            if (round == PlanRounds) break;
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
        var at = time / PalmStep - k0;
        var i1 = Math.Clamp((int)Math.Floor(at), 1, n - 3);
        var u = (float)(at - i1);
        float At(ReadOnlySpan<float> v) =>
            0.5f * (2 * v[i1] + (v[i1 + 1] - v[i1 - 1]) * u + (2 * v[i1 - 1] - 5 * v[i1] + 4 * v[i1 + 1] - v[i1 + 2]) * u * u + (3 * v[i1] - v[i1 - 1] - 3 * v[i1 + 1] + v[i1 + 2]) * u * u * u);
        return (true, new Vector3(At(x), At(y), At(z)), At(turn));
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
        float thick = _hand.Bones(0).AtTip * HandAnatomy.Broader * FrettingScale * 2; // fingertips never closer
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
                var w = g == f ? 1 : (float)Easing.Smooth(other.Placed) * Math.Clamp(1.5f - 2 * MathF.Abs(other.Fret - finger.Fret), 0, 1);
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
                    met += MathF.Max(0, placed[g] + thick * (f - g) - met) * (float)Easing.Smooth(_handPose[g].Placed) * Math.Clamp(1.5f - 2 * MathF.Abs(_handPose[g].Fret - finger.Fret), 0, 1);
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
                    var sharing = (float)Easing.Smooth(_handPose[f].Placed) * Math.Clamp(1.5f - 2 * MathF.Abs(other.Fret - _handPose[f].Fret), 0, 1) * (1 - barred) * (1 - Math.Clamp(other.Barre, 0, 1));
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
        _restString = moment ? float.Lerp((n - 1) / 2f, _laidRest, _laidSay) : PalmAround(time, (n - 1) / 2f).Hover;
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
    /// finger is put on its string anyway and looks bent out of shape. For tools/Fretbuzz.Shots --check.
    /// </summary>
    public float HandStrain { get; private set; }
    /// <summary>How far outside its fret's wires the worst pressing fingertip is drawn (frets; negative: inside). A
    /// finger drawn in another fret shows a wrong note.</summary>
    public float HandOffFret { get; private set; }
    /// <summary>The plucking fingertips as drawn last (thumb, index, middle, ring), and for each one that is on its
    /// string how far its middle is from the string, in tip radii (under 1: the string runs through the pad): for
    /// tools/Fretbuzz.Shots --check. Only while the hand plays with its fingers (<see cref="PluckingWithFingers"/>).</summary>
    public ReadOnlySpan<Vector3> PluckTips => _pluckTips;
    public ReadOnlySpan<float> PluckOff => _pluckOff;
    public bool PluckingWithFingers => _handsLaid && _pickPose.Pick < 0.01f;
    private readonly Vector3[] _pluckTips = new Vector3[4];
    private readonly float[] _pluckOff = new float[4];
    /// <summary>Where the fretting hand's knuckles were drawn last, and the direction from its index to its little
    /// finger: for tools/Fretbuzz.Shots --check, which looks for a hand that jumps or twitches.</summary>
    public Vector3 HandKnuckles { get; private set; }
    /// <summary>For Shots --check: how far the palm was brought from its averaged place toward its place of the moment
    /// (0 to 1), and how far short of its string (millimetres of hand) a pressing finger is even with the palm there.</summary>
    public float HandCaughtUp { get; private set; }
    public float HandUnreached { get; private set; }
    /// <summary>For Shots --check: where the palm's fit of this very moment puts the knuckles, and what the fit leaves.</summary>
    public Vector3 HandSolved { get; private set; }
    public float HandSolvedCost { get; private set; }
    public float HandClaimChange { get; private set; }
    public float HandTipMove { get; private set; }
    public float HandWholeChange { get; private set; }
    private readonly float[] _wasClaims = new float[4];
    private readonly Vector3[] _wasLanded = new Vector3[4];
    private float _wasWhole;
    private int _wasBarring;
    /// <summary>For Shots --check: also work out what only the sweep reads (a second fit a frame).</summary>
    public bool HandDiagnosis { get; set; }
    private static readonly bool DumpFit = Environment.GetEnvironmentVariable("FB_DUMPFIT") != null;
    public float HandWarmApart { get; private set; }
    public float HandWarmCost { get; private set; }
    private float _warm0, _warm1 = KnucklesPast, _warm2 = KnucklesNear, _warm3;
    /// <summary>For Shots --check: the plan's hand position (fret).</summary>
    public float HandPosition => _handPose.Position;
    public Vector3 HandAcross { get; private set; }
    /// <summary>Where the fretting hand's fingertips were drawn last (index to little finger) and how much each
    /// pressed: for tools/Fretbuzz.Shots --check, which measures how restless the free fingers are.</summary>
    public ReadOnlySpan<Vector3> HandTips => _handTips;
    public ReadOnlySpan<float> HandPresses => _fingerPress;
    private readonly Vector3[] _handTips = new Vector3[4];
    /// <summary>The fretting hand's joints as drawn last (per finger: sideways, knuckle, middle, end; radians), then
    /// the palm's turn and its place as drawn, from under its fingers: along the neck, past the edge and toward the player (in units of
    /// <see cref="TurnArm"/>, so that a shift counts like a turn). For tools/Fretbuzz.Shots --check, which looks for
    /// joints that snap from one frame to the next.</summary>
    public ReadOnlySpan<float> HandBends => _handBends;
    private readonly float[] _handBends = new float[20];
    /// <summary>How deep the fretting hand's palm was in the neck's wood last (millimetres of hand; negative: clear of
    /// it by that much). For tools/Fretbuzz.Shots --check.</summary>
    public float HandInNeck { get; private set; }
    /// <summary>How far short of its place over the neck's edge the thumb that braces a bend was last (across the
    /// neck's back: 1 is from its middle to its edge; 0: there, or not hooked). For tools/Fretbuzz.Shots --check.</summary>
    public float HandThumbShort { get; private set; }
    /// <summary>How deep a ball of the hand is in the neck (world units; the hand is posed on the squeezed neck).</summary>
    private float InNeck(Vector3 at, float radius) => _shape.Within(at.Y, at.Z, Mirror * at.X) + radius;
    /// <summary>How much of the fretting hand is there (0: none).</summary>
    public float HandPresence => _handPresence;

    /// <summary>How much a finger says where the hand is: all of it pressing, a little on its way to its place, and
    /// that only while no finger presses (<paramref name="pressing"/>: the hand's firmest finger).</summary>
    private static float Say(in FingerPose finger, float pressing) => finger.Placed * (finger.Press + 0.15f * (1 - finger.Press) * (1 - pressing));

    private void DrawHands(GuitarChart chart)
    {
        HandStrain = 0;
        _frettingHand.Clear();
        _pickingHand.Clear();
        _handMarks.Clear();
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
        var pickX = _camX + Mirror * (_halfView - 1.0f - MuteIn * mute);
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
        var heel = DrawPickingHand(bass, _pickPose, (wristY - pickY) * (1 - _pickPose.Arm) * (1 - onNeck), mute, scrape);
        // Playing with the fingers the hand is another one: over the strings, a finger at each. One hand: between
        // the two ways its posture turns from the one into the other.
        if (_pickPose.Pick < 0.99f)
        {
            DrawPluckingHand(n, bass, _pickPose, pickX - Mirror * PluckInside);
            _pickPlace = HandPlacement.Lerp(_pluckPlace, _pickPlace, (float)Easing.Smooth(_pickPose.Pick));
        }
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
            var color = ViewColors.PalmMute with { W = ViewColors.PalmMute.W * mute * _handPresence };
            _handMarks.Add(new Vector3(heelX, top, LineZ(heelX, top) + _face * 0.03f), 0.05f, new Vector3(heelX, bottom, LineZ(heelX, bottom) + _face * 0.03f), 0.05f, color);
        }

        // Tapping: the picking hand comes onto the neck from the bridge's side, pointing along it toward the nut, its
        // index reaching out to the tapped note, and goes back to the strings afterwards. It is one hand: on its way
        // its posture turns from the picking hand's into the tapping hand's and back.
        if (_tapping <= 0.01f) { Emit(_pickingHand, _pickPlace); return; }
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

    /// <summary>How high over the strings the tapping hand's knuckles are (millimetres of hand): its curled fingers
    /// clear the strings under them.</summary>
    private const float TapKnuckles = 34f;

    /// <summary>
    /// The picking hand tapping, the fingertip of <paramref name="finger"/> (0 index, 1 middle: the plan's, the
    /// middle while the hand holds a pick) at <paramref name="tip"/>: the hand points along the neck toward the nut
    /// with its palm to the strings, the tapping finger reaching out and down to its string, the other fingers curled
    /// into a loose fist over the strings. With the index tapping the thumb rests on the neck's edge by the lowest
    /// string (the side <paramref name="bass"/> points to) as an anchor; with the middle finger tapping, thumb and
    /// index keep hold of the pick (Guitar World; docs/fingering.md, section 4b). The forearm comes from the bridge's side.
    /// </summary>
    private void DrawTappingHand(Vector3 tip, int strings, Vector3 bass, float press, int finger)
    {
        const float scale = FrettingScale;
        var toBridge = new Vector3(Mirror, 0, 0);
        var away = -Front;
        var forward = -toBridge;   // from the wrist to the fingers: toward the nut
        var volar = Front;         // the palm: toward the strings
        var across = -bass;        // index to little finger: away from the lowest string, where the thumb is
        ref readonly var index = ref _hand.Bones(finger);
        // The tapping finger's knuckle: behind its tip toward the bridge and over the strings, the finger nearly straight.
        var height = TapKnuckles * scale;
        var reach = index.Length * scale * 0.9f;
        var knuckle = tip + toBridge * MathF.Sqrt(MathF.Max(reach * reach - height * height, 0)) + away * height;
        var frame = new PalmFrame(default, forward, across, volar, scale);
        frame = frame with { Wrist = knuckle - frame.Direction(_hand.KnuckleAt(finger)) * scale };
        var posture = new HandPosture { Cup = HandAnatomy.RestCup };
        // The others curl into the palm, each a little more than the one before (an index holding the pick: less, toward the thumb).
        for (var f = 0; f < 4; f++) posture[f] = f < finger ? new() { Knuckle = 0.9f, Middle = 1.3f, End = 0.7f } : new() { Knuckle = 1.3f + 0.08f * f, Middle = 1.7f, End = 1.2f };
        // It comes down on its tip.
        var reached = HandSolver.Touch(_hand, finger, _hand.Axes(frame, finger, posture.Cup), scale, tip, out posture[finger], Vector3.Normalize(volar + forward * 0.5f), press);
        // The thumb, its pad on the neck's edge by the lowest string, a little toward the bridge from the index's knuckle.
        var thumbRadius = _hand[HandAnatomy.Thumb].AtTip * scale;
        var edgeX = knuckle.X + Mirror * (12 * scale);
        var edgeY = StringY(0, strings, edgeX) + bass.Y * (GapAt(edgeX) * 0.6f + thumbRadius);
        var edge = new Vector3(edgeX, edgeY, LineZ(edgeX, edgeY) + _face * thumbRadius);
        // (Holding the pick: the thumb on the index's side, where the pick is.)
        if (finger > 0)
        {
            Span<Vector3> joints = stackalloc Vector3[4];
            HandAnatomy.Bend(_hand.Axes(frame, 0, posture.Cup), _hand.Bones(0), scale, posture.Index, joints);
            edge = Vector3.Lerp(joints[2], joints[3], 0.5f) - across * thumbRadius;
        }
        HandSolver.Oppose(_hand, frame, edge, out posture.Thumb);
        _tapPlace = new(frame, posture, frame.Wrist - forward * (ArmShown * scale) + away * (0.2f * ArmShown * scale), KnuckleOpacity,
            reached ? default : tip, -volar);
    }

    /// <summary>The plucking hand (millimetres of hand unless said): how far over the strings its knuckles are; how
    /// far toward the bass strings from the index's home string the index's knuckle is; how far toward the neck from
    /// the index the thumb plays (Niedt: the thumb ahead of the fingers, never behind the index); how far further into
    /// the picture than a pick the hand is (world units); how far off its string a waiting fingertip hovers (low: it is
    /// about to play) and how
    /// far a finger pulls through a string (strings). [EST: by eye.]</summary>
    private const float PluckKnuckles = 30f, PluckBack = 24f, ThumbAhead = 30f, PluckInside = 0.5f, PluckHover = 0.05f, PluckPull = 0.7f;
    /// <summary>A slap comes from this far off the strings and a pop pulls its string this far from the board
    /// (world units); with its heel on the strings (a palm mute) the hand's knuckles are this share lower. [EST: by eye.]</summary>
    private const float SlapFrom = 0.3f, PopAway = 0.12f, MutedLower = 0.35f;

    /// <summary>
    /// The picking hand playing with its fingers (<paramref name="pose"/>), at <paramref name="x"/> along the strings:
    /// the forearm comes from the bridge's side over the bass strings, the palm faces the strings, the fingers hang
    /// from the knuckles onto their strings (index nearest the neck), the thumb reaches toward the neck onto the bass
    /// strings. A finger waits over its string, is planted on it, and pulls through toward the palm (the thumb away
    /// from it); with rest strokes it comes to rest on the next string. Braced: ring and little finger reach for
    /// the guitar's top. <paramref name="bass"/>: the way to the lowest string.
    /// </summary>
    private void DrawPluckingHand(int strings, Vector3 bass, in PluckPose pose, float x)
    {
        const float scale = PickingScale;
        var toBridge = new Vector3(Mirror, 0, 0);
        var away = -Front;
        var treble = -bass;
        var forward = Vector3.Normalize(treble - toBridge * 0.45f);                              // wrist to fingers: across the strings, a little toward the neck
        var across = Vector3.Normalize(toBridge - Vector3.Dot(toBridge, forward) * forward);       // index to little finger: toward the bridge
        var volar = Front;                                                                        // the palm: to the strings
        // The index's knuckle: over the strings, toward the bass side of where its tip plays.
        var row = pose.Home - PluckBack * scale / MathF.Max(1e-3f, GapAt(x));
        var knuckleY = RowHeight(row, strings, x);
        var knuckle = new Vector3(x, knuckleY, LineZ(x, knuckleY)) + away * (PluckKnuckles * (1 - MutedLower * pose.Mute) * scale);
        var frame = new PalmFrame(default, forward, across, volar, scale);
        frame = frame with { Wrist = knuckle - frame.Direction(_hand.KnuckleAt(0)) * scale };
        var posture = new HandPosture { Cup = HandAnatomy.RestCup };
        float force = pose.Force, rests = pose.RestStroke;
        Vector3 Tip(in PluckFinger finger, float atX, float radius, float toward) => PluckTip(finger, atX, radius, toward, force, rests, strings);
        Vector3 On(in PluckFinger finger, float atX)
        {
            var y = RowHeight(Math.Clamp(finger.String, 0, strings - 1), strings, atX);
            return new Vector3(atX, y, LineZ(atX, y));
        }
        for (var f = 0; f < 3; f++)
        {
            var at = frame.At(_hand.KnuckleAt(f)).X;
            ref readonly var finger = ref f == 0 ? ref pose.Index : ref f == 1 ? ref pose.Middle : ref pose.Ring;
            _pluckAt[f + 1] = On(finger, at);
            Seen(f + 1, finger, Tip(finger, at, _hand.Bones(f).AtTip * scale, -1), _hand.Bones(f).AtTip * scale);
            // (Its last joints curl toward the palm as it pulls through.)
            HandSolver.Touch(_hand, f, _hand.Axes(frame, f, posture.Cup), scale, Tip(finger, at, _hand.Bones(f).AtTip * scale, -1), out posture[f], Vector3.Normalize(volar - forward * (0.4f + PullCurl * finger.Pull)), finger.Touch);
        }
        // The little finger goes with the ring finger; braced, both lie out toward the top.
        posture.Little = posture.Ring;
        var braced = Braced;
        // (The ring finger only where the passage doesn't have it pluck: the plan's.)
        posture.Ring = FingerAngles.Lerp(posture.Ring, braced, pose.RingBraced);
        posture.Little = FingerAngles.Lerp(posture.Little, braced, pose.Braced);
        // The thumb: ahead of the fingers, on the bass strings.
        var thumbX = frame.At(_hand.KnuckleAt(0)).X - Mirror * (ThumbAhead * scale);
        _pluckAt[0] = On(pose.Thumb, thumbX);
        Seen(0, pose.Thumb, Tip(pose.Thumb, thumbX, _hand[HandAnatomy.Thumb].AtTip * scale, 1), _hand[HandAnatomy.Thumb].AtTip * scale);
        // (For Shots --check: where each tip is, and how far from its string in tip radii while it is on it.)
        void Seen(int k, in PluckFinger finger, Vector3 tip, float radius) =>
            (_pluckTips[k], _pluckOff[k]) = (tip, finger.Touch >= 0.99f && finger.Strike == 0 && finger.Anchor == 0 ? Vector3.Distance(tip, _pluckAt[k]) / radius : 0);
        HandSolver.Oppose(_hand, frame, Tip(pose.Thumb, thumbX, _hand[HandAnatomy.Thumb].AtTip * scale, 1), out posture.Thumb);
        var arm = Vector3.Normalize(-forward + away * 0.3f);
        // (A fingertip on its string is solid: the string it has hooked is hidden behind it, or drawn across it from
        // the other side, and so it is seen to hold it. The braced fingers hold nothing.)
        static float Holds(in PluckFinger finger) => (float)Easing.Smooth(MathF.Max(finger.Touch, finger.Pull)) * (1 - finger.Strike) * (1 - finger.Anchor);
        _pluckPlace = new(frame, posture, frame.Wrist + arm * (ArmShown * 1.3f * scale), PalmOpacity * 0.8f, default, default)
        {
            Grips = new(Holds(pose.Index), Holds(pose.Middle), Holds(pose.Ring) * (1 - pose.RingBraced), 0), ThumbGrips = Holds(pose.Thumb),
        };
    }

    /// <summary>A plucking fingertip on its string hooks it with its end: only a cap of it comes through between the
    /// strings, at most this share of the tip's radius and this share of the gap between two strings wide (half its
    /// width: a fingertip is broader than the gap, and what is past the strings' plane must not reach the next
    /// string). Its string runs across the cap, this share of the cap's half-width from its middle. Pulling
    /// through, the last joints curl this much further toward the palm. The thumb lies along the strings, so less of
    /// its end comes through (<see cref="ThumbCap"/>), or its last bone would be in the strings beside its own.
    /// [EST: by eye.]</summary>
    private const float PluckCap = 1f, ThumbCap = 0.6f, PluckBetween = 0.7f, PluckBeside = 0.25f, PullCurl = 0.5f;
    /// <summary>How much more opaque a fingertip that holds a string is drawn than the rest of the see-through hand
    /// (with <see cref="ViewColors.Hand"/>'s faintness: nearly solid). [EST: by eye.]</summary>
    private const float GripOpacity = 1.9f;

    /// <summary>
    /// Where the middle of a plucking fingertip of <paramref name="radius"/> is, <paramref name="atX"/> along the
    /// strings: beside its string, on the side it plucks from (<paramref name="toward"/>: -1 a finger, which pulls
    /// toward the lower strings and the palm; +1 the thumb), hooked in behind it with its end (<see cref="PluckCap"/>,
    /// <see cref="PluckBeside"/>); it goes with the string while it presses on it (<see cref="StringPlucks"/>: the
    /// string's own push, not a second one), through the string's place still in among the strings and on, as far as
    /// the stroke is hard (<paramref name="force"/>); with a rest stroke (<paramref name="rests"/>) it stops against
    /// the next string, else it comes off the strings as it follows through. A waiting finger hovers low over the
    /// strings. A slap comes onto the string from off it and a pop goes away from the board with it, neither across.
    /// </summary>
    private Vector3 PluckTip(in PluckFinger finger, float atX, float radius, float toward, float force, float rests, int strings)
    {
        var hard = MathF.Max(0.3f, force);
        var across = 1 - finger.Strike;
        // (In strings: beside its string at first; against the next string where it rests.)
        var gap = MathF.Max(1e-3f, GapAt(atX));
        var cap = MathF.Min((toward > 0 ? ThumbCap : PluckCap) * radius, PluckBetween * gap);
        var beside = PluckBeside * cap / gap;
        // (How far the tip's middle stays on the hand's side for that cap to come through: past the string's far
        // side, not its middle. A string is as thick as a fingertip's end is deep.)
        var sunk = MathF.Sqrt(MathF.Max(0, radius * radius - cap * cap)) - NeckGeometry.StringHalf(Math.Clamp((int)MathF.Round(finger.String), 0, strings - 1), strings);
        var travel = float.Lerp(PluckPull * hard + beside, 1, rests);
        var row = finger.String + toward * across * (travel * finger.Pull - beside);
        var touching = Math.Clamp(MathF.Max(finger.Touch, finger.Pull * rests), 0, 1);
        var y = RowHeight(Math.Clamp(row, -0.7f, strings - 0.3f), strings, atX)
            + Plucked(Math.Clamp((int)MathF.Round(finger.String), 0, strings - 1), Mirror * atX) * finger.Touch * across;
        var off = (1 - touching) * PluckHover
            + finger.Strike * (toward > 0 ? (1 - MathF.Max(finger.Touch, finger.Pull)) * SlapFrom + finger.Pull * (1 - finger.Touch) * SlapFrom : finger.Pull * PopAway);
        return new Vector3(atX, y, LineZ(atX, y)) + -Front * (float.Lerp(radius, sunk, touching * across) + off);
    }

    /// <summary>A finger laid out toward the guitar's top to brace the hand. [EST: by eye.]</summary>
    private static readonly FingerAngles Braced = new() { Knuckle = 0.35f, Middle = 0.3f, End = 0.15f };

    private static readonly string[] PluckLetters = ["p", "i", "m", "a"];
    private readonly Vector3[] _pluckAt = new Vector3[4];

    /// <summary>
    /// How the picking hand sounds what it plays, on white discs like the fretting fingers' numbers: a plucking
    /// finger's letter on its string while it is planted and as it plucks, a pick's stroke as an arrow at the pick
    /// while it goes through its strings (down: toward the highest string).
    /// </summary>
    private void DrawPluckMarks(int strings, float pickX, float onNeck)
    {
        var fingers = 1 - (float)Easing.Smooth(_pickPose.Pick);
        for (var f = 0; f < 4; f++)
        {
            ref readonly var finger = ref _pickPose[f];
            // (Middle and ring pluck in hybrid picking too, beside the pick.)
            var shown = (1 - finger.Anchor) * (float)Easing.Smooth(MathF.Max(finger.Touch, finger.Pull) * 1.5f) * (f >= 2 ? MathF.Max(fingers, _pickPose.Hybrid) : fingers) * _handPresence;
            if (shown <= 0.01f) continue;
            var on = Math.Clamp((int)MathF.Round(finger.String), 0, strings - 1);
            FingerLabel(PluckLetters[f], _pluckAt[f], _pluckAt[f], LabelRadius(on, strings, _pluckAt[f].X), shown);
        }
        var stroke = (float)Easing.Smooth(_pickPose.Through * 1.5f) * (1 - fingers) * (1 - onNeck) * _handPresence;
        if (stroke <= 0.01f || MathF.Abs(_pickPose.Swing) < 0.02f) return;
        var row = Math.Clamp((int)MathF.Round(_pickPose.Row), 0, strings - 1);
        // (Beside the pick, toward the neck: the pick itself stays in view.)
        var x = pickX - Mirror * 0.45f;
        var y = RowHeight(_pickPose.Row, strings, x);
        var at = new Vector3(x, y, LineZ(x, y));
        FingerLabel(_pickPose.Swing > 0 ? "↓" : "↑", at, at, LabelRadius(row, strings, x), stroke);
    }

    /// <summary>How much of a forearm is drawn before it has faded out (millimetres of hand).</summary>
    private const float ArmShown = 55f;

    /// <summary>
    /// A hand to draw: where it is, what its joints do, where its forearm fades out and how opaque its knuckles are.
    /// <see cref="IndexAt"/>: where the index's tip has to be although no finger bends that way (none: default), its
    /// joints then bulging toward <see cref="Pole"/> (<see cref="HandSolver.Reach"/>).
    /// </summary>
    private readonly record struct HandPlacement(PalmFrame Frame, HandPosture Posture, Vector3 ArmEnd, float Knuckles, Vector3 IndexAt, Vector3 Pole)
    {
        /// <summary>How firmly each fingertip (index to little finger) and the thumb's holds a string, 0 to 1: drawn
        /// solid (<see cref="GripOpacity"/>).</summary>
        public Vector4 Grips { get; init; }
        public float ThumbGrips { get; init; }

        /// <summary>Between two: a hand changing what it does (its joints turn from the one posture into the other).</summary>
        public static HandPlacement Lerp(in HandPlacement a, in HandPlacement b, float t) =>
            new(PalmFrame.Lerp(a.Frame, b.Frame, t), HandPosture.Lerp(a.Posture, b.Posture, t), Vector3.Lerp(a.ArmEnd, b.ArmEnd, t),
                float.Lerp(a.Knuckles, b.Knuckles, t), t >= 0.5f ? b.IndexAt : a.IndexAt, t >= 0.5f ? b.Pole : a.Pole)
            { Grips = Vector4.Lerp(a.Grips, b.Grips, t), ThumbGrips = float.Lerp(a.ThumbGrips, b.ThumbGrips, t) };
    }

    /// <summary>Draws a placed hand into <paramref name="body"/>.</summary>
    private void Emit(BodyBatch body, in HandPlacement place)
    {
        Span<Vector3> joints = _joints;
        _hand.Place(place.Frame, place.Posture, joints);
        if (place.IndexAt != default) HandSolver.Reach(joints[HandAnatomy.Knuckle(0)], place.IndexAt, place.Pole, _hand.Bones(0), place.Frame.Scale, joints.Slice(HandAnatomy.Knuckle(0), 4));
        HandBody.Emit(body, _hand, place.Frame, joints, HandAnatomy.ThumbToward(place.Frame, place.Posture.Thumb), new(PalmOpacity, place.Knuckles, 1, true, place.ArmEnd) { Grips = place.Grips * GripOpacity, ThumbGrips = place.ThumbGrips * GripOpacity });
    }

    private static readonly string[] FingerDigits = ["1", "2", "3", "4"];

    /// <summary>
    /// Which finger presses where: a white disc with the finger's number on each pressed string (1 index to 4 little
    /// finger), drawn over everything at the strings (the hand, the notes); a finger lying across strings (a barre) is
    /// a bar over all of them with its number in the middle.
    /// </summary>
    private void DrawFingerLabels(int strings)
    {
        for (var f = 0; f < 4; f++)
        {
            var alpha = (float)Easing.Smooth(_fingerPress[f] * 1.5f) * _handPresence;
            if (alpha <= 0.02f) continue;
            var x = _fingerTips[f].X;
            int first = _fingerFirst[f], last = _fingerLast[f];
            // (With its string where a bend pushes it.)
            var y = _fingerTips[f].Y;
            var from = new Vector3(x, y, LineZ(x, y));
            var to = from;
            if (last != first && _fingerPress[f] * Math.Clamp(MathF.Abs(_fingerNear[f].Y - _fingerTips[f].Y) / (GapAt(x) * 0.5f), 0, 1) > 0.05f)
            {
                var y2 = StringY(last, strings, x);
                to = new Vector3(x, y2, LineZ(x, y2));
            }
            FingerLabel(FingerDigits[f], from, to, LabelRadius(first, strings, x), alpha);
        }
    }

    /// <summary>
    /// The finger labels without the ghost hands, from the fingering plan: on each string's note while it is held, in
    /// the middle of its fret (along with its slide and its bend), from <see cref="PressLead"/> before it; a finger on
    /// several strings at one fret (a barre) is one bar. A tapped note is T.
    /// </summary>
    private void ChartFingerLabels(GuitarChart chart, double time)
    {
        // Per string: 1–4 the finger, TapLabel a tapped note, 0 nothing.
        const int TapLabel = 5;
        var n = chart.Strings;
        Span<int> finger = stackalloc int[n];
        Span<float> along = stackalloc float[n], alpha = stackalloc float[n];
        finger.Clear();
        alpha.Clear();
        var fingers = chart.Fingering.Fingers;
        var tapped = chart.Fingering.Tapped;
        for (var i = chart.FirstNote(time - RingLookBack); i < chart.Notes.Length; i++)
        {
            ref readonly var note = ref chart.Notes[i];
            if (note.Time > time + PressLead) break;
            var s = note.String;
            if ((uint)s >= (uint)n || note.Fret <= 0) continue;
            var f = tapped[i] ? TapLabel : fingers[i];
            if (f is < 1 or > TapLabel) continue;
            var a = HeldDown(chart, i, time);
            // (The string's latest note wins, a coming one once it is nearer than the one before is held.)
            if (a <= 0.02f || (note.Time > time && alpha[s] >= a)) continue;
            finger[s] = f;
            alpha[s] = a;
            along[s] = note.Time > time ? _fretScale.Middle(note.Fret) : Mirror * TailX(note, FretX(note.Fret), Math.Min(time, note.Time + note.Sustain));
        }
        ReadOnlySpan<Vector2> pulls = _pulls.AsSpan(0, n);
        for (var s = 0; s < n; s++)
        {
            if (finger[s] == 0) continue;
            // A barre: the same finger at the same place on further strings, drawn once from the first to the last.
            var last = s;
            for (var t = s + 1; t < n; t++)
                if (finger[t] == finger[s] && finger[s] != TapLabel && MathF.Abs(along[t] - along[s]) < 0.01f) { last = t; finger[t] = 0; }
            var x = Mirror * along[s];
            float y0 = StringY(s, n, x) + pulls[s].Y, y1 = StringY(last, n, x) + pulls[last].Y;
            FingerLabel(finger[s] == TapLabel ? "T" : FingerDigits[finger[s] - 1], new Vector3(x, y0, LineZ(x, y0)), new Vector3(x, y1, LineZ(x, y1)),
                LabelRadius(s, n, x), alpha[s]);
        }
    }

    /// <summary>A finger label's radius in pixels: as big as the space between the strings at the hand allows.</summary>
    private float LabelRadius(int s, int strings, float x)
    {
        var other = s + 1 < strings ? s + 1 : s - 1;
        if (other < 0 || !Project(new Vector3(x, StringY(s, strings, x), 0), out var a, out _)
            || !Project(new Vector3(x, StringY(other, strings, x), 0), out var b, out _)) return 9 * _textScale;
        return Math.Clamp(Vector2.Distance(a, b) * 0.5f, 9 * _textScale, 22 * _textScale);
    }

    /// <summary>A finger label from <paramref name="from"/> to <paramref name="to"/> (the same point: a disc).</summary>
    private void FingerLabel(string text, Vector3 from, Vector3 to, float radius, float alpha)
    {
        if (alpha <= 0.02f || !Project(from, out var a, out _) || !Project(to, out var b, out _)) return;
        _shapes.Capsule(a, b, radius + 1.5f * _textScale, ViewColors.FingerLabelEdge with { W = ViewColors.FingerLabelEdge.W * alpha });
        _shapes.Capsule(a, b, radius, ViewColors.FingerLabel with { W = ViewColors.FingerLabel.W * alpha });
        var middle = (a + b) / 2;
        _text.AddCentered(text, middle.X, middle.Y + radius * 0.05f, radius * 1.45f, ViewColors.FingerDigit with { W = ViewColors.FingerDigit.W * alpha }, face: 1);
    }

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
        Span<Vector3> joints = _joints, reached = stackalloc Vector3[4];
        var there0 = _frettingThere;
        const float scale = FrettingScale;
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
        int barring = -1;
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
        var elbowAt = homeWrist + Vector3.Normalize(-forward + volar * ForearmLift) * (ForearmLength * scale);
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
        thumbAlong = float.Lerp(thumbAlong, MathF.Min(thumbAlong, _fretScale.Wire(RealNeck.Heel)), _handPose.High);
        var farSide = -edge.Y; // across the back, away from the palm
        var wantedSide = float.Lerp(float.Lerp(ThumbRests, 0, MathF.Max(whole, _handPose.Barre)), ThumbHooked, _handPose.Over);
        // Where the thumb can't get to it lies nearer the palm's edge of the back.
        Vector3 ThumbAt(float side)
        {
            var (y, z, away) = _shape.Back(thumbAlong, farSide * side);
            return new Vector3(Mirror * thumbAlong, y + away.X * thumbRadius, z + away.Y * thumbRadius);
        }
        // The thumb braces the pushes that need it: the hand closes round the neck ahead of each (the plan's).
        var braces = _handPose.Brace;
        var fit = new FrettingFit
        {
            PastHome = KnucklesPast + BendFromWrist * pushed + SqueezeDrop * squeeze, PastHolds = float.Lerp(HomePast, BendHolds, pushing),
            Hand = anatomy, Neck = _shape, Scale = scale, Mirror = Mirror, Whole = whole, Barring = barring, Cup = HandAnatomy.RestCup,
            Base = new Vector3(middleX, edgeY, LineZ(middleX, edgeY)), Edge = edge, Front = Front, Forward = forward, Across = across, Volar = volar,
            Elbow = elbowAt,
            // (The thumb that braces a bend has to get to its place over the neck: the hand comes in for it. Past
            // the heel it stays where it is.)
            ThumbTip = ThumbAt(wantedSide), ThumbBraces = braces,
            Tips = landed[..4], Claims = claims, Lying = lies, WholeFinger = wholeFinger, MayPass = mayPass, LastEnds = lastEnds, MiddleEnds = middleEnds,
        };
        // (Always from a relaxed hand's place: the answer is the moment's, not the last frame's carried on.)
        Span<float> placed = [0, KnucklesPast, KnucklesNear, 0];
        var left = LeastSquares.Minimize(ref fit, placed, FrettingFit.Residuals, PlacementSteps);
        if (_fitFollows)
        {
            Span<float> followed = [_fitFrom.X, _fitFrom.Y, _fitFrom.Z, _fitFrom.W];
            var leftFollowed = LeastSquares.Minimize(ref fit, followed, FrettingFit.Residuals, PlacementSteps);
            // (Kept unless the cold one is clearly better, the fingers' reach counted over again: one number decides,
            // so that two answers about as good don't take turns.)
            if (left + FitReach * fit.Short(placed) >= FitKept * (leftFollowed + FitReach * fit.Short(followed))) { followed.CopyTo(placed); left = leftFollowed; }
        }
        _fitAt = new Vector4(placed[0], placed[1], placed[2], placed[3]);
        if (draw && HandDiagnosis && DumpFit)
        {
            Span<float> rr = stackalloc float[FrettingFit.Residuals];
            fit.Evaluate(placed, rr);
            var text = new System.Text.StringBuilder($"  fit {_handsTime:0.000} x {placed[0]:0.0} {placed[1]:0.0} {placed[2]:0.0} {placed[3]:0.0} left {left:0.0} braces {braces:0.00} pushed {pushed:0.0} pushing {pushing:0.00} over {_handPose.Over:0.00} claims {claims[0]:0.0} {claims[1]:0.0} {claims[2]:0.0} {claims[3]:0.0} |");
            for (var q = 0; q < rr.Length; q++) if (MathF.Abs(rr[q]) > 0.5f) text.Append($" r{q}={rr[q]:0.0}");
            Console.WriteLine(text);
        }
        if (draw)
        {
            float dClaim = 0, dTip = 0;
            for (var f = 0; f < 4; f++)
            {
                dClaim = MathF.Max(dClaim, MathF.Abs(claims[f] - _wasClaims[f]));
                dTip = MathF.Max(dTip, MathF.Min(claims[f], _wasClaims[f]) * Vector3.Distance(landed[f], _wasLanded[f]) / scale);
                (_wasClaims[f], _wasLanded[f]) = (claims[f], landed[f]);
            }
            (HandClaimChange, HandTipMove, HandWholeChange) = (dClaim, dTip, MathF.Abs(whole - _wasWhole) + (barring != _wasBarring ? 1 : 0) * whole);
            (_wasWhole, _wasBarring) = (whole, barring);
            HandSolvedCost = left;
            if (HandDiagnosis)
            {
                // (Diagnosis: the same fit started from the last frame's answer. Another answer about as good: two minima.)
                Span<float> warm = [_warm0, _warm1, _warm2, _warm3];
                var warmLeft = LeastSquares.Minimize(ref fit, warm, FrettingFit.Residuals, PlacementSteps);
                var apart = 0f;
                for (var j = 0; j < 4; j++) apart = MathF.Max(apart, MathF.Abs(warm[j] - placed[j]));
                (HandWarmApart, HandWarmCost) = (apart, warmLeft);
                (_warm0, _warm1, _warm2, _warm3) = (placed[0], placed[1], placed[2], placed[3]);
            }
        }
        fit.Place(placed, out knuckles, out forward, out across);
        // A lies finger whose knuckle is still too near to lie straight goes on past its last string by that much.
        for (var f = 0; f < 4; f++)
            if (lies[f] > 0) over[f] = Math.Clamp(fit.Lain(f, Knuckle(f, knuckles), 0), 0, mayPass[f] * scale);
        var elbow = fit.Elbow;
        // The palm is where its fingers want it around now (PalmAround: it has weight; a barre letting go would else
        // swing the hand back within a frame). But never further from where they want it now than its pressing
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
        (bool There, Vector3 Knuckles, float Turn) around;
        if (Options.PalmPath == PalmPath.Planned) around = PalmPlanned(_handsTime);
        else
        {
            var averaged = PalmAround(_handsTime, 0, out var rides);
            around = (averaged.There, Options.PalmPath == PalmPath.Riding ? averaged.Knuckles with { X = centre + rides } : averaged.Knuckles, averaged.Turn);
        }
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
        var allowed = along0 < 1 ? Behind(1, wanted, presses, out frame, ref knuckles, ref turned) + PalmShort * scale : 0;
        if (along0 < 1 && Behind(along0, wanted, presses, out frame, ref knuckles, ref turned) > allowed)
        {
            // (As far behind as they still reach, found between where it would be and its place.)
            float tooFar = along0, near = 1;
            for (var i = 0; i < 9; i++)
            {
                var mid = (tooFar + near) / 2;
                if (Behind(mid, wanted, presses, out frame, ref knuckles, ref turned) > allowed) tooFar = mid; else near = mid;
            }
            along0 = near;
        }
        Behind(along0, wanted, presses, out frame, ref knuckles, ref turned);
        (HandCaughtUp, HandUnreached) = (was ? along0 : 0, was ? (allowed - PalmShort * scale) / scale : 0);
        (forward, across) = (frame.Forward, frame.Across);
        _frettingThere = true;
        (HandKnuckles, HandAcross) = (knuckles with { X = centre + (knuckles.X - centre) * stretch }, Vector3.Normalize(across with { X = across.X * stretch }));
        // A pressing fingertip comes down on its tip, arched: its last bone points at the board, leaning the way the
        // finger came. One lying across strings (a barre) has it flat on them instead.
        var arched = Vector3.Normalize(Front * 0.8f - edge * 0.6f);
        Span<bool> short2 = stackalloc bool[4];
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
        // The thumb's pad rests on the neck's back (the neck's own shape: NeckGeometry.Back). Across the back it lies past the middle, away
        // from the palm; behind the middle for a barre, which squeezes the neck; and it comes up to the far edge
        // and hooks over it while a string is bent, the hand's grip for the push.
        var thumbFrame = frame;
        HandThumbShort = 0;
        if (!HandSolver.Oppose(anatomy, thumbFrame, ThumbAt(wantedSide), out posture.Thumb))
        {
            float can = -ThumbNearest, cannot = wantedSide;
            for (var i = 0; i < 7; i++)
            {
                var mid = (can + cannot) / 2;
                if (HandSolver.Oppose(anatomy, thumbFrame, ThumbAt(mid), out _)) can = mid; else cannot = mid;
            }
            HandSolver.Oppose(anatomy, thumbFrame, ThumbAt(can), out posture.Thumb);
            HandThumbShort = (wantedSide - can) * braces;
        }

        anatomy.Place(frame, posture, joints);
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
        for (var f = 0; f < 4; f++)
            (_handBends[4 * f], _handBends[4 * f + 1], _handBends[4 * f + 2], _handBends[4 * f + 3]) = (posture[f].Spread, posture[f].Knuckle, posture[f].Middle, posture[f].End);
        (_handBends[16], _handBends[17], _handBends[18], _handBends[19]) = (turned, Vector3.Dot(knuckles - fit.Base, straightAcross) / (scale * TurnArm), Vector3.Dot(knuckles - fit.Base, edge) / (scale * TurnArm), Vector3.Dot(knuckles - fit.Base, Front) / (scale * TurnArm));
        // How deep the palm is in the neck's wood (its knuckles, its middle and its wrist, as thick as they are).
        var inNeck = float.MinValue;
        for (var f = 0; f < 4; f++) inNeck = MathF.Max(inNeck, InNeck(joints[HandAnatomy.Knuckle(f)], anatomy.Bones(f).AtKnuckle * scale));
        inNeck = MathF.Max(inNeck, MathF.Max(InNeck(joints[HandAnatomy.Palm], anatomy.PalmHalf * scale), InNeck(joints[HandAnatomy.Wrist], anatomy.PalmHalf * scale)));
        HandInNeck = inNeck / scale;
        for (var f = 0; f < 4; f++) _handTips[f] = joints[HandAnatomy.Tip(f)] with { X = centre + (joints[HandAnatomy.Tip(f)].X - centre) * stretch };
        HandOffFret = 0;
        for (var f = 0; f < 4; f++)
        {
            if (presses[f] <= 0.9f || _handPose[f].Wire > 0) continue;
            var at = _fretScale.FretAt(Mirror * _handTips[f].X);
            HandOffFret = MathF.Max(HandOffFret, MathF.Max(_handPose[f].Fret - 1 - at, at - _handPose[f].Fret));
        }
        // The arm, fading out.
        var armEnd = frame.Wrist + Vector3.Normalize(elbow - frame.Wrist) * (ArmShown * scale);
        HandBody.Emit(hand, anatomy, frame, joints, HandAnatomy.ThumbToward(frame, posture.Thumb), new(PalmOpacity, KnuckleOpacity, 1, true, armEnd) { Broader = HandAnatomy.Broader / MathF.Pow(stretch, StretchedFingers) });
        hand.Stretch(centre, stretch);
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
    /// <summary>The palm is nearly solid (times the hand's own faintness), so that one sees where the hand is under the neck.</summary>
    private const float PalmOpacity = 1.2f;

    /// <summary>
    /// The pick, its point at <see cref="_pick"/> and its body along <paramref name="axis"/> into the grip: a flat
    /// rounded triangle (a standard pick's shape, a little larger than life so that it reads), as wide
    /// along <paramref name="along"/> (the strings: its faces look across them, the way it strikes). A flat shape among the strings: those in front of it hide it,
    /// its point comes through between them.
    /// </summary>
    private void DrawPick(Vector3 axis, Vector3 along, float scale)
    {
        var alpha = _handPresence * (1 - _tapping);
        var wide = along - Vector3.Dot(along, axis) * axis;
        if (alpha <= 0.01f || wide.LengthSquared() < 1e-8f) return;
        wide = Vector3.Normalize(wide);
        float length = 32 * scale, half = 13.5f * scale, edge = 0.7f * scale;
        Vector4 fill = ViewColors.Pick with { W = ViewColors.Pick.W * alpha }, line = ViewColors.PickEdge with { W = ViewColors.PickEdge.W * alpha };
        var before = _pick;
        // Around the outline: up one side, over the far edge, down the other, back to the point.
        var outline = PickOutline;
        for (var k = 0; k < 2 * outline.Length - 1; k++)
        {
            var at = k < outline.Length ? outline[k] : outline[2 * outline.Length - 2 - k] * new Vector2(1, -1);
            var rim = _pick + axis * (length * at.X) + wide * (half * at.Y);
            if (k > 0) _pickShape.Add(_pick, before, rim, fill);
            _handMarks.Add(before, edge, rim, edge, line);
            before = rim;
        }
        _handMarks.Add(before, edge, _pick, edge, line);
    }

    /// <summary>How far the pick's point comes through the strings toward the viewer at a stroke.</summary>
    private const float PickThrough = 0.035f;

    /// <summary>How far the pick leans from pointing straight at the viewer toward lying along the strings' plane.</summary>
    private const float PickLean = 0.55f;

    /// <summary>One side of a standard pick's outline, from beside its (rounded) point to the middle of its far edge:
    /// along the pick in lengths, across it in half widths. Gently bowed sides, round shoulders, a nearly flat far edge.</summary>
    private static readonly Vector2[] PickOutline =
    [
        new(0.03f, 0.09f), new(0.14f, 0.27f), new(0.3f, 0.5f), new(0.48f, 0.74f), new(0.64f, 0.92f), new(0.76f, 1f),
        new(0.87f, 0.97f), new(0.95f, 0.8f), new(0.99f, 0.5f), new(1f, 0f),
    ];

    /// <summary>Where the index's knuckle is from the pick's grip (millimetres: toward the fingers, toward the hand's
    /// back, toward the little finger): the index is curled under the pick, the thumb reaches it nearly straight.</summary>
    private const float GripAhead = -14f, GripUp = 40f, GripAside = 6f;

    /// <summary>The picking hand is drawn smaller than the fretting hand: it is a sign at the picture's edge, not on its frets.</summary>
    private const float PickingScale = HandScale * 0.7f;

    /// <summary>How far into the picture the picking hand comes for a palm mute (world units along the neck), and how
    /// far off the strings the pick is while the hand rests between strokes.</summary>
    private const float MuteIn = 1.4f, PickRest = 0.12f;
    /// <summary>How far the hand rolls with a stroke at a full strum's speed (radians), and how far the wrist turns at most.</summary>
    private const float StrokeRoll = 0.35f, WristTurn = 0.6f;
    /// <summary>How far the grip is from the pick's point (hand units), and for a pinch harmonic, where the thumb's
    /// side follows the point onto the string. [EST: by eye; players show 5 to 10 mm, 2 to 5 playing fast.]</summary>
    private const float PickShows = 0.36f, PickPinched = 0.2f;

    /// <summary>
    /// The picking hand holding a pick whose point is at <see cref="_pick"/>, as a player holds one: the forearm comes
    /// from the bridge's side over the bass strings, the hand is on the strings' far side with its palm and the pick's
    /// point toward the viewer (as the fretting fingers press toward the viewer), the index is curled with the
    /// pick lying on the side of its last bone, and the thumb lies flat over the pick, nearly straight, along the
    /// strings: the pick's point sticks out past the thumb's side, toward the strings. <paramref name="bass"/>: the
    /// way to the lowest string.
    /// It moves as a picking hand does (<paramref name="pose"/>): single notes from the wrist, the hand turning about
    /// the pick while the forearm stays behind (<paramref name="wristBehind"/>: how far across the strings the forearm
    /// is from the pick); strums from the arm; the hand rolls with each stroke, and relaxes, its fingers looser,
    /// between strokes with time between them. <paramref name="mute"/>: the hand turns down onto its heel, which lies on
    /// the strings toward the bridge (a palm mute), the fingers curled closer. <paramref name="scrape"/>: the pick is
    /// slanted, its edge on the string (a pick scrape). Returns where the heel is.
    /// </summary>
    private Vector3 DrawPickingHand(Vector3 bass, in PluckPose pose, float wristBehind, float mute, float scrape)
    {
        const float scale = PickingScale;
        var unit = scale / HandScale;
        var toBridge = new Vector3(Mirror, 0, 0);
        // The pick stands off the string; slanted along it for a scrape.
        // The hand is beyond the strings, as the fretting fingers are: the pick points at the viewer.
        var away = -Front;
        // (And leans toward the low strings, where the thumb comes from: the pick comes down onto its string, and one
        // sees its face instead of its edge.)
        var off = Vector3.Normalize(away + bass * PickLean + toBridge * (0.9f * scrape));
        var arm = Vector3.Normalize(toBridge * 0.8f + bass * 0.5f + away * 0.3f);
        var forward = -arm;                                                                        // from the wrist to the fingers
        var back = Vector3.Normalize(away - Vector3.Dot(away, forward) * forward);                   // the back of the hand: away, the palm to the viewer
        var treble = -bass - Vector3.Dot(-bass, forward) * forward;
        var across = Vector3.Normalize(treble - Vector3.Dot(treble, back) * back);                  // index to pinky: toward the high strings

        // The hand turns about the pick: the wrist stays behind the strokes it makes (about the picture's depth), and
        // the hand rolls with the stroke about the forearm (the pick trails it).
        // (Turned about the depth, a point a across the neck from the pivot moves up or down by about a times the angle.)
        // (Places in the hand from the grip, millimetres: toward the fingers, toward the hand's back, toward the little finger.)
        var knuckleAt = _hand.KnuckleAt(0);
        var wristAt = new Vector3(GripAhead - knuckleAt.Y, GripUp + knuckleAt.Z, GripAside - knuckleAt.X);
        var heelAt = wristAt + new Vector3(0.42f * _hand.PalmLength, -(_hand.PalmHalf * 1.25f + 4), 20 * _hand.Size);
        var wristX = (wristAt.X * forward.X + wristAt.Y * back.X + wristAt.Z * across.X) * scale; // the wrist from the grip
        var pivot = MathF.Abs(wristX) > 1e-3f ? Math.Clamp(wristBehind / (_face * wristX), -WristTurn, WristTurn) : 0;
        Turn(Quaternion.CreateFromAxisAngle(Front, pivot) * Quaternion.CreateFromAxisAngle(forward, pose.Swing * StrokeRoll * pose.Force), 1);

        // A palm mute: the hand turns down about the grip, toward the bridge, until its heel lies on the strings.
        // (For a pinch harmonic the thumb is nearly at the point: little of the pick shows.)
        var shows = float.Lerp(PickShows, PickPinched, pose.Pinch) * unit;
        var grip = _pick + off * shows;
        Vector3 Heel(Vector3 f, Vector3 b, Vector3 a) =>
            grip + (heelAt.X * f + heelAt.Y * b + heelAt.Z * a) * scale;
        if (mute > 0.01f)
        {
            var axis = Vector3.Normalize(Vector3.Cross(away, toBridge));
            float Above(float angle)
            {
                var q = Quaternion.CreateFromAxisAngle(axis, angle);
                var h = Heel(Vector3.Transform(forward, q), Vector3.Transform(back, q), Vector3.Transform(across, q));
                // (Into the strings, as far as it pushes them in.)
                return Vector3.Dot(h - new Vector3(h.X, h.Y, LineZ(h.X, h.Y)), away) + HeelShift * _shape.CrownDepth(_strings / 2, _strings, Mirror * h.X) * mute;
            }
            float lo = 0, hi = 1.3f;
            if (Above(hi) > 0) lo = hi;
            for (var k = 0; k < 18 && Above(lo) > 0; k++)
            {
                var mid = (lo + hi) / 2;
                if (Above(mid) > 0) lo = mid; else hi = mid;
            }
            var down = Quaternion.CreateFromAxisAngle(axis, Above(0) > 0 ? lo * mute : 0);
            Turn(down, 0.3f);
            grip = _pick + off * shows;
        }

        void Turn(Quaternion q, float pick)
        {
            forward = Vector3.Normalize(Vector3.Transform(forward, q));
            back = Vector3.Normalize(Vector3.Transform(back, q));
            across = Vector3.Normalize(Vector3.Transform(across, q));
            off = Vector3.Normalize(Vector3.Transform(off, Quaternion.Slerp(Quaternion.Identity, q, pick)));
        }

        // Thumb and index hold the pick a little off the string. Places in the hand, in millimetres from the grip.
        Vector3 At(float ahead, float up, float aside) => grip + (forward * ahead + back * up + across * aside) * scale;
        // (No pick in a hand that plays with its fingers.)
        if (pose.Pick > 0.5f) DrawPick(off, toBridge, scale);

        var frame = new PalmFrame(At(wristAt.X, wristAt.Y, wristAt.Z), forward, across, -back, scale);
        var posture = new HandPosture { Cup = float.Lerp(HandAnatomy.RestCup, 0.8f, mute) };
        // Curled closer for a palm mute, looser while the hand rests.
        var curl = 0.25f * mute - 0.2f * pose.Rest;
        // The index curled, its last bone under the pick on the high strings' side; the other fingers curl loosely
        // into the palm, each a little more than the one before.
        HandSolver.Touch(_hand, 0, _hand.Axes(frame, 0, posture.Cup), scale, At(3, -4, 6), out posture.Index);
        for (var f = 1; f < 4; f++) posture[f] = new() { Knuckle = 1.0f + 0.08f * f + curl, Middle = 1.6f + curl, End = 1.1f + curl };
        // Hybrid picking: the middle and ring finger hover over their strings beside the pick ("like spider legs")
        // and pluck toward the palm.
        if (pose.Hybrid > 0.01f)
            for (var f = 1; f < 3; f++)
            {
                ref readonly var finger = ref f == 1 ? ref pose.Middle : ref pose.Ring;
                var atX = frame.At(_hand.KnuckleAt(f)).X;
                _pluckAt[f + 1] = new Vector3(atX, RowHeight(Math.Clamp(finger.String, 0, _strings - 1), _strings, atX), 0);
                _pluckAt[f + 1].Z = LineZ(atX, _pluckAt[f + 1].Y);
                var tip = PluckTip(finger, atX, _hand.Bones(f).AtTip * scale, -1, pose.Force, 0, _strings);
                HandSolver.Touch(_hand, f, _hand.Axes(frame, f, posture.Cup), scale, tip, out var plucking, default, finger.Touch);
                posture[f] = FingerAngles.Lerp(posture[f], plucking, pose.Hybrid);
            }
        // The thumb, nearly straight, flat over the pick from the low strings' side.
        HandSolver.Oppose(_hand, frame, At(4, 1, -6), out posture.Thumb);
        // The forearm comes from the elbow, which the strokes don't move: it keeps its line while the hand turns about
        // the pick and rolls, so the wrist is seen to bend (quick strokes are the wrist's).
        _pickPlace = new(frame, posture, frame.Wrist + arm * (ArmShown * 1.3f * scale), PalmOpacity * 0.8f, default, default);
        var heel = Heel(forward, back, across);
        return heel;
    }
}
