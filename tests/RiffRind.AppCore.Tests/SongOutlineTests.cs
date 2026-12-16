using RiffRind.Songs;
using RiffRind.Songs.Guitar;
using RiffRind.Songs.Keyboard;

namespace RiffRind.AppCore.Tests;

public class SongOutlineTests
{
    private static readonly ChordShape Em = new("Em", [0, 2, 2, 0, 0, 0], [0, 2, 3, 0, 0, 0]), G = new("G", [3, 2, 0, 0, 0, 3], [2, 1, 0, 0, 0, 3]);

    /// <summary>Two verses of chords around a rest, then a solo: an E minor pentatonic run with two pinch harmonics.</summary>
    private static (Song Song, GuitarPart Part) Make()
    {
        var part = new GuitarPart { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64], Shapes = [Em, G] };
        void Strum(double time, int shape)
        {
            part.Chords.Add(new Chord(time, shape, ChordStyle.None, 0.5));
            var frets = part.Shapes[shape].Frets;
            for (var s = 0; s < frets.Length; s++)
                if (frets[s] >= 0) part.Notes.Add(new GuitarNote { Time = time, String = s, Fret = frets[s], Sustain = 0.5, Chord = part.Chords.Count - 1, SlideTo = -1, UnpitchedSlideTo = -1 });
        }
        for (var i = 0; i < 4; i++) { Strum(i, i % 2); Strum(20 + i, 0); }
        (int String, int Fret)[] run = [(5, 12), (5, 15), (4, 12), (4, 15), (3, 12), (3, 14), (2, 12), (2, 14)];
        for (var i = 0; i < run.Length; i++)
            part.Notes.Add(new GuitarNote { Time = 30 + i * 0.25, String = run[i].String, Fret = run[i].Fret, Sustain = 0.2, Chord = -1, SlideTo = -1, UnpitchedSlideTo = -1, Techniques = i < 2 ? Technique.PinchHarmonic : Technique.None });
        var song = new Song { Parts = { part }, Sections = { new("Verse", 0, 10), new("No guitar", 10, 20), new("Verse", 20, 30), new("Solo", 30, 40) } };
        return (song, part);
    }

    [Fact]
    public void Sections_say_what_they_are_about()
    {
        var (song, part) = Make();
        var sections = SongOutline.Of(song, part).Sections;
        Assert.Equal(["Verse 1", "No guitar", "Verse 2", "Solo"], sections.Select(s => s.Name));
        Assert.Equal([SectionSubject.Chords, SectionSubject.Rest, SectionSubject.Chords, SectionSubject.Scale], sections.Select(s => s.Subject));
        Assert.Equal([4, 0, 4, 8], sections.Select(s => s.Attacks)); // a chord counts once
        Assert.False(sections[1].IsPlayed);
    }

    [Fact]
    public void A_sections_chords_come_once_with_the_songs_own_shape()
    {
        var (song, part) = Make();
        var verse = SongOutline.Of(song, part).Sections[0];
        Assert.Equal([("Em", Em), ("G", G)], verse.Chords.Select(c => (c.Name, c.Shape!)));
        Assert.StartsWith("Em G", verse.Progression);
    }

    [Fact]
    public void Techniques_are_the_ones_a_player_means()
    {
        var (song, part) = Make();
        var sections = SongOutline.Of(song, part).Sections;
        Assert.Equal([new TechniqueCount(nameof(Technique.PinchHarmonic), 2)], sections[3].Techniques);
        Assert.DoesNotContain(sections[0].Techniques, t => t.Name is "Strum" or "Offbeat"); // counted for lessons, no news to a player
    }

    [Fact]
    public void A_keyboard_part_has_an_outline_without_shapes()
    {
        var part = new KeyboardPart { Name = "Piano", ChordNames = { (0, "C") } };
        foreach (var pitch in new[] { 60, 64, 67 }) part.Notes.Add(new KeyboardNote { Time = 0, Pitch = pitch, Length = 1 });
        var song = new Song { Parts = { part }, Sections = { new("A", 0, 4) } };
        var section = Assert.Single(SongOutline.Of(song, part).Sections);
        Assert.Equal(1, section.Attacks);
        var chord = Assert.Single(section.Chords);
        Assert.Null(chord.Shape);
        Assert.Empty(section.Techniques);
    }

    [Fact]
    public void Only_repeated_names_are_numbered() =>
        Assert.Equal(["Intro", "Verse 1", "Solo", "Verse 2"], SongOutline.Numbered(["Intro", "Verse", "Solo", "Verse"]));
}
