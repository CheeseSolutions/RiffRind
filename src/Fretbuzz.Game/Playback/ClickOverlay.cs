using Fretbuzz.Dsp;
using Fretbuzz.Audio.Sources;

namespace Fretbuzz.Game.Playback;

/// <summary>
/// Where a <see cref="ClickOverlay"/> clicks, changed while it plays (syncing a chart to music: the clicks are the
/// chart's beats, and move as the sync does). Any thread sets; the feeder thread reads.
/// </summary>
public sealed class ClickPlan
{
    private volatile (double Time, bool Accent)[] _clicks = [];
    private volatile float _level = 0.5f;

    /// <summary>The clicks, in audio seconds, in order. <c>Accent</c>: a higher, louder click (the first beat of a bar).</summary>
    public (double Time, bool Accent)[] Clicks { get => _clicks; set => _clicks = value; }
    /// <summary>The clicks' peak level (0: silent).</summary>
    public float Level { get => _level; set => _level = value; }
}

/// <summary>Audio with clicks mixed over it at the times of a <see cref="ClickPlan"/>: a metronome on the music.</summary>
public sealed class ClickOverlay(IAudioReader inner, ClickPlan plan) : IAudioReader
{
    private const double ClickSeconds = 0.025;

    public int Channels => inner.Channels;
    public int SampleRate => inner.SampleRate;
    public long Frames => inner.Frames;
    public long Position { get => inner.Position; set => inner.Position = value; }

    public int Read(Span<float> buffer)
    {
        var first = inner.Position;
        var frames = inner.Read(buffer);
        var level = plan.Level;
        var clicks = plan.Clicks;
        if (frames == 0 || level <= 0 || clicks.Length == 0) return frames;
        int rate = SampleRate, channels = Channels;
        var length = (int)(ClickSeconds * rate);
        // The first click that can still sound in this block.
        int lo = 0, hi = clicks.Length;
        var from = (first - length) / (double)rate;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (clicks[mid].Time < from) lo = mid + 1; else hi = mid;
        }
        for (var k = lo; k < clicks.Length; k++)
        {
            var start = (long)Math.Round(clicks[k].Time * rate);
            if (start >= first + frames) break;
            var accent = clicks[k].Accent;
            for (var since = (int)Math.Max(0, first - start); since < length; since++)
            {
                var at = start + since - first;
                if (at >= frames) break;
                // A sharp attack on the click's frame, then a short decaying tone (as ClickTrack).
                var u = since / (double)rate;
                var tone = Math.Exp(-u * 180) * Math.Sin(2 * Math.PI * (accent ? 1760 : 1320) * u);
                var x = (float)(level * (accent ? 1 : 0.65) * (tone + (since < 3 ? 1 - since / 3.0 : 0)));
                for (var c = 0; c < channels; c++) buffer[(int)at * channels + c] += x;
            }
        }
        return frames;
    }

    public void Dispose() => inner.Dispose();
}
