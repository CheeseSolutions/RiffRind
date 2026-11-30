using Fretbuzz.Dsp.Spectral;
using System.Numerics.Tensors;

namespace Fretbuzz.Songs.Alignment;

/// <summary>
/// What <see cref="AudioAligner"/> hears in a recording, every <see cref="Hop"/> seconds: how strong each of the
/// twelve pitch classes is (chroma), and how much each one just grew (chroma onsets: a note starting). Frame f is
/// centred on f × Hop seconds.
/// </summary>
public sealed class AudioFeatures
{
    public const double Hop = 0.01;
    /// <summary>The semitones heard, as MIDI notes: A1 (55 Hz) to C7 (2093 Hz).</summary>
    public const int LowNote = 33, HighNote = 96, Notes = HighNote - LowNote + 1;
    /// <summary>How much of a frame's average rise is taken off every semitone's (see <see cref="Onsets"/>).</summary>
    private const float Broadband = 1.5f;

    public int Frames { get; }
    public double Duration { get; }
    /// <summary>Frames × 12: compressed energy per pitch class.</summary>
    public float[] Chroma { get; }
    /// <summary>
    /// Frames × <see cref="Notes"/>: how much each semitone's level rose (≥ 0) beyond the frame's average rise (a drum
    /// hit raises them all), compressed; the mean total per frame is about 1.
    /// </summary>
    public float[] Onsets { get; }

    private AudioFeatures(int frames, double duration, float[] chroma, float[] onsets)
    {
        Frames = frames;
        Duration = duration;
        Chroma = chroma;
        Onsets = onsets;
    }

    /// <param name="progress">0–1 as the recording is analysed.</param>
    public static AudioFeatures Compute(ReadOnlySpan<float> mono, int sampleRate, Action<float>? progress = null, CancellationToken cancel = default)
    {
        // A window of about 93 ms: narrow enough to tell semitones apart from the guitar's low octave up.
        var size = 2;
        while (size < 0.08 * sampleRate) size <<= 1;
        var hop = sampleRate * Hop;
        var frames = (int)(mono.Length / hop) + 1;
        var bands = HighNote - LowNote + 1;
        var fft = new Fft<double>(size);
        var window = new double[size];
        for (var i = 0; i < size; i++) window[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / size);
        // Between 50 Hz and 2.2 kHz. For note starts, every bin counts towards the semitone of its centre.
        int firstBin = Math.Max(2, (int)(50.0 * size / sampleRate)), lastBin = Math.Min(size / 2 - 2, (int)(2200.0 * size / sampleRate));
        var magnitude = new double[size / 2];
        var bandOf = new int[size / 2];
        for (var b = 0; b < bandOf.Length; b++)
        {
            var note = b == 0 ? -1 : (int)Math.Round(Fretbuzz.Music.Notes.Midi(b * (double)sampleRate / size));
            bandOf[b] = note is >= LowNote and <= HighNote ? note - LowNote : -1;
        }
        var level = new float[frames * bands];   // per semitone, from peaks: which notes sound
        var attack = new float[frames * bands];  // per semitone, from bins: steadier from frame to frame, for what rises
        var rising = new double[bands];
        double[] re = new double[size], im = new double[size];
        var energy = new double[bands];
        double sum = 0;
        for (var f = 0; f < frames; f++)
        {
            if ((f & 255) == 0)
            {
                cancel.ThrowIfCancellationRequested();
                progress?.Invoke((float)f / frames);
            }
            var start = (int)Math.Round(f * hop) - size / 2;
            for (var i = 0; i < size; i++)
            {
                var at = start + i;
                re[i] = at >= 0 && at < mono.Length ? mono[at] * window[i] : 0;
                im[i] = 0;
            }
            fft.Forward(re, im);
            Array.Clear(energy);
            Array.Clear(rising);
            for (var b = firstBin - 1; b <= lastBin + 1; b++)
            {
                var power = re[b] * re[b] + im[b] * im[b];
                magnitude[b] = Math.Sqrt(power);
                if (bandOf[b] >= 0) rising[bandOf[b]] += power;
            }
            for (var m = 0; m < bands; m++) attack[f * bands + m] = (float)Math.Sqrt(rising[m]);
            // For pitch, only the spectrum's peaks count, each at its interpolated frequency: at the low end a
            // semitone is narrower than a bin, and the bin's centre would name the wrong note.
            for (var b = firstBin; b <= lastBin; b++)
            {
                double left = magnitude[b - 1], mid = magnitude[b], right = magnitude[b + 1];
                if (mid <= left || mid < right || mid < 1e-9) continue;
                var curve = left - 2 * mid + right;
                var offset = curve < 0 ? Math.Clamp(0.5 * (left - right) / curve, -0.5, 0.5) : 0;
                var note = (int)Math.Round(Fretbuzz.Music.Notes.Midi((b + offset) * sampleRate / size));
                if (note is >= LowNote and <= HighNote) energy[note - LowNote] += mid * mid;
            }
            for (var m = 0; m < bands; m++)
            {
                var a = Math.Sqrt(energy[m]);
                level[f * bands + m] = (float)a;
                sum += a;
            }
        }

        // Levels relative to the recording's own average, so that loud and quiet masters give the same features.
        var reference = Math.Max(sum / Math.Max(1, (long)frames * bands), 1e-9);
        var chroma = new float[frames * 12];
        var onsets = new float[frames * bands];
        double onsetSum = 0;
        for (var f = 0; f < frames; f++)
        {
            int before = Math.Max(0, f - 1), after = Math.Min(frames - 1, f + 1);
            var mean = 0f;
            for (var m = 0; m < bands; m++)
            {
                chroma[f * 12 + (m + LowNote) % 12] += (float)Math.Log(1 + 10 * level[f * bands + m] / reference);
                var rise = (float)((attack[after * bands + m] - attack[before * bands + m]) / reference);
                onsets[f * bands + m] = Math.Max(0, rise);
                mean += Math.Max(0, rise) / bands;
            }
            for (var m = 0; m < bands; m++)
            {
                onsets[f * bands + m] = MathF.Sqrt(Math.Max(0, onsets[f * bands + m] - Broadband * mean));
                onsetSum += onsets[f * bands + m];
            }
        }
        var scale = (float)(frames / Math.Max(onsetSum, 1e-9));
        TensorPrimitives.Multiply(onsets, scale, onsets);
        progress?.Invoke(1);
        return new AudioFeatures(frames, mono.Length / (double)sampleRate, chroma, onsets);
    }
}
