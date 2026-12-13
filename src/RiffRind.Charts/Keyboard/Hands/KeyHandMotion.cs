using System.Diagnostics.CodeAnalysis;
using RiffRind.Charts.Hands;
using RiffRind.Music.Keyboard;
using RiffRind.Songs;
using RiffRind.Songs.Keyboard;

namespace RiffRind.Charts.Keyboard.Hands;

/// <summary>
/// One finger over the keys at a moment. Places are millimetres on a real keyboard (<see cref="KeyLayout"/>):
/// <see cref="Along"/> the keys from where key 0's left edge would be, <see cref="Depth"/> in from the white keys'
/// front edge, <see cref="Rise"/> of the key under it over the white keys' tops (a black key stands up),
/// <see cref="Lift"/> above that key's top.
/// </summary>
[SuppressMessage("Design", "CA1051", Justification = "A pose is plain data, set in place every frame without allocating; its fields are read and set by ref.")]
public struct KeyFingerPose
{
    public float Along, Depth, Rise, Lift;
    /// <summary>How far down it has its key (0: up, 1: at the bottom).</summary>
    public float Press;
    /// <summary>How much it is at a key of its own, playing it or about to (1), or only goes with the hand (0).</summary>
    public float Placed;
    /// <summary>The key it plays or goes to (MIDI); -1: none.</summary>
    public int Key;
}

/// <summary>A hand over the keys at a moment: its five fingers (index 0 the thumb to 4 the little finger) and how
/// much of it is there (it fades out where it has nothing to play for long).</summary>
[SuppressMessage("Design", "CA1051", Justification = "A pose is plain data, set in place every frame without allocating; its fields are read and set by ref.")]
public struct KeyHandPose
{
    public KeyFingerPose Thumb, Index, Middle, Ring, Little;
    public float Presence;
    /// <summary>The middle finger's place along the keys with the hand in a five-finger position where it plays (millimetres).</summary>
    public float Home;
    /// <summary>How far in on the keys the hand plays where it is: its short fingers' line from the white keys' front
    /// edge (millimetres; <see cref="KeyTouch"/>).</summary>
    public float Line;
    /// <summary>Where both hands play in one place they are stacked: 1 for the hand that is over the other, -1 for
    /// the one under it, 0 with room of its own (and everything between as they come together).</summary>
    public float Over;

    /// <summary>Digit 0 (the thumb) to 4.</summary>
    [System.Diagnostics.CodeAnalysis.UnscopedRef]
    public ref KeyFingerPose this[int digit] => ref System.Runtime.CompilerServices.Unsafe.Add(ref Thumb, digit);
}

/// <summary>
/// The hands' motion on a keyboard: from a fingering (<see cref="KeyFingering"/>), where every finger is at any time
/// of the song. A finger is over its key before its note, falls onto it and takes it down with the stroke, holds
/// it as long as the note is written (or until it is needed elsewhere), and goes to its next key calmly when it has
/// the time (<see cref="HandTiming.Move"/>: the one rule for every move of a hand). Fingers with nothing to play
/// stay with the hand, in a five-finger position around where it plays. A function of the time alone; nothing
/// allocates in <see cref="At"/>.
/// </summary>
public sealed class KeyHandMotion
{
    /// <summary>A finger down on a key from <see cref="Start"/>, let go at <see cref="End"/>.</summary>
    private readonly record struct Hold(double Start, double End, int Key, float Along, float Depth, float Rise, int Moment = 0);

    /// <summary>How far above its key a finger waits, and how much higher it lifts on its way to another key
    /// (millimetres). [EST]</summary>
    private const float Hover = 9, Arc = 7;
    /// <summary>A finger comes down onto its key this long before it takes it down (seconds). [EST]</summary>
    private const double Fall = 0.06;
    /// <summary>A key struck again by the same finger is up for at least this long between. [EST]</summary>
    private const double Between = 0.05;
    /// <summary>A hand appears this long before it plays and is gone this long after; a pause shorter than
    /// <see cref="Stays"/> it waits out where it is. [EST]</summary>
    private const double Appears = 1.2, Leaves = 1.5, Stays = 5;
    /// <summary>A resting hand gets out of the other's way in a pause of this long or more (seconds), when the other
    /// plays within this far of where it rests (millimetres: a hand's width and a bit). [EST]</summary>
    private const double Yields = 1.5;
    /// <summary>The longest a finger keeps a note that has no length written (seconds). [EST]</summary>
    private const double Unwritten = 0.6;
    private const float Crowded = 6f * (float)KeyLayout.WhiteMm;
    /// <summary>Two hands whose middle fingers are nearer than <see cref="Apart"/> are in each other's place (side by
    /// side, thumb beside thumb, they are that far apart), wholly one over the other from <see cref="Stacked"/>
    /// (millimetres). Stretches of it less than <see cref="StackGap"/> seconds apart are one, with one hand on top;
    /// how far the hands travel is looked at <see cref="StackAround"/> seconds before and after. [EST]</summary>
    private const float Apart = 4.5f * (float)KeyLayout.WhiteMm, Stacked = 3f * (float)KeyLayout.WhiteMm;
    private const double StackGap = 2, StackAround = 3;
    /// <summary>The hand on top plays this much further in on its keys, the one under it this much nearer their
    /// front (millimetres). [EST]</summary>
    private const float OverDeeper = 14, UnderNearer = 7;
    /// <summary>A finger whose key the hand has to leave is off it this long before the hand's next key is struck. [EST]</summary>
    private const double LetsGoBefore = 0.12;
    /// <summary>How far from its place in a five-finger position a finger plays without the hand moving, and how far
    /// under the hand the thumb does (millimetres). [EST]</summary>
    private const float FingerGives = 0.5f * (float)KeyLayout.WhiteMm, ThumbUnder = 3f * (float)KeyLayout.WhiteMm;
    /// <summary>How far away from the hand the thumb stretches without the hand moving (millimetres): the hand opens
    /// (thumb and index take a sixth). [EST]</summary>
    private const float ThumbOut = 3.5f * (float)KeyLayout.WhiteMm;
    /// <summary>How high over its key a finger waits (<see cref="KeyFingerPose.Lift"/> then): lower, it is coming down.</summary>
    public const float Waits = Hover;

    private readonly Hold[][][] _holds = [new Hold[KeyFinger.Count][], new Hold[KeyFinger.Count][]];
    /// <summary>Per hand: the moments it strikes at, and the hand's home then (<see cref="KeyHandPose.Home"/>).</summary>
    private readonly double[][] _times = new double[2][];
    private readonly float[][] _homes = new float[2][];
    /// <summary>Per hand and moment: the hand's line then, how far in on the keys it plays (<see cref="KeyTouch"/>).</summary>
    private readonly float[][] _lines = new float[2][];
    /// <summary>Per hand and moment: when the hand is free to leave for its next moment's place.</summary>
    private readonly double[][] _leaves = new double[2][];
    /// <summary>Per hand and moment: in the pause after it the other hand plays where this one is, so it gets out of the way.</summary>
    private readonly bool[][] _yields = new bool[2][];
    /// <summary>The stretches in which the hands share a place, and the hand that is over the other there.</summary>
    private (double Start, double End, int Upper)[] _stacks = [];

    /// <summary>How long a finger or a hand takes over <paramref name="millimetres"/> at its quickest: an octave in a
    /// quarter of a second. [EST]</summary>
    public static double Travel(double millimetres) => Math.Clamp(0.05 + 0.0012 * Math.Abs(millimetres), 0.05, 0.45);

    private static int Side(KeyHand hand) => hand == KeyHand.Right ? 1 : 0;
    /// <summary>Where finger <paramref name="finger"/> (1 to 5) is from the middle finger with the hand in a
    /// five-finger position: a white key per finger, the thumb toward the other hand.</summary>
    private static float Offset(KeyHand hand, int finger) => (hand == KeyHand.Right ? 1 : -1) * (finger - KeyFinger.Middle) * (float)KeyLayout.WhiteMm;

    /// <summary>The notes a hand strikes together: when, the furthest its home may be either way for its fingers to
    /// be at their keys (<paramref name="Least"/> to <paramref name="Most"/>), where it would be by itself, and how
    /// many keys; how far in the hand's line may be for them (<paramref name="LineLeast"/> to <paramref name="LineMost"/>).</summary>
    private readonly record struct Moment(double Time, float Least, float Most, float Natural, int Count, float LineLeast, float LineMost);

    public KeyHandMotion(PartNote[] sounds, KeyFingering fingering)
    {
        var strikes = new List<(double Time, float Along)>[2];
        foreach (var hand in new[] { KeyHand.Left, KeyHand.Right })
        {
            var perFinger = new List<Hold>[KeyFinger.Count];
            for (var f = 0; f < perFinger.Length; f++) perFinger[f] = [];
            var moments = new List<Moment>();
            strikes[Side(hand)] = [];
            Collect(sounds, fingering, hand, perFinger, moments, strikes[Side(hand)]);
            var lines = _lines[Side(hand)] = Lines(moments);
            for (var f = 0; f < perFinger.Length; f++)
            {
                for (var h = 0; h < perFinger[f].Count; h++)
                    perFinger[f][h] = perFinger[f][h] with { Depth = (float)KeyTouch.Depth(lines[perFinger[f][h].Moment], KeyLayout.IsBlack(perFinger[f][h].Key), f + 1) };
            }

            LetGoForItsNext(perFinger, moments);
            LetGoForTheHand(perFinger, fingering.Reach, hand);
            for (var f = 0; f < perFinger.Length; f++) _holds[Side(hand)][f] = [.. perFinger[f]];
            _times[Side(hand)] = [.. moments.Select(m => m.Time)];
            _homes[Side(hand)] = Homes(moments);
            _leaves[Side(hand)] = FreeToLeave(moments, perFinger);
        }
        FindYields(strikes);
        FindStacks();
    }

    /// <summary>A hand's notes as each finger's holds (as long as written, ties joined), its moments and its strikes.</summary>
    private static void Collect(PartNote[] sounds, KeyFingering fingering, KeyHand hand, List<Hold>[] perFinger, List<Moment> moments, List<(double Time, float Along)> strikes)
    {
        for (var i = 0; i < sounds.Length; i++)
        {
            if (fingering.Hands[i] != hand || fingering.Fingers[i] == 0 || HandSplit.KeyOf(sounds[i]) is not { } key) continue;
            var finger = fingering.Fingers[i];
            var end = sounds[i].End;
            for (var k = i + 1; k < sounds.Length && sounds[k].Time <= end + Chart.Together; k++)
                if (sounds[k].TiedFrom == i) end = Math.Max(end, sounds[k].End);
            var black = KeyLayout.IsBlack(key);
            var along = (float)(KeyLayout.Along(key) * KeyLayout.WhiteMm);
            var (lineLeast, lineMost) = KeyTouch.Line(black, finger);
            var together = moments.Count > 0 && sounds[i].Time - moments[^1].Time <= Chart.Together;
            // (How far in it plays is the hand's to say, once every moment is known: Lines.)
            perFinger[finger - 1].Add(new Hold(sounds[i].Time, Math.Max(end, sounds[i].Time + HandTiming.Touch), key, along, 0, black ? (float)KeyLayout.BlackRiseMm : 0, together ? moments.Count - 1 : moments.Count));
            // Where the hand is for this finger to be on its key: about its place in a five-finger position; the
            // thumb also from under the hand (it passes under before the hand follows, and the hand goes over it).
            var home = along - Offset(hand, finger);
            var out_ = hand == KeyHand.Right ? 1 : -1;
            var (a, b) = finger == KeyFinger.Thumb ? (home - out_ * ThumbUnder, home + out_ * ThumbOut) : (home - FingerGives, home + FingerGives);
            var (least, most) = (Math.Min(a, b), Math.Max(a, b));
            if (together)
            {
                var was = moments[^1];
                moments[^1] = new Moment(was.Time, Math.Max(was.Least, least), Math.Min(was.Most, most), (was.Natural * was.Count + home) / (was.Count + 1), was.Count + 1,
                    Math.Max(was.LineLeast, (float)lineLeast), Math.Min(was.LineMost, (float)lineMost));
            }
            else
            {
                moments.Add(new Moment(sounds[i].Time, least, most, home, 1, (float)lineLeast, (float)lineMost));
            }

            strikes.Add((sounds[i].Time, along));
        }
    }

    /// <summary>A finger lets go in time for its own next key; a note with no length written is kept for a share of
    /// the time to the hand's next note.</summary>
    private static void LetGoForItsNext(List<Hold>[] perFinger, List<Moment> moments)
    {
        // A note with no length written is kept for a share of the time to the hand's next note (not the
        // finger's own next, which may be minutes away), and no longer than a note rings without the pedal.
        double Rings(double start)
        {
            var next = moments.FindIndex(m => m.Time > start + Chart.Together);
            return Math.Max(HandTiming.Touch, Math.Min(Unwritten, HandTiming.Rings * ((next < 0 ? double.PositiveInfinity : moments[next].Time) - start)));
        }
        for (var f = 0; f < perFinger.Length; f++)
        {
            var holds = perFinger[f];
            if (holds.Count > 0 && holds[^1].End - holds[^1].Start <= HandTiming.Touch + 1e-9) holds[^1] = holds[^1] with { End = holds[^1].Start + Rings(holds[^1].Start) };
            // A finger lets go in time for its next key: for the way there, or to strike the same key again.
            for (var h = 0; h + 1 < holds.Count; h++)
            {
                var next = holds[h + 1];
                var room = next.Key == holds[h].Key ? Between + HandTiming.Strike : Travel(next.Along - holds[h].Along) + HandTiming.Strike + Fall;
                var end = Math.Max(holds[h].Start + HandTiming.Touch, Math.Min(holds[h].End, next.Start - room));
                // (A note with no length written rings on for a share of the time to the finger's next.)
                if (holds[h].End - holds[h].Start <= HandTiming.Touch + 1e-9) end = Math.Min(next.Start - room, holds[h].Start + Rings(holds[h].Start));
                holds[h] = holds[h] with { End = Math.Max(end, holds[h].Start + HandTiming.Touch) };
            }
        }
    }

    /// <summary>A finger lets go, too, when another has to play a key the hand doesn't span from the one it holds:
    /// the hand leaves (the pedal, or nothing, keeps the note).</summary>
    private static void LetGoForTheHand(List<Hold>[] perFinger, KeyReach reach, KeyHand hand)
    {
        // A finger lets go, too, when another has to play a key the hand doesn't span from the one it holds: the
        // hand leaves (the pedal, or nothing, keeps the note).
        for (var f = 0; f < perFinger.Length; f++)
        {
            var holds = perFinger[f];
            for (var h = 0; h < holds.Count; h++)
            {
                var end = holds[h].End;
                for (var g = 0; g < perFinger.Length; g++)
                {
                    if (g == f) continue;
                    var span = reach.Between(f + 1, g + 1);
                    foreach (var other in perFinger[g])
                    {
                        // (Also one struck as the hold ends: the hand can't be on both keys at that moment.)
                        var room = Math.Max(LetsGoBefore, Travel(other.Along - holds[h].Along) + HandTiming.Strike);
                        if (other.Start - room >= end) break;
                        if (other.Start <= holds[h].Start + Chart.Together) continue;
                        if (!span.Practical(KeyReach.Outward(holds[h].Key, other.Key, hand == KeyHand.Right))) { end = other.Start - room; break; }
                    }
                }
                holds[h] = holds[h] with { End = Math.Max(end, holds[h].Start + HandTiming.Touch) };
            }
        }
    }

    /// <summary>Where the hand is at each moment: it stays where it is as long as its fingers get to their keys from there.</summary>
    private static float[] Homes(List<Moment> moments)
    {
        // The hand stays where it is as long as its fingers get to their keys from there.
        var homes = new float[moments.Count];
        for (var m = 0; m < homes.Length; m++)
        {
            var (least, most, natural) = (moments[m].Least, moments[m].Most, moments[m].Natural);
            homes[m] = m == 0 || least > most ? natural : Math.Clamp(homes[m - 1], least, most);
        }
        return homes;
    }

    /// <summary>How quickly the hand's line comes back to the keys' front when nothing holds it in (seconds), and
    /// how long a moment counts for at most. [EST]</summary>
    private const double LineReturns = 2, LineMomentLasts = 2;

    /// <summary>
    /// The hand's line at each moment (<see cref="KeyTouch"/>): as near the keys' front as the moment's keys let it
    /// be, and moving in and out as little and as slowly as that allows. A hand with a black key under its thumb in
    /// a passage stays in for the passage, and plays the white keys between the black ones, instead of going in and
    /// out with every note. One least-squares path within each moment's bounds (the pull to the front against the
    /// speed in and out), found by sweeps.
    /// </summary>
    private static float[] Lines(List<Moment> moments)
    {
        var n = moments.Count;
        var lines = new float[n];
        var pull = new double[n];
        var stiff = new double[Math.Max(0, n - 1)];
        for (var m = 0; m < n; m++)
        {
            lines[m] = Math.Clamp((float)KeyTouch.Front, moments[m].LineLeast, Math.Max(moments[m].LineLeast, moments[m].LineMost));
            var before = m > 0 ? moments[m].Time - moments[m - 1].Time : LineMomentLasts;
            var after = m + 1 < n ? moments[m + 1].Time - moments[m].Time : LineMomentLasts;
            pull[m] = (Math.Min(before, LineMomentLasts) + Math.Min(after, LineMomentLasts)) / 2;
            if (m + 1 < n) stiff[m] = LineReturns * LineReturns / Math.Max(after, Chart.Together);
        }
        for (var sweep = 0; sweep < 2000; sweep++)
        {
            var moved = 0f;
            for (var m = 0; m < n; m++)
            {
                double sum = pull[m] * KeyTouch.Front, weight = pull[m];
                if (m > 0) { sum += stiff[m - 1] * lines[m - 1]; weight += stiff[m - 1]; }
                if (m + 1 < n) { sum += stiff[m] * lines[m + 1]; weight += stiff[m]; }
                var next = Math.Clamp((float)(sum / weight), moments[m].LineLeast, Math.Max(moments[m].LineLeast, moments[m].LineMost));
                moved = MathF.Max(moved, MathF.Abs(next - lines[m]));
                lines[m] = next;
            }
            if (moved < 0.01f) break;
        }
        return lines;
    }

    /// <summary>When the hand is free to leave each moment's place: when the fingers it had down there are up, those
    /// that let go before its next moment (one that holds on through it is a key the hand spans from there).</summary>
    private static double[] FreeToLeave(List<Moment> moments, List<Hold>[] perFinger)
    {
        // The hand leaves a place when the fingers it had down there are up: those that let go before its next
        // moment (one that holds on through it is a key the hand spans from there).
        var leaves = new double[moments.Count];
        for (var m = 0; m < leaves.Length; m++)
        {
            leaves[m] = moments[m].Time + HandTiming.Touch;
            if (m + 1 >= moments.Count) continue;
            foreach (var holds in perFinger)
            {
                foreach (var hold in holds)
                {
                    if (hold.Start > moments[m].Time + Chart.Together) break;
                    if (hold.End < moments[m + 1].Time - HandTiming.Strike) leaves[m] = Math.Max(leaves[m], hold.End);
                }
            }
        }
        return leaves;
    }

    /// <summary>
    /// Where both hands play in one place (<see cref="Apart"/>), one goes over the other, as a pianist's do: for the
    /// whole stretch the hand that came from further away and goes back further (it is the one crossing into the
    /// other's place); the right hand where neither did.
    /// </summary>
    private void FindStacks()
    {
        var stacks = new List<(double Start, double End, int Upper)>();
        int l = 0, r = 0;
        while (l < _times[0].Length || r < _times[1].Length)
        {
            var time = r >= _times[1].Length || (l < _times[0].Length && _times[0][l] <= _times[1][r]) ? _times[0][l++] : _times[1][r++];
            if (Presence(0, time) <= 0 || Presence(1, time) <= 0 || Math.Abs(Home(0, time) - Home(1, time)) >= Apart) continue;
            if (stacks.Count > 0 && time - stacks[^1].End < StackGap) stacks[^1] = stacks[^1] with { End = time };
            else stacks.Add((time, time, 1));
        }
        for (var i = 0; i < stacks.Count; i++)
        {
            var (start, end, _) = stacks[i];
            float Way(int side) => Math.Abs(Home(side, start) - Home(side, start - StackAround)) + Math.Abs(Home(side, end + StackAround) - Home(side, end));
            stacks[i] = (start, end, Way(0) > Way(1) + (float)KeyLayout.WhiteMm ? 0 : 1);
        }
        _stacks = [.. stacks];
    }

    /// <summary>How much <paramref name="side"/>'s hand is over (1) or under (-1) the other at <paramref name="time"/>.</summary>
    private float Over(int side, double time)
    {
        if (_stacks.Length == 0) return 0;
        var close = 1 - (float)Easing.Smooth(Math.Clamp((Math.Abs(Home(0, time) - Home(1, time)) - Stacked) / (Apart - Stacked), 0, 1));
        if (close <= 0) return 0;
        close *= Presence(1 - side, time);
        // (The stretch this is, or the nearest one.)
        var nearest = 0;
        for (var i = 1; i < _stacks.Length && _stacks[i].Start - time < time - _stacks[nearest].End; i++) nearest = i;
        return _stacks[nearest].Upper == side ? close : -close;
    }

    /// <summary>The pauses in which a hand is in the other one's way: longer than <see cref="Yields"/>, the other
    /// hand striking a key within <see cref="Crowded"/> of where this one rests.</summary>
    private void FindYields(List<(double Time, float Along)>[] strikes)
    {
        for (var side = 0; side < 2; side++)
        {
            var (times, homes, others) = (_times[side], _homes[side], strikes[1 - side]);
            var yields = _yields[side] = new bool[times.Length];
            for (var m = 0; m < times.Length; m++)
            {
                var until = m + 1 < times.Length ? times[m + 1] : double.PositiveInfinity;
                if (until - times[m] < Yields) continue;
                foreach (var (time, along) in others)
                {
                    if (time >= until) break;
                    if (time > times[m] && Math.Abs(along - homes[m]) < Crowded) { yields[m] = true; break; }
                }
            }
        }
    }

    /// <summary>Whether <paramref name="hand"/> plays anything in the part.</summary>
    public bool Plays(KeyHand hand) => hand != KeyHand.None && _times[Side(hand)].Length > 0;

    /// <summary>The pose of <paramref name="hand"/> at <paramref name="time"/>.</summary>
    public void At(double time, KeyHand hand, ref KeyHandPose pose)
    {
        var side = Side(hand);
        var times = _times[side];
        if (times.Length == 0) { pose = default; return; }
        var m = Last(times, time);
        var home = Home(side, time);
        pose.Home = home;
        pose.Presence = Presence(side, time);
        var over = pose.Over = Over(side, time);
        var deeper = over > 0 ? over * OverDeeper : over * UnderNearer;
        var line = pose.Line = Line(side, time);
        for (var f = 0; f < KeyFinger.Count; f++)
        {
            Finger(side, _holds[side][f], time, home, Offset(hand, f + 1), (float)KeyTouch.Depth(line, black: false, f + 1), ref pose[f]);
            pose[f].Depth += deeper;
        }
    }

    /// <summary>How much of a hand is there: from a little before it plays to a little after; short pauses it waits out.</summary>
    private float Presence(int side, double time)
    {
        var times = _times[side];
        if (times.Length == 0) return 0;
        var m = Last(times, time);
        var since = m < 0 ? double.PositiveInfinity : time - LastEnd(side, time);
        var until = m + 1 < times.Length ? times[m + 1] - time : double.PositiveInfinity;
        return since + until < Stays && !(m >= 0 && _yields[side][m]) ? 1 : Math.Clamp(Math.Max((float)Easing.Smooth(1 - (since - Leaves / 2) / (Leaves / 2)), (float)Easing.Smooth(1 - (until - Appears / 2) / (Appears / 2))), 0, 1);
    }

    /// <summary>Where the hand is at home: at its last moment's place, moving to the next one's when that comes.</summary>
    private float Home(int side, double time)
    {
        var (times, homes) = (_times[side], _homes[side]);
        var m = Last(times, time);
        if (m < 0) return homes[0];
        if (m + 1 >= times.Length) return homes[m];
        var (from, to) = HandTiming.Move(_leaves[side][m], times[m + 1] - HandTiming.Strike, Travel(homes[m + 1] - homes[m]));
        return float.Lerp(homes[m], homes[m + 1], Ease(time, from, to));
    }

    /// <summary>The hand's line (<see cref="Lines"/>): its last moment's, moving to the next one's with the hand.</summary>
    private float Line(int side, double time)
    {
        var (times, lines) = (_times[side], _lines[side]);
        var m = Last(times, time);
        if (m < 0) return lines[0];
        if (m + 1 >= times.Length) return lines[m];
        var (from, to) = HandTiming.Move(_leaves[side][m], times[m + 1] - HandTiming.Strike, Travel(lines[m + 1] - lines[m]));
        return float.Lerp(lines[m], lines[m + 1], Ease(time, from, to));
    }

    /// <summary>When the hand's fingers were all up last before <paramref name="time"/> (the time itself while one is down).</summary>
    private double LastEnd(int side, double time)
    {
        var last = double.NegativeInfinity;
        for (var f = 0; f < KeyFinger.Count; f++)
        {
            var holds = _holds[side][f];
            var h = Last(holds, time);
            if (h < 0) continue;
            last = Math.Max(last, Math.Min(time, holds[h].End));
        }
        return last;
    }

    /// <summary>
    /// One finger: on its key, on its way between two, or with the hand (<paramref name="offset"/> from its
    /// <paramref name="home"/>). A finger on its key stays on the key wherever the hand goes; off it, it goes with
    /// the hand, and its way from one key to the next is a way within the hand (from where it was in the hand as it
    /// let go to where it is in the hand as it strikes): a finger doesn't set off for a key the hand hasn't gone to.
    /// </summary>
    private void Finger(int side, Hold[] holds, double time, float home, float offset, float homeDepth, ref KeyFingerPose pose)
    {
        pose = new KeyFingerPose { Along = home + offset, Depth = homeDepth, Lift = Hover, Key = -1 };
        if (holds.Length == 0) return;
        var h = Last(holds, time + HandTiming.Strike + Fall);
        var was = h >= 0 ? holds[h] : default;
        // On its key: falling onto it, taking it down, holding it, letting it come up.
        if (h >= 0 && time <= was.End + HandTiming.Touch)
        {
            var fall = Ease(time, was.Start - HandTiming.Strike - Fall, was.Start - HandTiming.Strike);
            var up = Ease(time, was.End, was.End + HandTiming.Touch);
            pose = new KeyFingerPose
            {
                Along = was.Along,
                Depth = was.Depth,
                Rise = was.Rise,
                Key = was.Key,
                Placed = 1,
                Lift = Hover * (1 - fall),
                Press = Ease(time, was.Start - HandTiming.Strike, was.Start) * (1 - up),
            };
            // (It comes from somewhere: the way there ends as it falls, below.)
            if (fall >= 1) return;
        }
        // Between two keys, or between a key and the hand.
        var on = pose;
        var next = h + 1 < holds.Length ? holds[h + 1] : default;
        var coming = h >= 0 && time <= was.End + HandTiming.Touch;
        var (from, to) = coming ? (h > 0 ? holds[h - 1] : default, was) : (was, next);
        var (hasFrom, hasTo) = coming ? (h > 0, true) : (h >= 0, h + 1 < holds.Length);
        var free = hasFrom ? from.End + HandTiming.Touch : double.NegativeInfinity;
        var due = hasTo ? to.Start - HandTiming.Strike - Fall : double.PositiveInfinity;
        // With long to wait it goes back to the hand, and to its key in time.
        var idle = due - free > HandTiming.Idle + HandTiming.Approach;
        // (Places within the hand.)
        float fromAlong = hasFrom ? from.Along - Home(side, free) : offset, fromDepth = hasFrom ? from.Depth : homeDepth, fromRise = hasFrom ? from.Rise : 0;
        float toAlong = hasTo ? to.Along - Home(side, to.Start) : offset, toDepth = hasTo ? to.Depth : homeDepth, toRise = hasTo ? to.Rise : 0;
        float way, placed;
        if (!hasTo)
        {
            (way, placed) = (Ease(time, free, free + HandTiming.Approach), 1 - Ease(time, free, free + HandTiming.Approach));
        }
        else if (!hasFrom || idle)
        {
            // Home in between: away from the key it left, then to the one it goes to.
            var leaving = hasFrom ? Ease(time, free, free + HandTiming.Approach) : 1;
            var arriving = Ease(time, due - HandTiming.Approach, due);
            (fromAlong, fromDepth, fromRise) = (float.Lerp(fromAlong, offset, leaving), float.Lerp(fromDepth, homeDepth, leaving), float.Lerp(fromRise, 0, leaving));
            (way, placed) = (arriving, Math.Max(1 - leaving, arriving));
        }
        else
        {
            var (start, end) = HandTiming.Move(free, due, Travel(toAlong - fromAlong));
            (way, placed) = (Ease(time, start, end), 1);
        }
        pose = new KeyFingerPose
        {
            Along = home + float.Lerp(fromAlong, toAlong, way),
            Depth = float.Lerp(fromDepth, toDepth, way),
            Rise = float.Lerp(fromRise, toRise, way),
            // (Over the keys in an arc, higher the further it goes.)
            Lift = Hover + Arc * MathF.Min(1, MathF.Abs(toAlong - fromAlong) / (2 * (float)KeyLayout.WhiteMm)) * MathF.Sin(MathF.PI * way),
            Placed = placed,
            Key = hasTo && way > 0.5f ? to.Key : hasFrom && way <= 0.5f && !idle ? from.Key : -1,
        };
        // Falling onto its key: from where the way has brought it.
        if (coming)
        {
            var fall = Ease(time, was.Start - HandTiming.Strike - Fall, was.Start - HandTiming.Strike);
            pose.Lift = float.Lerp(pose.Lift, on.Lift, fall);
            (pose.Along, pose.Depth, pose.Rise, pose.Press, pose.Placed, pose.Key) = (float.Lerp(pose.Along, on.Along, fall), float.Lerp(pose.Depth, on.Depth, fall), float.Lerp(pose.Rise, on.Rise, fall), on.Press, 1, on.Key);
        }
    }

    private static float Ease(double time, double from, double to) =>
        to <= from ? (time >= to ? 1 : 0) : (float)Easing.Smooth(Math.Clamp((time - from) / (to - from), 0, 1));

    /// <summary>The last of <paramref name="times"/> at or before <paramref name="time"/>; -1: none.</summary>
    private static int Last(double[] times, double time)
    {
        int lo = 0, hi = times.Length;
        while (lo < hi)
        {
            var mid = (lo + hi) >>> 1;
            if (times[mid] <= time) lo = mid + 1; else hi = mid;
        }
        return lo - 1;
    }

    private static int Last(Hold[] holds, double time)
    {
        int lo = 0, hi = holds.Length;
        while (lo < hi)
        {
            var mid = (lo + hi) >>> 1;
            if (holds[mid].Start <= time) lo = mid + 1; else hi = mid;
        }
        return lo - 1;
    }
}
