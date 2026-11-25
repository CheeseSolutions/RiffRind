using Fretbuzz.Songs;

namespace Fretbuzz.Game;

public enum HoldKind : byte { Sustain, Bend, Slide, Tie }

/// <summary>
/// A pitch that must sound at <see cref="Time"/> (chart seconds) after <see cref="Note"/>'s attack (M9 stage 4).
/// <see cref="Midi"/> may be fractional (bends). <see cref="Group"/>: the attack it follows (its timing moves the check);
/// <see cref="Others"/>: the chord's other pitches.
/// </summary>
public sealed record NoteHold(int Note, double Time, double Midi, int Group, int[] Others, HoldKind Kind);

/// <summary>Turns a chart into what detection checks (M9): attack groups and holds.</summary>
public static class DetectionPlan
{
    /// <summary>A natural harmonic's pitch above the open string by fret (nodes at 1/2, 1/3, 1/4, 1/5 of the string); −1 if none.</summary>
    public static int HarmonicInterval(int fret) => fret switch
    {
        12 => 12,
        7 or 19 => 19,
        5 or 24 => 24,
        4 or 9 or 16 => 28,
        3 => 31,
        _ => -1,
    };

    /// <summary>The pitch a note sounds at its attack (MIDI), or null when it has none to check (dead notes, pinch harmonics, unknown harmonic nodes).</summary>
    public static int? AttackPitch(in Note n, Track track)
    {
        if (n.String >= track.Tuning.Length || n.Has(Technique.Mute) || n.Has(Technique.PinchHarmonic)) return null;
        if (n.Has(Technique.Harmonic))
        {
            var interval = HarmonicInterval(n.Fret);
            return interval < 0 ? null : track.Tuning[n.String] + interval;
        }
        var pitch = track.Pitch(n);
        // A pre-bend sounds bent from the attack.
        if (n.Bend is { Length: > 0 } bend && bend[0].Time <= n.Time + 0.01 && bend[0].Semitones > 0) pitch += (int)Math.Round(bend[0].Semitones);
        return pitch;
    }

    /// <summary>
    /// How far a group's attack may sound from its <see cref="NoteGroup.Midis"/> because of bends (semitones): a
    /// bend may be on its way up during the attack (up to the bend's top), a pre-bend may be picked unbent and pushed
    /// up at once (down to the fretted pitch). (0, 0) without bends.
    /// </summary>
    public static (double Low, double High) BendRange(ChartData chart, int group)
    {
        double low = 0, high = 0;
        var g = chart.Groups[group];
        for (var i = g.First; i < g.First + g.Count; i++)
        {
            if (chart.GroupOfNote[i] != group || chart.Notes[i].Bend is not { Length: > 0 } bend) continue;
            var n = chart.Notes[i];
            var pre = bend[0].Time <= n.Time + 0.01 && bend[0].Semitones > 0 ? Math.Round(bend[0].Semitones) : 0;
            low = Math.Min(low, -pre);
            high = Math.Max(high, n.MaxBend - pre);
        }
        return (low, high);
    }

    private static bool Unpitched(in Note n) => n.Has(Technique.Mute) || n.Has(Technique.PinchHarmonic);

    internal static (NoteGroup[], int[], NoteHold[], int[]) Build(Note[] notes, Track track)
    {
        var groups = new List<NoteGroup>();
        var of = new int[notes.Length];
        Array.Fill(of, -1);
        // Tied notes: the previous note on the string links into them; they keep the attack of the chain's start.
        var tiedFrom = new int[notes.Length];
        Array.Fill(tiedFrom, -1);
        var lastOnString = new Dictionary<int, int>();
        for (var i = 0; i < notes.Length; i++)
        {
            if (lastOnString.TryGetValue(notes[i].String, out var p) && notes[p].Has(Technique.LinkNext)) tiedFrom[i] = p;
            lastOnString[notes[i].String] = i;
        }

        for (var i = 0; i < notes.Length;)
        {
            var j = i + 1;
            while (j < notes.Length && notes[j].Time - notes[i].Time < 0.002) j++;
            var midis = new List<int>();
            var unpitched = new List<int>();
            for (var k = i; k < j; k++)
            {
                ref readonly var n = ref notes[k];
                if (n.Has(Technique.Ignore) || tiedFrom[k] >= 0 || n.String >= track.Tuning.Length) continue;
                if (AttackPitch(n, track) is { } midi)
                {
                    if (!midis.Contains(midi)) midis.Add(midi);
                    of[k] = groups.Count;
                }
                else if (Unpitched(n)) unpitched.Add(k);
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
            if (n.Has(Technique.Ignore) || n.String >= track.Tuning.Length) continue;
            var group = of[i];
            if (tiedFrom[i] >= 0)
            {
                var origin = tiedFrom[i];
                while (tiedFrom[origin] >= 0) origin = tiedFrom[origin];
                group = of[origin];
            }
            if (group < 0 && tiedFrom[i] < 0) continue;   // nothing pitched to follow
            if (group >= 0 && groups[group].Unpitched) continue;
            var others = group >= 0 && tiedFrom[i] < 0 ? groups[group].Midis : [];
            var basePitch = n.Has(Technique.Harmonic) ? AttackPitch(n, track) : track.Pitch(n);
            if (basePitch is not { } pitch) continue;
            var before = holds.Count;
            void Add(double time, double midi, HoldKind kind) => holds.Add(new NoteHold(i, time, midi, group, others, kind));

            if (tiedFrom[i] >= 0) Add(n.Time + 0.06, pitch, HoldKind.Tie);
            var end = n.Time + n.Sustain;
            if (n.SlideTo >= 0 && n.Sustain >= 0.1)
                Add(Math.Max(n.Time + 0.1, end - 0.03), track.Tuning[n.String] + n.SlideTo, HoldKind.Slide);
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
            else if (n.Sustain >= 0.4 && n.UnpitchedSlideTo < 0)
                Add(n.Time + Math.Clamp(n.Sustain * 0.75, 0.25, n.Sustain - 0.1), pitch, HoldKind.Sustain);
            count[i] = holds.Count - before;
        }
        holds.Sort((a, b) => a.Time.CompareTo(b.Time));
        return ([.. groups], of, [.. holds], count);
    }
}
