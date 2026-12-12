using System.Runtime.CompilerServices;
using RiffRind.Audio.Devices.Windows;
using RiffRind.Audio.Engine;

namespace RiffRind.Audio.Devices.Tests;

/// <summary>What can be checked off Windows: struct layouts (sizes from the Windows SDK), pure helpers.</summary>
public class WindowsBackendTests
{
    [Fact]
    public void Struct_layouts_match_the_windows_sdk()
    {
        Assert.Equal(40, Unsafe.SizeOf<Wasapi.WaveFormatExtensibleData>());   // WAVEFORMATEXTENSIBLE
        Assert.Equal(52, Unsafe.SizeOf<Asio.ChannelInfo>());                   // ASIOChannelInfo
        Assert.Equal(24, Unsafe.SizeOf<Asio.BufferInfo>());                    // ASIOBufferInfo (x64)
        Assert.Equal(32, Unsafe.SizeOf<Asio.Callbacks>());                     // ASIOCallbacks (x64)
    }

    [Fact]
    public void Wave_format_is_consistent()
    {
        var f = Wasapi.Format(48000, 2, SampleType.Int32Lsb24);
        Assert.Equal((32, 24, 8, 384000u, 22), (f.BitsPerSample, f.ValidBitsPerSample, f.BlockAlign, f.AvgBytesPerSec, f.ExtraSize));
        Assert.Equal(SampleType.Int32, Wasapi.Codec(SampleType.Int32Lsb24)); // WASAPI left-justifies 24-in-32
        Assert.Equal(Wasapi.SubtypeFloat, Wasapi.Format(44100, 1, SampleType.Float32).SubFormat);
        Assert.Equal(6, Wasapi.Format(48000, 2, SampleType.Int24).BlockAlign);
    }

    [Theory]
    [InlineData(64, 32, 2048, 256, -1, 64)]     // powers of two
    [InlineData(100, 32, 2048, 256, -1, 128)]
    [InlineData(64, 48, 960, 480, 48, 96)]     // multiples of 48 from the minimum
    [InlineData(16, 48, 960, 480, 48, 48)]
    [InlineData(4096, 32, 2048, 256, -1, 2048)] // larger than allowed: the maximum
    [InlineData(64, 256, 256, 256, 0, 256)]    // fixed size
    [InlineData(64, 128, 1024, 512, 0, 512)]   // granularity 0: preferred only
    public void Asio_buffer_size_is_the_smallest_allowed_size_not_below_the_request(int wanted, int min, int max, int preferred, int granularity, int expected) =>
        Assert.Equal(expected, Asio.ChooseBufferSize(wanted, min, max, preferred, granularity));

    [Fact]
    public void Channel_names_follow_the_speaker_mask()
    {
        Assert.Equal("FL,FR", Wasapi.ChannelNames(2, 0x3));
        Assert.Equal("MONO", Wasapi.ChannelNames(1, 0));
        Assert.Equal("FC", Wasapi.ChannelNames(1, 0x4));
        Assert.Equal("AUX0,AUX1,AUX2,AUX3", Wasapi.ChannelNames(4, 0));
        Assert.Equal("FL,FR,AUX2", Wasapi.ChannelNames(3, 0x3));
    }

    [Theory]
    [InlineData(16, SampleType.Int16)]
    [InlineData(18, SampleType.Int32)]
    [InlineData(19, SampleType.Float32)]
    [InlineData(27, SampleType.Int32Lsb24)]
    [InlineData(1, null)] // big-endian
    public void Asio_sample_types(int asio, SampleType? expected) => Assert.Equal(expected, Asio.Codec(asio));

    [Fact]
    public void Windows_backends_are_unavailable_elsewhere()
    {
        if (OperatingSystem.IsWindows()) return;
        Assert.False(new WasapiBackend().IsAvailable);
        Assert.False(new AsioBackend().IsAvailable);
        Assert.Empty(new WasapiBackend().ListDevices());
        Assert.NotNull(new AsioBackend().Start(EngineConfig.Single(BackendKind.Asio, 64, "x", 0, "x"), new Silence()));
    }
}

/// <summary>A callback that outputs silence (backends under test).</summary>
internal sealed unsafe class Silence : IAudioCallback
{
    public void OnStart(int inputCount) { }

    public void Process(float** inputs, int inputCount, float* outL, float* outR, int frames, int sampleRate,
        long cycleStartNs, long periodNs, long position, bool backendXrun)
    {
        if (outL != null) new Span<float>(outL, frames).Clear();
        if (outR != null) new Span<float>(outR, frames).Clear();
    }
}
