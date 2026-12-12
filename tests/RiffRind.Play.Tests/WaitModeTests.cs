using RiffRind.Charts.Guitar;
using RiffRind.Charts;
using RiffRind.Play;

namespace RiffRind.Play.Tests;

public sealed class WaitModeTests
{
    [Theory]
    [InlineData(1, 1, true)]
    [InlineData(0, 1, false)]
    [InlineData(1, 2, false)]   // a dyad needs both strings
    [InlineData(2, 3, true)]    // a string of three or four may go unheard
    [InlineData(1, 3, false)]
    [InlineData(3, 4, true)]
    [InlineData(2, 4, false)]
    [InlineData(4, 5, true)]    // three quarters of a bigger chord
    [InlineData(3, 5, false)]
    [InlineData(5, 6, true)]
    [InlineData(4, 6, false)]
    public void A_group_counts_as_played_when_enough_of_its_strings_were_heard(int hits, int strings, bool played) =>
        Assert.Equal(played, PlayDetection.Enough(hits, strings));

    private static NoteGroup[] Groups(params double[] times) => [.. times.Select(t => new NoteGroup(t, 0, 1, [60]))];

    [Fact]
    public void A_stretch_that_starts_inside_its_pickup_is_judged_from_the_pickup()
    {
        // Hurricane's lead: E4+B4 strums, then the run 11-12-11-9-... whose fifth note starts the Riff section.
        var groups = Groups(28.326, 28.567, 28.808, 28.888, 28.968, 29.048, 29.169, 29.289, 29.409);
        Assert.Equal(28.798, PlayDetection.JudgedFrom(groups, 29.289), 3);
    }

    [Fact]
    public void A_stretch_that_starts_after_a_rest_or_inside_a_long_passage_is_judged_from_its_start()
    {
        Assert.Equal(9.99, PlayDetection.JudgedFrom(Groups(8, 9, 10, 10.1), 10), 3);
        // Notes every 0.1 s for 3 s: no pickup, the stretch cuts the passage.
        Assert.Equal(9.99, PlayDetection.JudgedFrom(Groups([.. Enumerable.Range(0, 40).Select(k => 7 + k * 0.1)]), 10), 3);
    }

    [Fact]
    public void Waiting_goes_on_only_where_the_note_to_play_is()
    {
        var groups = Groups(1, 2, 3, 60, 61);
        // Waiting at the note at 60 s (wait mode switched on while paused there).
        Assert.True(PlayDetection.OnTrack(groups, 3, 5, 59.9));
        Assert.True(PlayDetection.OnTrack(groups, 3, 5, 60.1));
        // Restart: the song is back at the top. Following must start again there, not wait at 60 s.
        Assert.False(PlayDetection.OnTrack(groups, 3, 5, 0));
        Assert.False(PlayDetection.OnTrack(groups, 3, 5, 2.5));
        // The first note of the chart: anywhere before it.
        Assert.True(PlayDetection.OnTrack(groups, 0, 5, 0));
        // Everything played: at the end, not back at the top.
        Assert.True(PlayDetection.OnTrack(groups, 5, 5, 61.5));
        Assert.False(PlayDetection.OnTrack(groups, 5, 5, 0));
    }

    [Fact]
    public void A_dyad_played_on_one_string_points_at_the_string_that_is_missing()
    {
        // Hurricane's lead: G string fret 9 (E4) with B string fret 12 (B4); the player picks only the G string.
        var track = new RiffRind.Songs.Guitar.GuitarPart { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64] };
        track.Notes.Add(new RiffRind.Songs.Guitar.GuitarNote { Time = 1, String = 3, Fret = 9 });
        track.Notes.Add(new RiffRind.Songs.Guitar.GuitarNote { Time = 1, String = 4, Fret = 12 });
        var song = new RiffRind.Songs.Song();
        song.Parts.Add(track);
        var results = new NoteResults(new GuitarChart(song, track)) { Next = 0, Waiting = true };
        results.Wrong([64]);
        Assert.True(results.HeardInWrong(0));
        Assert.False(results.HeardInWrong(1));
        results.Wrong();
        Assert.False(results.HeardInWrong(0)); // a wrong note altogether: every note of the group lights up
    }
}
