namespace Fretbuzz.Dsp;

/// <summary>Minimal WAV reading (for impulse responses) and offline resampling.</summary>
public static class Wav
{
    /// <summary>
    /// Reads a WAV file mixed down to mono: PCM 16/24/32-bit, IEEE float 32/64, plain or WAVE_FORMAT_EXTENSIBLE.
    /// Throws <see cref="InvalidDataException"/> for anything else.
    /// </summary>
    public static (float[] Samples, int SampleRate) ReadMono(string path) => ReadMono(File.ReadAllBytes(path));

    public static (float[] Samples, int SampleRate) ReadMono(ReadOnlySpan<byte> file)
    {
        if (file.Length < 12 || !file[..4].SequenceEqual("RIFF"u8) || !file.Slice(8, 4).SequenceEqual("WAVE"u8))
            throw new InvalidDataException("not a WAV file");
        int format = 0, channels = 0, rate = 0, bits = 0;
        var data = ReadOnlySpan<byte>.Empty;
        for (var at = 12; at + 8 <= file.Length;)
        {
            var id = file.Slice(at, 4);
            var size = BitConverter.ToInt32(file.Slice(at + 4, 4));
            var body = file.Slice(at + 8, Math.Min(Math.Max(size, 0), file.Length - at - 8));
            if (id.SequenceEqual("fmt "u8) && body.Length >= 16)
            {
                format = BitConverter.ToUInt16(body);
                channels = BitConverter.ToUInt16(body[2..]);
                rate = BitConverter.ToInt32(body[4..]);
                bits = BitConverter.ToUInt16(body[14..]);
                if (format == 0xFFFE && body.Length >= 26) format = BitConverter.ToUInt16(body[24..]); // subformat GUID's first two bytes
            }
            else if (id.SequenceEqual("data"u8)) data = body;
            at += 8 + size + (size & 1);
        }
        if (channels < 1 || rate < 1 || data.IsEmpty) throw new InvalidDataException("missing fmt or data chunk");
        var bytes = bits / 8;
        if (!(format == 1 && bits is 16 or 24 or 32) && !(format == 3 && bits is 32 or 64))
            throw new InvalidDataException($"unsupported WAV encoding (format {format}, {bits} bits)");
        var frames = data.Length / (bytes * channels);
        var mono = new float[frames];
        for (var f = 0; f < frames; f++)
        {
            double sum = 0;
            for (var c = 0; c < channels; c++)
            {
                var s = data.Slice((f * channels + c) * bytes, bytes);
                sum += (format, bits) switch
                {
                    (1, 16) => BitConverter.ToInt16(s) / 32768.0,
                    (1, 24) => (s[0] | s[1] << 8 | (sbyte)s[2] << 16) / 8388608.0,
                    (1, 32) => BitConverter.ToInt32(s) / 2147483648.0,
                    (3, 32) => BitConverter.ToSingle(s),
                    _ => BitConverter.ToDouble(s),
                };
            }
            mono[f] = (float)(sum / channels);
        }
        return (mono, rate);
    }

    /// <summary>
    /// Band-limited resampling (Blackman-windowed sinc, 32 zero crossings per side) for offline use, e.g. bringing an
    /// impulse response to the device rate. Returns the input unchanged when the rates match.
    /// </summary>
    public static float[] Resample(ReadOnlySpan<float> input, double fromRate, double toRate)
    {
        if (Math.Abs(fromRate - toRate) < 1e-6 || input.Length == 0) return input.ToArray();
        var ratio = toRate / fromRate;
        var cutoff = Math.Min(1.0, ratio);               // downsampling: low-pass at the new Nyquist
        const int zeros = 32;
        var halfWidth = zeros / cutoff;                  // in input samples
        var output = new float[(int)Math.Ceiling(input.Length * ratio - 1e-9)];
        for (var n = 0; n < output.Length; n++)
        {
            var t = n / ratio;
            var first = (int)Math.Ceiling(t - halfWidth);
            var last = (int)Math.Floor(t + halfWidth);
            double sum = 0;
            for (var k = Math.Max(0, first); k <= Math.Min(input.Length - 1, last); k++)
            {
                var x = t - k;
                var arg = Math.PI * cutoff * x;
                var sinc = Math.Abs(arg) < 1e-12 ? 1 : Math.Sin(arg) / arg;
                var w = 0.42 + 0.5 * Math.Cos(Math.PI * x / halfWidth) + 0.08 * Math.Cos(2 * Math.PI * x / halfWidth); // Blackman
                sum += input[k] * cutoff * sinc * w;
            }
            output[n] = (float)sum;
        }
        return output;
    }
}
