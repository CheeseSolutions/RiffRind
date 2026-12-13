using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace RiffRind.Audio.Engine;

// Blittable types shared by the engine's C ABI (NativeAOT library) and the in-process engine.
// Changing a layout means bumping EngineAbi.Version. Enum fields are 32-bit integers in the C ABI.

public static class EngineAbi
{
    /// <summary>
    /// 4: effect chains (rr_chain_set, rr_block_param, rr_block_enable), stereo chain output tap.
    /// 5: host plugin bridges (rr_bridge_create, rr_bridge_get, rr_bridge_destroy, rr_bridge_signal, rr_plugin_callback).
    /// 6: native CLAP/VST3 plugins (rr_native_request, rr_native_response, rr_native_idle, rr_native_param_get,
    ///    rr_native_param_set, rr_native_param_text); chain blocks of type "native".
    /// 7: the song stream (rr_song_create, rr_song_destroy; <see cref="SongStream"/> layout).
    /// 8: taps carry the timing of their last block (<see cref="NativeFloatRing.ReadTime"/>), for input timestamps.
    /// 9: rr_native_request speaks <c>NativePluginRequest</c> / <c>NativePluginResponse</c> (instance details under "info").
    /// 10: input feeds (rr_feed_create, rr_feed_destroy): a mono <see cref="NativeFloatRing"/> added to an input before
    ///     its chain (a synthesized part heard through a tone).
    /// 11: rr_chain_set's JSON is camelCase and carries plugin connections under "wiring"; a block the engine can't
    ///     build keeps its place (blocks are addressed by their index in the chain).
    /// 12: generated inputs (<see cref="InputConfig.Source"/>: an input without a capture device) and note sources
    ///     (rr_notes_open, rr_notes_close; <see cref="NativeNoteRing"/> layout): note events played by a built-in
    ///     voice into an input before its chain (ADR 0023).
    /// </summary>
    public const int Version = 12;
    public const int MaxInputs = 4;
    public const int MaxTapChannels = 8;
    /// <summary>Devices one <c>IEngine.ListDevices</c> call returns at most.</summary>
    public const int MaxDevices = 128;
    /// <summary>Plugin bridges (ADR 0007) the engine can hold at once.</summary>
    public const int MaxBridges = 32;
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

public enum BackendKind { PipeWire = 0, Jack = 1, Wasapi = 2, Asio = 3, CoreAudio = 4 }

/// <summary>Parameters; <see cref="InputGainDb"/> takes the input index, the others ignore it.</summary>
public enum ParamId { InputGainDb = 0, OutputVolumeDb = 1, Mute = 2 }

[Flags]
[SuppressMessage("Naming", "CA1711", Justification = "The flags word of the native engine ABI, named as the C header names it.")]
public enum EngineFlags
{
    None = 0,
    /// <summary>WASAPI: fall back to shared mode (higher latency) when exclusive mode is refused or busy.</summary>
    AllowSharedMode = 1,
}

public enum EngineState { Stopped = 0, Running = 1, Error = 2 }

public enum DeviceDirection { Input = 0, Output = 1 }

/// <summary>What a tap channel carries.</summary>
public static class TapSource
{
    /// <summary>Raw samples of input <paramref name="index"/> (before gain): the DI signal.</summary>
    public static int Input(int index) => index;

    /// <summary>The mixed chains' output (left), before the master volume and mute: what gets recorded as "processed".</summary>
    public const int ChainOutput = 16;
    /// <summary>The mixed chain output (right; equals left while every chain is mono).</summary>
    public const int ChainOutputRight = 17;
}

/// <summary>Where an input's signal comes from.</summary>
public enum InputSource
{
    /// <summary>A channel of a capture device (a guitar).</summary>
    Device = 0,
    /// <summary>Nothing is captured: the input starts silent, and what plays into it is made in the engine or fed by
    /// the host (a note source, a feed). Its device and channel are ignored.</summary>
    Generated = 1,
}

/// <summary>The voices a note source can play (<c>rr_notes_open</c>).</summary>
public enum NoteVoice
{
    /// <summary>The built-in keys: an electric piano.</summary>
    Keys = 0,
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct InputConfig
{
    /// <summary>Index into the device's channels.</summary>
    public int Channel;
    /// <summary>ABI 12 (the field was reserved, 0, before).</summary>
    public InputSource Source;
    private fixed byte _device[EngineAbi.NameBytes];

    public string Device
    {
        readonly get { fixed (byte* p = _device) return EngineAbi.Read(p, EngineAbi.NameBytes); }
        set { fixed (byte* p = _device) EngineAbi.Write(p, EngineAbi.NameBytes, value); }
    }
}

[InlineArray(EngineAbi.MaxInputs)]
public struct InputConfigArray { private InputConfig _element; }

[StructLayout(LayoutKind.Sequential)]
public unsafe struct EngineConfig
{
    public BackendKind Backend;
    /// <summary>Buffer size (graph quantum) in frames.</summary>
    public int Frames;
    /// <summary>Number of used entries in <see cref="Inputs"/> (1..<see cref="EngineAbi.MaxInputs"/>).</summary>
    public int InputCount;
    public EngineFlags Flags;
    /// <summary>Inputs, e.g. one per player. All are mixed into the output for now (a chain per input comes with M4).</summary>
    public InputConfigArray Inputs;
    private fixed byte _outputDevice[EngineAbi.NameBytes];

    public string OutputDevice
    {
        readonly get { fixed (byte* p = _outputDevice) return EngineAbi.Read(p, EngineAbi.NameBytes); }
        set { fixed (byte* p = _outputDevice) EngineAbi.Write(p, EngineAbi.NameBytes, value); }
    }

    /// <summary>The used inputs as (device, channel), clamped to <see cref="EngineAbi.MaxInputs"/>: what a backend
    /// opens (the engine hands backends the captured inputs only, <see cref="CapturedOnly"/>). Control thread.</summary>
    public readonly List<(string Device, int Channel)> InputList()
    {
        var list = new List<(string, int)>();
        for (var k = 0; k < Math.Clamp(InputCount, 0, EngineAbi.MaxInputs); k++) list.Add((Inputs[k].Device, Inputs[k].Channel));
        return list;
    }

    /// <summary>
    /// This configuration with its captured inputs only, in their order, for a backend; <paramref name="backendIndex"/>
    /// says for each of this configuration's inputs which of the backend's it is (−1: generated). Control thread.
    /// </summary>
    public readonly EngineConfig CapturedOnly(Span<int> backendIndex)
    {
        var captured = this;
        captured.InputCount = 0;
        for (var k = 0; k < EngineAbi.MaxInputs; k++)
        {
            if (k < backendIndex.Length) backendIndex[k] = -1;
            captured.Inputs[k] = default;
        }
        for (var k = 0; k < Math.Clamp(InputCount, 0, EngineAbi.MaxInputs); k++)
        {
            if (Inputs[k].Source == InputSource.Generated) continue;
            if (k < backendIndex.Length) backendIndex[k] = captured.InputCount;
            captured.Inputs[captured.InputCount++] = Inputs[k];
        }
        return captured;
    }

    /// <summary>Convenience for the common single-input setup.</summary>
    public static EngineConfig Single(BackendKind backend, int frames, string inputDevice, int inputChannel, string outputDevice)
    {
        var c = new EngineConfig { Backend = backend, Frames = frames, InputCount = 1, OutputDevice = outputDevice };
        c.Inputs[0].Device = inputDevice;
        c.Inputs[0].Channel = inputChannel;
        return c;
    }
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct DeviceInfo
{
    public DeviceDirection Direction;
    public int ChannelCount;
    private fixed byte _id[EngineAbi.NameBytes];
    private fixed byte _description[EngineAbi.NameBytes];
    private fixed byte _channels[EngineAbi.ChannelBytes];

    /// <summary>Stable identifier used in settings (PipeWire node.name, JACK client name, WASAPI endpoint id).</summary>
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

[StructLayout(LayoutKind.Sequential)]
public struct InputStatus
{
    /// <summary>Peak since the previous snapshot and smoothed RMS, after the input gain.</summary>
    public float Peak, Rms;
    public long Clips;
    public int Connected;
    private int _reserved;
}

[InlineArray(EngineAbi.MaxInputs)]
public struct InputStatusArray { private InputStatus _element; }

/// <summary>Snapshot of the engine. Peaks are "since the previous snapshot".</summary>
[StructLayout(LayoutKind.Sequential)]
public struct EngineStatus
{
    public EngineState State;
    public BackendKind Backend;
    /// <summary>Frames per callback as actually delivered.</summary>
    public int Frames;
    public int SampleRate;

    public float OutputPeak, OutputRms;
    public int InputCount;
    public int OutputConnected;

    public long Cycles;
    /// <summary>Our callback returned after its deadline (end of the cycle).</summary>
    public long LateCallbacks;
    /// <summary>The graph skipped cycles: the stream position jumped. Not caused by our callback.</summary>
    public long SkippedCycles;
    /// <summary>Xruns reported by the backend (PipeWire xrun-recover flag, JACK xrun callback, WASAPI glitches).</summary>
    public long BackendXruns;

    public int CallbackP99Us, CallbackMaxUs, EndOffsetP999Us, EndOffsetMaxUs;

    /// <summary>Software latency reported by the backend, in frames; -1 when unknown.</summary>
    public float CaptureLatencyFrames, PlaybackLatencyFrames;

    /// <summary>GCs of the runtime the engine runs in. In the NativeAOT library this should stay 0.</summary>
    public long EngineGcCount;
    public long BytesAllocatedInCallback;

    public InputStatusArray Inputs;
}

[InlineArray(EngineAbi.MaxTapChannels)]
public struct TapSourceArray { private int _element; }

/// <summary>A tap: <see cref="ChannelCount"/> signals written frame-interleaved into one ring, so they stay sample-aligned.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct TapSpec
{
    public int ChannelCount;
    /// <summary>Ring size in frames; a block that doesn't fit is dropped whole (and counted).</summary>
    public int CapacityFrames;
    /// <summary><see cref="TapSource"/> values, one per channel.</summary>
    public TapSourceArray Sources;

    /// <summary>Frames a tap holds for something that listens to an input off the audio thread (tuner, judge, calibration): over a second at any rate.</summary>
    public const int ListeningFrames = 1 << 16;

    /// <summary>A tap on engine input <paramref name="input"/> alone, for something that listens to what is played into it.</summary>
    public static TapSpec Listening(int input) => Of(ListeningFrames, TapSource.Input(input));

    public static TapSpec Of(int capacityFrames, params ReadOnlySpan<int> sources)
    {
        if (sources.Length is < 1 or > EngineAbi.MaxTapChannels) throw new ArgumentOutOfRangeException(nameof(sources));
        var spec = new TapSpec { ChannelCount = sources.Length, CapacityFrames = capacityFrames };
        for (var i = 0; i < sources.Length; i++) spec.Sources[i] = sources[i];
        return spec;
    }
}
