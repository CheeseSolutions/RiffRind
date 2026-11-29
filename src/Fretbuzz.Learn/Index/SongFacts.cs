using Fretbuzz.Game;
using Fretbuzz.Music;
using Fretbuzz.Songs;

namespace Fretbuzz.Learn.Index;

/// <summary>
/// What a song teaches, per part and section (docs/learn.md §7): built once per song by <see cref="SongFacts.Of"/> and
/// kept in the index's cache, so lessons can find "power chords in the chorus of …" without opening songs. Plain data:
/// counts and names, no positions.
/// </summary>
public sealed class SongFacts
{
    public double Bpm { get; set; }
    public List<PartFacts> Parts { get; set; } = [];

    /// <summary>Counts in <see cref="SectionFacts.Counts"/> besides the <see cref="Technique"/> names.</summary>
    public static class Count
    {
        public const string Bend = "Bend", Slide = "Slide", UnpitchedSlide = "UnpitchedSlide", Octave = "Octave", Arpeggio = "Arpeggio",
            Shift = "Shift", UpStroke = "UpStroke", Barre = "Barre", OpenChord = "OpenChord", Slash = "Slash",
            Offbeat = "Offbeat", Sixteenth = "Sixteenth", Triplet = "Triplet", Gallop = "Gallop", Strum = "Strum";
    }

    /// <summary>Techniques worth counting (the rest are bookkeeping: chord notes, ties, ignored notes).</summary>
    private static readonly Technique[] Counted =
    [
        Technique.HammerOn, Technique.PullOff, Technique.PalmMute, Technique.Mute, Technique.Harmonic, Technique.PinchHarmonic,
        Technique.Tremolo, Technique.Vibrato, Technique.Accent, Technique.Tap, Technique.Slap, Technique.Pop, Technique.LetRing,
    ];

    /// <summary>The facts of <paramref name="song"/>: every part that has notes (alternate arrangements too).</summary>
    public static SongFacts Of(Song song)
    {
        var facts = new SongFacts { Bpm = song.Tempos.Count > 0 ? song.Tempos[0].Bpm : 0 };
        var keys = SongKeys.Find(song, song.Sections);
        var beats = song.Beats.Select(b => b.Time).ToArray();
        foreach (var track in song.Tracks)
        {
            if (track.Notes.Count == 0) continue;
            var theory = new ChartTheory(song, track, keys);
            var sections = song.SectionsOf(track);
            var part = new PartFacts
            {
                Name = track.Name, Role = track.Role, Instrument = track.Instrument, Tuning = [.. track.Tuning], Capo = track.Capo,
                IsAlternate = track.IsAlternate,
            };
            // Sections without notes ("No guitar") are left out; each keeps its index into the part's sections.
            for (var s = 0; s < sections.Count; s++)
                if (Section(song, track, theory, sections[s], s, beats) is { Notes: > 0 } section)
                {
                    section.KeyChange = keys.Song is { } home && section.Key.Length > 0 && section.Key != home.Name(signs: false);
                    section.Capo = track.Capo;
                    section.Tuning = TuningName(track.Tuning, track.Instrument);
                    part.Sections.Add(section);
                }
            facts.Parts.Add(part);
        }
        return facts;
    }

    private static SectionFacts Section(Song song, Track track, ChartTheory theory, Section section, int index, double[] beats)
    {
        var f = new SectionFacts
        {
            Name = section.Name, Index = index, Start = section.Start, End = section.End,
            Key = index < theory.SectionKeys.Length && theory.SectionKeys[index] is { } key ? key.Name(signs: false) : "",
            Meter = Meter(song, section.Start),
        };
        var counts = f.Counts;
        void Add(string name, int n = 1) { if (n > 0) counts[name] = counts.GetValueOrDefault(name) + n; }

        // Notes.
        var notes = track.Notes.Where(n => n.Time >= section.Start && n.Time < section.End && !n.Has(Technique.Ignore)).ToList();
        f.Notes = notes.Count;
        f.LowFret = notes.Count > 0 ? notes.Where(n => n.Fret > 0).Select(n => n.Fret).DefaultIfEmpty(0).Min() : 0;
        f.HighFret = notes.Count > 0 ? notes.Max(n => n.Fret) : 0;
        foreach (var n in notes)
        {
            if (!n.Has(Technique.ChordNote)) f.SingleNotes++;
            foreach (var t in Counted) if (n.Has(t)) Add(t.ToString());
            if (n.MaxBend > 0) Add(Count.Bend);
            if (n.SlideTo >= 0) Add(Count.Slide);
            else if (n.UnpitchedSlideTo >= 0) Add(Count.UnpitchedSlide);
            if (n.Stroke == Stroke.Up) Add(Count.UpStroke);
            if (n.Has(Technique.Arpeggio)) Add(Count.Arpeggio);
        }
        // Notes inside an arpeggio shape that aren't struck as a chord.
        foreach (var span in track.ShapeSpans)
            if (span.End > section.Start && span.Start < section.End && (span.IsArpeggio || (span.Shape < track.Shapes.Count && track.Shapes[span.Shape].IsArpeggio)))
                Add(Count.Arpeggio, notes.Count(n => n.Time >= span.Start && n.Time < span.End && !n.Has(Technique.ChordNote) && !n.Has(Technique.Arpeggio)));
        // Octaves: two notes struck together twelve half steps apart (and nothing else).
        foreach (var group in notes.GroupBy(n => Math.Round(n.Time, 3)))
        {
            var pitches = group.Select(n => track.Tuning[Math.Min(n.String, track.Tuning.Length - 1)] + n.Fret).ToArray();
            if (pitches.Length == 2 && Math.Abs(pitches[0] - pitches[1]) == 12) Add(Count.Octave);
        }
        f.Seconds = Math.Max(0, section.End - section.Start);
        f.NotesPerSecond = f.Seconds > 0 ? notes.Select(n => Math.Round(n.Time, 3)).Distinct().Count() / f.Seconds : 0;

        // Chords: names spelt in the key, kinds, barres and open shapes, and the progression without a key.
        var names = new List<string>();
        var numerals = new List<string>();
        for (var c = 0; c < track.Chords.Count; c++)
        {
            var chord = track.Chords[c];
            if (chord.Time < section.Start || chord.Time >= section.End) continue;
            f.Chords++;
            if ((chord.Style & (ChordStyle.StrumDown | ChordStyle.StrumUp)) != 0 || chord.Style == ChordStyle.None) Add(Count.Strum);
            var name = c < theory.ChordNames.Length ? theory.ChordNames[c] : "";
            if (name.Length > 0 && (names.Count == 0 || names[^1] != name))
            {
                names.Add(name);
                var numeral = c < theory.ChordNumerals.Length ? theory.ChordNumerals[c] : "";
                if (numeral.Length > 0 && (numerals.Count == 0 || numerals[^1] != numeral)) numerals.Add(numeral);
            }
            if (ChordSymbol.Parse(name) is { } symbol)
            {
                f.Kinds[symbol.Quality.Suffix] = f.Kinds.GetValueOrDefault(symbol.Quality.Suffix) + 1;
                if (symbol.Bass != symbol.Root) Add(Count.Slash);
            }
            if (chord.Shape >= 0 && chord.Shape < track.Shapes.Count)
            {
                var shape = track.Shapes[chord.Shape];
                if (IsBarre(shape)) Add(Count.Barre);
                else if (IsOpen(shape)) Add(Count.OpenChord);
            }
        }
        f.ChordNames = [.. names.Distinct()];
        f.Progression = string.Join(' ', numerals);

        // Hand shifts of two frets or more.
        var hands = track.HandPositions.Where(h => h.Time >= section.Start && h.Time < section.End).ToList();
        for (var i = 1; i < hands.Count; i++) if (Math.Abs(hands[i].Fret - hands[i - 1].Fret) >= 2) Add(Count.Shift);

        // Rhythm: where in the beat the attacks fall.
        if (beats.Length > 2)
        {
            var onsets = notes.Select(n => n.Time).Distinct().OrderBy(t => t).Select(t => Position(beats, t)).ToArray();
            foreach (var p in onsets)
            {
                var frac = p - Math.Floor(p);
                if (Near(frac, 0.5)) Add(Count.Offbeat);
                else if (Near(frac, 0.25) || Near(frac, 0.75)) Add(Count.Sixteenth);
                else if (Near(frac, 1 / 3.0) || Near(frac, 2 / 3.0)) Add(Count.Triplet);
            }
            // Gallops: a beat with attacks at 0, ½, ¾ (or 0, ¼, ½) and nothing else.
            foreach (var beat in onsets.GroupBy(p => Math.Floor(p + 0.04)))
            {
                var fr = beat.Select(p => p - beat.Key).Where(x => x > -0.05).OrderBy(x => x).ToArray();
                if (fr.Length == 3 && Near(fr[0], 0) && ((Near(fr[1], 0.5) && Near(fr[2], 0.75)) || (Near(fr[1], 0.25) && Near(fr[2], 0.5)))) Add(Count.Gallop);
            }
        }

        // Scales of the passages in the section (the time they cover inside it).
        foreach (var phrase in theory.Phrases)
        {
            var seconds = Math.Min(phrase.End, section.End) - Math.Max(phrase.Start, section.Start);
            if (seconds <= 0 || phrase.Name.Length == 0) continue;
            var space = phrase.Name.IndexOf(' ');
            var kind = space > 0 ? phrase.Name[(space + 1)..] : phrase.Name;
            var existing = f.Scales.FindIndex(x => x.Name == phrase.Name);
            if (existing >= 0) f.Scales[existing] = f.Scales[existing] with { Seconds = f.Scales[existing].Seconds + seconds };
            else f.Scales.Add(new ScaleUse(phrase.Name, kind, seconds, phrase.Range.LowFret, phrase.Range.HighFret));
        }
        return f;
    }

    /// <summary>
    /// A tuning's common name when it isn't standard ("drop D", "half step down", "D standard", "open G", "open D",
    /// "drop C"), "other" for any other, "" for standard.
    /// </summary>
    public static string TuningName(IReadOnlyList<int> tuning, Instrument instrument)
    {
        int[] standard = instrument == Instrument.Bass ? [28, 33, 38, 43] : [40, 45, 50, 55, 59, 64];
        if (tuning.Count < standard.Length) return "other";
        // Seven- and eight-string guitars (five-string basses) add low strings: compare the top ones.
        var top = tuning.Skip(tuning.Count - standard.Length).Select((p, i) => p - standard[i]).ToArray();
        if (top.All(d => d == 0)) return "";
        if (top.All(d => d == -1)) return "half step down";
        if (top.All(d => d == -2)) return "D standard";
        if (top[0] == -2 && top.Skip(1).All(d => d == 0)) return "drop D";
        if (top[0] == -4 && top.Skip(1).All(d => d == -2)) return "drop C";
        if (instrument == Instrument.Guitar && top.SequenceEqual([-2, -2, 0, 0, 0, -2])) return "open G";
        if (instrument == Instrument.Guitar && top.SequenceEqual([-2, 0, 0, -1, -2, -2])) return "open D";
        return "other";
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) < 0.05;


    /// <summary>A barre: one finger on two strings or more at the same fret, or (without fingers) four strings or more, none open, the lowest fret on two of them.</summary>
    internal static bool IsBarre(ChordShape shape)
    {
        var played = shape.Frets.Count(f => f >= 0);
        if (shape.Fingers.Any(x => x > 0))
            for (var finger = 1; finger <= 4; finger++)
            {
                var on = Enumerable.Range(0, shape.Frets.Length).Where(s => s < shape.Fingers.Length && shape.Fingers[s] == finger && shape.Frets[s] > 0).ToArray();
                if (on.Length >= 2 && on.Select(s => shape.Frets[s]).Distinct().Count() == 1) return true;
            }
        else if (played >= 4 && !shape.Frets.Contains(0))
        {
            var lowest = shape.Frets.Where(f => f > 0).DefaultIfEmpty(0).Min();
            return shape.Frets.Count(f => f == lowest) >= 2;
        }
        return false;
    }

    /// <summary>An open chord: three strings or more, at least one open, fingers within the first four frets.</summary>
    internal static bool IsOpen(ChordShape shape) =>
        shape.Frets.Count(f => f >= 0) >= 3 && shape.Frets.Contains(0) && shape.Frets.All(f => f <= 4);

    private static int Meter(Song song, double time)
    {
        var n = 4;
        foreach (var ts in song.TimeSignatures) if (ts.Time <= time + 1e-3) n = ts.Numerator;
        return n;
    }

    /// <summary>Fractional beat index of <paramref name="time"/>.</summary>
    private static double Position(double[] beats, double time)
    {
        var i = Array.BinarySearch(beats, time);
        if (i < 0) i = ~i;
        i = Math.Clamp(i, 1, beats.Length - 1);
        var a = beats[i - 1];
        var b = beats[i];
        return i - 1 + (time - a) / Math.Max(1e-6, b - a);
    }
}

public sealed class PartFacts
{
    public string Name { get; set; } = "";
    public TrackRole Role { get; set; }
    public Instrument Instrument { get; set; }
    public int[] Tuning { get; set; } = [];
    public int Capo { get; set; }
    public bool IsAlternate { get; set; }
    public List<SectionFacts> Sections { get; set; } = [];
}

public sealed class SectionFacts
{
    public string Name { get; set; } = "";
    /// <summary>Index into the part's sections (<see cref="Song.SectionsOf"/>): what practice opens.</summary>
    public int Index { get; set; }
    public double Start { get; set; }
    public double End { get; set; }
    public double Seconds { get; set; }
    /// <summary>"E minor" (plain letters); "" when unknown.</summary>
    public string Key { get; set; } = "";
    /// <summary>The section is in another key than the song as a whole.</summary>
    public bool KeyChange { get; set; }
    /// <summary>The part's capo (0: none) and tuning name (<see cref="SongFacts.TuningName"/>; "" standard).</summary>
    public int Capo { get; set; }
    public string Tuning { get; set; } = "";
    public int Meter { get; set; } = 4;
    public int Notes { get; set; }
    public int SingleNotes { get; set; }
    public int Chords { get; set; }
    public double NotesPerSecond { get; set; }
    public int LowFret { get; set; }
    public int HighFret { get; set; }
    /// <summary>The chords in the order they come, each once ("Em C G D").</summary>
    public string[] ChordNames { get; set; } = [];
    /// <summary>The chords' degrees, changes only, key-free ("i VI III VII i VI III VII").</summary>
    public string Progression { get; set; } = "";
    /// <summary>Chords per kind (the suffix: "" major, "m", "5", "7", …).</summary>
    public Dictionary<string, int> Kinds { get; set; } = [];
    /// <summary>Techniques by name and the counts of <see cref="SongFacts.Count"/>.</summary>
    public Dictionary<string, int> Counts { get; set; } = [];
    public List<ScaleUse> Scales { get; set; } = [];

    public int CountOf(string name) => Counts.GetValueOrDefault(name);

    /// <summary>Techniques that make a passage harder than the plain notes and chords it is made of.</summary>
    public static readonly string[] Extras =
    [
        nameof(Technique.PalmMute), nameof(Technique.Mute), nameof(Technique.HammerOn), nameof(Technique.PullOff),
        nameof(Technique.Harmonic), nameof(Technique.PinchHarmonic), nameof(Technique.Tremolo), nameof(Technique.Vibrato),
        nameof(Technique.Tap), nameof(Technique.Slap), nameof(Technique.Pop),
        SongFacts.Count.Bend, SongFacts.Count.Slide, SongFacts.Count.UnpitchedSlide,
    ];

    /// <summary>
    /// How much of the section leans on other techniques than <paramref name="topic"/> (palm muting, dead notes, bends,
    /// slides, legato, …): 0 plain, 1 every note.
    /// </summary>
    public double Extra(IReadOnlyCollection<string>? topic = null) =>
        Notes == 0 ? 0 : Math.Min(1, Extras.Where(x => topic is null || !topic.Contains(x)).Sum(CountOf) / (double)Notes);
    public int CountOf(Technique technique) => Counts.GetValueOrDefault(technique.ToString());
}

/// <summary>A scale a passage of the section is in: "E minor pentatonic", its kind ("minor pentatonic"), for how long, where on the neck.</summary>
public sealed record ScaleUse(string Name, string Kind, double Seconds, int LowFret, int HighFret);
