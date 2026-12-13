using System.Runtime.InteropServices;
using static RiffRind.Audio.Devices.Windows.Win32;

namespace RiffRind.Audio.Devices.Windows;

/// <summary>
/// Minimal MMDevice / WASAPI binding: vtable slots from mmdeviceapi.h and audioclient.h (Windows SDK).
/// All methods return HRESULTs; nothing here allocates on the audio path.
/// </summary>
internal static unsafe class Wasapi
{
    public static readonly Guid ClsidMMDeviceEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    public static readonly Guid IidMMDeviceEnumerator = new("A95664D2-9614-4F35-A746-DE8DB63617E6");
    public static readonly Guid IidAudioClient = new("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
    public static readonly Guid IidAudioRenderClient = new("F294ACFC-3146-4483-A7BF-ADDCA7C260E2");
    public static readonly Guid IidAudioCaptureClient = new("C8ADBD64-E71E-48a0-A4DE-185C395CD317");
    public static readonly Guid SubtypePcm = new("00000001-0000-0010-8000-00aa00389b71");
    public static readonly Guid SubtypeFloat = new("00000003-0000-0010-8000-00aa00389b71");

    public const int ERender = 0, ECapture = 1;
    public const uint DeviceStateActive = 1;
    public const int ShareModeShared = 0, ShareModeExclusive = 1;
    public const uint StreamFlagsEventCallback = 0x00040000;
    public const uint BufferFlagsDiscontinuity = 1, BufferFlagsSilent = 2;
    public const int E_BufferSizeNotAligned = unchecked((int)0x88890019);
    public const int E_DeviceInvalidated = unchecked((int)0x88890004);
    public const int E_UnsupportedFormat = unchecked((int)0x88890008);
    public const int E_DeviceInUse = unchecked((int)0x8889000A);
    public const int E_ExclusiveModeNotAllowed = unchecked((int)0x8889000E);
    public const ushort WaveFormatExtensible = 0xFFFE;

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct WaveFormatExtensibleData
    {
        public ushort FormatTag, Channels;
        public uint SamplesPerSec, AvgBytesPerSec;
        public ushort BlockAlign, BitsPerSample, ExtraSize;
        public ushort ValidBitsPerSample;
        public uint ChannelMask;
        public Guid SubFormat;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey { public Guid FormatId; public uint PropertyId; }

    // IMMDeviceEnumerator
    public static int EnumAudioEndpoints(nint e, int flow, uint mask, nint* collection) =>
        ((delegate* unmanaged<nint, int, uint, nint*, int>)Vt(e)[3])(e, flow, mask, collection);
    public static int GetDevice(nint e, char* id, nint* device) => ((delegate* unmanaged<nint, char*, nint*, int>)Vt(e)[5])(e, id, device);

    // IMMDeviceCollection
    public static int GetCount(nint c, uint* count) => ((delegate* unmanaged<nint, uint*, int>)Vt(c)[3])(c, count);
    public static int Item(nint c, uint index, nint* device) => ((delegate* unmanaged<nint, uint, nint*, int>)Vt(c)[4])(c, index, device);

    // IMMDevice
    public static int Activate(nint d, Guid* iid, uint context, nint* result) =>
        ((delegate* unmanaged<nint, Guid*, uint, void*, nint*, int>)Vt(d)[3])(d, iid, context, null, result);
    public static int OpenPropertyStore(nint d, nint* store) => ((delegate* unmanaged<nint, uint, nint*, int>)Vt(d)[4])(d, 0 /* STGM_READ */, store);
    public static int GetId(nint d, char** id) => ((delegate* unmanaged<nint, char**, int>)Vt(d)[5])(d, id);

    // IPropertyStore
    private static int GetValue(nint s, PropertyKey* key, void* propVariant) =>
        ((delegate* unmanaged<nint, PropertyKey*, void*, int>)Vt(s)[5])(s, key, propVariant);

    // IAudioClient
    public static int Initialize(nint c, int shareMode, uint flags, long bufferDuration, long periodicity, WaveFormatExtensibleData* format) =>
        ((delegate* unmanaged<nint, int, uint, long, long, WaveFormatExtensibleData*, Guid*, int>)Vt(c)[3])(c, shareMode, flags, bufferDuration, periodicity, format, null);
    public static int GetBufferSize(nint c, uint* frames) => ((delegate* unmanaged<nint, uint*, int>)Vt(c)[4])(c, frames);
    public static int GetStreamLatency(nint c, long* latency) => ((delegate* unmanaged<nint, long*, int>)Vt(c)[5])(c, latency);
    public static int GetCurrentPadding(nint c, uint* frames) => ((delegate* unmanaged<nint, uint*, int>)Vt(c)[6])(c, frames);
    public static int IsFormatSupported(nint c, int shareMode, WaveFormatExtensibleData* format) =>
        ((delegate* unmanaged<nint, int, WaveFormatExtensibleData*, nint*, int>)Vt(c)[7])(c, shareMode, format, null);
    public static int GetMixFormat(nint c, WaveFormatExtensibleData** format) => ((delegate* unmanaged<nint, WaveFormatExtensibleData**, int>)Vt(c)[8])(c, format);
    public static int GetDevicePeriod(nint c, long* defaultPeriod, long* minimumPeriod) =>
        ((delegate* unmanaged<nint, long*, long*, int>)Vt(c)[9])(c, defaultPeriod, minimumPeriod);
    public static int Start(nint c) => ((delegate* unmanaged<nint, int>)Vt(c)[10])(c);
    public static int Stop(nint c) => ((delegate* unmanaged<nint, int>)Vt(c)[11])(c);
    public static int SetEventHandle(nint c, nint handle) => ((delegate* unmanaged<nint, nint, int>)Vt(c)[13])(c, handle);
    public static int GetService(nint c, Guid* iid, nint* service) => ((delegate* unmanaged<nint, Guid*, nint*, int>)Vt(c)[14])(c, iid, service);

    // IAudioRenderClient
    public static int RenderGetBuffer(nint r, uint frames, byte** data) => ((delegate* unmanaged<nint, uint, byte**, int>)Vt(r)[3])(r, frames, data);
    public static int RenderReleaseBuffer(nint r, uint frames, uint flags) => ((delegate* unmanaged<nint, uint, uint, int>)Vt(r)[4])(r, frames, flags);

    // IAudioCaptureClient
    public static int CaptureGetBuffer(nint c, byte** data, uint* frames, uint* flags, ulong* devicePosition, ulong* qpcPosition) =>
        ((delegate* unmanaged<nint, byte**, uint*, uint*, ulong*, ulong*, int>)Vt(c)[3])(c, data, frames, flags, devicePosition, qpcPosition);
    public static int CaptureReleaseBuffer(nint c, uint frames) => ((delegate* unmanaged<nint, uint, int>)Vt(c)[4])(c, frames);
    public static int GetNextPacketSize(nint c, uint* frames) => ((delegate* unmanaged<nint, uint*, int>)Vt(c)[5])(c, frames);

    public static nint CreateEnumerator()
    {
        nint e;
        var clsid = ClsidMMDeviceEnumerator;
        var iid = IidMMDeviceEnumerator;
        var hr = CoCreateInstance(&clsid, 0, CLSCTX_ALL, &iid, &e);
        if (hr < 0) throw new WasapiException(hr, "Creating the device enumerator");
        return e;
    }

    public static string DeviceId(nint device)
    {
        char* id;
        if (GetId(device, &id) < 0) return "";
        try { return new string(id); }
        finally { CoTaskMemFree((nint)id); }
    }

    public static string FriendlyName(nint device)
    {
        nint store;
        if (OpenPropertyStore(device, &store) < 0) return "";
        try
        {
            // PKEY_Device_FriendlyName
            var key = new PropertyKey { FormatId = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), PropertyId = 14 };
            var pv = stackalloc byte[24];
            new Span<byte>(pv, 24).Clear();
            if (GetValue(store, &key, pv) < 0) return "";
            try { return *(ushort*)pv == 31 /* VT_LPWSTR */ ? new string(*(char**)(pv + 8)) : ""; }
            finally { _ = PropVariantClear(pv); }
        }
        finally { Release(store); }
    }

    /// <summary>Channel count and channel names of the device's shared-mode mix format.</summary>
    public static (int Count, string Names) Channels(nint device)
    {
        nint client;
        var iid = IidAudioClient;
        if (Activate(device, &iid, CLSCTX_ALL, &client) < 0) return (0, "");
        try
        {
            WaveFormatExtensibleData* mix;
            if (GetMixFormat(client, &mix) < 0) return (0, "");
            try
            {
                var mask = mix->FormatTag == WaveFormatExtensible ? mix->ChannelMask : 0;
                return (mix->Channels, ChannelNames(mix->Channels, mask));
            }
            finally { CoTaskMemFree((nint)mix); }
        }
        finally { Release(client); }
    }

    private static readonly string[] SpeakerNames = ["FL", "FR", "FC", "LFE", "BL", "BR", "FLC", "FRC", "BC", "SL", "SR"];

    internal static string ChannelNames(int channels, uint mask)
    {
        var names = new List<string>(channels);
        for (var bit = 0; bit < SpeakerNames.Length && names.Count < channels; bit++)
            if ((mask & (1u << bit)) != 0) names.Add(SpeakerNames[bit]);
        if (channels == 1 && names.Count == 0) names.Add("MONO");
        while (names.Count < channels) names.Add($"AUX{names.Count}");
        return string.Join(',', names);
    }

    internal static WaveFormatExtensibleData Format(int rate, int channels, SampleType type)
    {
        var (container, valid) = type switch
        {
            SampleType.Int16 => (16, 16),
            SampleType.Int24 => (24, 24),
            SampleType.Int32Lsb24 => (32, 24), // 24 valid bits in a 32-bit container
            _ => (32, 32),
        };
        var blockAlign = channels * container / 8;
        return new WaveFormatExtensibleData
        {
            FormatTag = WaveFormatExtensible,
            Channels = (ushort)channels,
            SamplesPerSec = (uint)rate,
            AvgBytesPerSec = (uint)(rate * blockAlign),
            BlockAlign = (ushort)blockAlign,
            BitsPerSample = (ushort)container,
            ExtraSize = 22,
            ValidBitsPerSample = (ushort)valid,
            ChannelMask = channels switch { 1 => 0x4, 2 => 0x3, _ => 0 },
            SubFormat = type == SampleType.Float32 ? SubtypeFloat : SubtypePcm,
        };
    }

    /// <summary>
    /// How we read/write a negotiated format. WASAPI left-justifies 24-in-32 (unlike ASIO's Int32Lsb24), so it is
    /// read as full-scale Int32.
    /// </summary>
    internal static SampleType Codec(SampleType negotiated) => negotiated == SampleType.Int32Lsb24 ? SampleType.Int32 : negotiated;

    /// <summary>The codec for a shared-mode mix format (WAVEFORMATEX or WAVEFORMATEXTENSIBLE).</summary>
    internal static SampleType? MixCodec(WaveFormatExtensibleData* f)
    {
        var isFloat = f->FormatTag == 3 || f->FormatTag == WaveFormatExtensible && f->SubFormat == SubtypeFloat;
        var isPcm = f->FormatTag == 1 || f->FormatTag == WaveFormatExtensible && f->SubFormat == SubtypePcm;
        return (isFloat, isPcm, f->BitsPerSample) switch
        {
            (true, _, 32) => SampleType.Float32,
            (true, _, 64) => SampleType.Float64,
            (_, true, 16) => SampleType.Int16,
            (_, true, 24) => SampleType.Int24,
            (_, true, 32) => SampleType.Int32,
            _ => null,
        };
    }

    internal static string Describe(int hr) => hr switch
    {
        E_DeviceInUse => "the device is in use by another application (exclusive mode)",
        E_ExclusiveModeNotAllowed => "exclusive mode is disabled for this device (Sound settings > device > Advanced > \"Allow applications to take exclusive control\")",
        E_UnsupportedFormat => "the device supports none of the formats we tried",
        E_DeviceInvalidated => "the device was unplugged or disabled",
        _ => Hr(hr),
    };
}

internal sealed class WasapiException : Exception
{
    public WasapiException(int hr, string what) : base($"{what}: {Wasapi.Describe(hr)}") => HResult = hr;
}
