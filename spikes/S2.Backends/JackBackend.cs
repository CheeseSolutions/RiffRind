using Spikes.Jack;

namespace S2.Backends;

internal sealed unsafe class JackBackend : IBackend
{
    private static nint _client, _in, _outL, _outR;

    public string Name => "JACK API (pipewire-jack)";

    public bool Start(BackendOptions o)
    {
        Libc.SetEnv("PIPEWIRE_QUANTUM", $"{o.Frames}/48000", overwrite: false);
        _client = Jack.ClientOpen("fretbuzz-s2-jack", Jack.NoStartServer, out var status);
        if (_client == 0) { Console.Error.WriteLine($"jack_client_open: 0x{status:x}"); return false; }
        _in = Jack.PortRegister(_client, "in", Jack.DefaultAudioType, Jack.PortFlags.IsInput, 0);
        _outL = Jack.PortRegister(_client, "out_l", Jack.DefaultAudioType, Jack.PortFlags.IsOutput, 0);
        _outR = Jack.PortRegister(_client, "out_r", Jack.DefaultAudioType, Jack.PortFlags.IsOutput, 0);
        Jack.SetProcessCallback(_client, &Process, 0);
        Jack.SetXrunCallback(_client, &OnXrun, 0);
        Jack.SetBufferSize(_client, (uint)o.Frames);
        if (Jack.Activate(_client) != 0) return false;
        ProbeDsp.SampleRate = (int)Jack.GetSampleRate(_client);

        var caps = Jack.GetPorts(_client, o.InPattern, Jack.DefaultAudioType, Jack.PortFlags.IsOutput);
        var plays = Jack.GetPorts(_client, o.OutPattern, Jack.DefaultAudioType, Jack.PortFlags.IsInput);
        if (caps.Count > 0) Jack.Connect(_client, caps[0], Jack.PortName(_in));
        if (plays.Count > 0) Jack.Connect(_client, Jack.PortName(_outL), plays[0]);
        if (plays.Count > 1) Jack.Connect(_client, Jack.PortName(_outR), plays[1]);
        Console.WriteLine($"in <- {caps.FirstOrDefault() ?? "(nothing)"}; out -> {string.Join(", ", plays.Take(2))}");
        return true;
    }

    public string LatencyReport()
    {
        Thread.Sleep(200);
        Jack.PortGetLatencyRange(_in, Jack.LatencyMode.Capture, out var cap);
        Jack.PortGetLatencyRange(_outL, Jack.LatencyMode.Playback, out var play);
        var n = Jack.GetBufferSize(_client);
        var rate = Jack.GetSampleRate(_client);
        double Ms(uint f) => f * 1000.0 / rate;
        return $"JACK port latency: capture {cap.Min}-{cap.Max} frames ({Ms(cap.Max):0.00} ms), playback {play.Min}-{play.Max} frames ({Ms(play.Max):0.00} ms); " +
               $"buffer {n}; JACK-style round trip = capture + playback = {Ms(cap.Max + play.Max):0.00} ms";
    }

    public void Dispose()
    {
        if (_client == 0) return;
        Jack.Deactivate(_client);
        Jack.ClientClose(_client);
        _client = 0;
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static int Process(uint frames, nint arg)
    {
        Jack.GetCycleTimes(_client, out _, out var startUs, out _, out var periodUs);
        ProbeDsp.Process(Jack.PortGetBuffer(_in, frames), Jack.PortGetBuffer(_outL, frames),
            Jack.PortGetBuffer(_outR, frames), (int)frames, (long)startUs, periodUs);
        return 0;
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static int OnXrun(nint arg)
    {
        if (ProbeDsp.Recording) Interlocked.Increment(ref ProbeDsp.Xruns);
        return 0;
    }
}
