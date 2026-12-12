using RiffRind.Charts;
using RiffRind.Charts.Guitar;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;

namespace RiffRind.Charts.Tests;

public class SongKeysTests
{
    private static readonly int[] Standard = [40, 45, 50, 55, 59, 64];

    // Open chords in standard tuning, by name.
    private static readonly Dictionary<string, int[]> Frets = new()
    {
        ["G"] = [3, 2, 0, 0, 0, 3],
        ["C"] = [-1, 3, 2, 0, 1, 0],
        ["D"] = [-1, -1, 0, 2, 3, 2],
        ["Em"] = [0, 2, 2, 0, 0, 0],
        ["Am"] = [-1, 0, 2, 2, 1, 0],
        ["E"] = [0, 2, 2, 1, 0, 0],
        ["F"] = [1, 3, 3, 2, 1, 1],
        ["A"] = [-1, 0, 2, 2, 2, 0],
        ["Bm"] = [-1, 2, 4, 4, 3, 2],
    };

    /// <summary>A strummed part: each section repeats its chords, one per second, every chord shape unnamed.</summary>
    private static Song Strummed(params (string Section, string[] Chords, int Times)[] sections)
    {
        var track = new GuitarPart { Name = "Rhythm", Tuning = Standard };
        var song = new Song { Parts = [track] };
        var time = 0.0;
        foreach (var (name, chords, times) in sections)
        {
            var start = time;
            for (var r = 0; r < times; r++)
            {
                foreach (var chord in chords)
                {
                    var frets = Frets[chord];
                    var shape = track.Shapes.FindIndex(s => s.Frets.SequenceEqual(frets));
                    if (shape < 0) { shape = track.Shapes.Count; track.Shapes.Add(new ChordShape("", frets, new int[6])); }
                    track.Chords.Add(new Chord(time, shape, ChordStyle.None, 0.9));
                    for (var s = 0; s < 6; s++)
                        if (frets[s] >= 0) track.Notes.Add(new GuitarNote(time, s, frets[s]) { Sustain = 0.9, Chord = track.Chords.Count - 1 });
                    time += 1;
                }
            }

            song.Sections.Add(new Section(name, start, time));
        }
        return song;
    }

    [Fact]
    public void A_progression_gets_its_key_names_and_numerals()
    {
        var song = Strummed(("Verse", ["G", "Em", "C", "D"], 4), ("Chorus", ["C", "G", "D", "G"], 4));
        var chart = new GuitarChart(song, song.GuitarParts()[0]);
        Assert.Equal("G major", chart.Theory.Key!.Value.Name());
        Assert.Equal(["G", "Em", "C", "D"], chart.Theory.ChordNames.Take(4));
        Assert.Equal(["I", "vi", "IV", "V"], chart.Theory.ChordNumerals.Take(4));
        Assert.Equal("Verse · G major", chart.Theory.SectionTitles[0]);
        Assert.Equal([true, false], chart.Theory.KeyChanges);
    }

    [Fact]
    public void A_minor_song_ending_on_its_tonic_is_minor()
    {
        var song = Strummed(("Verse", ["Am", "F", "C", "G"], 4), ("Outro", ["Am"], 4));
        var chart = new GuitarChart(song, song.GuitarParts()[0]);
        Assert.Equal("A minor", chart.Theory.Key!.Value.Name());
        Assert.Equal(["i", "VI", "III", "VII"], chart.Theory.ChordNumerals.Take(4));
    }

    [Fact]
    public void A_section_in_another_key_changes_key_but_the_relative_minor_does_not()
    {
        var song = Strummed(
            ("Verse", ["G", "C", "D", "G"], 4),
            ("Bridge", ["Em", "Bm", "C", "Em"], 3),
            ("Chorus", ["A", "D", "E", "A"], 4),
            ("Outro", ["G", "C", "D", "G"], 4));
        var chart = new GuitarChart(song, song.GuitarParts()[0]);
        Assert.Equal(["G major", "G major", "A major", "G major"], chart.Theory.SectionKeys.Select(k => k!.Value.Name()));
        Assert.Equal([true, false, true, true], chart.Theory.KeyChanges);
        var chorus = song.Sections[2].Start;
        var first = Array.FindIndex(chart.Chords, c => c.Time >= chorus);
        Assert.Equal(["I", "IV", "V"], chart.Theory.ChordNumerals.Skip(first).Take(3));
    }

    [Fact]
    public void The_charts_own_name_is_kept_when_it_fits_and_replaced_when_it_does_not()
    {
        var song = Strummed(("Verse", ["G", "C", "D", "G"], 2));
        var track = song.GuitarParts()[0];
        track.Shapes[0] = track.Shapes[0] with { Name = "G/B" };   // the charter's spelling: G B D fits it
        track.Shapes[1] = track.Shapes[1] with { Name = "E5" };    // a shape named for another tuning: doesn't fit
        track.Shapes[2] = track.Shapes[2] with { Name = "Dsus" };  // unknown to the app: named from the frets
        var chart = new GuitarChart(song, track);
        Assert.Equal(["G/B", "C", "D"], chart.Theory.ChordNames.Take(3));
    }

    [Fact]
    public void A_song_without_notes_has_no_key()
    {
        var song = new Song { Parts = [new GuitarPart { Tuning = Standard }], Sections = [new Section("Intro", 0, 4)] };
        var chart = new GuitarChart(song, song.GuitarParts()[0]);
        Assert.Null(chart.Theory.Key);
        Assert.Equal("Intro", chart.Theory.SectionTitles[0]);
    }
}

public class ChartTheoryTests
{
    private static readonly int[] Standard = [40, 45, 50, 55, 59, 64];

    [Fact]
    public void A_lick_between_chords_is_named_by_its_scale_with_range_and_frets()
    {
        // Am strummed, then an A minor pentatonic lick in the 5th position going down, then Am again.
        var track = new GuitarPart { Tuning = Standard, Shapes = [new ChordShape("", [-1, 0, 2, 2, 1, 0], new int[6])] };
        void Strum(double t)
        {
            track.Chords.Add(new Chord(t, 0, ChordStyle.None, 1));
            foreach (var (s, f) in new[] { (1, 0), (2, 2), (3, 2), (4, 1), (5, 0) }) track.Notes.Add(new GuitarNote(t, s, f) { Chord = track.Chords.Count - 1 });
        }
        Strum(0);
        (int String, int Fret)[] lick = [(5, 8), (5, 5), (4, 8), (4, 5), (3, 7), (3, 5), (2, 7), (2, 5), (1, 7), (1, 5)];
        for (var i = 0; i < lick.Length; i++) track.Notes.Add(new GuitarNote(2 + i * 0.25, lick[i].String, lick[i].Fret));
        Strum(5);
        var song = new Song { Parts = [track], Sections = [new Section("Verse", 0, 6)] };

        var theory = new GuitarTheory(song, track);
        Assert.Equal("A minor", theory.Key!.Value.Name());
        var phrase = Assert.Single(theory.Phrases);
        var neck = Assert.Single(theory.Necks);
        Assert.Equal("A minor pentatonic", phrase.Name);
        Assert.Equal(new PhraseRange(72, 50, 50, 72, false), phrase.Range);
        Assert.Equal((5, 8, true, false), (neck.LowFret, neck.HighFret, neck.HandStays, neck.Wanders));
        // The pentatonic box in the 5th position: two frets per string, roots (A) on both E strings and the D string.
        Assert.Equal(12, neck.Positions.Length);
        Assert.All(neck.Positions, p => Assert.InRange(p.Fret, 5, 8));
        Assert.Equal([(0, 5), (2, 7), (5, 5)], neck.Positions.Where(p => p.Root).Select(p => (p.String, p.Fret)));
        Assert.Equal(0, theory.PhraseAt(2.5));
        Assert.Equal(0, theory.PhraseAt(1.0, ahead: 2));
        Assert.Equal(-1, theory.PhraseAt(5.5));
    }

    [Fact]
    public void A_progression_is_shown_once_with_its_rounds()
    {
        var track = new GuitarPart { Tuning = Standard };
        int[][] shapes = [[3, 2, 0, 0, 0, 3], [0, 2, 2, 0, 0, 0], [-1, 3, 2, 0, 1, 0], [-1, -1, 0, 2, 3, 2]]; // G Em C D
        foreach (var f in shapes) track.Shapes.Add(new ChordShape("", f, new int[6]));
        for (var i = 0; i < 17; i++) // ends on G, the tonic
        {
            track.Chords.Add(new Chord(i, i % 4, ChordStyle.None, 0.9));
            for (var s = 0; s < 6; s++)
                if (shapes[i % 4][s] >= 0) track.Notes.Add(new GuitarNote(i, s, shapes[i % 4][s]) { Sustain = 0.9, Chord = i });
        }
        var song = new Song { Parts = [track], Sections = [new Section("Verse", 0, 17)] };
        Assert.Equal("G Em C D (I vi IV V) ×4+", new ChartTheory(song, track).Progressions[0]);
    }
}
