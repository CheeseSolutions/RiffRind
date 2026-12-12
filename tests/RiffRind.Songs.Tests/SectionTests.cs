using RiffRind.Songs.Guitar;

namespace RiffRind.Songs.Tests;

public sealed class SectionTests
{
    private static Song With(double firstNote, params Section[] sections) => new()
    {
        Parts = [new GuitarPart { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64], Notes = [new GuitarNote(firstNote, 0, 3), new GuitarNote(20, 1, 5)] }],
        Sections = [.. sections],
    };

    [Fact]
    public void Notes_before_the_first_marker_get_an_intro()
    {
        var song = With(1.5, new Section("Verse", 8, 20), new Section("Chorus", 20, 30));
        song.CoverStart();
        Assert.Equal(["Intro", "Verse", "Chorus"], song.Sections.Select(s => s.Name));
        Assert.Equal((0.0, 8.0), (song.Sections[0].Start, song.Sections[0].End));
    }

    [Fact]
    public void A_song_whose_sections_start_with_its_notes_is_left_alone()
    {
        var song = With(8, new Section("Verse", 8, 20));
        song.CoverStart();
        Assert.Single(song.Sections);
        var none = With(1);
        none.CoverStart();
        Assert.Empty(none.Sections);
    }

    [Fact]
    public void A_later_intro_marker_keeps_its_name()
    {
        var song = With(0.5, new Section("Intro", 4, 20));
        song.CoverStart();
        Assert.Equal(["Start", "Intro"], song.Sections.Select(s => s.Name));
    }
}
