using RiffRind.Audio.Engine.Core;
using RiffRind.Dsp.Effects;

namespace RiffRind.Audio.Engine.Tests;

// EngineCore is static: every test touching it lives in this class (xunit runs a class's tests sequentially).
public unsafe class EngineCoreTests
{

    private const int N = 64;
    private readonly float[] _in = new float[N], _in2 = new float[N], _l = new float[N], _r = new float[N];

    public EngineCoreTests()
    {
        EngineCore.WarmupNs = 0;
        for (var k = 0; k < EngineAbi.MaxInputs; k++) EngineCore.SetParam(ParamId.InputGainDb, k, 0);
        EngineCore.SetParam(ParamId.OutputVolumeDb, 0, 0);
        EngineCore.SetParam(ParamId.Mute, 0, 0);
        EngineCore.ClearInputs();
        EngineCore.OnStart(1);
        for (var k = 0; k < EngineAbi.MaxInputs; k++) EngineCore.SetChain(k, new ChainSpec());
    }

    private static ChainSpec Spec(params (string Id, string Type, (string, float)[] Params)[] blocks) => new()
    {
        Blocks = [.. blocks.Select(b => new BlockSpec { Id = b.Id, Type = b.Type, Params = b.Params.ToDictionary(p => p.Item1, p => p.Item2) })],
    };

    private void Run(long position = -1, bool xrun = false, long cycleStartNs = 0, long periodNs = 1_333_333, int inputs = 1)
    {
        fixed (float* i = _in, i2 = _in2, l = _l, r = _r)
        {
            var ptrs = stackalloc float*[] { i, i2 };
            EngineCore.Process(ptrs, inputs, l, r, N, 48000, cycleStartNs, periodNs, position, xrun);
        }
    }

    private static EngineStatus Status()
    {
        var s = new EngineStatus();
        EngineCore.FillStatus(ref s);
        return s;
    }

    [Fact]
    public void Passes_input_to_both_outputs_at_unity()
    {
        for (var i = 0; i < N; i++) _in[i] = MathF.Sin(i * 0.1f) * 0.5f;
        Run();
        Assert.Equal(_in, _l);
        Assert.Equal(_in, _r);
    }

    [Fact]
    public void Gain_ramps_within_one_block_then_holds()
    {
        Array.Fill(_in, 0.25f);
        EngineCore.SetParam(ParamId.InputGainDb, 0, 6.0206f); // ×2
        Run();
        Assert.True(_l[0] > 0.25f && _l[0] < 0.26f, $"first sample {_l[0]} should start the ramp");
        Assert.Equal(0.5f, _l[N - 1], 3);
        Run();
        Assert.All(_l, v => Assert.Equal(0.5f, v, 3));
    }

    [Fact]
    public void Mixes_inputs_each_with_its_own_gain_and_meter()
    {
        EngineCore.OnStart(2);
        Array.Fill(_in, 0.25f);
        Array.Fill(_in2, 0.1f);
        EngineCore.SetParam(ParamId.InputGainDb, 1, -90); // input 2 silenced
        EngineCore.OnStart(2);
        Run(inputs: 2);
        Assert.All(_l, v => Assert.Equal(0.25f, v, 5));
        EngineCore.SetParam(ParamId.InputGainDb, 1, 0);
        Run(inputs: 2); Run(inputs: 2);
        Assert.All(_l, v => Assert.Equal(0.35f, v, 5));
        var s = Status();
        Assert.Equal(2, s.InputCount);
        Assert.Equal(0.25f, s.Inputs[0].Peak, 4);
        Assert.Equal(0.1f, s.Inputs[1].Peak, 4);
    }

    [Fact]
    public void Mute_silences_output_but_input_meter_still_works()
    {
        Array.Fill(_in, 0.5f);
        EngineCore.SetParam(ParamId.Mute, 0, 1);
        Run(); Run();
        Assert.All(_l, v => Assert.Equal(0f, v));
        Assert.Equal(0.5f, Status().Inputs[0].Peak, 3);
        Assert.Equal(0f, Status().Inputs[0].Peak); // peak resets on read
    }

    [Fact]
    public void Null_buffers_are_silence_and_no_output()
    {
        var ptrs = stackalloc float*[] { null };
        EngineCore.Process(ptrs, 1, null, null, N, 48000, 0, 1_333_333, -1, false);
        Assert.Equal(1, Status().Cycles);
    }

    [Fact]
    public void Counts_clips_skipped_cycles_late_callbacks_and_backend_xruns()
    {
        Array.Fill(_in, 1.5f);
        Run(position: 0);
        Run(position: 64);
        Run(position: 192, xrun: true);                    // one cycle skipped
        Run(cycleStartNs: Monotonic.NowNs() - 5_000_000);  // returned 5 ms after a 1.33 ms cycle started
        var s = Status();
        Assert.Equal(4, s.Cycles);
        Assert.Equal(4, s.Inputs[0].Clips);
        Assert.Equal(1, s.SkippedCycles);
        Assert.Equal(1, s.BackendXruns);
        Assert.Equal(1, s.LateCallbacks);
    }

    [Fact]
    public void Tap_carries_raw_input_and_chain_output_frame_aligned()
    {
        EngineCore.OnStart(2);
        for (var i = 0; i < N; i++) { _in[i] = i; _in2[i] = 1000 + i; }
        EngineCore.SetParam(ParamId.InputGainDb, 0, 6.0206f);     // chain = 2·in1 + in2
        EngineCore.SetParam(ParamId.OutputVolumeDb, 0, -20);      // master volume must not affect the tap
        EngineCore.OnStart(2);
        var tap = EngineCore.CreateTap(TapSpec.Of(1024, TapSource.Input(0), TapSource.ChainOutput, TapSource.Input(3)));
        try
        {
            Run(inputs: 2);
            var frames = new float[N * 3];
            Assert.Equal(N * 3, tap.Read(frames));
            for (var i = 0; i < N; i++)
            {
                Assert.Equal(i, frames[3 * i]);                                  // raw DI, before gain
                Assert.Equal(2 * i + 1000 + i, frames[3 * i + 1], 2);              // chain output
                Assert.Equal(0f, frames[3 * i + 2]);                              // unused input → silence
            }
        }
        finally { EngineCore.DestroyTap(tap); }
    }

    [Fact]
    public void Tap_publishes_the_cycle_time_of_each_block()
    {
        EngineCore.OnStart(1);
        var tap = EngineCore.CreateTap(TapSpec.Of(1024, TapSource.Input(0), TapSource.ChainOutput));
        try
        {
            Assert.Equal(0, tap.ReadTime().Rate);
            Run(cycleStartNs: 5_000_000_000);
            Run(cycleStartNs: 5_000_000_000 + 1_333_333);
            var time = tap.ReadTime();
            Assert.Equal(48000, time.Rate);
            Assert.Equal(5_000_000_000 + 1_333_333, time.CycleNs);
            Assert.Equal(N * 2, time.SampleIndex);                       // the second block starts after the first
            Assert.Equal(0, tap.ReadPosition);
            // Frame 0 of the first block (sample 0) is one block earlier; frame 10 of the second, 10 frames later.
            Assert.Equal(5_000_000_000 + 1_333_333 - (long)Math.Round(N / 48000.0 * 1e9), time.TimeOf(0, channels: 2));
            Assert.Equal(5_000_000_000 + 1_333_333 + (long)Math.Round(10 / 48000.0 * 1e9), time.TimeOf(N * 2 + 20, channels: 2));
        }
        finally { EngineCore.DestroyTap(tap); }
    }

    [Fact]
    public void Full_tap_drops_whole_blocks_and_other_taps_are_unaffected()
    {
        var small = EngineCore.CreateTap(TapSpec.Of(1, TapSource.Input(0)));   // rounded up to one max block
        var big = EngineCore.CreateTap(TapSpec.Of(1 << 16, TapSource.Input(0)));
        try
        {
            for (var b = 0; b < EngineCore.MaxFrames / N + 4; b++) Run();
            Assert.Equal(0, small.Count % N);
            Assert.Equal(4 * N, small.Dropped);
            Assert.Equal(0, big.Dropped);
        }
        finally
        {
            EngineCore.DestroyTap(small);
            EngineCore.DestroyTap(big);
        }
    }

    [Fact]
    public void Process_does_not_allocate_even_with_taps()
    {
        var tap = EngineCore.CreateTap(TapSpec.Of(1 << 16, TapSource.Input(0), TapSource.ChainOutput));
        try
        {
            Run(); // JIT
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 200; i++) Run(position: i * N);
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        finally { EngineCore.DestroyTap(tap); }
    }

    [Fact]
    public void Taps_can_be_destroyed_while_the_audio_thread_runs()
    {
        var stop = false;
        var audio = new Thread(() => { while (!Volatile.Read(ref stop)) Run(); });
        audio.Start();
        try
        {
            for (var i = 0; i < 200; i++)
            {
                var tap = EngineCore.CreateTap(TapSpec.Of(4096, TapSource.Input(0), TapSource.ChainOutput));
                Assert.False(tap.IsNull);
                Thread.Yield();
                EngineCore.DestroyTap(tap); // must not free a ring a callback is writing
            }
        }
        finally
        {
            Volatile.Write(ref stop, true);
            audio.Join();
        }
    }

    [Fact]
    public void A_chain_switch_dips_to_silence_instead_of_jumping()
    {
        // 0.5 in; the first chain passes it, the second takes 20 dB off: an instant swap would jump by 0.45.
        Assert.Null(EngineCore.SetChain(0, Spec(("v", "volume", [("volume", 0f)]))));
        for (var i = 0; i < N; i++) _in[i] = 0.5f;
        var output = new List<float>();
        var stop = false;
        var audio = new Thread(() =>
        {
            while (!Volatile.Read(ref stop))
            {
                Run();
                lock (output) output.AddRange(_l);
                Thread.Sleep(1);
            }
        });
        // Counted in blocks, not milliseconds: Thread.Sleep(1) lasts about 15.6 ms on Windows, so a fixed wait ran too
        // few blocks there to finish the fade-in, and its leftover gain spoiled the next test (EngineCore is static).
        void WaitForSamples(int count)
        {
            var deadline = Environment.TickCount64 + 5000;
            while (true)
            {
                lock (output) if (output.Count >= count) return;
                Assert.True(Environment.TickCount64 < deadline, $"the audio thread produced fewer than {count} samples in 5 s");
                Thread.Sleep(1);
            }
        }
        audio.Start();
        try
        {
            WaitForSamples(2 * N);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Assert.Null(EngineCore.SetChain(0, Spec(("w", "volume", [("volume", -20f)]))));
            Assert.True(clock.ElapsedMilliseconds < 200, $"the switch took {clock.ElapsedMilliseconds} ms");
            Assert.Equal("w", EngineCore.ChainOf(0).IdOf(0)); // SetChain returns once the audio thread has swapped
            int swapped;
            lock (output) swapped = output.Count;
            WaitForSamples(swapped + (int)Math.Ceiling(EngineCore.SwitchFadeSeconds * 48000) + 2 * N); // the fade-in, and more
        }
        finally
        {
            Volatile.Write(ref stop, true);
            audio.Join();
        }
        float[] samples;
        lock (output) samples = [.. output];
        var step = 0.5f / (float)(EngineCore.SwitchFadeSeconds * 48000);
        var jump = 0f;
        for (var i = 1; i < samples.Length; i++) jump = Math.Max(jump, Math.Abs(samples[i] - samples[i - 1]));
        Assert.InRange(jump, step * 0.5f, step * 1.5f);     // one fade step, never the 0.45 of a hard swap
        Assert.Equal(0.5f, samples[0], 3);
        Assert.Contains(samples, v => v == 0);               // it went through silence
        Assert.Equal(0.05f, samples[^1], 3);
        var silent = samples.Count(v => v == 0);
        Assert.InRange(silent, 1, 4 * N);                    // and not for long: the rest of one block, at most a few
    }

    [Fact]
    public void Chain_processes_the_input_and_a_stereo_effect_splits_the_output()
    {
        Assert.Null(EngineCore.SetChain(0, Spec(("v", "volume", [("volume", -6.0206f)]))));
        for (var i = 0; i < N; i++) _in[i] = 0.5f;
        for (var k = 0; k < 40; k++) Run(); // let the 20 ms smoothing settle (snapped at build, so already there)
        Assert.All(_l, v => Assert.Equal(0.25f, v, 3));
        Assert.Equal(_l, _r);

        Assert.Null(EngineCore.SetChain(0, Spec(("v", "volume", [("volume", -6.0206f)]), ("c", "chorus", [("mix", 100)]))));
        var rng = new Random(1);
        var differs = false;
        for (var k = 0; k < 200; k++)
        {
            for (var i = 0; i < N; i++) _in[i] = (float)(rng.NextDouble() - 0.5);
            Run();
            for (var i = 0; i < N; i++) differs |= Math.Abs(_l[i] - _r[i]) > 1e-3;
        }
        Assert.True(differs, "chorus output should be stereo");
    }

    [Fact]
    public void Rebuilding_a_chain_keeps_instances_by_id_and_reports_unknown_types()
    {
        EngineCore.SetChain(0, Spec(("a", "delay", []), ("b", "reverb", [])));
        var delay = EngineCore.ChainOf(0).Blocks[0];
        var reverb = EngineCore.ChainOf(0).Blocks[1];
        var error = EngineCore.SetChain(0, Spec(("b", "reverb", [("mix", 50)]), ("x", "nonsense", []), ("a", "delay", [])));
        Assert.Contains("nonsense", error);
        var blocks = EngineCore.ChainOf(0).Blocks;
        Assert.Equal(3, blocks.Count); // the unknown block keeps its place
        Assert.Same(reverb, blocks[0]);
        Assert.IsType<MissingBlock>(blocks[1]);
        Assert.Same(delay, blocks[2]);
        Assert.Equal(50, blocks[0].GetParam(blocks[0].Info.IndexOf("mix")));
        // Duplicate ids and junk from raw JSON don't throw or leak.
        Assert.Null(EngineCore.SetChain(0, ChainSpec.FromJson("""{"blocks":[{"id":"d","type":"delay","params":null},{"id":"d","type":"delay"}]}""")));
        Assert.Contains("type", EngineCore.SetChain(0, ChainSpec.FromJson("""{"blocks":[null,{"id":null,"type":null}]}""")));
        EngineCore.SetChain(0, Spec(("b", "reverb", [])));
        reverb = EngineCore.ChainOf(0).Blocks[0];
        // Same id, different type: a new instance.
        EngineCore.SetChain(0, Spec(("b", "chorus", [])));
        Assert.NotSame(reverb, EngineCore.ChainOf(0).Blocks[0]);
    }

    [Fact]
    public void Process_with_a_full_chain_does_not_allocate()
    {
        EngineCore.SetChain(0, Spec([.. EffectCatalog.All.Select(i => (i.Type, i.Type, Array.Empty<(string, float)>()))]));
        for (var i = 0; i < N; i++) _in[i] = MathF.Sin(i * 0.2f) * 0.3f;
        for (var k = 0; k < 20; k++) Run();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var k = 0; k < 500; k++)
        {
            if (k == 100) EngineCore.SetBlockParam(0, 3, 0, 40);
            if (k == 200) EngineCore.SetBlockEnabled(0, 5, false);
            Run();
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.All(_l, v => Assert.True(float.IsFinite(v)));
    }

    [Fact]
    public void Chains_can_be_swapped_while_the_audio_thread_runs()
    {
        EngineCore.OnStart(1);
        using var stop = new CancellationTokenSource();
        var callbacks = 0;
        var audio = new Thread(() =>
        {
            var input = new float[N];
            var l = new float[N];
            var r = new float[N];
            for (var i = 0; i < N; i++) input[i] = MathF.Sin(i * 0.3f) * 0.3f;
            fixed (float* pi = input, pl = l, pr = r)
            {
                var ptrs = stackalloc float*[] { pi };
                while (!stop.IsCancellationRequested)
                {
                    EngineCore.Process(ptrs, 1, pl, pr, N, 48000, 0, 1_333_333, -1, false);
                    for (var i = 0; i < N; i++) if (!float.IsFinite(pl[i]) || !float.IsFinite(pr[i])) throw new InvalidOperationException("non-finite output");
                    callbacks++;
                }
            }
        });
        audio.Start();
        var types = EffectCatalog.All.Select(i => i.Type).ToArray();
        var rng = new Random(5);
        for (var k = 0; k < 200; k++)
        {
            var blocks = Enumerable.Range(0, rng.Next(0, 6)).Select(j => { var t = types[rng.Next(types.Length)]; return ($"{t}{rng.Next(3)}", t, Array.Empty<(string, float)>()); }).DistinctBy(b => b.Item1).ToArray();
            EngineCore.SetChain(0, Spec(blocks));
        }
        stop.Cancel();
        audio.Join();
        Assert.True(callbacks > 100, $"{callbacks} callbacks");
    }

    // ---------------- input feeds ----------------

    [Fact]
    public void A_feed_plays_into_its_input_before_the_chain_and_the_input_tap_does_not_hear_it()
    {
        var feed = EngineCore.CreateFeed(0, 4096);
        var tap = EngineCore.CreateTap(TapSpec.Of(4096, TapSource.Input(0)));
        try
        {
            Assert.True(EngineCore.CreateFeed(0, 4096).IsNull); // one per input
            Array.Fill(_in, 0.25f);
            var samples = new float[N + N / 2];
            Array.Fill(samples, 0.5f);
            Assert.Equal(samples.Length, feed.Write(samples));
            Run();
            Assert.All(_l, v => Assert.Equal(0.75f, v, 5)); // the guitar and the feed
            Run();
            Assert.Equal(0.75f, _l[N / 2 - 1], 5);
            Assert.Equal(0.25f, _l[N / 2], 5); // the feed ran dry: the guitar alone
            var heard = new float[2 * N];
            Assert.Equal(2 * N, tap.Read(heard));
            Assert.All(heard, v => Assert.Equal(0.25f, v, 5));
        }
        finally
        {
            EngineCore.DestroyTap(tap);
            EngineCore.DestroyFeed(feed);
        }
        Run();
        Assert.All(_l, v => Assert.Equal(0.25f, v, 5));
    }

    // ---------------- song stream ----------------

    /// <summary>Writes stereo frames: left = value, right = -value.</summary>
    private static void Feed(SongStream song, float value, int frames)
    {
        var samples = new float[frames * 2];
        for (var i = 0; i < frames; i++) { samples[2 * i] = value; samples[2 * i + 1] = -value; }
        Assert.True(song.Ring.TryWriteAll(samples));
    }

    [Fact]
    public void Song_is_mixed_after_the_guitar_and_publishes_its_clock()
    {
        var song = EngineCore.CreateSongStream(4096);
        try
        {
            Assert.True(EngineCore.CreateSongStream(4096).IsNull); // one at a time
            Feed(song, 0.25f, 4 * N);
            Array.Fill(_in, 0.5f);
            song.Playing = true;
            Run(cycleStartNs: 1_000_000); // fades in over this block
            Assert.Equal(0.5f, _l[0], 2);
            Assert.Equal(0.75f, _l[N - 1], 3);
            Run(cycleStartNs: 2_333_333);
            Assert.All(_l, v => Assert.Equal(0.75f, v, 5));
            Assert.All(_r, v => Assert.Equal(0.25f, v, 5));
            var clock = song.ReadClock();
            Assert.Equal(new SongClock(2_333_333, N, N, 48000, true, 0), clock);

            // A tap of the chain output doesn't contain the song.
            var tap = EngineCore.CreateTap(TapSpec.Of(1024, TapSource.ChainOutput));
            Run();
            var buffer = new float[N];
            Assert.Equal(N, tap.Read(buffer));
            Assert.All(buffer, v => Assert.Equal(0.5f, v, 5));
            EngineCore.DestroyTap(tap);
        }
        finally { EngineCore.DestroySongStream(song); }
    }

    [Fact]
    public void Song_pause_fades_out_keeps_the_rest_and_freezes_the_clock()
    {
        var song = EngineCore.CreateSongStream(4096);
        try
        {
            Feed(song, 0.5f, 6 * N);
            song.Playing = true;
            Run();
            Run();
            song.Playing = false;
            Run(cycleStartNs: 5_000_000); // the fade-out block
            Assert.True(_l[0] > 0.45f && MathF.Abs(_l[N - 1]) < 0.01f, $"{_l[0]} → {_l[N - 1]}");
            var paused = song.ReadClock();
            Assert.False(paused.Active);
            Assert.Equal(3 * N, paused.FramesAfter);
            Run(cycleStartNs: 9_000_000);
            Assert.All(_l, v => Assert.Equal(0f, v));
            Assert.Equal(3 * N, song.ReadClock().FramesAfter);
            Assert.Equal(3 * N * 2, song.Ring.Count); // nothing more was consumed
            song.Playing = true;
            Run();
            Assert.Equal(4 * N, song.ReadClock().FramesAfter);
            Assert.Equal(0.5f, _l[N - 1], 3);
        }
        finally { EngineCore.DestroySongStream(song); }
    }

    [Fact]
    public void Song_underrun_is_counted_and_flush_restarts_the_count()
    {
        var song = EngineCore.CreateSongStream(4096);
        try
        {
            Feed(song, 0.5f, N + N / 2);
            song.Playing = true;
            Run();
            Run(); // half a block of song, then silence
            var clock = song.ReadClock();
            Assert.Equal(N / 2, clock.BlockFrames);
            Assert.Equal(N / 2, clock.Underruns);
            Assert.Equal(0f, _l[N - 1]);

            Feed(song, 0.3f, 2 * N);
            song.Playing = false;
            song.Flush();
            Assert.Equal(0, song.Ring.Count);
            Assert.Equal(0, song.ReadClock().FramesAfter);
            Feed(song, 0.2f, 2 * N);
            song.Playing = true;
            Run();
            Run();
            Assert.Equal(0.2f, _l[N - 1], 4);
            Assert.Equal(2 * N, song.ReadClock().FramesAfter);
            Assert.Equal(0, Status().BytesAllocatedInCallback);
        }
        finally { EngineCore.DestroySongStream(song); }
    }

    [Fact]
    public void Song_gain_and_master_volume_apply()
    {
        var song = EngineCore.CreateSongStream(4096);
        try
        {
            Feed(song, 0.5f, 4 * N);
            song.Gain = 0.5f;
            song.Playing = true;
            Run();
            EngineCore.SetParam(ParamId.OutputVolumeDb, 0, -6.0206f);
            Run();
            Run();
            Assert.Equal(0.125f, _l[N - 1], 4);
        }
        finally { EngineCore.DestroySongStream(song); }
    }

    private float Peak() => _l.Max(MathF.Abs);

    /// <summary>Runs until the let-go notes have died away (the kernel is shared by every test of this class).</summary>
    private void RingOut()
    {
        Array.Clear(_in);
        for (var k = 0; k < 4000; k++)
        {
            Run();
            if (Peak() == 0f) return;
        }
        Assert.Fail("the notes never died away");
    }

    [Fact]
    public void A_note_source_plays_into_its_input_from_the_next_block_and_its_notes_are_let_go_with_it()
    {
        Assert.True(EngineCore.OpenNotes(-1, NoteVoice.Keys).IsNull);
        var notes = EngineCore.OpenNotes(0, NoteVoice.Keys);
        try
        {
            Assert.False(notes.IsNull);
            Assert.True(EngineCore.OpenNotes(0, NoteVoice.Keys).IsNull); // one per input
            Run();
            Assert.Equal(0f, Peak());
            Assert.True(notes.Write(new NativeNote { Pitch = 60, Velocity = 100 }));
            for (var k = 0; k < 20; k++) Run();
            var ringing = Peak();
            Assert.InRange(ringing, 0.02f, 0.5f);
            Assert.Equal(_l, _r);
            Assert.True(Status().Inputs[0].Peak > 0.02f, "the meter shows what is played");
            Assert.True(notes.Write(new NativeNote { Pitch = 60, Velocity = 0 }));
            for (var k = 0; k < 400; k++) Run();
            Assert.True(Peak() < 0.001f, "the key was let go");

            Assert.True(notes.Write(new NativeNote { Pitch = 64, Velocity = 100 }));
            Run();
            Assert.True(Peak() > 0.01f);
        }
        finally { EngineCore.CloseNotes(notes); }
        for (var k = 0; k < 400; k++) Run();
        Assert.True(Peak() < 0.001f, "nothing hangs when the source is closed with a key down");
        RingOut();
    }

    [Fact]
    public void A_note_source_goes_through_the_inputs_chain()
    {
        var notes = EngineCore.OpenNotes(0, NoteVoice.Keys);
        try
        {
            notes.Write(new NativeNote { Pitch = 57, Velocity = 110 });
            // (A block is a third of this note's period: the level is the loudest of a few blocks.)
            float Level()
            {
                var loudest = 0f;
                for (var k = 0; k < 16; k++) { Run(); loudest = MathF.Max(loudest, Peak()); }
                return loudest;
            }
            var plain = Level();
            Assert.Null(EngineCore.SetChain(0, Spec(("g", "volume", [("volume", -20f)]))));
            for (var k = 0; k < 20; k++) Run(); // the chain's switch
            Assert.InRange(Level(), plain * 0.05f, plain * 0.11f);
        }
        finally
        {
            EngineCore.CloseNotes(notes);
            EngineCore.SetChain(0, new ChainSpec());
            RingOut();
        }
    }

    [Fact]
    public void Generated_inputs_take_their_places_among_the_captured_ones()
    {
        // Input 0 is generated, input 1 is the backend's only (first) input.
        var config = new EngineConfig { InputCount = 2 };
        config.Inputs[0].Source = InputSource.Generated;
        config.Inputs[1].Device = "cable";
        Span<int> index = stackalloc int[2];
        var captured = config.CapturedOnly(index);
        Assert.Equal((1, "cable"), (captured.InputCount, captured.Inputs[0].Device));
        Assert.Equal([-1, 0], index.ToArray());

        EngineCore.SetInputs(index);
        EngineCore.OnStart(1);
        try
        {
            Assert.Equal((-1, 0, -1), (EngineCore.BackendInputOf(0), EngineCore.BackendInputOf(1), EngineCore.BackendInputOf(2)));
            Assert.Equal(2, Status().InputCount);
            // A backend that restarts itself (an ASIO driver reset) keeps the engine's inputs.
            EngineCore.OnStart(1);
            Assert.Equal((-1, 0, 2), (EngineCore.BackendInputOf(0), EngineCore.BackendInputOf(1), Status().InputCount));
            Array.Fill(_in, 0.25f); // what the backend captured
            EngineCore.SetParam(ParamId.InputGainDb, 0, -120); // the generated input's gain: nothing of the cable's
            Run();
            Run();
            Assert.Equal(0.25f, _l[N - 1], 3);
            var status = Status();
            Assert.Equal(0f, status.Inputs[0].Peak);
            Assert.Equal(0.25f, status.Inputs[1].Peak, 3);

            // The cable is silenced by its own gain; a feed into the generated input is heard.
            EngineCore.SetParam(ParamId.InputGainDb, 0, 0);
            EngineCore.SetParam(ParamId.InputGainDb, 1, -120);
            var feed = EngineCore.CreateFeed(0, 1024);
            try
            {
                var tone = new float[N];
                Array.Fill(tone, 0.5f);
                Run();
                feed.Write(tone);
                Run();
                Assert.Equal(0.5f, _l[N - 1], 3);
            }
            finally { EngineCore.DestroyFeed(feed); }
        }
        finally
        {
            EngineCore.SetParam(ParamId.InputGainDb, 1, 0);
            EngineCore.ClearInputs();
            EngineCore.OnStart(1);
        }
    }

    [Fact]
    public void Playing_notes_does_not_allocate()
    {
        var notes = EngineCore.OpenNotes(0, NoteVoice.Keys);
        try
        {
            notes.Write(new NativeNote { Pitch = 60, Velocity = 100 });
            for (var k = 0; k < 10; k++) Run();
            EngineCore.RequestReset();
            Run();
            for (var k = 0; k < 500; k++)
            {
                notes.Write(new NativeNote { Pitch = 40 + k % 40, Velocity = k % 3 == 0 ? 0 : 90 });
                Run();
            }
            Assert.Equal(0, Status().BytesAllocatedInCallback);
        }
        finally
        {
            EngineCore.CloseNotes(notes);
            RingOut();
        }
    }
}
