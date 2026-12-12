using RiffRind.Audio.Engine;
using RiffRind.Audio.Files;
using RiffRind.Charts;
using RiffRind.Charts.Guitar;
using RiffRind.Music;
using RiffRind.Songs;
using RiffRind.Songs.Library;
using RiffRind.Songs.Sync;
using RiffRind.Synth;
using RiffRind.Tests.Tones;

namespace RiffRind.Play.Tests;

/// <summary>
/// A part that is only pitches goes from a song to a score and to its theory labels without anything of the guitar's
/// (cleanup 4, ADR 0019): the chart, the groups to judge, wait mode, judging in time, keys and chord names.
/// </summary>
public sealed class AnyInstrumentTests
{
    private sealed class NoStreams : IEngineStreams
    {
        public NativeFloatRing CreateTap(in TapSpec spec) => throw new NotSupportedException();
        public void DestroyTap(NativeFloatRing tap) { }
        public SongStream CreateSongStream(int frames) => throw new NotSupportedException();
        public void DestroySongStream(SongStream stream) { }
        public NativeFloatRing CreateFeed(int input, int frames) => throw new NotSupportedException();
        public void DestroyFeed(NativeFloatRing feed) { }
    }

    private sealed class Settings : ISessionSettings, IPlayerSettings
    {
        public float SongVolumeDb => 0;
        public double AudioOffsetMs => 0;
        public double VideoOffsetMs => 0;
        public bool Detection => true;
    }

    /// <summary>C major up and down in eighths from <paramref name="start"/>, then C, F, G and C as named triads.</summary>
    private static TonePart Part(double start = 1)
    {
        var part = new TonePart { Name = "Tones", Role = PartRole.Lead };
        int[] scale = [60, 62, 64, 65, 67, 69, 71, 72, 71, 69, 67, 65, 64, 62, 60];
        var at = start;
        foreach (var pitch in scale) { part.Notes.Add((at, 0.2, pitch)); at += 0.25; }
        foreach (var (name, root) in new[] { ("C", 48), ("F", 53), ("G", 55), ("C", 48) })
        {
            foreach (var tone in new[] { 0, 4, 7 }) part.Notes.Add((at, 0.9, root + tone));
            part.Named.Add((at, name));
            at += 1;
        }
        return part;
    }

    private static SongSession Open(Song song)
    {
        var status = new EngineStatus { State = EngineState.Running, SampleRate = 48000, Frames = 64 };
        var session = new SongSession(new NoStreams(), () => status, new Settings(), new AudioDecoders([]));
        session.Open(new LibraryEntry { Path = "test:tones", Title = song.Info.Title, Format = "test" }, song, [new(0)]);
        return session;
    }

    [Fact]
    public void A_part_of_pitches_gets_a_plain_chart_with_groups_to_judge()
    {
        var part = Part();
        var chart = ChartFactory.Make(part.AsSong(), part);
        Assert.IsNotType<GuitarChart>(chart);
        Assert.Equal(27, chart.Sounds.Length);
        Assert.Equal(19, chart.Groups.Length); // 15 single notes, 4 chords
        Assert.Equal([48, 52, 55], chart.Groups[15].Midis);
        Assert.Equal(1, chart.Groups[0].Time, 6);
    }

    [Fact]
    public void A_guitar_part_played_on_keys_is_judged_and_named_alike_without_a_guitarists_hands()
    {
        var part = new Songs.Guitar.GuitarPart
        {
            Name = "Lead",
            Tuning = [40, 45, 50, 55, 59, 64],
            Notes = [new(1, 1, 3) { Sustain = 0.4 }, new(2, 2, 2) { Sustain = 0.4 }, new(3, 3, 0) { Sustain = 0.4 }, new(4, 1, 3) { Sustain = 0.4 }],
        };
        var song = new Song { Parts = [part] };
        var own = ChartFactory.Make(song, part, new PlayedBy(On: InstrumentKind.Guitar));
        var onKeys = ChartFactory.Make(song, (Part)part, new PlayedBy(On: InstrumentKind.Keyboard));
        Assert.IsType<GuitarChart>(own);
        Assert.IsNotType<GuitarChart>(onKeys);
        Assert.Equal(own.Groups.Select(g => g.Midis[0]), onKeys.Groups.Select(g => g.Midis[0]));
        Assert.Equal(own.Theory.Key, onKeys.Theory.Key);
        Assert.Equal(InstrumentKind.Keyboard, onKeys.PlayedBy.On);

        // And it sounds as the keys do, not as a guitar.
        var guitar = PartSynth.Render(part, 0, 5, 48000);
        var keys = PartSynth.Render(part, 0, 5, 48000, on: InstrumentKind.Keyboard);
        Assert.Contains(keys, x => Math.Abs(x) > 0.01f);
        Assert.NotEqual(guitar.Take(48000 * 2), keys.Take(48000 * 2));
        Assert.Equal(guitar, PartSynth.Render(part, 0, 5, 48000, on: InstrumentKind.Guitar));
    }

    [Fact]
    public void Its_theory_is_named_from_the_pitches()
    {
        var part = Part();
        var theory = ChartFactory.Make(part.AsSong(), part).Theory;
        Assert.Equal(new MusicalKey(0, false), theory.Key);
        Assert.Equal(["C", "F", "G", "C"], theory.ChordNames);
        Assert.Equal(["I", "IV", "V", "I"], theory.ChordNumerals);
    }

    [Fact]
    public void Wait_mode_follows_it_note_by_note()
    {
        var part = Part();
        using var session = Open(part.AsSong());
        // The fourth note is fumbled once before it is played right.
        var judge = new ScriptedJudge(group => group != 3);
        using var detection = new PlayDetection(session, new Settings(), judge) { WaitForNotes = true };
        for (var frame = 0; frame < 4; frame++) detection.Update();

        var results = detection.Results!;
        Assert.Equal(1, judge.Follows);
        Assert.All(results.State, state => Assert.Equal(NoteState.Hit, state));
        Assert.Equal((19, 20), (results.Hits, results.Judged)); // one wrong attack
        Assert.Equal(-1, results.Next);                         // nothing left to play
    }

    [Fact]
    public void Played_in_time_every_group_is_judged_as_the_song_reaches_it()
    {
        var part = Part(start: 0.2);
        part.Notes.RemoveRange(4, part.Notes.Count - 4); // four notes, done within a second
        using var session = Open(part.AsSong());
        var judge = new ScriptedJudge(group => group != 1);
        using var detection = new PlayDetection(session, new Settings(), judge);
        session.Clock!.Play();
        var until = Environment.TickCount64 + 10_000;
        while (detection.Judged < 4 && Environment.TickCount64 < until)
        {
            detection.Update();
            Thread.Sleep(5);
        }
        var results = detection.Results!;
        Assert.Equal(4, judge.Expected);
        Assert.Equal((3, 4), (results.Hits, results.Judged));
        Assert.Equal([NoteState.Hit, NoteState.Miss, NoteState.Hit, NoteState.Hit], results.State);
    }

    [Fact]
    public void It_keeps_its_notes_when_the_song_is_retimed_and_has_no_voice_yet()
    {
        var part = Part();
        part.Scale = new PartScale(0, RiffRind.Music.Scale.Major);
        // Twice as slow: every second of the chart is two of the music.
        var map = new SyncMap([new SyncPoint(0, 0), new SyncPoint(10, 20)]);
        var slow = Assert.IsType<TonePart>(part.Retimed(new Retiming(map)));
        Assert.Equal((2.0, 0.4, 60), (slow.Notes[0].Time, Math.Round(slow.Notes[0].Length, 6), slow.Notes[0].Pitch));
        Assert.Same(part.Scale, slow.Scale);
        // (The synth has the guitar's voice only: another instrument's part is silence until it brings one.)
        Assert.All(PartSynth.Render(part, 0, 1, 48000), sample => Assert.Equal(0f, sample));
    }

    private sealed class Keys : Keyboard.INoteFeed
    {
        public readonly List<INoteSink> Sinks = [];
        public bool Connected => true;
        public void Add(INoteSink sink) => Sinks.Add(sink);
        public void Remove(INoteSink sink) => Sinks.Remove(sink);
        public void Send(NoteEvent e) { foreach (var sink in Sinks.ToArray()) sink.Send(e); }
    }

    [Fact]
    public void A_keyboard_part_played_on_its_keys_is_judged_from_their_events()
    {
        // Four notes within a second; the second is skipped, the third struck on the wrong key first.
        var part = new RiffRind.Songs.Keyboard.KeyboardPart { Name = "Keys" };
        part.Notes.AddRange([new(0.3, 0.1, 60), new(0.5, 0.1, 62), new(0.7, 0.1, 64), new(0.9, 0.1, 65)]);
        var song = Song.Steady(new SongInfo { Title = "Keys", Length = 2 }, part, 120, 4, 6);
        using var session = Open(song);
        var keys = new Keys();
        using var detection = new PlayDetection(session, new Settings(), new Keyboard.KeyEventJudge(keys));
        session.Clock!.Play();
        var struck = new bool[4];
        var until = Environment.TickCount64 + 10_000;
        while (detection.Judged < 4 && Environment.TickCount64 < until)
        {
            for (var i = 0; i < 4; i++)
            {
                if (struck[i] || session.ViewTime < part.Notes[i].Time) continue;
                struck[i] = true;
                var now = Monotonic.NowNs();
                if (i == 1) continue;
                if (i == 2) keys.Send(NoteEvent.Down(70, 90, now));
                keys.Send(NoteEvent.Down(part.Notes[i].Pitch, 90, now));
                keys.Send(NoteEvent.Up(part.Notes[i].Pitch, now + 1));
            }
            detection.Update();
            Thread.Sleep(2);
        }
        var results = detection.Results!;
        Assert.Equal([NoteState.Hit, NoteState.Miss, NoteState.Hit, NoteState.Hit], results.State);
        Assert.Equal((3, 4), (results.Hits, results.Judged));
    }
}
