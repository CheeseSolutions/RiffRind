using Fretbuzz.Audio;

namespace Fretbuzz.Audio.Tests;

// EngineCore is static: every test touching it lives in this class (xunit runs a class's tests sequentially).
public unsafe class EngineCoreTests
{
    private const int N = 64;
    private readonly float[] _in = new float[N], _l = new float[N], _r = new float[N];

    public EngineCoreTests()
    {
        EngineCore.WarmupNs = 0;
        EngineCore.SetParam(ParamId.InputGainDb, 0);
        EngineCore.SetParam(ParamId.OutputVolumeDb, 0);
        EngineCore.SetParam(ParamId.Mute, 0);
        EngineCore.OnStart();
    }

    private void Run(long position = -1, bool xrun = false, long cycleStartNs = 0, long periodNs = 1_333_333)
    {
        fixed (float* i = _in, l = _l, r = _r)
            EngineCore.Process(i, l, r, N, 48000, cycleStartNs, periodNs, position, xrun);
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
        EngineCore.SetParam(ParamId.InputGainDb, 6.0206f); // ×2
        Run();
        Assert.True(_l[0] > 0.25f && _l[0] < 0.26f, $"first sample {_l[0]} should start the ramp");
        Assert.Equal(0.5f, _l[N - 1], 3);
        Run();
        Assert.All(_l, v => Assert.Equal(0.5f, v, 3));
    }

    [Fact]
    public void Mute_silences_output_but_input_meter_still_works()
    {
        Array.Fill(_in, 0.5f);
        EngineCore.SetParam(ParamId.Mute, 1);
        Run(); Run();
        Assert.All(_l, v => Assert.Equal(0f, v));
        var s = Status();
        Assert.Equal(0.5f, s.InputPeak, 3);
        Assert.Equal(0f, Status().InputPeak); // peak resets on read
    }

    [Fact]
    public void Null_buffers_are_silence_and_no_output()
    {
        EngineCore.Process(null, null, null, N, 48000, 0, 1_333_333, -1, false);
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
        Assert.Equal(4, s.InputClips);
        Assert.Equal(1, s.SkippedCycles);
        Assert.Equal(1, s.BackendXruns);
        Assert.Equal(1, s.LateCallbacks);
    }

    [Fact]
    public void Process_does_not_allocate()
    {
        Run(); // JIT
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++) Run(position: i * N);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
