using RiffRind.Music.Keyboard;
using RiffRind.Songs;
using RiffRind.Songs.Keyboard;

namespace RiffRind.Charts.Keyboard.Hands;

/// <summary>
/// The fingers of one hand on the keys (docs/keyboard-hands.md, section 4). The hand's notes are taken moment by
/// moment (the notes struck together); each moment has its candidate fingerings (fingers in the keys' order: no
/// crossed fingers within a chord), and the cheapest path through them is the fingering. A step's cost looks at two
/// moments back (a change of position shows over three notes) and at what every finger still holds. The costs are
/// the ergonomic model of Parncutt et al., extended to chords, held and repeated notes, rests and the pedal
/// (<c>KeyFingeringPlanner.Costs.cs</c>). Then figures that come again are fingered alike (<see cref="Figures"/>)
/// and the path is found once more. Written fingers win.
/// </summary>
internal sealed partial class KeyFingeringPlanner
{
    /// <summary>A moment: the hand's notes struck together (indices into the sounds, from the lowest key up).</summary>
    private readonly record struct Moment(double Time, int[] Notes, int[] Keys, double LetGo, bool Pedalled);

    /// <summary>What each finger (1 to 5, at index 0 to 4) struck last and holds until when: the hand's state.</summary>
    private sealed class Held
    {
        public readonly int[] Key = [-1, -1, -1, -1, -1];
        public readonly double[] Until = [0, 0, 0, 0, 0];
        public Held Copy()
        {
            var copy = new Held();
            Key.CopyTo(copy.Key, 0);
            Until.CopyTo(copy.Until, 0);
            return copy;
        }
    }

    private readonly PartNote[] _sounds;
    private readonly KeyReach _reach;
    private readonly bool _right;
    private readonly byte[] _written;
    private readonly PedalSpan[] _pedal;
    private readonly List<Moment> _moments = [];
    /// <summary>Per moment its candidates: a finger per note.</summary>
    private readonly List<byte[][]> _candidates = [];
    private byte[]? _usual;

    private KeyFingeringPlanner(PartNote[] sounds, KeyHand[] hands, KeyHand hand, byte[] written, PedalSpan[] pedal, KeyReach reach)
    {
        (_sounds, _reach, _right, _written, _pedal) = (sounds, reach, hand == KeyHand.Right, written, pedal);
        var now = new List<int>();
        for (var i = 0; i < sounds.Length; i++)
        {
            if (hands[i] != hand || HandSplit.KeyOf(sounds[i]) is null) continue;
            if (now.Count > 0 && sounds[i].Time - sounds[now[0]].Time > Chart.Together) Close(now);
            now.Add(i);
        }
        Close(now);
    }

    private void Close(List<int> now)
    {
        if (now.Count == 0) return;
        // (More notes than fingers: the hand takes the outer ones; the rest keep no finger.)
        int[] notes = [.. now.OrderBy(i => HandSplit.KeyOf(_sounds[i])).ThenBy(i => i).DistinctBy(i => HandSplit.KeyOf(_sounds[i]))];
        if (notes.Length > KeyFinger.Count) notes = [.. notes.Take(2), .. notes.Skip(notes.Length - 3)];
        var time = _sounds[notes[0]].Time;
        _moments.Add(new Moment(time, notes, [.. notes.Select(i => HandSplit.KeyOf(_sounds[i])!.Value)], notes.Max(i => End(i)), false));
        _candidates.Add(Candidates(notes));
        now.Clear();
    }

    /// <summary>When a note is let go: its own end, or the end of the notes that continue it.</summary>
    private double End(int note)
    {
        var end = _sounds[note].End;
        for (var i = note + 1; i < _sounds.Length && _sounds[i].Time <= end + Chart.Together; i++)
            if (_sounds[i].TiedFrom == note) end = Math.Max(end, _sounds[i].End);
        return end;
    }

    /// <summary>Every way of putting fingers on a moment's notes in the keys' order (outward: the thumb on the
    /// innermost), those the part's written fingers allow if any do.</summary>
    private byte[][] Candidates(int[] notes)
    {
        var all = new List<byte[]>();
        var fingers = new byte[notes.Length];
        void Choose(int at, int least)
        {
            if (at == notes.Length) { all.Add(_right ? [.. fingers] : [.. Enumerable.Reverse(fingers)]); return; }
            for (var f = least; f <= KeyFinger.Count - (notes.Length - 1 - at); f++)
            {
                fingers[at] = (byte)f;
                Choose(at + 1, f + 1);
            }
        }
        Choose(0, 1);
        var asWritten = all.Where(c => Enumerable.Range(0, notes.Length).All(i => _written[notes[i]] == 0 || _written[notes[i]] == c[i])).ToArray();
        return asWritten.Length > 0 ? asWritten : [.. all];
    }

    private bool Pedalled(double from, double to)
    {
        foreach (var span in _pedal)
            if (span.Down <= from && span.Up >= to) return true;
        return false;
    }

    /// <summary>
    /// The fingers of <paramref name="hand"/>'s notes into <paramref name="fingers"/> (per sound; 0 stays where a
    /// note is no key's or one too many for a hand).
    /// </summary>
    public static void Plan(PartNote[] sounds, KeyHand[] hands, KeyHand hand, byte[] written, PedalSpan[] pedal, KeyReach reach, byte[] fingers)
    {
        var planner = new KeyFingeringPlanner(sounds, hands, hand, written, pedal, reach);
        if (planner._moments.Count == 0) return;
        var path = planner.Path();
        planner._usual = planner.Figures(path);
        if (planner._usual is not null) path = planner.Path();
        for (var m = 0; m < path.Length; m++)
        {
            var moment = planner._moments[m];
            for (var i = 0; i < moment.Notes.Length; i++) fingers[moment.Notes[i]] = planner._candidates[m][path[m]][i];
        }
        // A note that continues another keeps its finger.
        for (var i = 0; i < sounds.Length; i++)
            if (sounds[i].TiedFrom >= 0 && hands[i] == hand) fingers[i] = fingers[sounds[i].TiedFrom];
    }

    /// <summary>The cheapest candidate per moment.</summary>
    private int[] Path()
    {
        var n = _moments.Count;
        // cost[m][b * K + c]: the cheapest way to moment m with candidate c, the moment before with b.
        var cost = new double[n][];
        var from = new int[n][];
        var held = new Held[n][];
        for (var m = 0; m < n; m++)
        {
            var (ks, kb) = (_candidates[m].Length, m > 0 ? _candidates[m - 1].Length : 1);
            (cost[m], from[m], held[m]) = (new double[kb * ks], new int[kb * ks], new Held[kb * ks]);
            Array.Fill(cost[m], double.PositiveInfinity);
            var moment = _moments[m];
            for (var c = 0; c < ks; c++)
            {
                var own = Own(m, c);
                for (var b = 0; b < kb; b++)
                {
                    if (m == 0) { (cost[m][c], held[m][c]) = (own, After(new Held(), m, c)); continue; }
                    var step = Between(m - 1, b, m, c);
                    var ka = m > 1 ? _candidates[m - 2].Length : 1;
                    for (var a = 0; a < ka; a++)
                    {
                        var before = cost[m - 1][a * kb + b];
                        if (double.IsPositiveInfinity(before)) continue;
                        var was = held[m - 1][a * kb + b];
                        var total = before + own + step + Holding(was, m, c) + (m > 1 ? Over(m - 2, a, m - 1, b, m, c) : 0);
                        if (total < cost[m][b * ks + c]) (cost[m][b * ks + c], from[m][b * ks + c]) = (total, a);
                    }
                    if (!double.IsPositiveInfinity(cost[m][b * ks + c]))
                        held[m][b * ks + c] = After(held[m - 1][from[m][b * ks + c] * kb + b], m, c);
                }
            }
        }
        // Back from the cheapest end.
        var path = new int[n];
        var last = Array.IndexOf(cost[^1], cost[^1].Min());
        var (kEnd, bEnd) = (_candidates[^1].Length, 0);
        (bEnd, path[^1]) = (last / kEnd, last % kEnd);
        for (var m = n - 1; m >= 1; m--)
        {
            var a = from[m][bEnd * _candidates[m].Length + path[m]];
            path[m - 1] = bEnd;
            bEnd = a;
        }
        return path;
    }

    /// <summary>A candidate by itself: its fingers, the keys they are down on together, and whether it is the
    /// figure's usual fingering.</summary>
    private double Own(int m, int c)
    {
        var (moment, fingers) = (_moments[m], _candidates[m][c]);
        var cost = 0.0;
        for (var i = 0; i < fingers.Length; i++)
        {
            cost += Alone(fingers[i], moment.Keys[i], fingers.Length > 1);
            if (_usual is not null && _usual[moment.Notes[i]] is not 0 and var usual && usual != fingers[i]) cost += Unlike;
            for (var j = i + 1; j < fingers.Length; j++)
            {
                var (f, g) = fingers[i] < fingers[j] ? (i, j) : (j, i);
                cost += Together(fingers[f], fingers[g], KeyReach.Outward(moment.Keys[f], moment.Keys[g], _right));
            }
        }
        return cost;
    }

    /// <summary>From one moment's candidate to the next's: every note to every note, on average.</summary>
    private double Between(int m0, int b, int m1, int c)
    {
        var (before, after) = (_moments[m0], _moments[m1]);
        var (fb, fc) = (_candidates[m0][b], _candidates[m1][c]);
        var since = after.Time - before.Time;
        // (How bound they are: from letting go to striking. With the pedal down the hand may let go at once.)
        var gap = Pedalled(before.Time, after.Time) ? since - 0.05 : Math.Max(0, after.Time - before.LetGo);
        var tight = gap <= Bound ? 1 : Math.Max(Loose, 1 - (1 - Loose) * (gap - Bound) / (Free - Bound));
        var line = fb.Length == 1 && fc.Length == 1;
        var sum = 0.0;
        for (var i = 0; i < fb.Length; i++)
            for (var j = 0; j < fc.Length; j++) sum += Step(fb[i], before.Keys[i], fc[j], after.Keys[j], tight, since, line);
        return sum / (fb.Length * fc.Length) * (line ? 1 : fb.Length > 1 && fc.Length > 1 ? ChordToChord : ToOrFromChord);
    }

    /// <summary>Three single notes in a row.</summary>
    private double Over(int m0, int a, int m1, int b, int m2, int c)
    {
        if (_moments[m0].Keys.Length != 1 || _moments[m1].Keys.Length != 1 || _moments[m2].Keys.Length != 1) return 0;
        // (Not over a rest: the hand has moved by then anyway.)
        if (_moments[m2].Time - _moments[m1].LetGo > Free || _moments[m1].Time - _moments[m0].LetGo > Free) return 0;
        return Three(_candidates[m0][a][0], _moments[m0].Keys[0], _candidates[m1][b][0], _moments[m1].Keys[0], _candidates[m2][c][0], _moments[m2].Keys[0]);
    }

    /// <summary>A candidate against what the fingers still hold from before: a finger that has to leave its key, and
    /// the new keys together with the held ones.</summary>
    private double Holding(Held was, int m, int c)
    {
        var (moment, fingers) = (_moments[m], _candidates[m][c]);
        var cost = 0.0;
        for (var h = 0; h < KeyFinger.Count; h++)
        {
            if (was.Key[h] < 0 || was.Until[h] <= moment.Time + Chart.Together) continue;
            var again = Array.IndexOf(fingers, (byte)(h + 1));
            if (again >= 0)
            {
                if (moment.Keys[again] != was.Key[h]) cost += Pedalled(moment.Time - 0.05, moment.Time) ? BreakHoldPedalled : BreakHold;
                continue;
            }
            for (var i = 0; i < fingers.Length; i++)
            {
                if (moment.Keys[i] == was.Key[h]) { cost += BreakHoldPedalled; continue; } // the held key struck again by another finger
                var (f, kf, g, kg) = h + 1 < fingers[i] ? (h + 1, was.Key[h], (int)fingers[i], moment.Keys[i]) : (fingers[i], moment.Keys[i], h + 1, was.Key[h]);
                cost += Together(f, g, KeyReach.Outward(kf, kg, _right));
            }
        }
        return cost;
    }

    private Held After(Held was, int m, int c)
    {
        var now = was.Copy();
        var (moment, fingers) = (_moments[m], _candidates[m][c]);
        for (var i = 0; i < fingers.Length; i++) (now.Key[fingers[i] - 1], now.Until[fingers[i] - 1]) = (moment.Keys[i], End(moment.Notes[i]));
        return now;
    }

    /// <summary>
    /// Figures that come again are fingered alike: of every four single notes in a row with the same steps on the same
    /// colours of keys, the fingering the first path gave most often is the figure's usual one. Per sound, the finger
    /// most of its figures usually have (0: none); null when nothing repeats.
    /// </summary>
    private byte[]? Figures(int[] path)
    {
        const int Notes = 4;
        var seen = new Dictionary<(int, int, int, int), Dictionary<int, int>>();
        (int, int, int, int)? Key(int m)
        {
            for (var k = 0; k < Notes; k++)
                if (m + k >= _moments.Count || _moments[m + k].Keys.Length != 1 || k > 0 && _moments[m + k].Time - _moments[m + k - 1].LetGo > Free) return null;
            int K(int k) => _moments[m + k].Keys[0];
            var colours = 0;
            for (var k = 0; k < Notes; k++) colours |= KeyLayout.IsBlack(K(k)) ? 1 << k : 0;
            return (K(1) - K(0), K(2) - K(1), K(3) - K(2), colours);
        }
        int Fingers(int m) => Enumerable.Range(0, Notes).Aggregate(0, (all, k) => all * 8 + _candidates[m + k][path[m + k]][0]);
        for (var m = 0; m < _moments.Count; m++)
        {
            if (Key(m) is { } key)
            {
                if (!seen.TryGetValue(key, out var ways)) seen[key] = ways = [];
                ways[Fingers(m)] = ways.GetValueOrDefault(Fingers(m)) + 1;
            }
        }

        var votes = new Dictionary<int, int[]>();
        for (var m = 0; m < _moments.Count; m++)
        {
            if (Key(m) is not { } key || seen[key] is not { } ways || ways.Values.Sum() < 2) continue;
            var usual = ways.OrderByDescending(w => w.Value).ThenBy(w => w.Key).First().Key;
            for (var k = Notes - 1; k >= 0; k--, usual /= 8)
            {
                if (!votes.TryGetValue(_moments[m + k].Notes[0], out var tally)) votes[_moments[m + k].Notes[0]] = tally = new int[KeyFinger.Count + 1];
                tally[usual % 8]++;
            }
        }
        if (votes.Count == 0) return null;
        var fingers = new byte[_sounds.Length];
        foreach (var (note, tally) in votes) fingers[note] = (byte)Array.IndexOf(tally, tally.Max());
        return fingers;
    }
}
