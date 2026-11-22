namespace Fretbuzz.Detection.Benchmark;

/// <summary>
/// Takes made up of synthesized plucks, annotated like GuitarSet's, so the same checks run on them without any
/// dataset: the kinds of passages the game must get right. They are easier than a real guitar (no fret noise, no
/// sympathetic strings), so they catch a broken rule, not a slightly worse one. Deterministic.
/// </summary>
public static class Synthetic
{
    public const int Rate = 48000;

    public static IEnumerable<Take> Takes()
    {
        yield return ArpeggioOverDrone();
        yield return QuickRun();
        yield return SlowNotes();
        yield return StrummedChords();
        yield return PowerChords();
    }

    /// <summary>Picked notes a fifth of a second apart over an open D that keeps ringing (the intro of "Wanted Dead or Alive").</summary>
    private static Take ArpeggioOverDrone()
    {
        int[] pattern = [50, 69, 77, 69, 50, 67, 76, 67, 50, 65, 74, 65, 50, 64, 72, 64, 50, 60, 69, 60, 50, 59, 67, 59];
        var notes = new List<Expected>();
        var random = new Random(11);
        for (var i = 0; i < 96; i++) notes.Add(Note(0.5 + i * 0.2 + (random.NextDouble() - 0.5) * 0.03, pattern[i % pattern.Length], 0));
        return Render("arpeggio over a drone", notes, 12);
    }

    /// <summary>A pentatonic run up and down, eight notes a second.</summary>
    private static Take QuickRun()
    {
        int[] scale = [45, 48, 50, 52, 55, 57, 60, 62, 64, 67, 69, 72, 74, 76];
        var notes = new List<Expected>();
        var random = new Random(12);
        for (var i = 0; i < 104; i++)
        {
            var step = i % 26;
            notes.Add(Note(0.5 + i * 0.125 + (random.NextDouble() - 0.5) * 0.02, scale[step < 14 ? step : 26 - step], 0, 0.5));
        }
        return Render("quick run", notes, 13);
    }

    /// <summary>Single notes all over the neck, with time between them.</summary>
    private static Take SlowNotes()
    {
        var notes = new List<Expected>();
        var random = new Random(14);
        for (var i = 0; i < 60; i++) notes.Add(Note(0.5 + i * 0.6, 40 + random.Next(40), 0));
        return Render("slow notes", notes, 15);
    }

    /// <summary>Open chords strummed down, the strings 12 ms apart.</summary>
    private static Take StrummedChords()
    {
        int[][] chords = [[40, 47, 52, 56, 59, 64], [45, 52, 57, 61, 64], [50, 57, 62, 66], [43, 47, 50, 55, 59, 67], [48, 52, 55, 60, 64], [45, 52, 57, 60, 64], [40, 47, 52, 55, 59, 64], [50, 57, 62, 65]];
        var notes = new List<Expected>();
        for (var i = 0; i < 48; i++)
        {
            var chord = chords[(i * 3) % chords.Length];
            for (var s = 0; s < chord.Length; s++) notes.Add(Note(0.5 + i * 0.8 + s * 0.008, chord[s], s, 0.7));
        }
        return Render("strummed chords", notes, 16);
    }

    /// <summary>Root and fifth, moved around the low strings.</summary>
    private static Take PowerChords()
    {
        int[] roots = [40, 43, 45, 47, 48, 50, 52, 45, 43, 41];
        var notes = new List<Expected>();
        for (var i = 0; i < 60; i++)
        {
            var root = roots[(i * 7) % roots.Length];
            notes.Add(Note(0.5 + i * 0.4, root, 0, 0.35));
            notes.Add(Note(0.5 + i * 0.4 + 0.004, root + 7, 1, 0.35));
        }
        return Render("power chords", notes, 17);
    }

    private static Expected Note(double time, int midi, int @string, double duration = 1.2) => new(time, duration, midi, @string, midi);

    /// <summary>
    /// Each note as a plucked string: a pick click and decaying, slightly inharmonic partials whose strengths follow
    /// where the string was picked; over a little noise. A note stops after twice its duration.
    /// </summary>
    private static Take Render(string name, List<Expected> notes, int seed)
    {
        var random = new Random(seed);
        var audio = new float[(int)((notes[^1].Time + 2) * Rate)];
        for (var i = 0; i < audio.Length; i++) audio[i] = (float)((random.NextDouble() * 2 - 1) * 0.0005);
        foreach (var n in notes)
        {
            var f0 = 440 * Math.Pow(2, (n.Midi - 69 + (random.NextDouble() - 0.5) * 0.06) / 12);
            var amplitude = 0.12 + random.NextDouble() * 0.2;
            var picked = 0.12 + random.NextDouble() * 0.2;
            var start = (int)(n.Time * Rate);
            var length = (int)Math.Min(audio.Length - start, n.Duration * 2 * Rate);
            var phases = Enumerable.Range(0, 16).Select(_ => random.NextDouble() * 6.28).ToArray();
            for (var h = 1; h <= 15; h++)
            {
                var f = h * f0 * Math.Sqrt(1 + 0.00008 * h * h);
                if (f > 9000) break;
                var strength = amplitude * Math.Abs(Math.Sin(Math.PI * h * picked)) / h;
                var decay = 1.5 + 0.6 * h;
                for (var i = 0; i < length; i++)
                {
                    var t = i / (double)Rate;
                    // The last tenth fades out: the string is stopped, not cut.
                    var fade = Math.Min(1, (length - i) / (0.1 * length));
                    audio[start + i] += (float)(strength * fade * Math.Exp(-t * decay) * Math.Sin(2 * Math.PI * f * t + phases[h]));
                }
            }
            for (var i = 0; i < Rate / 400 && start + i < audio.Length; i++)
                audio[start + i] += (float)(amplitude * 0.8 * (random.NextDouble() * 2 - 1) * Math.Exp(-i / (double)Rate * 3000));
        }
        return new Take(name, "synthetic", name, audio, Rate, [.. notes.OrderBy(n => n.Time).ThenBy(n => n.String)]);
    }
}
