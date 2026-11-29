using Fretbuzz.Songs;

namespace Fretbuzz.Game.Playback;

/// <summary>
/// A metronome rendered into a buffer: a click on every beat of a chart, higher and louder on the first beat of a bar,
/// the same sound as <see cref="ClickTrack"/> and <see cref="ClickOverlay"/>. For audio made ahead of time (a lesson's
/// count-in and click, played as the song's audio or mixed into a synthesized guitar).
/// </summary>
public static class Clicks
{
    private const double ClickSeconds = 0.025;

    /// <summary>
    /// Adds a click for each of <paramref name="beats"/> to <paramref name="mono"/>, whose first sample is chart time
    /// <paramref name="from"/>, at <paramref name="level"/> (peak).
    /// </summary>
    public static void Mix(Span<float> mono, int rate, double from, IReadOnlyList<Beat> beats, float level)
    {
        var length = (int)(ClickSeconds * rate);
        foreach (var beat in beats)
        {
            var start = (long)Math.Round((beat.Time - from) * rate);
            if (start >= mono.Length) break;
            if (start + length < 0) continue;
            var accent = beat.IsDownbeat;
            for (var since = (int)Math.Max(0, -start); since < length && start + since < mono.Length; since++)
            {
                var u = since / (double)rate;
                var tone = Math.Exp(-u * 180) * Math.Sin(2 * Math.PI * (accent ? 1760 : 1320) * u);
                mono[(int)(start + since)] += (float)(level * (accent ? 1 : 0.65) * (tone + (since < 3 ? 1 - since / 3.0 : 0)));
            }
        }
    }

    /// <summary>
    /// The chart's beats as a stereo 32-bit float WAV file in memory, <paramref name="seconds"/> long: a song's audio
    /// that is only a metronome (a lesson's exercise).
    /// </summary>
    public static byte[] Wav(IReadOnlyList<Beat> beats, double seconds, int rate = 48000, float level = 0.5f, ReadOnlySpan<float> under = default)
    {
        var frames = (int)Math.Ceiling(seconds * rate);
        var mono = new float[frames];
        // What plays under the click (a lesson's backing), from chart time 0.
        under[..Math.Min(under.Length, frames)].CopyTo(mono);
        Mix(mono, rate, 0, beats, level);
        using var stream = new MemoryStream(44 + frames * 8);
        using (var w = new BinaryWriter(stream, System.Text.Encoding.ASCII, leaveOpen: true))
        {
            var data = frames * 2 * sizeof(float);
            w.Write("RIFF"u8);
            w.Write(36 + data);
            w.Write("WAVE"u8);
            w.Write("fmt "u8);
            w.Write(16);
            w.Write((short)3); // IEEE float
            w.Write((short)2);
            w.Write(rate);
            w.Write(rate * 2 * sizeof(float));
            w.Write((short)(2 * sizeof(float)));
            w.Write((short)32);
            w.Write("data"u8);
            w.Write(data);
            foreach (var x in mono)
            {
                w.Write(x);
                w.Write(x);
            }
        }
        return stream.ToArray();
    }
}
