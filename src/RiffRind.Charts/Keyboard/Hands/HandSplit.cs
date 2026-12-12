using RiffRind.Music.Keyboard;
using RiffRind.Songs;
using RiffRind.Songs.Keyboard;

namespace RiffRind.Charts.Keyboard.Hands;

/// <summary>
/// Which hand plays each note of a part that doesn't say (a one-track MIDI file, a guitar's part played on keys):
/// at every moment the notes struck together are divided at some key, the lower ones the left hand's. The division
/// is chosen over the whole part (a path over the moments) so that each hand takes no more than it spans, stays
/// where it was, and a line stays in the hand that plays it; hands don't cross. What the part does say is kept.
/// [EST] throughout: docs/keyboard-hands.md, section 4.
/// </summary>
internal static class HandSplit
{
    /// <summary>Where each hand is with nothing to play: an octave below and above middle C.</summary>
    private const double LeftHome = 48, RightHome = 72;
    /// <summary>Per semitone a hand takes more than it spans; per note more than its five fingers.</summary>
    private const double Unreachable = 20, TooMany = 50;
    /// <summary>Per semitone a hand's middle moves further than <see cref="InPlace"/> from where it was, less the
    /// longer it has had (<see cref="Settle"/> seconds halve it).</summary>
    private const double Move = 1, InPlace = 4, Settle = 1;
    /// <summary>A hand coming in that hasn't played for <see cref="Away"/> seconds; a line changing hands; per
    /// semitone a hand reaches past where the other one is; per semitone from home.</summary>
    private const double Enter = 6, Away = 2, Switch = 14, Cross = 3, Home = 0.05;

    private struct Memory
    {
        public double LeftAt, RightAt, LeftTime, RightTime, LeftUntil, RightUntil;
        public int LeftLow, LeftHigh, RightLow, RightHigh;
        public bool LeftLast, RightLast;
    }

    /// <summary>The hand of every sound: the <paramref name="written"/> one where there is one, the plan's for the
    /// rest; <see cref="KeyHand.None"/> only for a sound no key plays.</summary>
    public static KeyHand[] Of(PartNote[] sounds, KeyHand[] written, KeyReach reach)
    {
        var hands = (KeyHand[])written.Clone();
        var moments = Moments(sounds);
        if (moments.Count == 0) return hands;
        var widest = reach.Widest;
        // Per moment and division (the first k of its keys to the left hand): the cheapest way there.
        var cost = new double[moments.Count][];
        var from = new int[moments.Count][];
        var memory = new Memory[moments.Count][];
        var start = new Memory { LeftAt = LeftHome, RightAt = RightHome, LeftTime = double.NegativeInfinity, RightTime = double.NegativeInfinity, LeftUntil = double.NegativeInfinity, RightUntil = double.NegativeInfinity };
        for (var m = 0; m < moments.Count; m++)
        {
            var notes = moments[m];
            var n = notes.Length;
            (cost[m], from[m], memory[m]) = (new double[n + 1], new int[n + 1], new Memory[n + 1]);
            var time = sounds[notes[0]].Time;
            for (var k = 0; k <= n; k++)
            {
                cost[m][k] = double.PositiveInfinity;
                if (!Allowed(notes, k, written)) continue;
                var prior = m == 0 ? 1 : cost[m - 1].Length;
                for (var p = 0; p < prior; p++)
                {
                    var before = m == 0 ? 0 : cost[m - 1][p];
                    if (double.IsPositiveInfinity(before)) continue;
                    var was = m == 0 ? start : memory[m - 1][p];
                    var now = was;
                    var c = before + Hand(sounds, notes, 0, k, time, left: true, ref now, was, widest) + Hand(sounds, notes, k, n, time, left: false, ref now, was, widest);
                    (now.LeftLast, now.RightLast) = (k > 0, k < n);
                    if (c < cost[m][k]) (cost[m][k], from[m][k], memory[m][k]) = (c, p, now);
                }
            }
            // (What the part writes crosses the hands, or nothing fits: the keys are divided freely.)
            if (cost[m].All(double.IsPositiveInfinity))
                for (var k = 0; k <= n; k++) (cost[m][k], from[m][k], memory[m][k]) = (k == n / 2 ? (m == 0 ? 0 : cost[m - 1].Min()) : double.PositiveInfinity, m == 0 ? 0 : Array.IndexOf(cost[m - 1], cost[m - 1].Min()), m == 0 ? start : memory[m - 1][Array.IndexOf(cost[m - 1], cost[m - 1].Min())]);
        }
        var at = Array.IndexOf(cost[^1], cost[^1].Min());
        for (var m = moments.Count - 1; m >= 0; m--)
        {
            for (var i = 0; i < moments[m].Length; i++)
                if (hands[moments[m][i]] == KeyHand.None) hands[moments[m][i]] = i < at ? KeyHand.Left : KeyHand.Right;
            at = from[m][at];
        }
        // A note that continues another is its hand's.
        for (var i = 0; i < sounds.Length; i++)
            if (sounds[i].TiedFrom >= 0 && hands[i] == KeyHand.None) hands[i] = hands[sounds[i].TiedFrom];
        return hands;
    }

    /// <summary>The key a sound is struck on; null: none (no pitch, ignored, or the continuation of another note).</summary>
    public static int? KeyOf(in PartNote sound) =>
        sound.Is(NoteTraits.Ignored) || sound.TiedFrom >= 0 ? null : (sound.Attack ?? sound.Pitch) is >= 0 and < 128 and var key ? key : null;

    /// <summary>The sounds struck together, moment by moment, each from its lowest key up.</summary>
    private static List<int[]> Moments(PartNote[] sounds)
    {
        var moments = new List<int[]>();
        var now = new List<int>();
        for (var i = 0; i < sounds.Length; i++)
        {
            if (KeyOf(sounds[i]) is null) continue;
            if (now.Count > 0 && sounds[i].Time - sounds[now[0]].Time > Chart.Together) Close();
            now.Add(i);
        }
        Close();
        return moments;

        void Close()
        {
            if (now.Count == 0) return;
            moments.Add([.. now.OrderBy(i => KeyOf(sounds[i])).ThenBy(i => i)]);
            now.Clear();
        }
    }

    /// <summary>Whether dividing a moment's keys at <paramref name="k"/> agrees with the hands the part writes.</summary>
    private static bool Allowed(int[] notes, int k, KeyHand[] written)
    {
        for (var i = 0; i < notes.Length; i++)
            if (written[notes[i]] != KeyHand.None && (written[notes[i]] == KeyHand.Left) != (i < k)) return false;
        return true;
    }

    /// <summary>What it costs a hand to take the keys <paramref name="first"/>..<paramref name="end"/> of a moment,
    /// and where that leaves it.</summary>
    private static double Hand(PartNote[] sounds, int[] notes, int first, int end, double time, bool left, ref Memory now, in Memory was, double widest)
    {
        if (end <= first) return 0;
        int low = KeyOf(sounds[notes[first]])!.Value, high = KeyOf(sounds[notes[end - 1]])!.Value;
        var until = 0.0;
        for (var i = first; i < end; i++) until = Math.Max(until, sounds[notes[i]].End);
        var (at, wasAt, wasTime, wasUntil, wasLow, wasHigh, wasLast, otherAt, otherTime, otherLast) = left
            ? ((low + high) / 2.0, was.LeftAt, was.LeftTime, was.LeftUntil, was.LeftLow, was.LeftHigh, was.LeftLast, was.RightAt, was.RightTime, was.RightLast)
            : ((low + high) / 2.0, was.RightAt, was.RightTime, was.RightUntil, was.RightLow, was.RightHigh, was.RightLast, was.LeftAt, was.LeftTime, was.LeftLast);
        // What it still holds counts into what it spans.
        var (spanLow, spanHigh) = wasUntil > time + Chart.Together ? (Math.Min(low, wasLow), Math.Max(high, wasHigh)) : (low, high);
        var cost = Unreachable * Math.Max(0, spanHigh - spanLow - widest) + TooMany * Math.Max(0, end - first - KeyFinger.Count);
        var free = time - wasTime;
        cost += Move * Math.Max(0, Math.Abs(at - wasAt) - InPlace) / (1 + free / Settle);
        if (free > Away) cost += Enter;
        // (A line changing hands: the moment before was the other hand's alone, and this one is this hand's alone.)
        if (!wasLast && otherLast && end - first == notes.Length && time - otherTime < Away) cost += Switch;
        // Reaching past the other hand, where that one is or just was.
        if (time - otherTime < Away) cost += Cross * Math.Max(0, left ? high - otherAt : otherAt - low);
        cost += Home * Math.Abs(at - (left ? LeftHome : RightHome));
        if (left) (now.LeftAt, now.LeftTime, now.LeftUntil, now.LeftLow, now.LeftHigh) = (at, time, until, low, high);
        else (now.RightAt, now.RightTime, now.RightUntil, now.RightLow, now.RightHigh) = (at, time, until, low, high);
        return cost;
    }
}
