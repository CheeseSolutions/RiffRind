using Fretbuzz.Dsp;
using Fretbuzz.Dsp.Resampling;
using Fretbuzz.Engine;
using Fretbuzz.Game.Playback;

namespace Fretbuzz.Game.Tests;

public unsafe class PlaybackTests
{
    /// <summary>A mono or stereo source whose sample value encodes its frame index (frame × 1e-6), or a sine.</summary>
    private sealed class FakeReader(int rate, long frames, int channels = 1, double sineHz = 0) : IAudioReader
    {
        public int Channels => channels;
        public int SampleRate => rate;
        public long Frames => frames;
        public long Position { get; set; }

        public int Read(Span<float> buffer)
        {
            var n = (int)Math.Min(buffer.Length / channels, frames - Position);
            for (var i = 0; i < n; i++)
            {
                var f = Position + i;
                var v = sineHz > 0 ? (float)Math.Sin(2 * Math.PI * sineHz * f / rate) * 0.5f : f * 1e-6f;
                for (var c = 0; c < channels; c++) buffer[i * channels + c] = c == 1 ? -v : v;
            }
            Position += n;
            return n;
        }

        public void Dispose() { }
    }

    [Fact]
    public void Resampler_passes_equal_rates_through_and_makes_mono_stereo()
    {
        var r = new StereoResampler(new FakeReader(48000, 1000), 48000);
        Assert.True(r.Passthrough);
        var out_ = new float[2 * 1200];
        Assert.Equal(1000, r.Read(out_));
        Assert.Equal(123e-6f, out_[2 * 123]);
        Assert.Equal(123e-6f, out_[2 * 123 + 1]);
    }

    [Theory]
    [InlineData(44100, 48000)]
    [InlineData(48000, 44100)]
    [InlineData(22050, 48000)]
    public void Resampler_keeps_a_sine_clean_and_the_length_right(int from, int to)
    {
        const double hz = 1000;
        var seconds = 1.0;
        var r = new StereoResampler(new FakeReader(from, (long)(from * seconds), channels: 2, sineHz: hz), to);
        var out_ = new float[2 * to * 2];
        var n = 0;
        int got;
        while ((got = r.Read(out_.AsSpan(2 * n, 4096))) > 0) n += got;
        Assert.InRange(n, to * seconds - 2, to * seconds + 2);
        // Away from the edges, compare with the ideal sine at the new rate.
        double err = 0;
        var count = 0;
        for (var i = 100; i < n - 100; i++)
        {
            var ideal = Math.Sin(2 * Math.PI * hz * i / to) * 0.5;
            err = Math.Max(err, Math.Abs(out_[2 * i] - ideal));
            Assert.Equal(-out_[2 * i], out_[2 * i + 1], 6);
            count++;
        }
        Assert.True(err < 1e-5, $"max error {err} ({20 * Math.Log10(err / 0.5):0} dB)");
    }

    private const int Block = 128, Rate = 48000;
    private const long PeriodNs = Block * 1_000_000_000L / Rate;

    /// <summary>A fake audio thread: one Mix per call, timestamps a period apart.</summary>
    private sealed class FakeEngine
    {
        public readonly float[] L = new float[Block], R = new float[Block];
        public long Now = 1_000_000_000;

        public void Cycle(SongStream stream)
        {
            Array.Clear(L);
            Array.Clear(R);
            fixed (float* l = L, r = R) stream.Mix(l, r, Block, Rate, Now);
            Now += PeriodNs;
        }

        /// <summary>The frame index the (encoded) source frame carries at sample i.</summary>
        public long FrameAt(int i) => (long)Math.Round(L[i] * 1e6);
    }

    private static void WaitFor(Func<bool> condition, string what)
    {
        var deadline = Environment.TickCount64 + 3000;
        while (!condition())
        {
            if (Environment.TickCount64 > deadline) throw new TimeoutException(what);
            Thread.Sleep(2);
        }
    }

    [Fact]
    public void Player_plays_pauses_seeks_and_reports_the_heard_position()
    {
        var stream = SongStream.Allocate(Rate);
        var engine = new FakeEngine();
        try
        {
            engine.Cycle(stream); // the engine runs: the feeder learns the device rate
            using var player = new SongPlayer(stream, () => new FakeReader(Rate, Rate * 10));
            WaitFor(() => stream.Ring.Count >= Rate / 4, "first fill");
            Assert.Equal(10, player.Duration, 6);
            Assert.Equal(0, player.Position(engine.Now, 0));

            player.Play();
            WaitFor(() => stream.Playing, "playing");
            for (var k = 0; k < 10; k++) engine.Cycle(stream);
            // Fully faded in: the samples are the song's frames 9 × Block onward.
            Assert.Equal(9 * Block, engine.FrameAt(0));
            Assert.Equal(10 * Block - 1, engine.FrameAt(Block - 1));
            // Heard now = the start of the last block + the time since, minus the output latency.
            var last = engine.Now - PeriodNs;
            Assert.Equal(9.0 * Block / Rate, player.Position(last, 0), 9);
            Assert.Equal((9.0 * Block + 64) / Rate, player.Position(last + 64 * 1_000_000_000L / Rate, 0), 6);
            Assert.Equal((9.0 * Block - 480) / Rate, player.Position(last, 0.010), 6);

            player.Pause();
            engine.Cycle(stream); // fade-out block
            var paused = player.Position(engine.Now + 5_000_000_000, 0);
            Assert.Equal(11.0 * Block / Rate, paused, 9);
            engine.Cycle(stream);
            Assert.All(engine.L, v => Assert.Equal(0f, v));

            player.Seek(5.0);
            Assert.Equal(5.0, player.Position(engine.Now, 0));
            WaitFor(() => !player.IsSeeking && stream.Ring.Count > 0, "seek");
            player.Play();
            WaitFor(() => stream.Playing, "playing again");
            engine.Cycle(stream);
            engine.Cycle(stream);
            Assert.Equal(5 * Rate + Block, engine.FrameAt(0));
            Assert.Equal(5.0 + (double)Block / Rate, player.Position(engine.Now - PeriodNs, 0), 9);
        }
        finally { stream.Free(); }
    }

    [Fact]
    public void Player_ends_after_the_last_frame_and_restarts_from_the_top()
    {
        var stream = SongStream.Allocate(Rate);
        var engine = new FakeEngine();
        try
        {
            engine.Cycle(stream);
            using var player = new SongPlayer(stream, () => new FakeReader(Rate, Block * 20));
            player.Play();
            WaitFor(() => stream.Playing, "playing");
            for (var k = 0; k < 25; k++) engine.Cycle(stream);
            WaitFor(() => player.Ended, "end");
            Assert.False(player.IsPlaying);
            Assert.Equal(20.0 * Block / Rate, player.Position(engine.Now, 0), 9);
            Assert.Equal(0, player.Underruns); // running out at the end isn't an underrun
        }
        finally { stream.Free(); }
    }

    /// <summary>A fake audio thread that keeps running, as the engine's does.</summary>
    private sealed class RunningEngine : IDisposable
    {
        private readonly Thread _thread;
        private volatile bool _stop;

        public RunningEngine(SongStream stream)
        {
            _thread = new Thread(() =>
            {
                float* l = stackalloc float[Block], r = stackalloc float[Block];
                while (!_stop)
                {
                    stream.Mix(l, r, Block, Rate, Monotonic.NowNs());
                    Thread.Sleep(2);
                }
            });
            _thread.Start();
        }

        public void Dispose()
        {
            _stop = true;
            _thread.Join();
        }
    }

    /// <summary>
    /// The stream is the engine's and outlives the players: practice at another speed, left near the end, then a
    /// preview from the middle that is cut off, then the song again. Each one starts where it is told to, not
    /// where the one before it stopped.
    /// </summary>
    [Fact]
    public void A_new_player_on_a_used_stream_starts_at_the_top()
    {
        var stream = SongStream.Allocate(Rate);
        using (var engine = new RunningEngine(stream))
        {
            using (var practice = new SongPlayer(stream, () => new FakeReader(Rate, Rate * 10)) { Speed = 0.7 })
            {
                practice.Seek(8);
                practice.Play();
                WaitFor(() => !practice.IsSeeking && practice.Position(Monotonic.NowNs(), 0) > 8.05, "practice plays");
                practice.Pause();
                practice.Speed = 1; // leaving the Play screen
            }
            using (var preview = new SongPlayer(stream, () => new FakeReader(Rate, Rate * 10), 10))
            {
                preview.Seek(3.3);
                preview.Play();
                WaitFor(() => !preview.IsSeeking && preview.Position(Monotonic.NowNs(), 0) > 3.35, "preview plays");
            }
            using var song = new SongPlayer(stream, () => new FakeReader(Rate, Rate * 10), 10) { Speed = 1 };
            Assert.Equal(0, song.Position(Monotonic.NowNs(), 0), 3);
            song.Play();
            WaitFor(() => stream.Playing, "song plays");
            Thread.Sleep(150);
            Assert.InRange(song.Position(Monotonic.NowNs(), 0), 0.02, 0.6);
        }
        stream.Free();
    }
}
