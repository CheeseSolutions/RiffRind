using RiffRind.Charts;
using RiffRind.Charts.Keyboard;
using RiffRind.Music;
using RiffRind.Play.Keyboard;
using RiffRind.Songs;
using RiffRind.Songs.Keyboard;

namespace RiffRind.Play.Tests;

/// <summary>The judge of an instrument that reports its notes (a keyboard), fed by hand on a clock of the test's own.</summary>
public sealed class KeyEventJudgeTests
{
    private sealed class Feed : INoteFeed
    {
        public readonly List<INoteSink> Sinks = [];
        public bool Connected { get; set; } = true;
        public void Add(INoteSink sink) => Sinks.Add(sink);
        public void Remove(INoteSink sink) => Sinks.Remove(sink);
    }

    private const long Ms = 1_000_000;
    private long _now;
    private readonly Feed _feed = new();

    /// <summary>C, D, a C major triad, then a held E (two seconds).</summary>
    private static Chart Chart()
    {
        var part = new KeyboardPart { Name = "Keys" };
        part.Notes.AddRange([new(1, 0.4, 60), new(1.5, 0.4, 62), new(2, 0.4, 60), new(2, 0.4, 64), new(2, 0.4, 67), new(3, 2, 64)]);
        return ChartFactory.Make(Song.Steady(new SongInfo { Title = "Keys", Length = 6 }, part, 120, 4, 12), part);
    }

    private KeyEventJudge Judge()
    {
        var judge = new KeyEventJudge(_feed, () => _now);
        Assert.True(judge.Start());
        return judge;
    }

    private static List<NoteVerdict> Take(KeyEventJudge judge)
    {
        var all = new List<NoteVerdict>();
        while (judge.TryTake(out var v)) all.Add(v);
        return all;
    }

    private static void Press(KeyEventJudge judge, int pitch, long atMs) => judge.Send(NoteEvent.Down(pitch, 90, atMs * Ms));
    private static void Release(KeyEventJudge judge, int pitch, long atMs) => judge.Send(NoteEvent.Up(pitch, atMs * Ms));

    [Fact]
    public void A_keyboard_part_gets_a_chart_with_groups_from_its_keys()
    {
        var chart = Chart();
        Assert.Equal(4, chart.Groups.Length);
        Assert.Equal([60, 64, 67], chart.Groups[2].Midis);
        Assert.Equal(InstrumentKind.Keyboard, chart.Part.Instrument.Kind);
        Assert.Equal(PartRole.Keys, chart.Part.Role);
    }

    [Fact]
    public void It_listens_only_while_there_is_a_device()
    {
        _feed.Connected = false;
        using var judge = new KeyEventJudge(_feed, () => _now);
        Assert.False(judge.Available);
        Assert.False(judge.Start());
        _feed.Connected = true;
        Assert.True(judge.Start());
        Assert.Single(_feed.Sinks);
        judge.Stop();
        Assert.Empty(_feed.Sinks);
    }

    [Fact]
    public void A_key_struck_near_its_time_is_a_hit_with_its_timing()
    {
        var chart = Chart();
        using var judge = Judge();
        judge.ExpectGroup(chart, 0, 1000 * Ms, 1500 * Ms);
        Press(judge, 60, 1030);
        var verdict = Assert.Single(Take(judge));
        Assert.Equal((0, 60, true, 1), (verdict.Id, verdict.Pitch, verdict.Hit, verdict.Size));
        Assert.Equal(0.03, verdict.TimingError, 6);
        Assert.Equal(-1, verdict.Attack);
    }

    [Fact]
    public void Early_is_negative_and_too_early_is_not_the_note()
    {
        var chart = Chart();
        using var judge = Judge();
        judge.ExpectGroup(chart, 0, 1000 * Ms, 1500 * Ms);
        Press(judge, 60, 880); // 120 ms early: outside the window
        Assert.Empty(Take(judge));
        Press(judge, 60, 950);
        Assert.Equal(-0.05, Assert.Single(Take(judge)).TimingError, 6);
    }

    [Fact]
    public void A_wrong_key_or_no_key_is_a_miss_once_the_time_is_over()
    {
        var chart = Chart();
        using var judge = Judge();
        judge.ExpectGroup(chart, 0, 1000 * Ms, 1500 * Ms);
        Press(judge, 61, 1000);
        _now = 1090 * Ms;
        judge.Update();
        Assert.Empty(Take(judge)); // still in time
        _now = 1101 * Ms;
        judge.Update();
        var verdict = Assert.Single(Take(judge));
        Assert.Equal((0, 60, false), (verdict.Id, verdict.Pitch, verdict.Hit));
    }

    [Fact]
    public void A_chord_is_judged_key_by_key()
    {
        var chart = Chart();
        using var judge = Judge();
        judge.ExpectGroup(chart, 2, 2000 * Ms, 3000 * Ms);
        Press(judge, 60, 1990);
        Press(judge, 67, 2010);
        _now = 2200 * Ms;
        judge.Update();
        var verdicts = Take(judge);
        Assert.Equal([(60, true), (67, true), (64, false)], verdicts.Select(v => (v.Pitch, v.Hit)));
        Assert.All(verdicts, v => Assert.Equal(3, v.Size));
    }

    [Fact]
    public void A_key_struck_twice_plays_one_note_and_the_next_of_its_pitch()
    {
        var chart = Chart();
        using var judge = Judge();
        judge.ExpectGroup(chart, 0, 1000 * Ms, 1500 * Ms); // C
        judge.ExpectGroup(chart, 2, 1080 * Ms, 3000 * Ms); // a chord with a C, close by
        Press(judge, 60, 1010);
        Press(judge, 60, 1070);
        Assert.Equal([0, 2], Take(judge).Select(v => v.Id));
    }

    [Fact]
    public void A_hold_wants_its_key_down_where_it_is_checked()
    {
        var chart = Chart();
        Assert.NotEmpty(chart.Holds);
        var hold = Array.FindIndex(chart.Holds, h => (int)h.Midi == 64 && h.Time > 3);
        Assert.True(hold >= 0);
        using var judge = Judge();

        Press(judge, 64, 3000);
        judge.ExpectHold(chart, hold, 4000 * Ms);
        _now = 4000 * Ms;
        judge.Update();
        Assert.True(Assert.Single(Take(judge)) is { Kind: NoteVerdictKind.Hold, Hit: true });

        // Let go a moment before the check: still held. Let go long before: not.
        Release(judge, 64, 4450);
        judge.ExpectHold(chart, hold, 4500 * Ms);
        _now = 4500 * Ms;
        judge.Update();
        Assert.True(Assert.Single(Take(judge)).Hit);
        judge.ExpectHold(chart, hold, 4900 * Ms);
        _now = 4900 * Ms;
        judge.Update();
        Assert.False(Assert.Single(Take(judge)).Hit);
    }

    [Fact]
    public void Following_takes_every_strike_as_an_attack_on_the_next_note()
    {
        var chart = Chart();
        using var judge = Judge();
        judge.Follow(chart, 0, chart.Groups.Length);

        Press(judge, 62, 100); // wrong: the song wants C
        var wrong = Assert.Single(Take(judge));
        Assert.Equal((0, 60, false, 0L), (wrong.Id, wrong.Pitch, wrong.Hit, wrong.Attack));

        Press(judge, 60, 500);
        var right = Assert.Single(Take(judge));
        Assert.Equal((0, true, 1L), (right.Id, right.Hit, right.Attack));

        Press(judge, 62, 5000); // whenever it comes
        Assert.Equal((1, true, 2L), Take(judge).Select(v => (v.Id, v.Hit, v.Attack)).Single());
    }

    [Fact]
    public void Following_gathers_a_chord_from_keys_struck_together()
    {
        var chart = Chart();
        using var judge = Judge();
        judge.Follow(chart, 2, chart.Groups.Length);

        // Two of three keys, then nothing: by the shared rule (all but one of three) the chord is played.
        Press(judge, 60, 1000);
        Press(judge, 64, 1020);
        Assert.Empty(Take(judge));
        _now = 1100 * Ms;
        judge.Update();
        var partial = Take(judge);
        Assert.Equal([(60, true), (64, true), (67, false)], partial.Select(v => (v.Pitch, v.Hit)));
        Assert.Single(partial.Select(v => v.Attack).Distinct());

        // The next group is the held E.
        Press(judge, 64, 2000);
        Assert.Equal(3, Assert.Single(Take(judge)).Id);
    }

    [Fact]
    public void Following_a_chord_with_a_wrong_key_in_it_is_not_the_chord()
    {
        var chart = Chart();
        using var judge = Judge();
        judge.Follow(chart, 2, chart.Groups.Length);
        Press(judge, 60, 1000);
        Press(judge, 64, 1010);
        Press(judge, 66, 1020); // F♯ for G
        _now = 1100 * Ms;
        judge.Update();
        Assert.All(Take(judge), v => Assert.False(v.Hit));

        // All three, struck over 40 ms: played at once, no waiting for the span.
        Press(judge, 60, 2000);
        Press(judge, 64, 2020);
        Press(judge, 67, 2040);
        var played = Take(judge);
        Assert.Equal(3, played.Count);
        Assert.All(played, v => Assert.True(v.Hit));
    }

    [Fact]
    public void Wait_mode_plays_the_demo_through_with_the_keys_it_asks_for()
    {
        var song = KeyboardDemo.Build();
        var chart = ChartFactory.Make(song, song.Parts[0]);
        using var judge = Judge();
        judge.Follow(chart, 0, chart.Groups.Length);
        long at = 0;
        var played = 0;
        foreach (var group in chart.Groups)
        {
            foreach (var pitch in group.Midis) Press(judge, pitch, at);
            at += 200;
            foreach (var pitch in group.Midis) Release(judge, pitch, at - 50);
            var verdicts = Take(judge);
            Assert.Equal(group.Midis.Length, verdicts.Count);
            Assert.All(verdicts, v => Assert.True(v.Hit));
            played++;
        }
        Assert.Equal(chart.Groups.Length, played);
    }

    [Fact]
    public void Clearing_forgets_what_was_expected()
    {
        var chart = Chart();
        using var judge = Judge();
        judge.ExpectGroup(chart, 0, 1000 * Ms, 1500 * Ms);
        judge.Follow(chart, 0, 2);
        judge.Clear();
        Press(judge, 60, 1000);
        _now = 2000 * Ms;
        judge.Update();
        Assert.Empty(Take(judge));
    }
}
