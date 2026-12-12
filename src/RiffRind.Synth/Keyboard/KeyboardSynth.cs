using RiffRind.Dsp.Instruments;
using RiffRind.Songs.Keyboard;

namespace RiffRind.Synth.Keyboard;

/// <summary>
/// A keyboard part as sound: its notes as key strokes on the built-in keys (<see cref="KeysVoice"/>), the voice the
/// engine plays live (ADR 0023), so an audition of a part and the part played by hand sound alike. Sample-accurate:
/// every key goes down and up at its own sample.
/// </summary>
public static class KeyboardSynth
{
    /// <summary>Seconds at most that the last notes ring on after the stretch.</summary>
    private const double RingOut = 2.0;

    /// <summary>
    /// The notes of <paramref name="part"/> that start in [<paramref name="from"/>, <paramref name="to"/>), mono at
    /// <paramref name="sampleRate"/>, from <paramref name="from"/> on, plus their ring-out.
    /// </summary>
    public static float[] Render(KeyboardPart part, double from, double to, int sampleRate) =>
        Render(part.Notes.Select(n => (n.Time, n.End, n.Pitch, n.Velocity)), from, to, sampleRate);

    /// <summary>
    /// Any part's notes on the keys (<paramref name="notes"/>: <see cref="Songs.Part.PitchNotes"/>): every note with
    /// an attack and a pitch is a key, held through the notes tied to it.
    /// </summary>
    public static float[] Render(Songs.PartNote[] notes, double from, double to, int sampleRate)
    {
        var ends = new double[notes.Length];
        for (var i = 0; i < notes.Length; i++)
        {
            ends[i] = notes[i].Time + notes[i].Length;
            for (var origin = notes[i].TiedFrom; origin >= 0; origin = notes[origin].TiedFrom) ends[origin] = Math.Max(ends[origin], ends[i]);
        }
        return Render(Enumerable.Range(0, notes.Length).Where(i => notes[i].TiedFrom < 0 && (notes[i].Attack ?? notes[i].Pitch) is not null)
            .Select(i => (notes[i].Time, ends[i], (notes[i].Attack ?? notes[i].Pitch)!.Value, KeyboardNote.Usual)), from, to, sampleRate);
    }

    private static float[] Render(IEnumerable<(double Time, double End, int Pitch, int Velocity)> notes, double from, double to, int sampleRate)
    {
        var events = new List<(long Sample, int Pitch, int Velocity)>();
        foreach (var note in notes)
        {
            if (note.Time < from || note.Time >= to) continue;
            var down = (long)Math.Round((note.Time - from) * sampleRate);
            events.Add((down, note.Pitch, Math.Clamp(note.Velocity, 1, 127)));
            events.Add((Math.Max(down + 1, (long)Math.Round((note.End - from) * sampleRate)), note.Pitch, 0));
        }
        // (A key let go and struck again at the same sample: up first.)
        events.Sort(static (a, b) => a.Sample != b.Sample ? a.Sample.CompareTo(b.Sample) : a.Velocity.CompareTo(b.Velocity));
        var stretch = Math.Max(0, (long)Math.Ceiling((to - from) * sampleRate));
        var last = events.Count > 0 ? events[^1].Sample : 0;
        var output = new float[Math.Max(stretch, last) + (long)(RingOut * sampleRate)];
        var voice = new KeysVoice();
        var at = 0L;
        foreach (var (sample, pitch, velocity) in events)
        {
            if (sample > at)
            {
                voice.Render(output.AsSpan((int)at, (int)(sample - at)), sampleRate);
                at = sample;
            }
            if (velocity > 0) voice.NoteOn(pitch, velocity);
            else voice.NoteOff(pitch);
        }
        // The rest in blocks, until the stretch is over and nothing sounds.
        const int Block = 256;
        var end = at;
        while (at < output.Length && (at < stretch || voice.Active))
        {
            var n = (int)Math.Min(Block, output.Length - at);
            voice.Render(output.AsSpan((int)at, n), sampleRate);
            at += n;
            end = at;
        }
        return end < output.Length ? output[..(int)Math.Max(end, stretch)] : output;
    }
}
