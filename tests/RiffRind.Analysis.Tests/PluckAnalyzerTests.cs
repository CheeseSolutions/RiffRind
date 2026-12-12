using RiffRind.Analysis.Detection;
using RiffRind.Analysis.Guitar;

namespace RiffRind.Analysis.Tests;

public class PluckAnalyzerTests
{
    private const int Rate = 48000;

    [Theory]
    [InlineData(40, 0)]
    [InlineData(40, -18)]
    [InlineData(45, 12)]
    [InlineData(64, -7)]
    [InlineData(28, 9)]    // bass low E
    [InlineData(69, 25)]
    public void Measures_how_far_a_string_is_from_its_note(int midi, double cents)
    {
        var audio = new float[Rate];
        NoteVerifierTests.Pluck(audio, 0, midi, cents: cents);
        var analyzer = new PluckAnalyzer(Rate);
        var r = analyzer.Analyze(audio, 0, 0, midi);
        Assert.True(r.Matches, $"heard {r.HeardMidi:0.00}");
        Assert.InRange(r.Sample.Cents, cents - 2, cents + 2);
        Assert.Equal(12, r.Sample.Partials.Length);
        Assert.Equal(0, r.Sample.Partials.Max(), 3);
        Assert.InRange(r.Sample.LevelDb, -40, 0);
    }

    [Fact]
    public void A_different_note_does_not_match()
    {
        var audio = new float[Rate];
        NoteVerifierTests.Pluck(audio, 0, 47);
        var r = new PluckAnalyzer(Rate).Analyze(audio, 1, 2, 45);
        Assert.False(r.Matches);
        Assert.InRange(r.HeardMidi, 46.7, 47.3);
    }

    [Fact]
    public void A_profile_sums_up_its_plucks()
    {
        var p = new GuitarProfile
        {
            NoiseRms = 1e-4,   // -80 dBFS
            Plucks =
            [
                new PluckSample { Fret = 0, Cents = -10, LevelDb = -30 },
                new PluckSample { Fret = 0, Cents = -14, LevelDb = -28 },
                new PluckSample { Fret = 0, Cents = 30, LevelDb = -26 },
                new PluckSample { Fret = 5, Cents = 50, LevelDb = -32 },
            ],
        };
        Assert.Equal(-10, p.TuningOffsetCents);
        Assert.Equal(52, p.SignalToNoiseDb, 6);
    }
}
