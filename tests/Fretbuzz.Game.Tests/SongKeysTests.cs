using Fretbuzz.Songs;

namespace Fretbuzz.Game.Tests;

public class SongKeysTests
{
    private static readonly int[] Standard = [40, 45, 50, 55, 59, 64];

    // Open chords in standard tuning, by name.
    private static readonly Dictionary<string, int[]> Frets = new()
    {
        ["G"] = [3, 2, 0, 0, 0, 3], ["C"] = [-1, 3, 2, 0, 1, 0], ["D"] = [-1, -1, 0, 2, 3, 2], ["Em"] = [0, 2, 2, 0, 0, 0],
        ["Am"] = [-1, 0, 2, 2, 1, 0], ["E"] = [0, 2, 2, 1, 0, 0], ["F"] = [1, 3, 3, 2, 1, 1], ["A"] = [-1, 0, 2, 2, 2, 0],
        ["Bm"] = [-1, 2, 4, 4, 3, 2],
    };

    /// <summary>A strummed part: each section repeats its chords, one per second, every chord shape unnamed.</summary>
    private static Song Strummed(params (string Section, string[] Chords, int Times)[] sections)
    {
        var track = new Track { Name = "Rhythm", Tuning = Standard };
        var song = new Song { Tracks = [track] };
        var time = 0.0;
        foreach (var (name, chords, times) in sections)
        {
            var start = time;
            for (var r = 0; r < times; r++)
                foreach (var chord in chords)
                {
                    var frets = Frets[chord];
                    var shape = track.Shapes.FindIndex(s => s.Frets.SequenceEqual(frets));
                    if (shape < 0) { shape = track.Shapes.Count; track.Shapes.Add(new ChordShape("", frets, new int[6])); }
                    track.Chords.Add(new Chord(time, shape, ChordStyle.None, 0.9));
                    for (var s = 0; s < 6; s++)
                        if (frets[s] >= 0) track.Notes.Add(new Note(time, s, frets[s]) { Sustain = 0.9, Chord = track.Chords.Count - 1 });
                    time += 1;
                }
            song.Sections.Add(new Section(name, start, time));
        }
        return song;
    }

    [Fact]
    public void A_progression_gets_its_key_names_and_numerals()
    {
        var song = Strummed(("Verse", ["G", "Em", "C", "D"], 4), ("Chorus", ["C", "G", "D", "G"], 4));
        var chart = new ChartData(song, song.Tracks[0]);
        Assert.Equal("G major", chart.Key!.Value.Name());
        Assert.Equal(["G", "Em", "C", "D"], chart.ChordNames.Take(4));
        Assert.Equal(["I", "vi", "IV", "V"], chart.ChordNumerals.Take(4));
        Assert.Equal("Verse · G major", chart.SectionTitles[0]);
        Assert.Equal([true, false], chart.KeyChanges);
    }

    [Fact]
    public void A_minor_song_ending_on_its_tonic_is_minor()
    {
        var song = Strummed(("Verse", ["Am", "F", "C", "G"], 4), ("Outro", ["Am"], 4));
        var chart = new ChartData(song, song.Tracks[0]);
        Assert.Equal("A minor", chart.Key!.Value.Name());
        Assert.Equal(["i", "VI", "III", "VII"], chart.ChordNumerals.Take(4));
    }

    [Fact]
    public void A_section_in_another_key_changes_key_but_the_relative_minor_does_not()
    {
        var song = Strummed(
            ("Verse", ["G", "C", "D", "G"], 4),
            ("Bridge", ["Em", "Bm", "C", "Em"], 3),
            ("Chorus", ["A", "D", "E", "A"], 4),
            ("Outro", ["G", "C", "D", "G"], 4));
        var chart = new ChartData(song, song.Tracks[0]);
        Assert.Equal(["G major", "G major", "A major", "G major"], chart.SectionKeys.Select(k => k!.Value.Name()));
        Assert.Equal([true, false, true, true], chart.KeyChanges);
        var chorus = song.Sections[2].Start;
        var first = Array.FindIndex(chart.Chords, c => c.Time >= chorus);
        Assert.Equal(["I", "IV", "V"], chart.ChordNumerals.Skip(first).Take(3));
    }

    [Fact]
    public void The_charts_own_name_is_kept_when_it_fits_and_replaced_when_it_does_not()
    {
        var song = Strummed(("Verse", ["G", "C", "D", "G"], 2));
        var track = song.Tracks[0];
        track.Shapes[0] = track.Shapes[0] with { Name = "G/B" };   // the charter's spelling: G B D fits it
        track.Shapes[1] = track.Shapes[1] with { Name = "E5" };    // a shape named for another tuning: doesn't fit
        track.Shapes[2] = track.Shapes[2] with { Name = "Dsus" };  // unknown to the app: named from the frets
        var chart = new ChartData(song, track);
        Assert.Equal(["G/B", "C", "D"], chart.ChordNames.Take(3));
    }

    [Fact]
    public void A_song_without_notes_has_no_key()
    {
        var song = new Song { Tracks = [new Track { Tuning = Standard }], Sections = [new Section("Intro", 0, 4)] };
        var chart = new ChartData(song, song.Tracks[0]);
        Assert.Null(chart.Key);
        Assert.Equal("Intro", chart.SectionTitles[0]);
    }
}
