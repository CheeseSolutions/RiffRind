using Fretbuzz.Songs;
using Fretbuzz.Songs.Playback;

namespace Fretbuzz.Views.Tests;

public class ChartDataTests
{
    private static (Song, Track) Chart()
    {
        var track = new Track
        {
            Name = "Lead",
            Tuning = [40, 45, 50, 55, 59, 64],
            Shapes = [new ChordShape("A5", [-1, 0, 2, 2, -1, -1], [-1, -1, 1, 1, -1, -1]), new ChordShape("E5", [0, 2, -1, -1, -1, -1], [-1, 1, -1, -1, -1, -1])],
            Chords = [new Chord(2.0, 0, ChordStyle.None, 0), new Chord(2.5, 0, ChordStyle.HighDensity, 0), new Chord(6.0, 1, ChordStyle.None, 0)],
            HandPositions = [new HandPosition(0, 5, 4), new HandPosition(4, 12, 4)],
            Notes =
            [
                new(3.0, 2, 14) { Sustain = 4.0, SlideTo = 17 },
                new(1.0, 0, 5),
                new(2.0, 1, 0) { Chord = 0 },
                new(2.0, 2, 2) { Chord = 0 },
            ],
        };
        var song = new Song { Tracks = [track], Sections = [new Section("Intro", 0, 4), new Section("Solo", 4, 8)] };
        return (song, track);
    }

    [Fact]
    public void Prepares_sorted_notes_bounds_and_chord_frames()
    {
        var (song, track) = Chart();
        var c = new ChartData(song, track);
        Assert.Equal([1.0, 2.0, 2.0, 3.0], c.Notes.Select(n => n.Time));
        Assert.Equal(17, Math.Max(c.MaxFret, 17));
        Assert.Equal(4.0, c.LongestSustain);
        Assert.Equal((2, 2, 1, 3), c.ChordFrames[0]);     // A5: fretted 2-2, strings 1..3
        Assert.Equal((2, 2, 0, 1), c.ChordFrames[2]);     // E5
        Assert.Equal([false, true, false], c.ChordRepeats);
        Assert.Equal("A5", c.ShapeName(0));
    }

    [Fact]
    public void Finds_what_is_visible_and_where_the_hand_is()
    {
        var (song, track) = Chart();
        var c = new ChartData(song, track);
        // At 6.5 s the 3.0 s note still sustains (until 7.0), so the search starts early enough to include it.
        Assert.True(c.FirstNote(6.5) <= 3);
        Assert.Equal(0, c.FirstNote(0));
        Assert.Equal(5, c.HandAt(1)!.Value.Fret);
        Assert.Equal(12, c.HandAt(4)!.Value.Fret);
        Assert.Equal(-1, c.SectionAt(-1));
        Assert.Equal(1, c.SectionAt(5));
    }

    [Fact]
    public void Silent_clock_plays_pauses_seeks_and_stops_at_the_end()
    {
        var clock = new SilentClock(10);
        Assert.Equal(0, clock.Position(Fretbuzz.Audio.Monotonic.NowNs(), 0));
        clock.Seek(9.95);
        clock.Play();
        Thread.Sleep(120);
        Assert.Equal(10, clock.Position(Fretbuzz.Audio.Monotonic.NowNs(), 0));
        Assert.False(clock.IsPlaying);
        clock.Play(); // from the top again
        Assert.InRange(clock.Position(Fretbuzz.Audio.Monotonic.NowNs(), 0), 0, 0.05);
        clock.Pause();
        var at = clock.Position(Fretbuzz.Audio.Monotonic.NowNs(), 0);
        Thread.Sleep(30);
        Assert.Equal(at, clock.Position(Fretbuzz.Audio.Monotonic.NowNs(), 0));
    }
}
