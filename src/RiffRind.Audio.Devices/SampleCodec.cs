namespace RiffRind.Audio.Devices;

/// <summary>Device sample formats (all little-endian). Int32LsbN: N significant bits in the low end of 32 (ASIO).</summary>
public enum SampleType { Int16, Int24, Int32, Float32, Float64, Int32Lsb16, Int32Lsb18, Int32Lsb20, Int32Lsb24 }

/// <summary>
/// Converts one channel between a device buffer and float samples. <c>stride</c> is the distance in bytes between
/// consecutive frames of the channel (sample size for planar buffers, sample size × channels for interleaved ones).
/// Allocation-free; safe on the audio thread.
/// </summary>
public static unsafe class SampleCodec
{
    public static int BytesPerSample(SampleType type) => type switch
    {
        SampleType.Int16 => 2,
        SampleType.Int24 => 3,
        SampleType.Float64 => 8,
        _ => 4,
    };

    private static int LowBits(SampleType type) => type switch
    {
        SampleType.Int32Lsb16 => 16,
        SampleType.Int32Lsb18 => 18,
        SampleType.Int32Lsb20 => 20,
        SampleType.Int32Lsb24 => 24,
        _ => 32,
    };

    public static void ToFloat(byte* src, int stride, SampleType type, float* dst, int frames)
    {
        switch (type)
        {
            case SampleType.Int16:
                for (var i = 0; i < frames; i++, src += stride) dst[i] = *(short*)src * (1f / 32768f);
                break;
            case SampleType.Int24:
                for (var i = 0; i < frames; i++, src += stride) dst[i] = ((src[0] << 8 | src[1] << 16 | src[2] << 24) >> 8) * (1f / 8388608f);
                break;
            case SampleType.Float32:
                for (var i = 0; i < frames; i++, src += stride) dst[i] = *(float*)src;
                break;
            case SampleType.Float64:
                for (var i = 0; i < frames; i++, src += stride) dst[i] = (float)*(double*)src;
                break;
            default:
                {
                    var scale = (float)(1.0 / (1L << (LowBits(type) - 1)));
                    for (var i = 0; i < frames; i++, src += stride) dst[i] = *(int*)src * scale;
                    break;
                }
        }
    }

    /// <summary>Writes floats into a device buffer; integer formats are clamped to full scale.</summary>
    public static void FromFloat(float* src, SampleType type, byte* dst, int stride, int frames)
    {
        switch (type)
        {
            case SampleType.Int16:
                for (var i = 0; i < frames; i++, dst += stride) *(short*)dst = (short)Quantize(src[i], 16);
                break;
            case SampleType.Int24:
                for (var i = 0; i < frames; i++, dst += stride)
                {
                    var v = Quantize(src[i], 24);
                    dst[0] = (byte)v; dst[1] = (byte)(v >> 8); dst[2] = (byte)(v >> 16);
                }
                break;
            case SampleType.Float32:
                for (var i = 0; i < frames; i++, dst += stride) *(float*)dst = src[i];
                break;
            case SampleType.Float64:
                for (var i = 0; i < frames; i++, dst += stride) *(double*)dst = src[i];
                break;
            default:
                {
                    var bits = LowBits(type);
                    for (var i = 0; i < frames; i++, dst += stride) *(int*)dst = Quantize(src[i], bits);
                    break;
                }
        }
    }

    public static void Silence(byte* dst, SampleType type, int stride, int frames)
    {
        var size = BytesPerSample(type);
        for (var i = 0; i < frames; i++, dst += stride) new Span<byte>(dst, size).Clear();
    }

    private static int Quantize(float v, int bits)
    {
        var full = (double)(1L << (bits - 1));
        var q = Math.Round(v * full);
        return (int)Math.Clamp(q, -full, full - 1);
    }
}
