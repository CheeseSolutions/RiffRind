using Fretbuzz.Analysis.Detection;
using Fretbuzz.Songs;

namespace Fretbuzz.Charts;

public enum HoldKind : byte { Sustain, Bend, Slide, Tie }

/// <summary>
/// A pitch that must sound at <see cref="Time"/> (chart seconds) after note <see cref="Note"/>'s attack (M9 stage 4).
/// <see cref="Midi"/> may be fractional (bends). <see cref="Group"/>: the attack it follows (its timing moves the check);
/// <see cref="Others"/>: the chord's other pitches.
/// </summary>
public sealed record NoteHold(int Note, double Time, double Midi, int Group, int[] Others, HoldKind Kind);

/// <summary>Turns a chart into what detection checks (M9): attack groups and holds.</summary>
public static class DetectionPlan
{
    /// <summary>What detection expects of group <paramref name="group"/>: its pitches (or an onset for dead notes) between two input samples.</summary>
    public static ExpectedGroup Expected(Chart chart, int group, long start, long next, double cents)
    {
        var g = chart.Groups[group];
        return new ExpectedGroup(group, start, start, next, g.Midis, cents, g.Unpitched ? GroupKind.Onset : GroupKind.Pitch);
    }

    /// <summary>Every group as wait mode follows it (<see cref="NoteVerifier.Follow"/>): pitches and how far its bends reach.</summary>
    public static FollowNote[] FollowNotes(Chart chart) =>
        [.. chart.Groups.Select((g, k) => BendRange(chart, k) is var (low, high)
            ? new FollowNote(k, g.Midis, g.Unpitched ? GroupKind.Onset : GroupKind.Pitch) { BendLow = low, BendHigh = high } : default)];

    /// <summary>
    /// How far a group's attack may sound from its <see cref="NoteGroup.Midis"/> because of bends (semitones): a
    /// bend may be on its way up during the attack (up to the bend's top), a pre-bend may be picked unbent and pushed
    /// up at once (down to the fretted pitch). (0, 0) without bends.
    /// </summary>
    public static (double Low, double High) BendRange(Chart chart, int group)
    {
        double low = 0, high = 0;
        var g = chart.Groups[group];
        for (var i = g.First; i < g.First + g.Count; i++)
        {
            if (chart.GroupOfNote[i] != group || chart.Sounds[i].Bend is not { Length: > 0 }) continue;
            var n = chart.Sounds[i];
            var pre = Math.Round(n.PreBend);
            low = Math.Min(low, -pre);
            high = Math.Max(high, n.MaxBend - pre);
        }
        return (low, high);
    }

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
            while (j < notes.Length && notes[j].Time - notes[i].Time < Chart.Together) j++;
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
                else if (n.Is(NoteTraits.Dead | NoteTraits.Indefinite)) unpitched.Add(k);
            }
            if (midis.Count > 0) groups.Add(new NoteGroup(notes[i].Time, i, j - i, [.. midis]));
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
                Add(Math.Max(n.Time + 0.1, end - 0.03), glide, HoldKind.Slide);
            else if (n.Bend is { Length: > 0 } bend && n.MaxBend > 0)
            {
                // Where the bend arrives and stays: a point whose value holds for at least 60 ms.
                var added = 0;
                for (var k = 0; k < bend.Length && added < 4; k++)
                {
                    var b = bend[k];
                    if (b.Time < n.Time + 0.05 || b.Time > end + 0.02) continue;
                    if (k > 0 && Math.Abs(bend[k - 1].Semitones - b.Semitones) < 0.01) continue;   // not an arrival
                    var stays = k + 1 >= bend.Length ? end - b.Time : Math.Abs(bend[k + 1].Semitones - b.Semitones) < 0.01 ? (k + 2 < bend.Length ? bend[k + 2].Time : end) - b.Time : bend[k + 1].Time - b.Time;
                    if (stays < 0.06) continue;
                    Add(b.Time + 0.03, pitch + b.Semitones, HoldKind.Bend);
                    added++;
                }
            }
            else if (n.Length >= 0.4 && !n.Is(NoteTraits.TrailsOff))
                Add(n.Time + Math.Clamp(n.Length * 0.75, 0.25, n.Length - 0.1), pitch, HoldKind.Sustain);
            count[i] = holds.Count - before;
        }
        holds.Sort((a, b) => a.Time.CompareTo(b.Time));
        return ([.. groups], of, [.. holds], count);
    }
}
