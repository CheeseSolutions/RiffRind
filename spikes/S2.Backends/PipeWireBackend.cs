using System.Diagnostics;
using System.Runtime.InteropServices;
using Spikes.PipeWire;

namespace S2.Backends;

/// <summary>Native PipeWire: a pw_filter with DSP ports, process() called on PipeWire's RT data thread.</summary>
internal sealed unsafe class PipeWireBackend : IBackend
{
    private const string NodeName = "fretbuzz-s2-pw";
    private static nint _loop, _filter;
    private static void* _in, _outL, _outR;
    private static Pw.FilterEvents* _events;
    private static int _state;

    public string Name => $"PipeWire native pw_filter (libpipewire {Pw.LibraryVersion})";

    public bool Start(BackendOptions o)
    {
        Pw.Init(null, null);
        _loop = Pw.ThreadLoopNew("fretbuzz-s2", 0);
        _events = (Pw.FilterEvents*)NativeMemory.AllocZeroed((nuint)sizeof(Pw.FilterEvents));
        _events->Version = 1;
        _events->Process = &Process;
        _events->StateChanged = &OnStateChanged;

        var props = Pw.PropertiesNewString(
            $"media.type=Audio media.category=Filter media.role=DSP node.name={NodeName} " +
            $"node.latency={o.Frames}/48000 node.force-quantum={o.Frames} node.always-process=true");
        Pw.ThreadLoopLock(_loop);
        _filter = Pw.FilterNewSimple(Pw.ThreadLoopGetLoop(_loop), NodeName, props, _events, 0);
        _in = AddPort(Pw.DirectionInput, "in");
        _outL = AddPort(Pw.DirectionOutput, "out_l");
        _outR = AddPort(Pw.DirectionOutput, "out_r");
        var rc = Pw.FilterConnect(_filter, Pw.FilterFlagRtProcess, null, 0);
        Pw.ThreadLoopUnlock(_loop);
        if (rc < 0) { Console.Error.WriteLine($"pw_filter_connect: {rc}"); return false; }
        Pw.ThreadLoopStart(_loop);

        for (var i = 0; i < 50 && Volatile.Read(ref _state) < 3; i++) Thread.Sleep(20);
        Link(o.InPattern, $"{NodeName}:in", output: true);
        LinkOutputs(o.OutPattern);
        return true;
    }

    private static void* AddPort(uint direction, string name) =>
        Pw.FilterAddPort(_filter, direction, Pw.PortFlagMapBuffers, 8,
            Pw.PropertiesNewString($"format.dsp=\"32 bit float mono audio\" port.name={name}"), null, 0);

    // Linking is a control-plane job; for the probe, pw-link is good enough.
    private static void Link(string pattern, string ours, bool output)
    {
        var port = PwLinkList(output ? "-o" : "-i").FirstOrDefault(p => System.Text.RegularExpressions.Regex.IsMatch(p, pattern));
        if (port is null) { Console.WriteLine($"no port matches {pattern}"); return; }
        Run("pw-link", output ? $"\"{port}\" \"{ours}\"" : $"\"{ours}\" \"{port}\"");
        Console.WriteLine(output ? $"in <- {port}" : $"{ours} -> {port}");
    }

    private static void LinkOutputs(string pattern)
    {
        var ports = PwLinkList("-i").Where(p => System.Text.RegularExpressions.Regex.IsMatch(p, pattern)).Take(2).ToList();
        if (ports.Count > 0) { Run("pw-link", $"\"{NodeName}:out_l\" \"{ports[0]}\""); Console.WriteLine($"out_l -> {ports[0]}"); }
        if (ports.Count > 1) { Run("pw-link", $"\"{NodeName}:out_r\" \"{ports[1]}\""); Console.WriteLine($"out_r -> {ports[1]}"); }
    }

    private static List<string> PwLinkList(string flag) =>
        Run("pw-link", flag).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private static string Run(string file, string args)
    {
        using var p = System.Diagnostics.Process.Start(new ProcessStartInfo(file, args) { RedirectStandardOutput = true, RedirectStandardError = true })!;
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return output;
    }

    public string LatencyReport() =>
        "PipeWire: see the S6 latency report (pw-dump) for per-port latency; the filter itself adds no buffering.";

    public void Dispose()
    {
        if (_loop == 0) return;
        Pw.ThreadLoopLock(_loop);
        Pw.FilterDisconnect(_filter);
        Pw.FilterDestroy(_filter);
        Pw.ThreadLoopUnlock(_loop);
        Pw.ThreadLoopStop(_loop);
        Pw.ThreadLoopDestroy(_loop);
        _loop = 0;
    }

    [UnmanagedCallersOnly]
    private static void Process(nint data, Pw.SpaIoPosition* pos)
    {
        var n = (uint)pos->Duration;
        if ((pos->ClockFlags & Pw.SpaIoPosition.ClockFlagXrunRecover) != 0 && ProbeDsp.Recording)
            Interlocked.Increment(ref ProbeDsp.Xruns);
        // clock.rate is the duration unit, e.g. 1/48000 s.
        var periodUs = pos->RateDenom == 0 ? n * 1e6 / 48000 : n * 1e6 * pos->RateNum / pos->RateDenom;
        ProbeDsp.Process(Pw.FilterGetDspBuffer(_in, n), Pw.FilterGetDspBuffer(_outL, n), Pw.FilterGetDspBuffer(_outR, n),
            (int)n, (long)(pos->Nsec / 1000), periodUs);
    }

    [UnmanagedCallersOnly]
    private static void OnStateChanged(nint data, int oldState, int state, byte* error)
    {
        Volatile.Write(ref _state, state + 1); // shift so error (-1) maps to 0
    }
}
