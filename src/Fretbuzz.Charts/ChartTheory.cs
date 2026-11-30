using Fretbuzz.Music.Guitar;
using Fretbuzz.Songs.Guitar;
using System.Runtime.InteropServices;
using System.Text;
using Fretbuzz.Music;
using Fretbuzz.Songs;

namespace Fretbuzz.Charts;

/// <summary>
/// A single-note passage (a riff, a lick, a solo run) and the scale it comes from: "A minor pentatonic" (its notation,
/// spelt in the key), where it runs (<see cref="Range"/>; the views put that into words: "A4 down to E3 · frets 5–8").
/// <see cref="Repeats"/>: the same scale as the passage just before (the tab names it once). <see cref="Positions"/>:
/// the scale's frets over the part of the neck the passage uses (the highway shows them on the strings);
/// <see cref="Wanders"/>: the passage moves along the neck, more than a hand spans, so only the frets around the hand
/// are worth showing at any time.
/// </summary>
public sealed record ScalePhrase(double Start, double End, string Name, PhraseRange Range, bool Repeats, ScalePosition[] Positions, bool Wanders)
{
    /// <summary>The scale's root (a pitch class) and the scale; <see cref="Name"/> is both as the key spells them.</summary>
    public int Root { get; init; }
    public Scale Scale { get; init; } = Scale.Major;
}

/// <summary>
/// Where a passage runs: its first and last notes and its lowest and highest (MIDI, spelt with flats when the key
/// prefers them), and the frets the hand stays on (<see cref="HandStays"/>; open strings don't move it).
/// </summary>
public readonly record struct PhraseRange(int First, int Last, int Low, int High, int LowFret, int HighFret, bool Flats, bool HandStays);

/// <summary>A fret of the passage's scale on one string; <see cref="Root"/>: the scale's root note; <see cref="Degree"/>: "1", "♭3".</summary>
public readonly record struct ScalePosition(int String, int Fret, bool Root, string Degree = "");

/// <summary>
/// What a part is made of, in music theory: chord names and their degrees, the key per section, the scale of each
/// single-note passage and each section's chord progression (docs/theory-labels.md). Built once per part (every
/// <see cref="ChartData"/> has one; the song details build it alone); the views only read the strings.
/// </summary>
public sealed class ChartTheory
{
    /// <summary>Notes closer than this (end of one to the start of the next) belong to one passage.</summary>
    private const double PhraseGap = 1.0;
    private const int PhraseMinimum = 6;
    /// <summary>A scale shape spans at least this many frets (a box); a passage wider than a hand spans wanders.</summary>
    private const int BoxFrets = 4, HandSpan = 5;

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
    /// Per chord of <see cref="GuitarPart.Chords"/>: its name as shown ("Em", "D/F♯"): the chart's own when it fits the
    /// frets, else worked out from them (<see cref="ChordNamer"/>), spelt in the key; "" when it has none.
    /// </summary>
    public string[] ChordNames { get; }
    /// <summary>Per chord: its degree in the key at its time ("vi", "♭VII", "V7"); "" when it has no chord or key.</summary>
    public string[] ChordNumerals { get; }
    /// <summary>Single-note passages with their scales, in time order.</summary>
    public ScalePhrase[] Phrases { get; }
    /// <summary>
    /// Per section: its chords in order, a repeating pattern once with how often it comes ("G Em C D (I vi IV V) ×4");
    /// "" when the part plays no chords there.
    /// </summary>
    public string[] Progressions { get; }
    /// <summary>
    /// Chords picked string by string, held as a whole (<see cref="Arpeggios.Find"/>: the chart's, or found in its
    /// notes), in time order. The fingering plan holds them; the highway shows their notes like a scale's.
    /// </summary>
    public HeldChord[] Arpeggios { get; }
    /// <summary>Per arpeggio: its notes on the strings, the root marked and each note's degree in the chord ("1", "♭3", "5").</summary>
    public ScalePosition[][] ArpeggioPositions { get; }
    /// <summary>Per arpeggio: its chord's name as shown (spelt in the key), "" when no chord kind holds its notes.</summary>
    public string[] ArpeggioNames { get; }

    public ChartTheory(Song song, GuitarPart track) : this(song, track, SongKeys.Find(song, song.SectionsOf(track))) { }

    /// <param name="keys">The song's keys (<see cref="SongKeys.Find"/>), when they are already known: every part shares them
    /// (a part with sections of its own has its section keys worked out again).</param>
    public ChartTheory(Song song, GuitarPart track, (MusicalKey? Song, MusicalKey?[] Sections) keys)
    {
        _sections = [.. song.SectionsOf(track)];
        if (track.Sections is { Count: > 0 }) keys = SongKeys.Find(song, track.Sections);
        (Key, SectionKeys) = keys;
        SectionTitles = new string[_sections.Length];
        KeyChanges = new bool[_sections.Length];
        for (var i = 0; i < _sections.Length; i++)
        {
            SectionTitles[i] = SectionKeys[i] is not { } k ? _sections[i].Name : _sections[i].Name.Length == 0 ? k.Name() : $"{_sections[i].Name} · {k.Name()}";
            KeyChanges[i] = SectionKeys[i] is not null && (i == 0 || SectionKeys[i] != SectionKeys[i - 1]);
        }

        var chords = track.Chords;
        ChordNames = new string[chords.Count];
        ChordNumerals = new string[chords.Count];
        var pitches = new List<int>(8);
        for (var c = 0; c < chords.Count; c++)
            (ChordNames[c], ChordNumerals[c]) = Label(track, chords[c], KeyAt(chords[c].Time), pitches);

        Phrases = FindPhrases(track);
        Progressions = new string[_sections.Length];
        for (var s = 0; s < _sections.Length; s++) Progressions[s] = Progression(chords, s);

        Arpeggios = Charts.Arpeggios.Find([.. track.Notes.OrderBy(n => n.Time).ThenBy(n => n.String)], track.Tuning, track.Shapes, track.ShapeSpans,
            look: track.Instrument != Instrument.Bass, chords: track.Chords);
        ArpeggioNames = new string[Arpeggios.Length];
        ArpeggioPositions = new ScalePosition[Arpeggios.Length][];
        for (var a = 0; a < Arpeggios.Length; a++)
        {
            var held = Arpeggios[a];
            ArpeggioNames[a] = held.Chord is { } chord ? (KeyAt(held.Start) is { } k ? chord.Name(k) : chord.Name()) : "";
            var positions = new List<ScalePosition>();
            for (var s = 0; s < held.Shape.Frets.Length && s < track.Tuning.Length; s++)
            {
                if (held.Shape.Frets[s] < 0) continue;
                var interval = held.Chord is { } c ? track.Tuning[s] + held.Shape.Frets[s] - c.Root : 0;
                positions.Add(new ScalePosition(s, held.Shape.Frets[s], held.Chord is not null && (interval % 12 + 12) % 12 == 0,
                    held.Chord is { } c2 ? c2.Quality.Degree(interval) : ""));
            }
            ArpeggioPositions[a] = [.. positions];
        }
    }

    /// <summary>The arpeggio held at <paramref name="time"/> or starting within <paramref name="ahead"/> seconds (the
    /// latest to start, when one still rings into the next), or -1.</summary>
    public int ArpeggioAt(double time, double ahead = 0)
    {
        var at = -1;
        for (var i = 0; i < Arpeggios.Length; i++)
        {
            if (Arpeggios[i].Start > time + ahead) break;
            if (Arpeggios[i].End >= time) at = i;
        }
        return at;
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
    private static (string Name, string Numeral) Label(GuitarPart track, Chord chord, MusicalKey? key, List<int> pitches)
    {
        if (chord.Shape < 0 || chord.Shape >= track.Shapes.Count) return ("", "");
        var shape = track.Shapes[chord.Shape];
        pitches.Clear();
        for (var s = 0; s < shape.Frets.Length && s < track.Tuning.Length; s++)
            if (shape.Frets[s] >= 0) pitches.Add(track.Tuning[s] + shape.Frets[s]);
        var span = CollectionsMarshal.AsSpan(pitches);
        // A muted strum has no harmony to name; the chart may still call it something.
        var muted = (chord.Style & ChordStyle.Mute) != 0;
        ChordSymbol? symbol = ChordSymbol.Parse(shape.Name) is { } written && ChordNamer.Fits(written, span) ? written : null;
        if (symbol is null && !muted) symbol = ChordNamer.FromPitches(span);
        if (symbol is not { } chordSymbol) return (shape.Name.Trim(), "");
        var name = key is { } inKey ? chordSymbol.Name(inKey) : chordSymbol.Name();
        return (name, key is { } k && !muted ? k.Numeral(chordSymbol) : "");
    }

    /// <summary>
    /// Runs of single notes (and double stops) outside chords, cut where the player rests a second or a section
    /// begins, each with at least <see cref="PhraseMinimum"/> pitched notes, named by <see cref="ScaleFinder"/>.
    /// </summary>
    private ScalePhrase[] FindPhrases(GuitarPart track)
    {
        var notes = track.Notes.OrderBy(n => n.Time).ThenBy(n => n.String).ToArray();
        var phrases = new List<ScalePhrase>();
        var run = new List<GuitarNote>();
        var end = double.MinValue;
        var section = int.MinValue;

        void Close()
        {
            if (run.Count >= PhraseMinimum && Name(track, run) is { } named)
            {
                var previous = phrases.Count > 0 ? phrases[^1] : null;
                var repeats = previous is not null && previous.Name == named.Name && run[0].Time - previous.End < 8;
                phrases.Add(new ScalePhrase(run[0].Time, end, named.Name, named.Range, repeats, named.Positions, named.Wanders) { Root = named.Root, Scale = named.Scale });
            }
            run.Clear();
        }

        for (var i = 0; i < notes.Length;)
        {
            // Notes struck together.
            var j = i;
            while (j < notes.Length && notes[j].Time - notes[i].Time < 1e-4) j++;
            var time = notes[i].Time;
            var chord = j - i > 2;
            for (var k = i; k < j && !chord; k++) chord = notes[k].Chord >= 0 && !notes[k].Has(Technique.Arpeggio) && j - i > 1;
            var here = SectionAt(time);
            if (chord || time - end > PhraseGap || here != section) Close();
            section = here;
            if (!chord)
                for (var k = i; k < j; k++)
                {
                    if (!Pitched(notes[k])) continue;
                    run.Add(notes[k]);
                    end = Math.Max(end, notes[k].Time + notes[k].Sustain);
                }
            else end = time;
            end = Math.Max(end, time);
            i = j;
        }
        Close();
        return [.. phrases];
    }

    private (string Name, int Root, Scale Scale, PhraseRange Range, ScalePosition[] Positions, bool Wanders)? Name(GuitarPart track, List<GuitarNote> run)
    {
        Span<double> weights = stackalloc double[12];
        for (var i = 0; i < run.Count; i++)
        {
            var note = run[i];
            var next = i + 1 < run.Count ? run[i + 1].Time - note.Time : note.Sustain;
            var pitch = track.Pitch(note);
            weights[(pitch % 12 + 12) % 12] += Math.Clamp(Math.Max(note.Sustain, next), 0.05, 1.0);
        }
        var key = KeyAt(run[0].Time);
        // A part that says its scale (a lesson) is named by it.
        var given = track.Scale is { } ps ? (Root: ps.Root, Scale: new Scale(ps.Name, ps.Intervals)) : ((int Root, Scale Scale)?)null;
        if ((given ?? ScaleFinder.Best(weights, key)) is not { } found) return null;
        var flats = key?.PrefersFlats ?? false;
        var name = $"{(key is { } k ? Harmony.Spell(k, found.Root) : Notes.PitchClass(found.Root, signs: true))} {found.Scale.Name}";

        int first = track.Pitch(run[0]), last = track.Pitch(run[^1]), low = int.MaxValue, high = int.MinValue;
        int lowFret = int.MaxValue, highFret = int.MinValue;
        var open = false;
        foreach (var n in run)
        {
            var p = track.Pitch(n);
            low = Math.Min(low, p);
            high = Math.Max(high, p);
            if (n.Fret <= track.Capo) { open = true; continue; }
            lowFret = Math.Min(lowFret, n.Fret);
            highFret = Math.Max(highFret, n.Fret);
        }
        var wanders = lowFret <= highFret && highFret - lowFret > HandSpan;
        var range = new PhraseRange(first, last, low, high, lowFret, highFret, flats, HandStays: lowFret <= highFret && !wanders);
        return (name, found.Root, found.Scale, range, Positions(track, found.Root, found.Scale, lowFret, highFret, open), wanders);
    }

    /// <summary>
    /// The scale's frets on every string where the passage is played: its frets, widened to a box of at least
    /// <see cref="BoxFrets"/>; the open strings when it plays them.
    /// </summary>
    private static ScalePosition[] Positions(GuitarPart track, int root, Scale scale, int lowFret, int highFret, bool open)
    {
        var capo = track.Capo;
        if (lowFret > highFret) (lowFret, highFret) = (capo + 1, capo + BoxFrets);   // open strings only
        highFret = Math.Max(highFret, lowFret + BoxFrets - 1);
        var positions = new List<ScalePosition>();
        for (var s = 0; s < track.Tuning.Length; s++)
            for (var f = open ? capo : lowFret; f <= highFret; f++)
            {
                if (f > capo && f < lowFret) continue;
                var interval = track.Tuning[s] + f - root;
                if (scale.Has(interval)) positions.Add(new ScalePosition(s, f, (interval % 12 + 12) % 12 == 0, ScaleShapes.Degree(interval, scale.Intervals)));
            }
        return [.. positions];
    }

    private static bool Pitched(GuitarNote n) =>
        !n.Has(Technique.Mute) && !n.Has(Technique.Harmonic) && !n.Has(Technique.PinchHarmonic) && !n.Has(Technique.Ignore);

    /// <summary>A section's chords: names without immediate repeats, the shortest pattern that repeats through them.</summary>
    private string Progression(List<Chord> chords, int section)
    {
        double from = _sections[section].Start, to = section + 1 < _sections.Length ? _sections[section + 1].Start : double.MaxValue;
        var names = new List<int>();
        for (var c = 0; c < chords.Count; c++)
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
