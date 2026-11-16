using Fretbuzz.Audio;

namespace Fretbuzz.Audio.Tests;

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
        EngineCore.OnStart(1);
    }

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
}
