using RiffRind.Learn.Guitar;
using RiffRind.Learn.Index;
using RiffRind.Music;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;

namespace RiffRind.Learn.Tests;

public sealed class IndexTests
{
    private static readonly GuitarContext C = GuitarContext.Standard;

    /// <summary>A chart with two sections: power chords, then an easy riff with a gallop.</summary>
    private static Song TwoSections()
    {
        var chart = C.Phrase(100);
        for (var beat = 0; beat < 16; beat++) chart.Chord(beat, "E5", [0, 2, 2], [-1, 1, 1]);
        for (var beat = 16; beat < 32; beat++)
        {
            chart.Note(beat, 0, 3, 0.5);
            chart.Note(beat + 0.5, 0, 5, 0.25);
            chart.Note(beat + 0.75, 0, 3, 0.25);
        }
        var song = chart.Build("test", "");
        var half = 16 * 60 / 100.0;
        song.Sections.Clear();
        song.Sections.Add(new Section("Riff", 0, half));
        song.Sections.Add(new Section("Gallop", half, song.Info.Length));
        return song;
    }

    [Fact]
    public void Facts_count_chord_kinds_and_rhythms_per_section()
    {
        var facts = SongFacts.Of(TwoSections());
        var part = Assert.Single(facts.Parts);
        Assert.Equal(2, part.Sections.Count);
        var (riff, gallop) = (part.Sections[0], part.Sections[1]);
        Assert.Equal(16, riff.Chords);
        Assert.Equal(16, riff.Kinds.GetValueOrDefault("5"));
        Assert.Equal(0, gallop.Chords);
        Assert.Equal(48, gallop.SingleNotes);
        Assert.True(gallop.CountOf(SongFacts.Count.Gallop) >= 15, $"gallops: {gallop.CountOf(SongFacts.Count.Gallop)}");
        Assert.Equal(0, riff.CountOf(SongFacts.Count.Gallop));
        Assert.Equal(1, gallop.Index);
    }

    [Fact]
    public void Queries_find_the_section_that_is_about_the_lesson()
    {
        var english = new Dictionary<string, string>();
        var b = new LessonBuilder("T", C, english);
        var part = SongFacts.Of(TwoSections()).Parts[0];
        var power = Find.Kind(b, "power", ["5"], 8, "{n} power chords");
        var gallops = Find.Counted(b, "gallops", SongFacts.Count.Gallop, 6, "{n} gallops");
        Assert.True(power.Weight(part.Sections[0]) > 0);
        Assert.Equal(0, power.Weight(part.Sections[1]));
        Assert.Equal(0, gallops.Weight(part.Sections[0]));
        Assert.True(gallops.Weight(part.Sections[1]) > 0);
        var what = power.What(part.Sections[0]);
        Assert.Equal("16 power chords", what.Fill(english[what.Key]));
    }

    [Fact]
    public void Palm_muting_and_other_techniques_make_a_section_less_plain_but_not_its_own_topic()
    {
        var plain = new SectionFacts { Notes = 40, Kinds = { ["5"] = 20 } };
        var muted = new SectionFacts { Notes = 40, Kinds = { ["5"] = 20 }, Counts = { ["PalmMute"] = 30, ["Bend"] = 4 } };
        Assert.Equal(0, plain.Extra());
        Assert.Equal(34 / 40.0, muted.Extra(), 6);
        Assert.Equal(30 / 40.0, muted.Extra(["Bend"]), 6);
        var b = new LessonBuilder("T", C, new Dictionary<string, string>());
        Assert.Contains(SongFacts.Count.Shift, Find.Counted(b, "shifts", SongFacts.Count.Shift, 6, "{n} shifts").Topic);
    }

    [Fact]
    public void Beginner_lessons_want_plainer_links_than_later_ones()
    {
        double PlainOf(string id) => ((CheckOutStep)Curriculum.All.Single(l => l.Id == id).Build(C).Steps[^1]).Plain;
        Assert.True(PlainOf("P3.6") > PlainOf("T4.4"));
    }

    [Fact]
    public void A_progression_is_found_by_degrees_in_any_key()
    {
        var b = new LessonBuilder("T", C, new Dictionary<string, string>());
        var q = Find.Progression(b, "p", "I IV V");
        Assert.True(q.Weight(new SectionFacts { Progression = "I IV V I IV V", Key = new Music.MusicalKey(7, false) }) > 0);
        Assert.Equal(0, q.Weight(new SectionFacts { Progression = "I V IV", Key = new Music.MusicalKey(9, false) }));
        var chords = Find.Chords(b, "c", "Em", "Am");
        Assert.True(chords.Weight(new SectionFacts { ChordNames = ["Em", "Am", "C"] }) > chords.Weight(new SectionFacts { ChordNames = ["Em", "Am", "C", "G", "D"] }));
        Assert.Equal(0, chords.Weight(new SectionFacts { ChordNames = ["Em", "C"] }));
    }

    [Fact]
    public void Lessons_with_links_end_with_them_and_their_words_are_in_the_table()
    {
        var english = Curriculum.English;
        var withLinks = Curriculum.All.Where(l => l.Ready && l.Build(C).Steps[^1] is CheckOutStep).ToList();
        Assert.True(withLinks.Count >= 15, $"{withLinks.Count} lessons have links");
        foreach (var lesson in withLinks)
        {
            var step = (CheckOutStep)lesson.Build(C).Steps[^1];
            Assert.NotEmpty(step.Queries);
            foreach (var q in step.Queries)
            {
                var what = q.What(new SectionFacts { Key = new Music.MusicalKey(4, true) });
                Assert.True(english.ContainsKey(what.Key), what.Key);
            }
        }
    }
}

public sealed class FigureSoundTests
{
    private static readonly GuitarContext C = GuitarContext.Standard;

    private static Figure FigureOf(string lesson, string title)
    {
        var english = Curriculum.English;
        return Curriculum.All.Single(l => l.Id == lesson).Build(C).Steps.OfType<ReadStep>()
            .Single(s => english[s.Title.Key] == title).Figure!;
    }

    [Fact]
    public void The_arpeggio_figure_sounds_its_chords_string_by_string()
    {
        var figure = FigureOf("P3.9", "String by string");
        var notes = figure.Sound!.GuitarParts()[0].Notes;
        Assert.Equal(notes.Count, notes.Select(n => n.Time).Distinct().Count());
        Assert.Equal(4, figure.MarkTimes!.Count);
    }

    [Fact]
    public void The_off_beat_figure_plays_notes_between_the_beats()
    {
        var figure = FigureOf("T2.5", "Off the beat");
        var bpm = 70.0;
        Assert.All(figure.MarkTimes!, t => Assert.Equal(0.5, t * bpm / 60 % 1, 6));
    }

    [Fact]
    public void Mark_times_never_outnumber_or_outlast_the_sound()
    {
        foreach (var lesson in Curriculum.All.Where(l => l.Ready))
        {
            foreach (var step in lesson.Build(C).Steps.OfType<ReadStep>())
            {
                if (step.Figure is { MarkTimes: { } times, Sound: { } sound })
                {
                    var end = sound.GuitarParts()[0].Notes.Max(n => n.Time);
                    Assert.True(times.All(t => t <= end + 1e-6), $"{lesson.Id}: a mark after the sound ends");
                    Assert.True(times.Zip(times.Skip(1)).All(x => x.First < x.Second), $"{lesson.Id}: marks out of order");
                }
            }
        }
    }

    [Theory]
    [InlineData(new[] { 40, 45, 50, 55, 59, 64 }, "")]
    [InlineData(new[] { 38, 45, 50, 55, 59, 64 }, "Drop D")]
    [InlineData(new[] { 39, 44, 49, 54, 58, 63 }, "Half-step down")]
    [InlineData(new[] { 38, 43, 48, 53, 57, 62 }, "Full-step down")]
    [InlineData(new[] { 38, 43, 50, 55, 59, 62 }, "Open G")]
    [InlineData(new[] { 35, 40, 45, 50, 55, 59, 64 }, "")]
    [InlineData(new[] { 36, 43, 48, 53, 57, 62 }, "Drop C")]
    [InlineData(new[] { 38, 45, 50, 55, 57, 62 }, "DADGAD")]
    [InlineData(new[] { 40, 45, 50, 55, 59, 63 }, "other")]
    public void Tunings_are_named(int[] tuning, string name) =>
        Assert.Equal(name, Index.SongFacts.TuningName(tuning, Music.Instrument.Guitar));
}
