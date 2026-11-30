using Fretbuzz.Audio.Engine;
using Fretbuzz.Music;

namespace Fretbuzz.Analysis.Tests;

public class TunerAnalyzerTests
{
    [Fact]
    public void Coarse_first_then_refined_once_the_note_is_steady_then_held_after_it_stops()
    {
        var analyzer = new TunerAnalyzer();
        var state = new TunerAnalyzer.State();
        var f = Notes.Frequency(40 - 0.123); // a slightly flat low E
        var signal = Signals.Pluck(f, 48000, decaySeconds: 3);
        TunerReading? first = null, last = null;
        long t = 0;
        for (var end = 4096; end <= signal.Length; end += TunerAnalyzer.Hop, t += 10)
        {
            var window = signal.AsSpan(Math.Max(0, end - 16384), Math.Min(end, 16384));
            last = analyzer.Analyze(window, Signals.Rate, t, ref state);
            first ??= last;
        }
        Assert.False(first!.Refined);
        Assert.True(last!.Refined);
        Assert.InRange(Notes.Cents(last.Frequency, Extensions.FirstPartial(f)), -0.2, 0.2);

        var silence = new float[16384];
        var held = analyzer.Analyze(silence, Signals.Rate, t + 100, ref state);
        Assert.True(held.Held);
        Assert.Equal(last.Frequency, held.Frequency);
        Assert.False(analyzer.Analyze(silence, Signals.Rate, t + 1000, ref state).HasPitch);
    }

    [Fact]
    public void Reads_from_the_engine_tap_on_its_own_thread()
    {
        var ring = NativeFloatRing.Allocate(65536);
        using var analyzer = new TunerAnalyzer();
        try
        {
            analyzer.Start(ring, () => Signals.Rate);
            var tone = Signals.Sine(196.0, 512 * 190);
            for (var i = 0; i < tone.Length; i += 512)
            {
                while (ring.Write(tone.AsSpan(i, 512)) == 0) Thread.Sleep(1);
                Thread.Sleep(1);
            }
            var deadline = Environment.TickCount64 + 3000;
            while (!analyzer.Latest.Refined && Environment.TickCount64 < deadline) Thread.Sleep(10);
            Assert.True(analyzer.Latest.Refined, "no refined reading");
            Assert.InRange(Notes.Cents(analyzer.Latest.Frequency, 196.0), -0.1, 0.1);
        }
        finally
        {
            analyzer.Stop();
            ring.Free();
        }
    }
}
