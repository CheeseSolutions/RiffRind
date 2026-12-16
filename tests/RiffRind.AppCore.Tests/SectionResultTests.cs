using RiffRind.Charts;
using RiffRind.Play;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;

namespace RiffRind.AppCore.Tests;

public sealed class SectionResultTests
{
    /// <summary>Three sections of ten seconds with a note a second.</summary>
    private static (Song Song, NoteResults Results) Played(Func<int, bool?> hit)
    {
        var part = new GuitarPart
        {
            Name = "Lead",
            Tuning = [40, 45, 50, 55, 59, 64],
            Notes = [.. Enumerable.Range(0, 30).Select(i => new GuitarNote(i + 0.5, 1, 3) { Sustain = 0.1 })],
        };
        var song = new Song
        {
            Info = new SongInfo { Title = "Test", Length = 30 },
            Parts = [part],
            Sections = [new Section("Intro", 0, 10), new Section("Verse", 10, 20), new Section("Solo", 20, 30)],
        };
        var results = new NoteResults(ChartFactory.Make(song, part));
        for (var i = 0; i < 30; i++)
            if (hit(i) is { } h) results.Set(i, h, 0, 0);
        return (song, results);
    }

    [Fact]
    public void Each_section_is_scored_by_its_own_notes_and_the_lowest_is_the_one_to_practice()
    {
        var (song, results) = Played(i => i < 10 || (i < 20 ? i % 2 == 0 : i % 5 != 0));
        var sections = SectionResult.Of(song, results);
        Assert.Equal([new NoteScore(10, 10), new NoteScore(5, 10), new NoteScore(8, 10)], sections.Select(s => s.Score));
        Assert.Equal([BestGrade.Good, BestGrade.Poor, BestGrade.Fair], sections.Select(s => s.Grade));
        Assert.Equal(1, SectionResult.Weakest(sections)?.Index);
        Assert.Equal(new NoteScore(23, 30), results.Score());
    }

    [Fact]
    public void A_section_that_was_hardly_played_says_nothing_and_a_good_run_has_no_weakest()
    {
        var (song, results) = Played(i => i < 20 ? true : i < 22 ? false : null);
        var sections = SectionResult.Of(song, results);
        Assert.Equal(BestGrade.None, sections[2].Grade);
        Assert.Null(SectionResult.Weakest(sections));
    }
}
