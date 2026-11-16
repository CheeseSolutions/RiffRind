using System.Runtime.InteropServices;
using System.Text;

namespace Fretbuzz.Audio;

// Blittable types shared by the engine's C ABI (NativeAOT library) and the in-process engine.
// Changing a layout means bumping EngineAbi.Version.

public static class EngineAbi
{
    public const int Version = 2;
    public const int NameBytes = 256;
    public const int ChannelBytes = 128;

    internal static unsafe void Write(byte* dst, int capacity, string? value)
    {
        var span = new Span<byte>(dst, capacity);
        span.Clear();
        if (string.IsNullOrEmpty(value)) return;
        // Truncates at a character boundary if the value doesn't fit; always NUL-terminated.
        System.Text.Unicode.Utf8.FromUtf16(value, span[..(capacity - 1)], out _, out var written);
        span[written] = 0;
    }

    internal static unsafe string Read(byte* src, int capacity)
    {
        var span = new ReadOnlySpan<byte>(src, capacity);
        var end = span.IndexOf((byte)0);
        return Encoding.UTF8.GetString(end < 0 ? span : span[..end]);
    }
}

public enum BackendKind { PipeWire = 0, Jack = 1 }

public enum ParamId { InputGainDb = 0, OutputVolumeDb = 1, Mute = 2 }

public enum EngineState { Stopped = 0, Running = 1, Error = 2 }

public enum DeviceDirection { Input = 0, Output = 1 }

[StructLayout(LayoutKind.Sequential)]
public unsafe struct EngineConfig
{
    public int Backend;
    /// <summary>Buffer size (graph quantum) in frames.</summary>
    public int Frames;
    /// <summary>Index into the input device's channels.</summary>
    public int InputChannel;
    private fixed byte _inputDevice[EngineAbi.NameBytes];
    private fixed byte _outputDevice[EngineAbi.NameBytes];

    public string InputDevice
    {
        readonly get { fixed (byte* p = _inputDevice) return EngineAbi.Read(p, EngineAbi.NameBytes); }
        set { fixed (byte* p = _inputDevice) EngineAbi.Write(p, EngineAbi.NameBytes, value); }
    }

    public string OutputDevice
    {
        readonly get { fixed (byte* p = _outputDevice) return EngineAbi.Read(p, EngineAbi.NameBytes); }
        set { fixed (byte* p = _outputDevice) EngineAbi.Write(p, EngineAbi.NameBytes, value); }
    }
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct DeviceInfo
{
    public int Direction;
    public int ChannelCount;
    private fixed byte _id[EngineAbi.NameBytes];
    private fixed byte _description[EngineAbi.NameBytes];
    private fixed byte _channels[EngineAbi.ChannelBytes];

    /// <summary>Stable identifier used in settings (PipeWire node.name, JACK client name).</summary>
    public string Id
    {
        readonly get { fixed (byte* p = _id) return EngineAbi.Read(p, EngineAbi.NameBytes); }
        set { fixed (byte* p = _id) EngineAbi.Write(p, EngineAbi.NameBytes, value); }
    }

    public string Description
    {
        readonly get { fixed (byte* p = _description) return EngineAbi.Read(p, EngineAbi.NameBytes); }
        set { fixed (byte* p = _description) EngineAbi.Write(p, EngineAbi.NameBytes, value); }
    }

    /// <summary>Channel names, comma separated (e.g. "FL,FR" or "MONO").</summary>
    public string Channels
    {
        readonly get { fixed (byte* p = _channels) return EngineAbi.Read(p, EngineAbi.ChannelBytes); }
        set { fixed (byte* p = _channels) EngineAbi.Write(p, EngineAbi.ChannelBytes, value); }
    }
}

/// <summary>Snapshot of the engine. Peaks are "since the previous snapshot".</summary>
[StructLayout(LayoutKind.Sequential)]
public struct EngineStatus
{
    public int State;
    public int Backend;
    /// <summary>Frames per callback as actually delivered.</summary>
    public int Frames;
    public int SampleRate;

    public float InputPeak, InputRms, OutputPeak, OutputRms;

    public long Cycles;
    /// <summary>Our callback returned after its deadline (end of the cycle).</summary>
    public long LateCallbacks;
    /// <summary>The graph skipped cycles: the stream position jumped. Not caused by our callback.</summary>
    public long SkippedCycles;
    /// <summary>Xruns reported by the backend (PipeWire xrun-recover flag, JACK xrun callback).</summary>
    public long BackendXruns;
    public long InputClips;

    public int CallbackP99Us, CallbackMaxUs, EndOffsetP999Us, EndOffsetMaxUs;

    /// <summary>Software latency reported by the backend, in frames; -1 when unknown.</summary>
    public float CaptureLatencyFrames, PlaybackLatencyFrames;

    public int InputConnected, OutputConnected;

    /// <summary>GCs of the runtime the engine runs in. In the NativeAOT library this should stay 0.</summary>
    public long EngineGcCount;
    public long BytesAllocatedInCallback;
}
