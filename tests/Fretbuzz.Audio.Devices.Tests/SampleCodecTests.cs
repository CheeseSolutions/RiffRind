namespace Fretbuzz.Audio.Devices.Tests;

public unsafe class SampleCodecTests
{
    public static TheoryData<SampleType, double> Types => new()
    {
        { SampleType.Int16, 1.0 / 32768 }, { SampleType.Int24, 1.0 / 8388608 }, { SampleType.Int32, 1e-7 },
        { SampleType.Float32, 0 }, { SampleType.Float64, 0 }, { SampleType.Int32Lsb16, 1.0 / 32768 },
        { SampleType.Int32Lsb18, 1.0 / 131072 }, { SampleType.Int32Lsb20, 1.0 / 524288 }, { SampleType.Int32Lsb24, 1.0 / 8388608 },
    };

    [Theory]
    [MemberData(nameof(Types))]
    public void Round_trips_one_channel_of_an_interleaved_buffer(SampleType type, double tolerance)
    {
        const int frames = 100, channels = 3, channel = 1;
        var size = SampleCodec.BytesPerSample(type);
        var stride = size * channels;
        var src = new float[frames];
        for (var i = 0; i < frames; i++) src[i] = MathF.Sin(i * 0.3f) * 0.9f;
        src[0] = -1f;
        var device = new byte[frames * stride];
        Array.Fill(device, (byte)0xAB); // other channels must stay untouched
        var back = new float[frames];
        fixed (float* s = src, b = back)
        fixed (byte* d = device)
        {
            SampleCodec.FromFloat(s, type, d + channel * size, stride, frames);
            SampleCodec.ToFloat(d + channel * size, stride, type, b, frames);
        }
        for (var i = 0; i < frames; i++) Assert.Equal(src[i], back[i], tolerance + 1e-7);
        for (var i = 0; i < frames; i++) Assert.Equal(0xAB, device[i * stride]);
    }

    [Theory]
    [InlineData(SampleType.Int16, new byte[] { 0xFF, 0x7F }, 1.5f)]
    [InlineData(SampleType.Int16, new byte[] { 0x00, 0x80 }, -1.5f)]
    [InlineData(SampleType.Int24, new byte[] { 0xFF, 0xFF, 0x7F }, 2f)]
    [InlineData(SampleType.Int32Lsb24, new byte[] { 0xFF, 0xFF, 0x7F, 0x00 }, 2f)]
    [InlineData(SampleType.Int32, new byte[] { 0xFF, 0xFF, 0xFF, 0x7F }, 1f)]
    public void Integer_formats_clamp_at_full_scale(SampleType type, byte[] expected, float value)
    {
        var device = new byte[expected.Length];
        fixed (byte* d = device) SampleCodec.FromFloat(&value, type, d, expected.Length, 1);
        Assert.Equal(expected, device);
    }

    [Fact]
    public void Int24_reads_sign_extended()
    {
        var device = new byte[] { 0x00, 0x00, 0x80 };
        float v;
        fixed (byte* d = device) SampleCodec.ToFloat(d, 3, SampleType.Int24, &v, 1);
        Assert.Equal(-1f, v);
    }
}
