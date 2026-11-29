using System.Numerics;
using Fretbuzz.Game;
using Fretbuzz.Game.Hands;
using Fretbuzz.Render;

namespace Fretbuzz.Views;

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
/// (<see cref="HandRig.Flex"/>) wherever that gets them to their strings (a pressing finger is put on its string
/// anyway, a barring finger lies flat).
/// The fretting hand is where the chart's motion plan has it (<see cref="HandMotion"/>: fingers
/// prepare, stay planted, slide, relax; the hand fades out in rests), and a pressing finger goes with its string's bend or
/// vibrato; the picking hand's pick goes through the strings as the chart's picking plan has it
/// (<see cref="Picking"/>: strokes down and up, strums, tremolo, palm mutes) (docs/ghost-hands.md).
/// </summary>
public sealed partial class HighwayView
{
    /// <summary>World units per millimetre of hand: the highway's string gap is a real neck's 7 mm at the nut.</summary>
    private const float HandScale = StringGap / 7f;
    private const float FrettingScale = HandScale * 0.8f;

    /// <summary>How far a free finger's tip stays off the strings, and how far apart the hand's surfaces melt together.</summary>
    private const float HoverFront = 0.3f, HandBlend = 0.05f;
    /// <summary>A finger changing strings, at the top of its arc: how much further off the strings it is (in hovers) and
    /// how far back toward the hand's edge it curls (in string gaps).</summary>
    private const float LiftOff = 0.8f, LiftBack = 0.9f;
    /// <summary>How much further off the strings a finger with nothing to play is (in hovers).</summary>
    private const float FreeBack = 1.6f;
    /// <summary>A pull-off's flick at its height: how far across toward the floor the fingertip is (strings) and how
    /// far off them (hovers).</summary>
    private const float FlickReach = 0.5f, FlickOff = 0.6f;
    /// <summary>A tapping finger, before it strikes, is this much further off the string (in hovers): it snaps down.</summary>
    private const float TapCock = 2.2f;

    private readonly Vector3[] _fingerTips = new Vector3[4];
    private readonly float[] _fingerPress = new float[4];
    private readonly Vector3[] _fingerNear = new Vector3[4];
    private Vector3 _pick;
    private readonly int[] _fingerFirst = new int[4], _fingerLast = new int[4]; // the strings each finger presses
    private HandPose _handPose;
    private PickPose _pickPose;
    private float _handPresence, _tapping, _restString = 2.5f, _frettingTurn;
    // Where each neck hand's knuckles were last frame: the palm follows its fingers smoothly (a hand has weight).
    private Vector3 _frettingKnuckles;
    /// <summary>The picking hand's bones at the strings and tapping on the neck, and the two blended (the hand drawn).</summary>
    private readonly HandFrame _pickFrame = new(), _tapFrame = new(), _handFrame = new();
    private bool _frettingThere;
    private double _handsTime = double.NaN;
    private float _handFollow = 1, _wristFollow = 1;
    /// <summary>Where the picking hand's forearm is across the strings (a string index): it follows the pick slowly,
    /// so that the wrist makes the quick strokes.</summary>
    private float _wristRow = float.NaN;
    /// <summary>This frame's time in sixtieths of a second (−1: a jump), for the resting string's blend.</summary>
    private float _restFollow;
    /// <summary>How long the forearm takes to follow the pick (seconds of the song).</summary>
    private const double WristLag = 0.2;
    /// <summary>The palm catches up with where its fingers want it over about this long (seconds of the song).</summary>
    private const double PalmLag = 0.06;
    /// <summary>How far behind its pressing fingers the palm may be while it follows them (millimetres of hand).</summary>
    private const float PalmBehind = 10f;

    /// <summary>Whether the hands are in the picture this frame (<see cref="LayoutHands"/>).</summary>
    private bool _handsLaid;
    /// <summary>The space between a relaxed hand's fingertips (along the highway's neck, where the hand is), and a
    /// fretting fingertip's radius.</summary>
    private float TipGap => HandRig.KnuckleGap * FrettingScale * _handStretch * 1.2f;
    private static float TipRadius => HandRig.Fingers[HandRig.Index].Radius * FrettingScale * 0.7f * 0.6f;
    /// <summary>Where the picking hand's tapping finger is along the neck (from the nut).</summary>
    private static float TapAlong(in FingerPose tap) => FretScale.Wire(tap.Fret - 1) + 0.72f * FretScale.Width(tap.Fret);

    /// <summary>
    /// Where the hands are this frame, before anything is drawn: the fretting fingertips (<see cref="_fingerTips"/>)
    /// and what they and the tapping finger press down (<see cref="AddPress"/>), so the strings can be drawn pressed.
    /// Once per frame (the hand's resting string follows its fingers).
    /// </summary>
    private void LayoutHands(ChartData chart, double time)
    {
        _handsLaid = false;
        // (A jump in time, back or far ahead: no catching up, the hands are where they are.)
        var passed = time - _handsTime;
        _handFollow = passed is >= 0 and < 0.25 ? (float)(1 - Math.Exp(-passed / PalmLag)) : 1;
        _wristFollow = passed is >= 0 and < 0.25 ? (float)(1 - Math.Exp(-passed / WristLag)) : 1;
        _restFollow = passed is >= 0 and < 0.25 ? (float)(passed * 60) : -1;
        _handsTime = time;
        if (!Options.Hands || chart.Notes.Length == 0) { _frettingThere = false; return; }
        var n = chart.Strings;

        // Where the plan has the hand now (Game: HandMotion), and where bends and vibrato push the strings.
        chart.Hands.At(time, ref _handPose);
        _handPresence = _handPose.Presence;
        if (_handPresence <= 0.01f) { _frettingThere = false; return; }
        _handStretch = Stretch(MathF.Max(1, _handPose.Position) + 1.5f);
        _handsLaid = true;
        ReadOnlySpan<Vector2> pulls = _pulls.AsSpan(0, n); // worked out before (Draw)

        // Where each fingertip is along the neck (from the nut). A finger at a fret: just behind its wire; fingers
        // sharing a fret lie side by side in it, the lower finger nearer the nut.
        Span<float> placed = stackalloc float[4], along = stackalloc float[4];
        var tipGap = TipGap;
        float thick = HandRig.Fingers[HandRig.Index].Radius * FrettingScale * 1.7f; // fingertips never closer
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
            var share = float.Lerp(0.72f, float.Lerp(0.3f, 0.88f, same > 1 ? Math.Min(before / (same - 1), 1) : 0), Math.Clamp(same - 1, 0, 1));
            // Beside a full barre the hand is bound to the barre's fret: the barring finger lies right behind its wire,
            // the others come down nearer the middle of their frets, as far as they get from there.
            var full = 0f;
            for (var g = 0; g < 4; g++)
                if (g != f) full = MathF.Max(full, (float)Easing.Smooth(_handPose[g].Placed) * _handPose[g].Press * FullBarre(_handPose[g].Barre));
            share = float.Lerp(share, float.Lerp(0.34f, float.Lerp(0.16f, 0.62f, same > 1 ? Math.Min(before / (same - 1), 1) : 0), Math.Clamp(same - 1, 0, 1)), full);
            share = float.Lerp(share, 0.86f, FullBarre(finger.Barre) * Math.Clamp(2 - same, 0, 1));
            placed[f] = FretScale.Wire(finger.Fret - 1) + share * FretScale.Width(finger.Fret);
            // A natural harmonic is touched over the fret wire itself, not behind it.
            placed[f] = float.Lerp(placed[f], FretScale.Wire(finger.Fret), finger.Wire);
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
                float from = FretScale.Wire(finger.Fret - 1) + 0.3f * FretScale.Width(finger.Fret), to = FretScale.Wire(finger.Fret - 1) + 0.88f * FretScale.Width(finger.Fret);
                var met = Math.Clamp(centre + (f - 1.5f) * tipGap, from, to);
                // (Fingers sharing a fret keep their order and their room.)
                for (var g = 0; g < f; g++)
                    if (_handPose[g].Placed > 0.5f && MathF.Abs(_handPose[g].Fret - finger.Fret) < 0.5f) met = MathF.Max(met, placed[g] + thick * (f - g));
                placed[f] = float.Lerp(placed[f], met, (1 - barred) * (1 - finger.Wire) * (1 - Math.Clamp(finger.Barre, 0, 1)));
                fit += Say(finger, pressing) * (placed[f] - (f - 1.5f) * tipGap);
            }
        }
        // The hand lies where its placed fingers put it (else at its position); a free finger stays where a relaxed
        // hand has it, between its neighbours (never crossing them).
        var hand = FretScale.Middle(MathF.Max(1, _handPose.Position) + 1.5f);
        if (weight > 0.01f)
        {
            // (A finger over its place holds the hand there as firmly as one that presses: between two notes of a
            // quick passage the hand doesn't wander off to its position and back.)
            var held = 0f;
            for (var f = 0; f < 4; f++) held = MathF.Max(held, (float)Easing.Smooth(_handPose[f].Placed));
            hand = float.Lerp(hand, fit / weight, held);
            // (It follows as firmly as the fingers say, per sixtieth of a second: the same at any frame rate.)
            var keep = 1 - MathF.Min(1, weight);
            _restString = float.Lerp(_restString, rest / weight, _restFollow < 0 ? 1 - keep : 1 - MathF.Pow(keep, _restFollow));
        }
        for (var f = 0; f < 4; f++)
        {
            float lo = float.NegativeInfinity, hi = float.PositiveInfinity;
            for (var g = 0; g < 4; g++)
            {
                if (g == f || _handPose[g].Placed < 0.5f) continue;
                if (g < f) lo = MathF.Max(lo, placed[g] + thick * (f - g));
                else hi = MathF.Min(hi, placed[g] - thick * (g - f));
            }
            var free = hand + (f - 1.5f) * tipGap;
            free = lo > hi ? (lo + hi) / 2 : Math.Clamp(free, lo, hi);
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
            // The fingertips are on the strings' other side from the board.
            // A free finger hovers lower beside one that presses: the fingers share tendons, the ring and the little
            // finger most of all.
            var beside = MathF.Max(f > 0 ? _handPose[f - 1].Press * _handPose[f - 1].Placed : 0, f < 3 ? _handPose[f + 1].Press * _handPose[f + 1].Placed : 0);
            var hover = float.Lerp(HoverFront * (1 - (f >= 2 ? 0.5f : 0.3f) * beside), 0.01f, press);
            // A finger with nothing to play leans back, well off the strings: it doesn't look about to press.
            hover += HoverFront * FreeBack * (1 - finger.Placed) * (1 - 0.5f * beside);
            // On its way to another string it comes off in an arc: further off the strings, and curled back toward the
            // hand's edge (seen along the depth, a finger that only lifts looks like it slides over).
            hover += HoverFront * LiftOff * finger.Lift;
            hover += HoverFront * FlickOff * finger.Flick;
            y += (Options.LowStringOnTop ? -1 : 1) * LiftBack * GapAt(x) * finger.Lift;
            _fingerPress[f] = press;
            _fingerFirst[f] = Math.Clamp(on, 0, n - 1);
            _fingerLast[f] = Math.Clamp((int)MathF.Round(finger.String + finger.Barre), 0, n - 1);
            // What it presses goes down to the board with it (a harmonic is touched over the wire, a dead note's
            // string only lain on: neither is pressed down); a barre presses every string it lies across.
            var down = Options.StringPress ? press * (1 - finger.Wire) * (1 - finger.Light) : 0;
            var across = down * Math.Clamp(finger.Barre, 0, 1);
            for (int s = Math.Min(_fingerFirst[f], _fingerLast[f]), to = Math.Max(_fingerFirst[f], _fingerLast[f]); s <= to; s++)
                AddPress(s, along[f], s == _fingerFirst[f] ? down : across);
            var at = along[f];
            float Sunk(int s, float amount) => _face * NeckGeometry.BoardDepth(Math.Clamp(s, 0, n - 1), n, at) * amount;
            _fingerTips[f] = new Vector3(x, y, LineZ(x, y) - _face * (tipRadius + hover) + Sunk(on, down));
            // A barre: the finger lies flat from its tip to the last string it covers.
            var last = RowHeight(finger.String + finger.Barre, n, x);
            var lying = Math.Clamp(finger.Barre, 0, 1) * finger.Placed;
            _fingerNear[f] = Vector3.Lerp(_fingerTips[f], new Vector3(x, last, LineZ(x, last) - _face * (tipRadius + hover) + Sunk(_fingerLast[f], across)),
                (float)Easing.Smooth(lying));
        }
        // The picking hand's finger tapping on the neck presses its string too (the pick's edge, scraping, doesn't).
        ref readonly var tapping = ref _handPose.Tap;
        if (tapping.Placed > 0)
            AddPress((int)MathF.Round(tapping.String), TapAlong(tapping), tapping.Press * tapping.Placed * (1 - tapping.Pick) * (1 - tapping.Light));
    }

    /// <summary>
    /// How far the last frame's hands were from what a hand can do: the furthest a pressing fingertip was from where
    /// a finger bending only as fingers bend gets to (in finger lengths; 0: every finger was a real one). Such a
    /// finger is put on its string anyway and looks bent out of shape. For tools/Fretbuzz.Shots --check.
    /// </summary>
    public float HandStrain { get; private set; }
    /// <summary>Where the fretting hand's knuckles were drawn last, and the direction from its index to its little
    /// finger: for tools/Fretbuzz.Shots --check, which looks for a hand that jumps or twitches.</summary>
    public Vector3 HandKnuckles { get; private set; }
    public Vector3 HandAcross { get; private set; }
    /// <summary>How much of the fretting hand is there (0: none).</summary>
    public float HandPresence => _handPresence;

    /// <summary>How much a finger says where the hand is: all of it pressing, a little on its way to its place, and
    /// that only while no finger presses (<paramref name="pressing"/>: the hand's firmest finger).</summary>
    private static float Say(in FingerPose finger, float pressing) => finger.Placed * (finger.Press + 0.15f * (1 - finger.Press) * (1 - pressing));

    private void DrawHands(ChartData chart)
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
        DrawNeckHand(_frettingHand, n, _fingerTips, _fingerNear, _fingerPress, ref _frettingKnuckles, ref _frettingThere);
        if (Options.FingerNumbers) DrawFingerLabels(n);

        // The picking hand: over the string being played, at the very edge of the picture on the bridge's side (the
        // pick just inside it, the hand itself mostly past it). For a tap or a pick scrape it goes onto the neck, one
        // way there and one back (HandMotion's visits).
        chart.Picking.At(_handsTime, ref _pickPose);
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
        if (_tapping <= 0.01f) { _pickFrame.Emit(_pickingHand, PalmOpacity); return; }
        var press = tap.Press * onNeck;
        var tipX = Mirror * tapAlong + (1 - onNeck) * (pickX - Mirror * tapAlong); // it comes in from the bridge's side
        var tipY = RowHeight(Math.Clamp(tap.String + FlickReach * tap.Flick, 0, n - 0.5f), n, tipX);
        var tappedString = Math.Clamp((int)MathF.Round(tap.String), 0, n - 1);
        tipY += pulls[tappedString].Y * press;
        var sunk = Options.StringPress ? NeckGeometry.BoardDepth(tappedString, n, tapAlong) * press * (1 - tap.Light) : 0;
        var hover = HoverFront * (1 + TapCock * (1 - tap.Press) + FlickOff * tap.Flick);
        var tip = new Vector3(tipX, tipY, LineZ(tipX, tipY) - _face * (tipRadius + float.Lerp(hover, 0.01f, press) - sunk));
        DrawTappingHand(tip, n, bass);
        _handFrame.Blend(_pickFrame, _tapFrame, (float)Easing.Smooth(_tapping));
        _handFrame.Emit(_pickingHand, PalmOpacity);
        // The tapped note is marked like a fretted one, T for tap (the pick's edge scraping isn't a finger).
        var at = new Vector3(tip.X, tipY, LineZ(tip.X, tipY));
        if (Options.FingerNumbers) FingerLabel("T", at, at, LabelRadius(tappedString, n, at.X), (float)Easing.Smooth(press * 1.5f) * _handPresence);
    }

    /// <summary>How high over the strings the tapping hand's knuckles are (millimetres of hand): its curled fingers
    /// clear the strings under them.</summary>
    private const float TapKnuckles = 34f;

    /// <summary>
    /// The picking hand tapping, its index fingertip at <paramref name="tip"/>: the hand points along the neck toward
    /// the nut with its palm to the strings, the index reaching out and down to its string, the other fingers curled
    /// into a loose fist over the strings, the thumb resting on the neck's edge by the lowest string (the
    /// side <paramref name="bass"/> points to), as an anchor. The forearm comes from the bridge's side.
    /// </summary>
    private void DrawTappingHand(Vector3 tip, int strings, Vector3 bass)
    {
        const float scale = FrettingScale;
        var hand = _tapFrame;
        var toBridge = new Vector3(Mirror, 0, 0);
        var away = -Front;
        var forward = -toBridge;   // from the wrist to the fingers: toward the nut
        var volar = Front;         // the palm: toward the strings
        var across = -bass;        // index to little finger: away from the lowest string, where the thumb is
        ref readonly var index = ref HandRig.Fingers[HandRig.Index];
        // The index's knuckle: behind its tip toward the bridge and over the strings, the finger nearly straight.
        var height = TapKnuckles * scale;
        var reach = index.Length * scale * 0.9f;
        var knuckle = tip + toBridge * MathF.Sqrt(MathF.Max(reach * reach - height * height, 0)) + away * height;
        if (!HandRig.Flex(knuckle, forward, volar, across, tip, index, scale, hand.Finger(0))) HandRig.Reach(knuckle, tip, -volar, index, scale, hand.Finger(0));

        var gap = HandRig.KnuckleGap * scale;
        var wrist = knuckle + across * (1.5f * gap) - forward * (HandRig.PalmLength * scale) + away * (8 * scale);
        var palm = hand.Palm = HandRig.PalmRadius * scale;
        hand.KnuckleOpacity = KnuckleOpacity;
        for (var f = 0; f < 4; f++)
        {
            ref readonly var bones = ref HandRig.Fingers[HandRig.Index + f];
            var radius = hand.Radius[f] = bones.Radius * scale;
            var at = knuckle + across * (f * gap) - forward * ((HandRig.KnuckleBack[f] - HandRig.KnuckleBack[0]) * scale);
            // Curled into the palm, each a little more than the one before.
            if (f > 0) HandRig.Curl(at, forward, volar, bones, scale, 1.3f + 0.08f * f, 1.7f, 1.2f, hand.Finger(f));
            hand.Nail[f] = away;
            hand.Root[f] = wrist + across * ((f - 1.5f) * gap * 0.6f);
            hand.Base[f] = at + volar * (radius * 0.3f);
        }
        // (The heel inside the palm, on the little finger's side.)
        (hand.HeelFrom, hand.HeelTo) = (wrist + across * gap, Vector3.Lerp(wrist, knuckle, 0.4f) + across * (2 * gap));
        // The thumb, from the index's side of the wrist, its pad on the neck's edge by the lowest string, a little
        // toward the bridge from the index's knuckle.
        ref readonly var thumb = ref HandRig.Fingers[HandRig.Thumb];
        var thumbRadius = hand.ThumbRadius = thumb.Radius * scale;
        var edgeX = knuckle.X + Mirror * (12 * scale);
        var edgeY = StringY(0, strings, edgeX) + bass.Y * (GapAt(edgeX) * 0.6f + thumbRadius);
        var rest = new Vector3(edgeX, edgeY, LineZ(edgeX, edgeY) + _face * thumbRadius);
        var thumbBase = wrist - across * (18 * scale) + forward * (8 * scale) + volar * (4 * scale);
        var thumbHome = wrist - across * (34 * scale) + forward * (40 * scale) + volar * (10 * scale);
        HandRig.Oppose(thumbBase, thumbHome, rest, volar - across * 0.6f, thumb, scale, hand.Thumb);
        (hand.Web, hand.ThumbNail) = (Vector3.Lerp(knuckle, wrist, 0.3f), bass);
        // The arm, fading out.
        (hand.Wrist, hand.ArmEnd) = (wrist, wrist - forward * (50 * scale) + away * (10 * scale));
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
    private void ChartFingerLabels(ChartData chart, double time)
    {
        var n = chart.Strings;
        Span<int> finger = stackalloc int[n];
        Span<float> along = stackalloc float[n], alpha = stackalloc float[n];
        finger.Clear();
        alpha.Clear();
        var fingers = chart.Fingering.Fingers;
        var picking = chart.Fingering.Picking;
        var held = chart.Fingering.HeldUntil;
        for (var i = chart.FirstNote(time - RingLookBack); i < chart.Notes.Length; i++)
        {
            ref readonly var note = ref chart.Notes[i];
            if (note.Time > time + PressLead) break;
            var s = note.String;
            if ((uint)s >= (uint)n || note.Fret <= 0) continue;
            var f = picking[i] ? 5 : fingers[i];
            if (f is < 1 or > 5) continue;
            float a;
            if (note.Time > time) a = (float)Easing.Smooth(1 - (note.Time - time) / PressLead);
            else
            {
                var sounds = note.Time + note.Sustain;
                var end = Math.Max(sounds, held[i]);
                a = time <= end ? 1 : (float)(1 - Easing.Smooth((time - end) / StringRelease));
            }
            // (The string's latest note wins, a coming one once it is nearer than the one before is held.)
            if (a <= 0.02f || (note.Time > time && alpha[s] >= a)) continue;
            finger[s] = f;
            alpha[s] = a;
            along[s] = note.Time > time ? FretScale.Middle(note.Fret) : Mirror * TailX(note, FretX(note.Fret), Math.Min(time, note.Time + note.Sustain));
        }
        ReadOnlySpan<Vector2> pulls = _pulls.AsSpan(0, n);
        for (var s = 0; s < n; s++)
        {
            if (finger[s] == 0) continue;
            // A barre: the same finger at the same place on further strings, drawn once from the first to the last.
            var last = s;
            for (var t = s + 1; t < n; t++)
                if (finger[t] == finger[s] && finger[s] < 5 && MathF.Abs(along[t] - along[s]) < 0.01f) { last = t; finger[t] = 0; }
            var x = Mirror * along[s];
            float y0 = StringY(s, n, x) + pulls[s].Y, y1 = StringY(last, n, x) + pulls[last].Y;
            FingerLabel(finger[s] == 5 ? "T" : FingerDigits[finger[s] - 1], new Vector3(x, y0, LineZ(x, y0)), new Vector3(x, y1, LineZ(x, y1)),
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
    /// <summary>The neck's back from the strings, in millimetres of hand: the neck's thickness less what the strings stand off it.</summary>
    private float NeckBack => Options.Neck.ThicknessMm - 3f;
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
    private static float Stretch(float fret)
    {
        const float scaleLength = 648f; // mm, a 25.5" neck
        var real = scaleLength * (MathF.Pow(2, -(fret - 1) / 12f) - MathF.Pow(2, -fret / 12f));
        return FretScale.Width(fret) / (real * FrettingScale);
    }

    /// <summary>This frame's <see cref="Stretch"/> at the fretting hand.</summary>
    private float _handStretch = 1.6f;

    /// <summary>
    /// The fretting hand, seen from the player's side: its fingertips at <paramref name="tips"/> (index to pinky). It
    /// comes around the highest string's edge (the bottom of the strings with the low string on top, else the top),
    /// its thumb on the neck's back.
    /// </summary>
    private void DrawNeckHand(BodyBatch hand, int strings, scoped ReadOnlySpan<Vector3> tips, scoped ReadOnlySpan<Vector3> nears, ReadOnlySpan<float> presses,
        ref Vector3 last, ref bool there)
    {
        Span<Vector3> joints = stackalloc Vector3[HandRig.Joints], reached = stackalloc Vector3[HandRig.Joints];
        const float scale = FrettingScale;
        // The hand is posed on the neck squeezed along its length to a real neck's proportions about the hand's place
        // (fingertips and all), and stretched back at the end (Stretch): its fingers spread over the highway's wide
        // frets as a hand's do over a real neck's.
        var stretch = _handStretch;
        var centre = Mirror * FretScale.Middle(MathF.Max(1, _handPose.Position) + 1.5f);
        Span<Vector3> squeezed = stackalloc Vector3[8];
        for (var f = 0; f < 4; f++)
        {
            squeezed[f] = tips[f] with { X = centre + (tips[f].X - centre) / stretch };
            squeezed[4 + f] = nears[f] with { X = centre + (nears[f].X - centre) / stretch };
        }
        tips = squeezed[..4];
        nears = squeezed[4..];
        if (there) last.X = centre + (last.X - centre) / stretch;
        var edge = new Vector3(0, Options.LowStringOnTop ? -1 : 1, 0); // from the strings past the hand's edge
        float cos = MathF.Cos(PalmTilt), sin = MathF.Sin(PalmTilt);
        var forward = -edge * cos - Front * sin; // from the wrist to the fingers: along the strings' plane and away
        var volar = -edge * sin + Front * cos;   // where the palm faces: the player (and the neck beside it)
        var across = new Vector3(Mirror, 0, 0);          // index to pinky: toward the higher frets
        Vector3 straightForward = forward, straightAcross = across;

        // The hand is under its fingers: the pressing ones say where (one sliding on ahead takes the hand along).
        float middleX = 0f, said = 0f;
        for (var f = 0; f < 4; f++)
        {
            var say = 0.2f + 0.8f * presses[f];
            middleX += say * (tips[f].X - Mirror * (f - 1.5f) * HandRig.KnuckleGap * scale);
            said += say;
        }
        middleX /= said;
        var edgeY = StringY(strings - 1, strings, middleX);
        var knuckles = new Vector3(middleX, edgeY, LineZ(middleX, edgeY)) + edge * (KnucklesPast * scale) + Front * (KnucklesNear * scale);
        Vector3 Knuckle(int f, Vector3 middle) =>
            middle + across * ((f - 1.5f) * HandRig.KnuckleGap * scale) - forward * (HandRig.KnuckleBack[f] * scale);
        // A finger lying across many strings (a full barre) sets the hand, as in a barre chord: its knuckle is at its
        // fret, straight past the neck's edge, and the whole hand turns toward the other pressing fingers' frets, so
        // that they go there side by side, curled, and none has to lean from its knuckle by itself.
        Span<float> over = stackalloc float[4];
        over.Clear();
        int barring = -1;
        var whole = 0f;
        for (var f = 0; f < 4; f++)
        {
            var w = Lying(nears[f] - tips[f]) * WholeFinger(nears[f] - tips[f], HandRig.Fingers[HandRig.Index + f], scale) * presses[f];
            if (w > whole) (whole, barring) = (w, f);
        }
        if (barring >= 0)
        {
            ref readonly var bar = ref HandRig.Fingers[HandRig.Index + barring];
            Vector3 forward0 = forward, across0 = across;
            var yaw = 0f;
            for (var pass = 0; pass < 3; pass++)
            {
                var lain = BarrePoint(tips[barring], nears[barring], (bar.Distal + bar.Middle) * scale);
                knuckles.X += whole * (lain.X - Knuckle(barring, knuckles).X);
                float lean = 0, say = 0;
                for (var g = 0; g < 4; g++)
                {
                    if (g == barring || presses[g] <= 0.01f) continue;
                    var to = tips[g] - Knuckle(g, knuckles);
                    var ahead = MathF.Max(Vector3.Dot(to, forward), 0.25f * HandRig.Fingers[HandRig.Index + g].Length * scale);
                    lean += presses[g] * MathF.Atan2(Vector3.Dot(to, across), ahead);
                    say += presses[g];
                }
                if (say <= 0.01f) break;
                yaw = Math.Clamp(yaw + lean / say, -HandTurn, HandTurn);
                var turn = yaw * whole * MathF.Min(1, say);
                forward = forward0 * MathF.Cos(turn) + across0 * MathF.Sin(turn);
                across = across0 * MathF.Cos(turn) - forward0 * MathF.Sin(turn);
            }
            var set = BarrePoint(tips[barring], nears[barring], (bar.Distal + bar.Middle) * scale);
            knuckles.X += whole * (set.X - Knuckle(barring, knuckles).X);
        }
        // No finger out of reach: the hand comes further around the neck for the furthest fingertip (the others curl more).
        var excess = 0f;
        const int reaching = 4;
        for (var f = 0; f < reaching; f++)
            excess = MathF.Max(excess, Vector3.Distance(Knuckle(f, knuckles), tips[f]) - HandRig.Fingers[HandRig.Index + f].Length * scale * 0.9f);
        // Nor closer than a curled finger gets: then the hand drops away from the edge.
        var cramped = 0f;
        for (var f = 0; f < 4; f++)
            cramped = MathF.Max(cramped, presses[f] * (HandRig.Fingers[HandRig.Index + f].Length * scale * float.Lerp(0.6f, BarreCurl, whole) - Vector3.Distance(Knuckle(f, knuckles), tips[f])));
        knuckles += edge * (excess > 0 ? -excess * 1.2f : MathF.Max(cramped, 0));
        // A finger lying across strings is nearly straight: its end joint hardly bends backward (the index's and the
        // little finger's a little, the others' less). The hand drops back from the edge until it is. (Its last bone
        // lies along the strings from the tip, the other two run on to the knuckle: across many strings the whole
        // finger lies, its knuckle a finger's length from its tip. The bones keep their lengths.)
        for (var pass = 0; pass < 2; pass++)
        {
            var back = 0f;
            for (var f = 0; f < 4; f++)
            {
                var flat = nears[f] - tips[f];
                if (flat.LengthSquared() <= 1e-6f) continue;
                ref readonly var bones = ref HandRig.Fingers[HandRig.Index + f];
                var end = BarrePoint(tips[f], nears[f], bones.Distal * scale - over[f]);
                var straight = (bones.Proximal + bones.Middle) * scale * (f is 0 or 3 ? 0.95f : 0.985f);
                // (Lying across many strings, its middle bone lies on them too: only the first runs on to the knuckle.)
                var first = bones.Proximal * scale * 0.97f - Vector3.Distance(Knuckle(f, knuckles), BarrePoint(tips[f], nears[f], (bones.Distal + bones.Middle) * scale - over[f]));
                var need = Lying(flat) * float.Lerp(straight - Vector3.Distance(Knuckle(f, knuckles), end), first, WholeFinger(flat, bones, scale));
                // A full barre's finger goes on past the last string instead, its tip beyond the neck's far edge: the
                // hand stays close under the neck, where the other fingers come down on their strings curled.
                var further = Math.Clamp(need, 0, bones.Distal * scale * BarrePast * WholeFinger(flat, bones, scale) - over[f]);
                over[f] += further;
                back = MathF.Max(back, need - further);
            }
            if (back <= 0) break;
            knuckles += edge * back;
        }
        // Whatever the hand gave way to above: a pressing finger reaches its string (one that ends beside it teaches the
        // wrong thing). The hand comes back toward the strings as far as its shortest-reaching finger needs; a barre
        // then bends a little instead of lying dead straight.
        for (var round = 0; round < 2; round++)
        {
            int short_ = -1, tight = -1;
            var left = 0f;
            for (var pass = 0; pass < 4; pass++)
            {
                var beyond = 0f;
                short_ = -1;
                for (var f = 0; f < reaching; f++)
                {
                    var b = presses[f] * (f == barring ? 1 - whole : 1) * (Vector3.Distance(Knuckle(f, knuckles), tips[f]) - HandRig.Fingers[HandRig.Index + f].Length * scale * 0.96f);
                    if (b > beyond) (beyond, short_) = (b, f);
                }
                left = beyond;
                if (beyond <= 0) break;
                // (Not so far that another pressing finger has its tip on top of its knuckle.)
                var room = float.MaxValue;
                tight = -1;
                for (var f = 0; f < reaching; f++)
                {
                    if (presses[f] <= 0.01f) continue;
                    var r = Vector3.Distance(Knuckle(f, knuckles), tips[f]) - HandRig.Fingers[HandRig.Index + f].Length * scale * BarreCurl;
                    if (r < room) (room, tight) = (r, f);
                }
                if (room <= 0) break;
                knuckles -= edge * MathF.Min(beyond * 1.3f, room);
            }
            // One finger still short of its string while another is as curled as fingers get (the little finger on a
            // low string, the middle one on a high one): the hand turns, the short finger's knuckle toward the strings.
            if (round > 0 || left <= 0 || short_ < 0 || tight < 0 || tight == short_) break;
            var arm = (short_ - tight) * HandRig.KnuckleGap * scale;
            var turn = -Math.Clamp(1.3f * left / arm, -HandTurn, HandTurn);
            (forward, across) = (forward * MathF.Cos(turn) + across * MathF.Sin(turn), across * MathF.Cos(turn) - forward * MathF.Sin(turn));
        }
        // The palm follows where its fingers want it, smoothly.
        // (Never further behind than its pressing fingers reach: in a slide the hand goes with them.)
        // So does its turn (a barre letting go would else swing the hand back within a frame).
        var turned = MathF.Atan2(-Vector3.Dot(across, straightForward), Vector3.Dot(across, straightAcross));
        if (there) turned = float.Lerp(_frettingTurn, turned, _handFollow);
        _frettingTurn = turned;
        forward = straightForward * MathF.Cos(turned) + straightAcross * MathF.Sin(turned);
        across = straightAcross * MathF.Cos(turned) - straightForward * MathF.Sin(turned);
        if (there)
        {
            var lag = Vector3.Lerp(last, knuckles, _handFollow) - knuckles;
            var pressing = 0f;
            for (var f = 0; f < 4; f++) pressing = MathF.Max(pressing, presses[f]);
            var most = float.Lerp(float.MaxValue / 4, PalmBehind * scale, pressing);
            if (lag.Length() > most) lag *= most / lag.Length();
            knuckles += lag;
        }
        last = knuckles with { X = centre + (knuckles.X - centre) * stretch };
        there = true;
        (HandKnuckles, HandAcross) = (last, Vector3.Normalize(across with { X = across.X * stretch }));
        var wrist = knuckles - forward * (HandRig.PalmLength * scale) + volar * (4 * scale);
        var palm = HandRig.PalmRadius * scale;
        for (var f = 0; f < 4; f++)
        {
            ref readonly var bones = ref HandRig.Fingers[HandRig.Index + f];
            var radius = bones.Radius * scale;
            var knuckle = Knuckle(f, knuckles);
            var flat = nears[f] - tips[f];
            // Bent as a real finger bends where that gets it to its string; a pressing finger that would end
            // beside its string is put on it anyway (the knuckle gives): by as much as it presses.
            var tip = over[f] > 0 ? BarrePoint(tips[f], nears[f], -over[f]) : tips[f];
            if (!HandRig.Flex(knuckle, forward, volar, across, tip, bones, scale, joints) && presses[f] > 0)
            {
                if (presses[f] > 0.9f) HandStrain = MathF.Max(HandStrain, Vector3.Distance(joints[3], tip) / (bones.Length * scale));
                HandRig.Reach(knuckle, tip, -volar, bones, scale, reached);
                var by = (float)Easing.Smooth(presses[f]);
                for (var j = 0; j < HandRig.Joints; j++) joints[j] = Vector3.Lerp(joints[j], reached[j], by);
            }
            var lying = Lying(flat);
            if (lying > 0)
            {
                // A barre: the last bone flat on the strings from the tip toward the last string covered; the two
                // bones before it reach its joint from the knuckle, bulging away from the palm (nearly straight
                // when the hand has dropped back for it: the whole finger then lies across the strings). (By as much as
                // the finger lies: it rolls flat, it doesn't switch.)
                var end = BarrePoint(tips[f], nears[f], bones.Distal * scale - over[f]);
                float a = bones.Proximal * scale, b = bones.Middle * scale;
                var to = end - knuckle;
                var d = Math.Clamp(to.Length(), MathF.Abs(a - b) + 1e-4f, a + b - 1e-4f);
                var e = Vector3.Normalize(to);
                var side = -volar - Vector3.Dot(-volar, e) * e;
                side = side.LengthSquared() > 1e-8f ? Vector3.Normalize(side) : across;
                var cosA = (a * a + d * d - b * b) / (2 * a * d);
                var arched = knuckle + e * (a * cosA) + side * (a * MathF.Sqrt(MathF.Max(0, 1 - cosA * cosA)));
                // Across many strings the middle bone lies on them as well, along the fret and the board's curve.
                var lain = BarrePoint(tips[f], nears[f], (bones.Distal + bones.Middle) * scale - over[f]);
                joints[1] = Vector3.Lerp(joints[1], Vector3.Lerp(arched, lain, WholeFinger(flat, bones, scale)), lying);
                joints[2] = Vector3.Lerp(joints[2], end, lying);
                joints[3] = tip;
            }
            AddFinger(hand, joints, radius, 1, KnuckleOpacity, -volar);
        }
        // The palm, one piece: thick bars across the hand from the knuckles' row down to the wrist, melting together.
        var behind = volar * (HandRig.Fingers[HandRig.Index].Radius * scale * 0.3f);
        for (var row = 0; row < 5; row++)
        {
            var u = row / 4f;
            Vector3 At(int f) => Vector3.Lerp(Knuckle(f, knuckles), wrist + across * ((f - 1.5f) * HandRig.KnuckleGap * scale * 0.75f) + forward * (HandRig.KnuckleBack[f] * scale * (1 - u)), u) - behind;
            hand.Add(At(0), palm * float.Lerp(1.15f, 1.4f, u), At(3), palm * float.Lerp(1.05f, 1.35f, u), PalmOpacity, PalmOpacity);
        }
        hand.Add(Knuckle(0, knuckles) - behind, palm, wrist - across * (1.5f * HandRig.KnuckleGap * scale * 0.75f), palm * 1.2f, PalmOpacity, PalmOpacity);
        hand.Add(Knuckle(3, knuckles) - behind, palm * 0.9f, wrist + across * (1.5f * HandRig.KnuckleGap * scale * 0.75f), palm * 1.2f, PalmOpacity, PalmOpacity);

        // The thumb, from the index's side of the wrist, its nail toward the player. It lies on the neck's back, well
        // to the nut's side of the index (so the two don't lie over each other in the picture).
        ref readonly var thumb = ref HandRig.Fingers[HandRig.Thumb];
        var thumbRadius = thumb.Radius * scale;
        var thumbBase = wrist - across * (20 * scale) + forward * (6 * scale) + volar * (6 * scale);
        var thumbHome = wrist - across * (40 * scale) + forward * (44 * scale) + volar * (12 * scale);
        var restY = edgeY - edge.Y * ((strings - 1) * GapAt(middleX) * 0.5f);
        var rest = new Vector3(tips[0].X - Mirror * (26 * scale), restY, LineZ(middleX, restY) + _face * (NeckBack * scale + thumbRadius));
        HandRig.Oppose(thumbBase, thumbHome, rest, Front - across * 0.6f, thumb, scale, joints);
        AddThumb(hand, joints, thumbRadius, palm, Vector3.Lerp(Knuckle(0, knuckles) - behind, wrist, 0.3f), Front);
        // The arm, fading out.
        hand.Add(wrist, palm * 2f, wrist - forward * (50 * scale) + volar * (10 * scale), palm * 2.1f, PalmOpacity, 0);
        hand.StretchX(centre, stretch);
    }

    /// <summary>How much a finger lying across <paramref name="strings"/> more strings than its tip's is a full barre.</summary>
    private static float FullBarre(float strings) => (float)Easing.Smooth((strings - 2) / 2);

    /// <summary>A full barre: how far the hand turns toward the other fingers' frets at most (radians), how far past the
    /// last string the barring finger's tip goes (in its last bone's lengths), and how close to their knuckles the
    /// other fingers' tips then come (in finger lengths; 0.6 without a barre).</summary>
    private const float HandTurn = 0.4f, BarrePast = 1.3f, BarreCurl = 0.42f;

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
    private static float WholeFinger(Vector3 flat, in FingerBones bones, float scale) =>
        (float)Easing.Smooth((flat.Length() - bones.Distal * scale) / (bones.Middle * scale));

    /// <summary>How much a finger lies across strings (0: on its tip, 1: flat), from how far its tip is from the last string it covers.</summary>
    private static float Lying(Vector3 flat) => (float)Easing.Smooth(flat.Length() / (StringGap * 0.8f));

    /// <summary>How opaque the fretting hand still is at its knuckles (its fingertips: fully).</summary>
    private const float KnuckleOpacity = 0.85f;
    /// <summary>The palm is nearly solid (times the hand's own faintness), so that one sees where the hand is under the neck.</summary>
    private const float PalmOpacity = 2.5f;

    /// <summary>
    /// A thumb: its first bone is inside the hand (the ball of the thumb, as thick as the palm and one piece with it,
    /// webbed to the index's side at <paramref name="web"/>); only the two bones after it are a finger, short and
    /// thick, with one joint between them and a nail facing <paramref name="nail"/>.
    /// </summary>
    internal static void AddThumb(BodyBatch hand, ReadOnlySpan<Vector3> joints, float radius, float palm, Vector3 web, Vector3 nail)
    {
        hand.Add(joints[0], palm * 1.35f, joints[1], radius * 1.35f, PalmOpacity, PalmOpacity);
        hand.Add(joints[1], radius * 1.2f, web, palm, PalmOpacity, PalmOpacity);
        hand.Add(Vector3.Lerp(joints[0], joints[1], 0.5f), palm * 1.2f, web, palm, PalmOpacity, PalmOpacity);
        var bone = Vector3.Normalize(joints[3] - joints[2]);
        var side = nail - Vector3.Dot(nail, bone) * bone;
        nail = side.LengthSquared() > 1e-6f ? Vector3.Normalize(side) : default;
        hand.Add(joints[1], radius * 1.15f, joints[2], radius, PalmOpacity, 1, creaseB: true);
        hand.Add(joints[2], radius, joints[3], radius * 0.86f, 1, 1, creaseA: true, nail: nail);
    }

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

    /// <summary>A finger's three bones, thinner toward the tip, with creases at its joints and a nail facing <paramref name="nail"/>.</summary>
    internal static void AddFinger(BodyBatch hand, ReadOnlySpan<Vector3> joints, float radius, float tip = 1, float knuckle = 1, Vector3 nail = default)
    {
        if (nail != default)
        {
            // The nail lies on the last bone's back: the given side, squared to the bone.
            var bone = Vector3.Normalize(joints[3] - joints[2]);
            var side = nail - Vector3.Dot(nail, bone) * bone;
            nail = side.LengthSquared() > 1e-6f ? Vector3.Normalize(side) : default;
        }
        float middle = float.Lerp(knuckle, tip, 0.5f), end = float.Lerp(knuckle, tip, 0.8f);
        hand.Add(joints[0], radius, joints[1], radius * 0.92f, knuckle, middle, creaseA: true, creaseB: true);
        hand.Add(joints[1], radius * 0.92f, joints[2], radius * 0.84f, middle, end, creaseA: true, creaseB: true);
        hand.Add(joints[2], radius * 0.84f, joints[3], radius * 0.74f, end, tip, creaseA: true, nail: nail);
    }

    /// <summary>The picking hand is drawn smaller than the fretting hand: it is a sign at the picture's edge, not on its frets.</summary>
    private const float PickingScale = HandScale * 0.7f;

    /// <summary>How far into the picture the picking hand comes for a palm mute (world units along the neck), and how
    /// far off the strings the pick is while the hand rests between strokes.</summary>
    private const float MuteIn = 1.4f, PickRest = 0.12f;
    /// <summary>How far the hand rolls with a stroke at a full strum's speed (radians), and how far the wrist turns at most.</summary>
    private const float StrokeRoll = 0.35f, WristTurn = 0.6f;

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
    private Vector3 DrawPickingHand(Vector3 bass, in PickPose pose, float wristBehind, float mute, float scrape)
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
        var wristX = ((-42 - HandRig.PalmLength) * forward.X + 34 * back.X + 36 * across.X) * scale; // the wrist from the grip
        var pivot = MathF.Abs(wristX) > 1e-3f ? Math.Clamp(wristBehind / (_face * wristX), -WristTurn, WristTurn) : 0;
        Turn(Quaternion.CreateFromAxisAngle(Front, pivot) * Quaternion.CreateFromAxisAngle(forward, pose.Swing * StrokeRoll), 1);

        // A palm mute: the hand turns down about the grip, toward the bridge, until its heel lies on the strings.
        var grip = _pick + off * (0.36f * unit);
        Vector3 Heel(Vector3 f, Vector3 b, Vector3 a) =>
            grip + ((-42 - HandRig.PalmLength * 0.55f) * f + (34 - HandRig.PalmRadius * 1.1f) * b + 40 * a) * scale;
        if (mute > 0.01f)
        {
            var axis = Vector3.Normalize(Vector3.Cross(away, toBridge));
            float Above(float angle)
            {
                var q = Quaternion.CreateFromAxisAngle(axis, angle);
                var h = Heel(Vector3.Transform(forward, q), Vector3.Transform(back, q), Vector3.Transform(across, q));
                // (Into the strings, as far as it pushes them in.)
                return Vector3.Dot(h - new Vector3(h.X, h.Y, LineZ(h.X, h.Y)), away) + HeelShift * NeckGeometry.CrownDepth(_strings / 2, _strings, Mirror * h.X) * mute;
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
            grip = _pick + off * (0.36f * unit);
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
        DrawPick(off, toBridge, scale);

        var hand = _pickFrame;
        var first = At(-42, 34, 6); // the index's knuckle
        var wrist = first + across * (30 * scale) - forward * (HandRig.PalmLength * scale);
        var palm = hand.Palm = HandRig.PalmRadius * scale;
        hand.KnuckleOpacity = 1;
        // Curled closer for a palm mute, looser while the hand rests.
        var curl = 0.25f * mute - 0.2f * pose.Rest;
        for (var f = 0; f < 4; f++)
        {
            ref readonly var bones = ref HandRig.Fingers[HandRig.Index + f];
            var radius = hand.Radius[f] = bones.Radius * scale;
            var knuckle = first + across * (f * HandRig.KnuckleGap * scale) - forward * ((HandRig.KnuckleBack[f] - HandRig.KnuckleBack[0]) * scale);
            if (f == 0)
                // Curled, its last bone under the pick on the high strings' side.
                HandRig.Flex(knuckle, forward, -back, across, At(3, -4, 6), bones, scale, hand.Finger(f));
            else
                // The other fingers curl loosely into the palm, each a little more than the one before.
                HandRig.Curl(knuckle, forward, -back, bones, scale, 1.0f + 0.08f * f + curl, 1.6f + curl, 1.1f + curl, hand.Finger(f));
            hand.Nail[f] = back;
            hand.Root[f] = wrist + across * ((f - 1.5f) * HandRig.KnuckleGap * scale * 0.6f);
            hand.Base[f] = knuckle - back * (radius * 0.3f);
        }
        // The heel of the hand, on the little finger's side (it lies on the strings for a palm mute).
        var heel = Heel(forward, back, across);
        (hand.HeelFrom, hand.HeelTo) = (wrist + across * (6 * scale), heel + back * (palm * 0.9f));
        // The thumb, nearly straight, flat over the pick from the low strings' side; its nail on its back, away from the pick.
        ref readonly var thumb = ref HandRig.Fingers[HandRig.Thumb];
        hand.ThumbRadius = thumb.Radius * scale;
        HandRig.Oppose(At(-104, 16, -4), At(-56, 8, -16), At(4, 1, -6), back, thumb, scale, hand.Thumb);
        (hand.Web, hand.ThumbNail) = (Vector3.Lerp(first, wrist, 0.3f), Vector3.Normalize(bass + back));
        // The arm, fading out.
        (hand.Wrist, hand.ArmEnd) = (wrist, wrist - forward * (70 * scale));
        return heel;
    }
}
