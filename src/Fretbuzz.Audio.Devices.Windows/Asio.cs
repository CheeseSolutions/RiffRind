using System.Runtime.InteropServices;
using static Fretbuzz.Audio.Devices.Windows.Win32;

namespace Fretbuzz.Audio.Devices.Windows;

/// <summary>
/// The IASIO driver interface (COM vtable, 64-bit Windows only), written from the public interface description;
/// no Steinberg SDK code. Windows <c>long</c> is 32-bit, so ASIO's long/ASIOBool/ASIOError are int here.
/// </summary>
internal static unsafe class Asio
{
    public const int Ok = 0;
    public const int Success = 0x3f4847a0;
    public const int NotPresent = -1000;

    // asioMessage selectors
    public const int SelectorSupported = 1, EngineVersion = 2, ResetRequest = 3, BufferSizeChange = 4, ResyncRequest = 5,
        LatenciesChanged = 6, SupportsTimeInfo = 7, Overload = 15;

    [StructLayout(LayoutKind.Sequential)]
    public struct ChannelInfo
    {
        public int Channel, IsInput, IsActive, ChannelGroup, Type;
        public fixed byte Name[32];
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BufferInfo
    {
        public int IsInput, ChannelNum;
        public nint Buffer0, Buffer1;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Callbacks
    {
        public delegate* unmanaged<int, int, void> BufferSwitch;
        public delegate* unmanaged<double, void> SampleRateDidChange;
        public delegate* unmanaged<int, int, nint, double*, int> AsioMessage;
        public delegate* unmanaged<nint, int, int, nint> BufferSwitchTimeInfo;
    }

    public static int Init(nint d, nint sysHandle) => ((delegate* unmanaged<nint, nint, int>)Vt(d)[3])(d, sysHandle);
    public static void GetErrorMessage(nint d, byte* text) => ((delegate* unmanaged<nint, byte*, void>)Vt(d)[6])(d, text);
    public static int Start(nint d) => ((delegate* unmanaged<nint, int>)Vt(d)[7])(d);
    public static int Stop(nint d) => ((delegate* unmanaged<nint, int>)Vt(d)[8])(d);
    public static int GetChannels(nint d, int* inputs, int* outputs) => ((delegate* unmanaged<nint, int*, int*, int>)Vt(d)[9])(d, inputs, outputs);
    public static int GetLatencies(nint d, int* input, int* output) => ((delegate* unmanaged<nint, int*, int*, int>)Vt(d)[10])(d, input, output);
    public static int GetBufferSize(nint d, int* min, int* max, int* preferred, int* granularity) =>
        ((delegate* unmanaged<nint, int*, int*, int*, int*, int>)Vt(d)[11])(d, min, max, preferred, granularity);
    public static int CanSampleRate(nint d, double rate) => ((delegate* unmanaged<nint, double, int>)Vt(d)[12])(d, rate);
    public static int GetSampleRate(nint d, double* rate) => ((delegate* unmanaged<nint, double*, int>)Vt(d)[13])(d, rate);
    public static int SetSampleRate(nint d, double rate) => ((delegate* unmanaged<nint, double, int>)Vt(d)[14])(d, rate);
    public static int GetChannelInfo(nint d, ChannelInfo* info) => ((delegate* unmanaged<nint, ChannelInfo*, int>)Vt(d)[18])(d, info);
    public static int CreateBuffers(nint d, BufferInfo* infos, int count, int size, Callbacks* callbacks) =>
        ((delegate* unmanaged<nint, BufferInfo*, int, int, Callbacks*, int>)Vt(d)[19])(d, infos, count, size, callbacks);
    public static int DisposeBuffers(nint d) => ((delegate* unmanaged<nint, int>)Vt(d)[20])(d);
    public static int ControlPanel(nint d) => ((delegate* unmanaged<nint, int>)Vt(d)[21])(d);
    public static int OutputReady(nint d) => ((delegate* unmanaged<nint, int>)Vt(d)[23])(d);

    /// <summary>ASIOSampleType → our codec; null for big-endian and DSD types (not used by Windows drivers).</summary>
    public static SampleType? Codec(int asioType) => asioType switch
    {
        16 => SampleType.Int16,
        17 => SampleType.Int24,
        18 => SampleType.Int32,
        19 => SampleType.Float32,
        20 => SampleType.Float64,
        24 => SampleType.Int32Lsb16,
        25 => SampleType.Int32Lsb18,
        26 => SampleType.Int32Lsb20,
        27 => SampleType.Int32Lsb24,
        _ => null,
    };

    /// <summary>
    /// Picks the driver buffer size for a wanted size: the smallest allowed size ≥ wanted (else the largest).
    /// Granularity -1 means powers of two; 0 (or min = max) means only the preferred size.
    /// </summary>
    public static int ChooseBufferSize(int wanted, int min, int max, int preferred, int granularity)
    {
        if (min >= max || granularity == 0) return preferred;
        var best = max;
        if (granularity < 0)
        {
            for (var size = min; size <= max && size > 0; size *= 2)
                if (size >= wanted) { best = size; break; }
        }
        else
        {
            for (var size = min; size <= max; size += granularity)
                if (size >= wanted) { best = size; break; }
        }
        return best;
    }

    public static string ErrorMessage(nint driver)
    {
        var text = stackalloc byte[128];
        new Span<byte>(text, 128).Clear();
        GetErrorMessage(driver, text);
        return Marshal.PtrToStringAnsi((nint)text) ?? "";
    }

    public static string Name(in ChannelInfo info)
    {
        fixed (byte* p = info.Name)
        {
            var length = new ReadOnlySpan<byte>(p, 32).IndexOf((byte)0);
            return Marshal.PtrToStringAnsi((nint)p, length < 0 ? 32 : length);
        }
    }

    public static string Describe(int error) => error switch
    {
        NotPresent => "hardware not present",
        -999 => "hardware malfunction",
        -998 => "invalid parameter",
        -997 => "invalid mode",
        -996 => "hardware is not running (no sample clock)",
        -995 => "no clock",
        -994 => "out of memory",
        _ => $"error {error}",
    };
}
