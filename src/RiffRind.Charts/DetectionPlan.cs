using RiffRind.Songs;
using RiffRind.Songs.Guitar;

namespace RiffRind.Charts;

/// <summary>Why a pitch is checked: a note held, a bend arrived, a slide's end, a tie's continuation, the tremolo bar
/// arrived (and staying).</summary>
public enum HoldKind : byte { Sustain, Bend, Slide, Tie, Bar }

/// <summary>
/// A pitch that must sound at <see cref="Time"/> (chart seconds) after note <see cref="Note"/>'s attack (M9 stage 4).
/// <see cref="Midi"/> may be fractional (bends). <see cref="Group"/>: the attack it follows (its timing moves the check);
/// <see cref="Others"/>: the chord's other pitches.
/// </summary>
public sealed record NoteHold(int Note, double Time, double Midi, int Group, int[] Others, HoldKind Kind);

/// <summary>Turns a part's notes into what a judge checks (M9): attack groups and holds.</summary>
public static class DetectionPlan
{
    /// <summary>
    /// How far a group's attack may sound from its <see cref="NoteGroup.Midis"/> because of bends and the bar
    /// (semitones): a bend may be on its way up during the attack (up to the bend's top), a pre-bend may be picked
    /// unbent and pushed up at once (down to the fretted pitch); the bar may move either way while the note starts
    /// (over <see cref="BarAttack"/>), and a pre-dive may be struck before the bar is down. (0, 0) without either.
    /// </summary>
    public static (double Low, double High) BendRange(Chart chart, int group)
    {
        double low = 0, high = 0;
        var g = chart.Groups[group];
        for (var i = g.First; i < g.First + g.Count; i++)
        {
            if (chart.GroupOfNote[i] != group) continue;
            var n = chart.Sounds[i];
            if (n.Bend is { Length: > 0 })
            {
                var pre = Math.Round(n.PreBend);
                low = Math.Min(low, -pre);
                high = Math.Max(high, n.MaxBend - pre);
            }
            if (n.Bar is { Length: > 0 } bar)
            {
                // (The attack's pitch has the bar at the attack, rounded: the rest is the bar's way from there.)
                var struck = Math.Round(GuitarBar.Along(bar, n.Time));
                foreach (var b in bar)
                    if (b.Time <= n.Time + BarAttack) (low, high) = (Math.Min(low, b.Semitones - struck), Math.Max(high, b.Semitones - struck));
                var after = GuitarBar.Along(bar, n.Time + BarAttack) - struck;
                (low, high) = (Math.Min(low, Math.Min(after, -struck)), Math.Max(high, Math.Max(after, -struck)));
            }
        }
        return (low, high);
    }

    /// <summary>How long after the attack the bar's move still counts as the attack's (seconds).</summary>
    private const double BarAttack = 0.1;
    /// <summary>A bar or a bend that arrives at a value and stays this long is checked there (seconds).</summary>
    private const double Stays = 0.06;
    /// <summary>A sustained note is checked where the bar moves less than this around the check, semitones.</summary>
    private const double BarSteady = 0.3;

    /// <summary>
    /// Attack groups and holds of a part's notes (in play order): the group of each note, the holds in time order,
    /// how many holds each note has.
    /// </summary>
    internal static (NoteGroup[], int[], NoteHold[], int[]) Build(PartNote[] notes)
    {
        var groups = new List<NoteGroup>();
        var of = new int[notes.Length];
        Array.Fill(of, -1);

        for (var i = 0; i < notes.Length;)
        {
            var j = i + 1;
            while (j < notes.Length && Part.StruckTogether(notes[i].Time, notes[j].Time)) j++;
            var midis = new List<int>();
            var unpitched = new List<int>();
            for (var k = i; k < j; k++)
            {
                ref readonly var n = ref notes[k];
                // A tied note keeps the attack of the chain's start.
                if (n.Is(NoteTraits.Ignored) || n.TiedFrom >= 0) continue;
                if (n.Attack is { } midi)
                {
                    if (!midis.Contains(midi)) midis.Add(midi);
                    of[k] = groups.Count;
                }
                else if (n.Is(NoteTraits.Dead | NoteTraits.Indefinite))
                {
                    unpitched.Add(k);
                }
            }
            if (midis.Count > 0)
            {
                groups.Add(new NoteGroup(notes[i].Time, i, j - i, [.. midis]));
            }
            else if (unpitched.Count > 0)
            {
                // Only dead notes here (a chug, a rake): any attack counts.
                foreach (var k in unpitched) of[k] = groups.Count;
                groups.Add(new NoteGroup(notes[i].Time, i, j - i, [], Unpitched: true));
            }
            i = j;
        }

        var holds = new List<NoteHold>();
        var count = new int[notes.Length];
        for (var i = 0; i < notes.Length; i++)
        {
            ref readonly var n = ref notes[i];
            if (n.Is(NoteTraits.Ignored)) continue;
            var group = of[i];
            if (n.TiedFrom >= 0)
            {
                var origin = n.TiedFrom;
                while (notes[origin].TiedFrom >= 0) origin = notes[origin].TiedFrom;
                group = of[origin];
            }
            if (group < 0 && n.TiedFrom < 0) continue;   // nothing pitched to follow
            if (group >= 0 && groups[group].Unpitched) continue;
            var others = group >= 0 && n.TiedFrom < 0 ? groups[group].Midis : [];
            if (n.Held is not { } pitch) continue;
            var before = holds.Count;
            void Add(double time, double midi, HoldKind kind) => holds.Add(new NoteHold(i, time, midi, group, others, kind));

            if (n.TiedFrom >= 0) Add(n.Time + 0.06, pitch, HoldKind.Tie);
            var end = n.End;
            if (n.GlideTo is { } glide && n.Length >= 0.1)
            {
                Add(Math.Max(n.Time + 0.1, end - 0.03), glide, HoldKind.Slide);
            }
            else if (n.Bend is { Length: > 0 } bend && n.MaxBend > 0)
            {
                var added = 0;
                foreach (var b in Arrivals(bend, n.Time, end))
                {
                    if (added++ >= 4) break;
                    Add(b.Time + 0.03, pitch + b.Semitones + Bar(n, b.Time + 0.03), HoldKind.Bend);
                }
            }
            else if (n.Bar is { Length: > 0 } bar && Arrivals(bar, n.Time, end).Any())
            {
                var added = 0;
                foreach (var b in Arrivals(bar, n.Time, end))
                {
                    if (added++ >= 4) break;
                    Add(b.Time + 0.03, pitch + b.Semitones, HoldKind.Bar);
                }
            }
            else if (n.Length >= 0.4 && !n.Is(NoteTraits.TrailsOff))
            {
                var at = n.Time + Math.Clamp(n.Length * 0.75, 0.25, n.Length - 0.1);
                // (Where the bar is on its way, the pitch isn't one to check.)
                if (n.Bar is not { } moving || Math.Abs(Bar(n, at - 0.05) - Bar(n, at + 0.05)) < BarSteady)
                    Add(at, pitch + Bar(n, at), HoldKind.Sustain);
            }
            count[i] = holds.Count - before;
        }
        holds.Sort((a, b) => a.Time.CompareTo(b.Time));
        return ([.. groups], of, [.. holds], count);
    }

    /// <summary>The bar's offset over note <paramref name="n"/> at <paramref name="time"/> (0 without one).</summary>
    private static double Bar(in PartNote n, double time) => n.Bar is { } bar ? GuitarBar.Along(bar, time) : 0;

    /// <summary>
    /// Where a curve over a note (a bend, the bar) arrives at a value and stays: a point whose value holds for at
    /// least <see cref="Stays"/>, from 50 ms after the attack (<paramref name="start"/>) to the note's end.
    /// </summary>
    private static IEnumerable<BendPoint> Arrivals(BendPoint[] curve, double start, double end)
    {
        for (var k = 0; k < curve.Length; k++)
        {
            var b = curve[k];
            if (b.Time < start + 0.05 || b.Time > end + 0.02) continue;
            if (k > 0 && Math.Abs(curve[k - 1].Semitones - b.Semitones) < 0.01) continue;   // not an arrival
            var stays = k + 1 >= curve.Length ? end - b.Time : Math.Abs(curve[k + 1].Semitones - b.Semitones) < 0.01 ? (k + 2 < curve.Length ? curve[k + 2].Time : end) - b.Time : curve[k + 1].Time - b.Time;
            if (stays >= Stays) yield return b;
        }
    }
}
