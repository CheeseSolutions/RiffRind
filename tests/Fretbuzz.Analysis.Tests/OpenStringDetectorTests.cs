using Fretbuzz.Analysis.Guitar;
using Fretbuzz.Analysis.Detection;
using Fretbuzz.Music;

namespace Fretbuzz.Analysis.Tests;

/// <summary>Guitar navigation hears open strings (ADR 0013): synthetic plucks; real playing is measured on takes.</summary>
public class OpenStringDetectorTests
{
    private static readonly int[] Guitar = [40, 45, 50, 55, 59, 64];
    private static readonly int[] Bass = [28, 33, 38, 43];

    /// <summary>Half a second of near silence, then the plucks, each ringing for <paramref name="seconds"/>.</summary>
    private static List<int> Play(int[] tuning, double seconds, params double[][] plucks) => Play(tuning, seconds, 0.25, plucks);

    private static List<int> Play(int[] tuning, double seconds, double decay, params double[][] plucks)
    {
        var detector = new OpenStringDetector(Signals.Rate, tuning);
        var audio = new List<float>(Signals.Pluck(100, Signals.Rate / 2, noise: 0.0005).Select(x => x * 0.001f));
        foreach (var notes in plucks)
        {
            var n = (int)(seconds * Signals.Rate);
            var sum = new float[n];
            for (var k = 0; k < notes.Length; k++)
            {
                var pluck = Signals.Pluck(Notes.Frequency(notes[k]), n, seed: k + 1, decaySeconds: decay);
                for (var i = 0; i < n; i++) sum[i] += pluck[i] / notes.Length;
            }
            // The pick touches the string before it plucks again: the last 25 ms are damped.
            for (var i = n - (int)(0.025 * Signals.Rate); i < n; i++) sum[i] *= 0.15f;
            audio.AddRange(sum);
        }
        var heard = new List<int>();
        var all = audio.ToArray();
        for (var i = 0; i < all.Length; i += 480) detector.Process(all.AsSpan(i, Math.Min(480, all.Length - i)), heard);
        return heard;
    }

    [Fact]
    public void Every_open_string_is_named()
    {
        for (var s = 0; s < Guitar.Length; s++) Assert.Equal([s], Play(Guitar, 1, [Guitar[s]]));
        for (var s = 0; s < Bass.Length; s++) Assert.Equal([s], Play(Bass, 1, [Bass[s]]));
    }

    [Fact]
    public void The_same_string_again_and_then_another_are_each_heard()
    {
        Assert.Equal([2, 2, 3, 0], Play(Guitar, 1, [50], [50], [55], [40]));
    }

    [Fact]
    public void Quick_presses_on_a_string_that_still_rings_are_each_heard()
    {
        Assert.Equal([2, 2, 2], Play(Guitar, 0.4, 1.0, [50], [50], [50]));
        Assert.Equal([0, 0, 0], Play(Guitar, 0.4, 1.5, [40], [40], [40]));
    }

    [Theory]
    [InlineData(41)]  // F2: a fret up from the low E
    [InlineData(47)]  // B2: between A and D
    [InlineData(52)]  // E3: the octave of the low E, no open string
    [InlineData(62)]  // D4: the D string's note an octave up
    [InlineData(66)]  // F#4
    public void A_fretted_note_presses_nothing(int midi) => Assert.Empty(Play(Guitar, 1, [midi]));

    [Fact]
    public void Two_strings_or_a_chord_press_nothing()
    {
        Assert.Empty(Play(Guitar, 1, [45, 50]));
        Assert.Empty(Play(Guitar, 1, [40, 47, 52])); // an E power chord on the open low string
        Assert.Empty(Play(Guitar, 1, [40, 45, 50, 55, 59, 64]));
    }

    [Fact]
    public void A_detuned_guitar_is_heard_with_its_offset()
    {
        var detector = new OpenStringDetector(Signals.Rate, Guitar) { Cents = -30 };
        var heard = new List<int>();
        detector.Process(new float[Signals.Rate / 4], heard);
        detector.Process(Signals.Pluck(Notes.Frequency(45 - 0.30), Signals.Rate, decaySeconds: 0.25), heard);
        Assert.Equal([1], heard);
        Assert.True(detector.Latency < 0.2);
    }

    [Fact]
    public void Nothing_allocates_while_listening()
    {
        var detector = new OpenStringDetector(Signals.Rate, Guitar);
        var heard = new List<int>(16);
        var audio = Signals.Pluck(Notes.Frequency(50), Signals.Rate, decaySeconds: 0.25);
        detector.Process(audio, heard);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 5; i++) { heard.Clear(); detector.Process(audio, heard); }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
