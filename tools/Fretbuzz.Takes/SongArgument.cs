using Fretbuzz.Music;
using Fretbuzz.Music.Guitar;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Guitar;
using Fretbuzz.Songs.Library;

/// <summary>The song a command line names, in every mode that takes one.</summary>
internal static class SongArgument
{
    public const string Forms = """
        A <song> is a song file, opened as the game plays it (on the music the user added, if any), or
          lesson:<id>[:<step>]  a lesson's exercise (its first Watch step, or step number <step>, counted from 0; the
                                steps are listed on the error output), as a standard-tuned guitar plays it
          run:<notes>           notes a quarter of a second apart on a standard-tuned guitar from 1 s, each
                                string/fret (strings from 0, the lowest), struck together with +: run:0/3,0/5,1/2+2/2
          demo                  the built-in keyboard demo
        """;

    /// <param name="notes">Takes the importer's notes about a file, for a mode that prints them.</param>
    public static Song Open(IReadOnlyList<ISongFormat> formats, string what, List<string>? notes = null)
    {
        if (what == "demo") return Fretbuzz.Charts.Keyboard.KeyboardDemo.Build();
        if (what.StartsWith("run:"))
        {
            var run = what[4..].Split(',').SelectMany((group, i) => group.Split('+').Select(n => new Fretbuzz.Songs.Guitar.GuitarNote(1 + i * 0.25, int.Parse(n.Split('/')[0]), int.Parse(n.Split('/')[1])) { Sustain = 0.2 }));
            var made = new GuitarPart { Name = "Run", Tuning = [.. TuningPresets.StandardPitches(Instrument.Guitar, 6)], Notes = [.. run] };
            return new Song { Parts = [made] };
        }
        if (!what.StartsWith("lesson:"))
        {
            if (notes is null) return formats.OpenAsPlayed(what);
            // (Imported here for its notes about the file, then put on the user's added music as the game plays it.)
            return Fretbuzz.Songs.Sync.AddedAudioFile.Apply(formats.Import(what, notes)[0], what, Fretbuzz.Songs.Sync.AddedAudioFile.Load(what, 0));
        }
        var parts = what.Split(':');
        var lesson = Fretbuzz.Learn.Curriculum.Find(parts[1]) ?? throw new ArgumentException($"no lesson {parts[1]}");
        var steps = lesson.Build(Fretbuzz.Learn.Guitar.GuitarContext.Standard).Steps;
        for (var k = 0; k < steps.Count; k++) Console.Error.WriteLine($"  step {k}: {steps[k].GetType().Name} {steps[k].Title.Key}");
        var step = parts.Length > 2 ? steps[int.Parse(parts[2])] : steps.First(x => x is Fretbuzz.Learn.WatchStep);
        return step switch
        {
            Fretbuzz.Learn.WatchStep w => w.Exercise.Song,
            Fretbuzz.Learn.TryStep t => t.Exercise.Song,
            _ => throw new ArgumentException("not a Watch or Try step"),
        };
    }
}
