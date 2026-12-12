using RiffRind.Music.Guitar;
using RiffRind.Songs.Guitar;

namespace RiffRind.Charts.Guitar.Hands;

/// <summary>Which finger plucks which string.</summary>
public sealed partial class Plucking
{
    /// <summary>The fingers that pluck, in the order they lie over the strings from the lowest: p, i, m, a.</summary>
    private static readonly PluckWith[] Hand = [PluckWith.Thumb, PluckWith.Index, PluckWith.Middle, PluckWith.Ring];

    /// <summary>
    /// Per event played with the fingers: the finger for each of its strings (null: more strings than fingers, it is
    /// brushed; and for events not played with the fingers). The cheapest path over the events
    /// (<see cref="PluckStyle"/>): each finger near its home string (the thumb on the bass strings, then a string a
    /// finger up to the highest), fingers in the strings' order, no finger twice in quick succession, no crossing
    /// from one string to the next. The chart's own fingers are kept.
    /// </summary>
    private PluckWith[]?[] Fingers(Struck[] struck, PluckMode[] modes, GuitarNote[] notes, int strings)
    {
        var result = new PluckWith[]?[struck.Length];
        var ways = new List<int[]>[struck.Length];
        var cost = new float[struck.Length][];
        var back = new int[struck.Length][];
        var last = -1;
        for (var n = 0; n < struck.Length; n++)
        {
            if (modes[n] != PluckMode.Fingers) continue;
            ways[n] = Ways(struck[n], notes, strings);
            if (ways[n].Count == 0) continue; // brushed: the path goes on past it
            cost[n] = new float[ways[n].Count];
            back[n] = new int[ways[n].Count];
            for (var w = 0; w < ways[n].Count; w++)
            {
                var own = Own(struck[n], ways[n][w], strings);
                var best = 0f;
                back[n][w] = -1;
                if (last >= 0)
                {
                    best = float.MaxValue;
                    for (var v = 0; v < ways[last].Count; v++)
                    {
                        var c = cost[last][v] + Change(struck[last], ways[last][v], struck[n], ways[n][w]);
                        if (c < best) (best, back[n][w]) = (c, v);
                    }
                }
                cost[n][w] = own + best;
            }
            last = n;
        }
        for (int n = last, w = last >= 0 ? Array.IndexOf(cost[last], cost[last].Min()) : -1; n >= 0;)
        {
            result[n] = [.. ways[n][w].Select(f => Hand[f])];
            w = back[n][w];
            if (w < 0) break;
            do n--; while (n >= 0 && cost[n] == null);
        }
        return result;
    }

    /// <summary>The ways the hand can pluck an event: a finger (0 p to 3 a) per string, in the strings' order; the
    /// chart's fingers where it gives them. None: more strings than the fingers that play.</summary>
    private List<int[]> Ways(in Struck e, GuitarNote[] notes, int strings)
    {
        var ways = new List<int[]>();
        var count = e.Strings.Length;
        if (count > Hand.Length) return ways;
        var way = new int[count];
        var marks = e.Notes.Select(i => notes[i].Pluck switch { Pluck.Thumb => 0, Pluck.Index => 1, Pluck.Middle => 2, Pluck.Ring or Pluck.Little => 3, _ => -1 }).ToArray();
        void Fill(int k, int from, bool marked)
        {
            if (k == count) { ways.Add([.. way]); return; }
            for (var f = from; f < Hand.Length; f++)
            {
                if (marked ? marks[k] >= 0 && marks[k] != f : float.IsInfinity(Style.Use[f])) continue;
                way[k] = f;
                Fill(k + 1, f + 1, marked);
            }
        }
        // (The chart's fingers first; where they can't be had in order, or it gives none, the style's.)
        if (marks.Any(m => m >= 0)) Fill(0, 0, true);
        if (ways.Count == 0) Fill(0, 0, false);
        return ways;
    }

    /// <summary>The string finger <paramref name="f"/> is at home on: the thumb's highest bass string, then a string a finger.</summary>
    private static int Home(int f, int strings) => strings - 4 + f;

    private float Own(in Struck e, int[] way, int strings)
    {
        var cost = 0f;
        for (var k = 0; k < way.Length; k++)
        {
            var away = e.Strings[k] - Home(way[k], strings);
            // (The thumb has all the bass strings.)
            cost += Style.Use[way[k]] + Style.Away * (way[k] == 0 ? Math.Max(0, away) : Math.Abs(away));
        }
        return cost;
    }

    private float Change(in Struck from, int[] was, in Struck to, int[] now)
    {
        var soon = (float)Math.Clamp(1 - (to.Time - from.Time) / PluckStyle.Quick, 0, 1);
        if (soon <= 0) return 0;
        var cost = 0f;
        for (var k = 0; k < now.Length; k++)
        {
            for (var j = 0; j < was.Length; j++)
            {
                int strings = to.Strings[k] - from.Strings[j], fingers = now[k] - was[j];
                if (fingers == 0)
                {
                    // (A bass's finger rakes on to the next lower string: it rests there already.)
                    if (!(Style.Rakes && strings == -1)) cost += (now[k] == 0 ? Style.ThumbRepeat : Style.Repeat) * soon;
                }
                else if (now[k] > 0 && was[j] > 0 && strings != 0 && Math.Sign(strings) != Math.Sign(fingers))
                {
                    cost += Style.Crossed * soon;
                }
            }
        }

        return cost;
    }
}
