using RiffRind.Learn.Index;
using RiffRind.Music;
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
    public void A_section_leads_to_the_lessons_about_it()
    {
        var (song, part) = Make();
        var outline = SongOutline.Of(song, part);
        var solo = SongLessons.Of(outline.Sections[3], InstrumentKind.Guitar, _ => false);
        Assert.Equal([(SubjectKind.Scale, "T5.4"), (SubjectKind.Technique, "P8.2")], solo.Select(a => (a.Kind, a.Lesson!.Id)));
        Assert.Equal(2, solo[1].Count); // one is enough: a lesson itself looks for plenty of them
        Assert.DoesNotContain(solo, a => a.Done);
    }

    [Fact]
    public void The_first_lesson_not_done_is_offered_and_what_is_learned_comes_last()
    {
        var (song, part) = Make();
        var whole = SongOutline.Of(song, part).Whole;
        var after = SongLessons.Of(whole, InstrumentKind.Guitar, id => id == "T5.4", missingFirst: true);
        Assert.Equal("T5.8", after.Single(a => a.Kind == SubjectKind.Scale).Lesson!.Id); // the next one about it
        var all = SongLessons.Of(whole, InstrumentKind.Guitar, id => id is "T5.4" or "T5.8", missingFirst: true);
        Assert.Equal(("T5.4", true), (all[^1].Lesson!.Id, all[^1].Done));
        Assert.False(all[0].Done);
    }

    [Theory]
    [InlineData(SubjectKind.Chord, "7sus4", "T4.5")]
    [InlineData(SubjectKind.Chord, "5", "P3.6")]
    [InlineData(SubjectKind.Progression, "I IV V", "T6.3")]
    public void The_lesson_about_little_else_comes_first(SubjectKind kind, string name, string lesson) =>
        Assert.Equal(lesson, LessonsAbout.Of(new Subject(kind, name))[0].Id);

    [Fact]
    public void A_keyboard_player_is_not_sent_to_guitar_lessons()
    {
        var (song, part) = Make();
        Assert.All(SongLessons.Of(SongOutline.Of(song, part).Whole, InstrumentKind.Keyboard, _ => false), a => Assert.Null(a.Lesson));
    }

    /// <summary>What a song can show without a lesson about it: a lesson written for one of these takes it off the list.
    /// (Chords and scales can be looked up in the Reference.)</summary>
    [Fact]
    public void What_has_no_lesson_is_known()
    {
        string[] Without(SubjectKind kind, IEnumerable<string> names) => [.. names.Where(n => LessonsAbout.Of(new Subject(kind, n)).Count == 0).Order()];
        Assert.Equal([nameof(Technique.Pop), nameof(Technique.Slap)], Without(SubjectKind.Technique, SongOutline.Told));
        Assert.Equal(["locrian"], Without(SubjectKind.Scale, Learn.Reference.Scales.Select(s => s.Name)));
        Assert.Equal([""], Without(SubjectKind.Chord, ChordQuality.All.Select(q => q.Suffix))); // plain major
    }

    [Theory]
    [InlineData("i5 VI5 VII5 i5", "i VI VII")] // power chords stand for their degrees
    [InlineData("I IV V I", "I IV V")]
    [InlineData("iii vii°", null)]
    public void A_progression_finds_the_longest_one_with_a_lesson(string numerals, string? found) =>
        Assert.Equal(found, LessonsAbout.Progression(numerals)?.Degrees);

    [Fact]
    public void Only_repeated_names_are_numbered() =>
        Assert.Equal(["Intro", "Verse 1", "Solo", "Verse 2"], SongOutline.Numbered(["Intro", "Verse", "Solo", "Verse"]));
}
