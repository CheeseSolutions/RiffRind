using Fretbuzz.Dsp;
using Fretbuzz.Audio.Sources;

namespace Fretbuzz.Game.Playback;

/// <summary>
/// A metronome as song audio (latency calibration): a short click every <see cref="Period"/> seconds from
/// <see cref="First"/>, louder on every fourth. Stereo, generated on the fly.
/// </summary>
public sealed class ClickTrack(double first, double period, double seconds, int sampleRate = 48000) : IAudioReader
{
    public double First => first;
    public double Period => period;
    public int Channels => 2;
    public int SampleRate => sampleRate;
    public long Frames => (long)(seconds * sampleRate);
    public long Position { get; set; }

    public int Read(Span<float> buffer)
    {
        var frames = (int)Math.Min(buffer.Length / 2, Frames - Position);
        if (frames <= 0) return 0;
        var clickFrames = (int)(0.025 * sampleRate);
        for (var i = 0; i < frames; i++)
        {
            var t = (Position + i) / (double)sampleRate - first;
            var x = 0f;
            if (t >= 0)
            {
                var k = Math.Floor(t / period);
                var since = (int)Math.Round((t - k * period) * sampleRate);
                if (since < clickFrames)
                {
                    var accent = (long)k % 4 == 0;
                    var u = since / (double)sampleRate;
                    // A sharp attack exactly on the pulse's frame, then a short decaying tone: easy to hear and to time.
                    var tone = Math.Exp(-u * 180) * Math.Sin(2 * Math.PI * (accent ? 1760 : 1320) * u);
                    var attack = since < 3 ? 1 - since / 3.0 : 0;
                    x = (float)((accent ? 0.7 : 0.45) * (tone + attack));
                }
            }
            buffer[2 * i] = buffer[2 * i + 1] = x;
        }
        Position += frames;
        return frames;
    }

    public void Dispose() { }
}
