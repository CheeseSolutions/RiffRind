using System.Text;
using RiffRind.Music;
using RiffRind.Songs;

namespace RiffRind.Charts;

/// <summary>
/// A single-note passage (a riff, a lick, a solo run) and the scale it comes from: "A minor pentatonic" (its notation,
/// spelt in the key), where it runs (<see cref="Range"/>; the views put that into words: "A4 down to E3").
/// <see cref="Repeats"/>: the same scale as the passage just before (the tab names it once). <see cref="Notes"/>: the
/// passage's notes (indices into the part's notes in play order), for what an instrument adds to it.
/// </summary>
public sealed record ScalePhrase(double Start, double End, string Name, PhraseRange Range, bool Repeats)
{
    /// <summary>The scale's root (a pitch class) and the scale; <see cref="Name"/> is both as the key spells them.</summary>
    public int Root { get; init; }
    public Scale Scale { get; init; } = Scale.Major;
    public int[] Notes { get; init; } = [];
}

/// <summary>
/// Where a passage runs: its first and last notes and its lowest and highest (MIDI, spelt with flats when the key
/// prefers them).
/// </summary>
public readonly record struct PhraseRange(int First, int Last, int Low, int High, bool Flats);

/// <summary>
/// What a part is made of, in music theory: chord names and their degrees, the key per section, the scale of each
/// single-note passage and each section's chord progression (docs/theory-labels.md). Worked out from the pitches,
/// whatever plays them; built once per part (every <see cref="Chart"/> has one; the song details build it alone);
/// the views only read the strings. A guitar's adds the neck (<see cref="Guitar.GuitarTheory"/>).
/// </summary>
public class ChartTheory
{
    /// <summary>Notes closer than this (end of one to the start of the next) belong to one passage.</summary>
    private const double PhraseGap = 1.0;
    private const int PhraseMinimum = 6;

    private readonly Section[] _sections;

    /// <summary>The song's key (all its parts together, <see cref="SongKeys"/>); null when nothing sounds.</summary>
    public MusicalKey? Key { get; }
    /// <summary>Per section: its key (the song's unless the section changes key).</summary>
    public MusicalKey?[] SectionKeys { get; }
    /// <summary>Per section: "Verse · G major" (the name alone when there is no key, the key alone when the section has no name).</summary>
    public string[] SectionTitles { get; }
    /// <summary>Per section: whether its key differs from the section before it (the first section's always does).</summary>
    public bool[] KeyChanges { get; }
    /// <summary>
    /// Per chord of the part (<see cref="Part.PitchChords"/>): its name as shown ("Em", "D/F♯"): the chart's own when
    /// it fits the notes, else worked out from them (<see cref="ChordNamer"/>), spelt in the key; "" when it has none.
    /// </summary>
    public string[] ChordNames { get; }
    /// <summary>Per chord: what <see cref="ChordNames"/> names, as a symbol (root, quality, bass) for whoever counts
    /// or compares chords instead of showing them; null when it has no name or the chart's word for it is no chord.</summary>
    public ChordSymbol?[] Chords { get; }
    /// <summary>Per chord: its degree in the key at its time ("vi", "♭VII", "V7"); "" when it has no chord or key.</summary>
    public string[] ChordNumerals { get; }
    /// <summary>Single-note passages with their scales, in time order.</summary>
    public ScalePhrase[] Phrases { get; }
    /// <summary>
    /// Per section: its chords in order, a repeating pattern once with how often it comes ("G Em C D (I vi IV V) ×4");
    /// "" when the part plays no chords there.
    /// </summary>
    public string[] Progressions { get; }

    public ChartTheory(Song song, Part part) : this(song, part, SongKeys.Find(song, song.SectionsOf(part))) { }

    /// <param name="keys">The song's keys (<see cref="SongKeys.Find"/>), when they are already known: every part shares them
    /// (a part with sections of its own has its section keys worked out again).</param>
    public ChartTheory(Song song, Part part, (MusicalKey? Song, MusicalKey?[] Sections) keys) : this(song, part, keys, part.PitchNotes()) { }

    /// <param name="notes">The part's notes as heard (<see cref="Part.PitchNotes"/>), when the caller has them.</param>
    protected ChartTheory(Song song, Part part, (MusicalKey? Song, MusicalKey?[] Sections)? known, PartNote[] notes)
    {
        _sections = [.. song.SectionsOf(part)];
        var keys = known ?? SongKeys.Find(song, song.SectionsOf(part));
        if (part.Sections is { Count: > 0 }) keys = SongKeys.Find(song, part.Sections);
        (Key, SectionKeys) = keys;
        SectionTitles = new string[_sections.Length];
        KeyChanges = new bool[_sections.Length];
        for (var i = 0; i < _sections.Length; i++)
        {
            SectionTitles[i] = SectionKeys[i] is not { } k ? _sections[i].Name : _sections[i].Name.Length == 0 ? k.Name() : $"{_sections[i].Name} · {k.Name()}";
            KeyChanges[i] = SectionKeys[i] is not null && (i == 0 || SectionKeys[i] != SectionKeys[i - 1]);
        }

        var chords = part.PitchChords();
        ChordNames = new string[chords.Length];
        ChordNumerals = new string[chords.Length];
        Chords = new ChordSymbol?[chords.Length];
        for (var c = 0; c < chords.Length; c++)
            (ChordNames[c], ChordNumerals[c], Chords[c]) = Label(chords[c], KeyAt(chords[c].Time));

        Phrases = FindPhrases(part, notes);
        Progressions = new string[_sections.Length];
        for (var s = 0; s < _sections.Length; s++) Progressions[s] = Progression(chords, s);
    }

    /// <summary>The key at <paramref name="time"/>: its section's, else the song's.</summary>
    public MusicalKey? KeyAt(double time)
    {
        var s = SectionAt(time);
        return s >= 0 ? SectionKeys[s] : SectionKeys.Length > 0 ? SectionKeys[0] : Key;
    }

    /// <summary>The passage sounding at <paramref name="time"/> or starting within <paramref name="ahead"/> seconds, or -1.</summary>
    public int PhraseAt(double time, double ahead = 0)
    {
        for (var i = 0; i < Phrases.Length; i++)
        {
            if (Phrases[i].Start > time + ahead) break;
            if (Phrases[i].End >= time) return i;
        }
        return -1;
    }

    private int SectionAt(double time)
    {
        for (var i = _sections.Length - 1; i >= 0; i--) if (_sections[i].Start <= time) return i;
        return -1;
    }

    /// <summary>The name and numeral of one chord (see <see cref="ChordNames"/>).</summary>
    private static (string Name, string Numeral, ChordSymbol? Symbol) Label(PartChord chord, MusicalKey? key)
    {
        if (chord.Pitches.Length == 0 && chord.Name.Length == 0) return ("", "", null);
        ReadOnlySpan<int> span = chord.Pitches;
        // A muted strum has no harmony to name; the chart may still call it something.
        ChordSymbol? symbol = ChordSymbol.Parse(chord.Name) is { } written && ChordNamer.Fits(written, span) ? written : null;
        if (symbol is null && !chord.Muted) symbol = ChordNamer.FromPitches(span);
        // (Nothing fits the notes: the chart's own word stands, read as a chord where it is one.)
        if (symbol is not { } chordSymbol) return (chord.Name.Trim(), "", ChordSymbol.Parse(chord.Name.Trim()));
        var name = key is { } inKey ? chordSymbol.Name(inKey) : chordSymbol.Name();
        return (name, key is { } k && !chord.Muted ? k.Numeral(chordSymbol) : "", chordSymbol);
    }

    /// <summary>
    /// Runs of single notes (and double stops) outside chords, cut where the player rests a second or a section
    /// begins, each with at least <see cref="PhraseMinimum"/> pitched notes, named by <see cref="ScaleFinder"/>.
    /// </summary>
    private ScalePhrase[] FindPhrases(Part part, PartNote[] notes)
    {
        var phrases = new List<ScalePhrase>();
        var run = new List<int>();
        var end = double.MinValue;
        var section = int.MinValue;

        void Close()
        {
            if (run.Count >= PhraseMinimum && Name(part, notes, run) is { } named)
            {
                var previous = phrases.Count > 0 ? phrases[^1] : null;
                var start = notes[run[0]].Time;
                var repeats = previous is not null && previous.Name == named.Name && start - previous.End < 8;
                phrases.Add(new ScalePhrase(start, end, named.Name, named.Range, repeats) { Root = named.Root, Scale = named.Scale, Notes = [.. run] });
            }
            run.Clear();
        }

        for (var i = 0; i < notes.Length;)
        {
            // Notes struck together.
            var j = i;
            while (j < notes.Length && Part.StruckTogether(notes[i].Time, notes[j].Time)) j++;
            var time = notes[i].Time;
            var chord = j - i > 2;
            for (var k = i; k < j && !chord; k++) chord = notes[k].Is(NoteTraits.InChord) && j - i > 1;
            var here = SectionAt(time);
            if (chord || time - end > PhraseGap || here != section) Close();
            section = here;
            if (!chord)
            {
                for (var k = i; k < j; k++)
                {
                    if (!notes[k].Plain) continue;
                    run.Add(k);
                    end = Math.Max(end, notes[k].End);
                }
            }
            else
            {
                end = time;
            }

            end = Math.Max(end, time);
            i = j;
        }
        Close();
        return [.. phrases];
    }

    private (string Name, int Root, Scale Scale, PhraseRange Range)? Name(Part part, PartNote[] notes, List<int> run)
    {
        Span<double> weights = stackalloc double[12];
        for (var i = 0; i < run.Count; i++)
        {
            var note = notes[run[i]];
            var next = i + 1 < run.Count ? notes[run[i + 1]].Time - note.Time : note.Length;
            var pitch = note.Pitch!.Value;
            weights[(pitch % 12 + 12) % 12] += Math.Clamp(Math.Max(note.Length, next), 0.05, 1.0);
        }
        var key = KeyAt(notes[run[0]].Time);
        // A part that says its scale (a lesson) is named by it.
        var given = part.Scale is { } ps ? (ps.Root, ps.Scale) : ((int Root, Scale Scale)?)null;
        if ((given ?? ScaleFinder.Best(weights, key)) is not { } found) return null;
        var flats = key?.PrefersFlats ?? false;
        var name = $"{(key is { } k ? Harmony.Spell(k, found.Root) : Notes.PitchClass(found.Root, signs: true))} {found.Scale.Name}";

        int first = notes[run[0]].Pitch!.Value, last = notes[run[^1]].Pitch!.Value, low = int.MaxValue, high = int.MinValue;
        foreach (var index in run)
        {
            var p = notes[index].Pitch!.Value;
            low = Math.Min(low, p);
            high = Math.Max(high, p);
        }
        return (name, found.Root, found.Scale, new PhraseRange(first, last, low, high, flats));
    }

    /// <summary>A section's chords: names without immediate repeats, the shortest pattern that repeats through them.</summary>
    private string Progression(PartChord[] chords, int section)
    {
        double from = _sections[section].Start, to = section + 1 < _sections.Length ? _sections[section + 1].Start : double.MaxValue;
        var names = new List<int>();
        for (var c = 0; c < chords.Length; c++)
        {
            if (chords[c].Time < from - 1e-6 || chords[c].Time >= to - 1e-6 || ChordNames[c].Length == 0) continue;
            if (names.Count > 0 && ChordNames[names[^1]] == ChordNames[c]) continue;
            names.Add(c);
        }
        if (names.Count == 0) return "";

        // The shortest period the whole run follows (a last round may stop early).
        var period = names.Count;
        for (var p = 1; p <= names.Count / 2 && period == names.Count; p++)
        {
            var fits = true;
            for (var i = p; i < names.Count && fits; i++) fits = ChordNames[names[i]] == ChordNames[names[i % p]];
            if (fits) period = p;
        }
        const int Longest = 12;
        var shown = Math.Min(period, Longest);
        var text = new StringBuilder();
        for (var i = 0; i < shown; i++) text.Append(i > 0 ? " " : "").Append(ChordNames[names[i]]);
        if (period > Longest) text.Append(" …");
        if (ChordNumerals[names[0]].Length > 0)
        {
            text.Append(" (");
            for (var i = 0; i < shown; i++) text.Append(i > 0 ? " " : "").Append(ChordNumerals[names[i]].Length > 0 ? ChordNumerals[names[i]] : "?");
            text.Append(period > Longest ? " …)" : ")");
        }
        if (period < names.Count)
        {
            var rounds = names.Count / period;
            text.Append($" ×{rounds}").Append(names.Count % period != 0 ? "+" : "");
        }
        return text.ToString();
    }
}
