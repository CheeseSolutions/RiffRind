using RiffRind.Audio.Files;
using RiffRind.Dsp;
using RiffRind.Songs;
using RiffRind.Songs.Alignment;
using RiffRind.Songs.Guitar;
using RiffRind.Synth;

namespace RiffRind.Songs.Tests;

public class AudioAlignerTests
{
    private sealed class Silence(int rate, long frames, int channels) : IAudioReader
    {
        public int Channels => channels;
        public int SampleRate => rate;
        public long Frames => frames;
        public long Position { get; set; }

        public int Read(Span<float> buffer)
        {
            var n = (int)Math.Min(buffer.Length / channels, frames - Position);
            buffer[..(n * channels)].Clear();
            Position += n;
            return n;
        }

        public void Dispose() { }
    }

    [Fact]
    public void Clicks_sound_at_their_times_whatever_the_block_size()
    {
        var plan = new ClickPlan { Clicks = [(0.1, true), (0.35, false), (5, false)], Level = 0.5f };
        float[] Render(int block)
        {
            using var overlay = new ClickOverlay(new Silence(48000, 24000, 2), plan);
            var all = new List<float>();
            var buffer = new float[block * 2];
            int n;
            while ((n = overlay.Read(buffer)) > 0) all.AddRange(buffer.AsSpan(0, n * 2));
            return [.. all];
        }
        var whole = Render(24000);
        Assert.Equal(48000, whole.Length);
        // Silent before the first click, loudest on its first frame, both channels alike; the accent is louder.
        Assert.All(whole.Take(2 * 4800), x => Assert.Equal(0, x));
        Assert.Equal(0.5f, whole[2 * 4800], 3);
        Assert.Equal(whole[2 * 4800], whole[2 * 4800 + 1]);
        Assert.Equal(0.5f * 0.65f, whole[2 * 16800], 3);
        Assert.All(whole.Skip(2 * (4800 + 1300)).Take(2 * 10000), x => Assert.Equal(0, x));
        // Blocks that cut a click in two give the same samples.
        Assert.Equal(whole, Render(1000));
        Assert.Equal(whole, Render(37));

        // Changed while it plays; and off.
        plan.Level = 0;
        Assert.All(Render(512), x => Assert.Equal(0, x));
    }

    private const int Rate = 22050;
    private static readonly int[][] Chords = [[45, 52, 57, 60, 64], [41, 48, 53, 57, 60], [48, 52, 55, 60, 64], [43, 50, 55, 59, 62]]; // Am F C G

    /// <summary>A tab: a bar per chord at 120 BPM, a bass note on every beat and the chord picked in eighths over it.</summary>
    private static Song Tab(int bars = 24, int seed = 1)
    {
        var random = new Random(seed);
        var song = new Song { Info = new SongInfo { Title = "Tab" } };
        GuitarPart guitar = new() { Name = "Guitar", Tuning = [40, 45, 50, 55, 59, 64] }, bass = new() { Name = "Bass", Role = PartRole.Bass, Tuning = [28, 33, 38, 43] };
        for (var bar = 0; bar < bars; bar++)
        {
            var chord = Chords[(bar + (bar / 8)) % 4];
            for (var beat = 0; beat < 4; beat++)
            {
                var time = 1 + bar * 2 + beat * 0.5;
                song.Beats.Add(new Beat(time, beat == 0 ? bar + 1 : -1));
                bass.Notes.Add(new GuitarNote(time, 0, chord[0] - 12 - 28) { Sustain = 0.4 });
                for (var eighth = 0; eighth < 2; eighth++)
                {
                    if (random.Next(5) == 0) continue; // a rest now and then
                    // Any string that reaches the pitch: only pitch and time matter here.
                    var pitch = chord[random.Next(chord.Length)];
                    var s = pitch >= 59 ? 4 : pitch >= 50 ? 2 : 0;
                    guitar.Notes.Add(new GuitarNote(time + eighth * 0.25, s, pitch - guitar.Tuning[s]) { Sustain = 0.2 });
                }
            }
        }
        song.Parts = [guitar, bass];
        return song;
    }

    /// <summary>The tab as a recording: plucked tones and a noise burst on every beat, at <paramref name="place"/>(chart time), <paramref name="semitones"/> off.</summary>
    private static float[] Record(Song song, Func<double, double> place, int semitones = 0)
    {
        var x = new float[(int)((place(song.Length) + 3) * Rate)];
        var random = new Random(7);
        foreach (var track in song.GuitarParts())
        {
            foreach (var n in track.Notes)
            {
                var hz = Music.Notes.Frequency(track.Pitch(n) + semitones);
                var start = (int)Math.Round(place(n.Time) * Rate);
                for (var i = 0; i < Rate * 0.8 && start + i < x.Length; i++)
                {
                    var t = i / (double)Rate;
                    var envelope = Math.Min(1, t / 0.004) * Math.Exp(-t / 0.3);
                    for (var h = 1; h <= 4; h++) x[start + i] += (float)(0.12 / h * envelope * Math.Sin(2 * Math.PI * hz * h * t));
                }
            }
        }

        foreach (var beat in song.Beats)
        {
            var start = (int)Math.Round(place(beat.Time) * Rate);
            for (var i = 0; i < Rate * 0.03 && start + i < x.Length; i++) x[start + i] += (float)((random.NextDouble() - 0.5) * 0.3 * (1 - i / (Rate * 0.03)));
        }
        return x;
    }

    private static double WorstError(Song song, AlignResult result, Func<double, double> place) =>
        song.GuitarParts().SelectMany(t => t.Notes).Max(n => Math.Abs(result.Map.Map(n.Time) - place(n.Time)));

    [Fact]
    public void A_recording_that_starts_later_and_plays_slower_is_found()
    {
        var song = Tab();
        double Place(double chart) => 3.2 + chart * 1.03;
        var result = AudioAligner.Align(song, Record(song, Place), Rate, cancel: TestContext.Current.CancellationToken);
        Assert.True(result.Found, $"fit {result.Fit:0.00}, contrast {result.Contrast:0.00}");
        Assert.Equal(0, result.Semitones);
        Assert.InRange(WorstError(song, result, Place), 0, 0.03);
        // A steady tempo needs few points.
        Assert.InRange(result.Map.Points.Count, 1, 8);
    }

    [Fact]
    public void A_recording_that_changes_tempo_is_followed()
    {
        var song = Tab();
        // The chart's tempo for 20 s, then 6 % faster.
        double Place(double chart) => chart < 21 ? 1.5 + chart : 22.5 + (chart - 21) / 1.06;
        var result = AudioAligner.Align(song, Record(song, Place), Rate, cancel: TestContext.Current.CancellationToken);
        Assert.True(result.Found, $"fit {result.Fit:0.00}, contrast {result.Contrast:0.00}");
        // The corner is rounded a little.
        Assert.InRange(WorstError(song, result, Place), 0, 0.06);
    }

    [Fact]
    public void A_recording_tuned_a_semitone_down_is_found_and_named()
    {
        var song = Tab();
        double Place(double chart) => 0.7 + chart;
        var result = AudioAligner.Align(song, Record(song, Place, semitones: -1), Rate, cancel: TestContext.Current.CancellationToken);
        Assert.True(result.Found, $"fit {result.Fit:0.00}, contrast {result.Contrast:0.00}");
        Assert.Equal(-1, result.Semitones);
        Assert.InRange(WorstError(song, result, Place), 0, 0.03);
    }

    [Fact]
    public void Another_song_is_not_taken_for_this_one()
    {
        var song = Tab();
        // Other notes at another tempo, in another key.
        var other = Tab(seed: 5);
        var result = AudioAligner.Align(song, Record(other, t => 2 + t * 1.31, semitones: 6), Rate, cancel: TestContext.Current.CancellationToken);
        Assert.False(result.Found, $"fit {result.Fit:0.00}, contrast {result.Contrast:0.00}");

        // Too little to go by.
        Assert.False(AudioAligner.Align(new Song(), new float[Rate], Rate, cancel: TestContext.Current.CancellationToken).Found);
    }

    [Fact]
    public void Mono_reading_averages_the_channels()
    {
        var plan = new ClickPlan { Clicks = [(0, true)], Level = 0.5f };
        using var reader = new ClickOverlay(new Silence(48000, 4800, 2), plan);
        float last = -1;
        var (mono, rate) = reader.ReadMono(p => last = p, TestContext.Current.CancellationToken);
        Assert.Equal((4800, 48000), (mono.Length, rate));
        Assert.Equal(0.5f, mono[0], 3);
        Assert.Equal(1, last);
    }
}
