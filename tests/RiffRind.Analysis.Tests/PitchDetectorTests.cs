using RiffRind.Music;

namespace RiffRind.Analysis.Tests;

public class PitchDetectorTests
{
    private readonly PitchDetector _d = new();

    // From B0 (5-string bass) to E6 (24th fret, high E), each 0.137 semitone off the note.
    public static TheoryData<int> Notes_ => new() { 23, 28, 33, 40, 45, 50, 55, 59, 64, 69, 76, 88 };

    private double Refined(float[] x)
    {
        var coarse = _d.Detect(x, Signals.Rate);
        Assert.True(coarse.IsValid, "no pitch detected");
        return _d.RefineFundamental(x, Signals.Rate, coarse.Frequency);
    }

    [Theory, MemberData(nameof(Notes_))]
    public void Sine_is_exact(int midi)
    {
        var f = Notes.Frequency(midi + 0.137);
        Assert.InRange(Notes.Cents(Refined(Signals.Sine(f, 16384)), f), -0.05, 0.05);
    }

    [Theory, MemberData(nameof(Notes_))]
    public void Stiff_string_tone_reads_its_fundamental_within_a_tenth_of_a_cent(int midi)
    {
        var f = Notes.Frequency(midi + 0.137);
        var x = Signals.Pluck(f, 16384, decaySeconds: 1.5);
        // The coarse (period) estimate is pulled sharp by the inharmonic partials; refinement fixes it.
        Assert.InRange(Notes.Cents(_d.Detect(x, Signals.Rate).Frequency, Extensions.FirstPartial(f)), 2, 8);
        Assert.InRange(Notes.Cents(Refined(x), Extensions.FirstPartial(f)), -0.1, 0.1);
    }

    [Theory, MemberData(nameof(Notes_))]
    public void Weak_fundamental_still_reads_the_fundamental(int midi)
    {
        var f = Notes.Frequency(midi + 0.137);
        var x = Signals.Pluck(f, 16384, fundamentalGain: 0.1, seed: midi);
        Assert.InRange(Notes.Cents(Refined(x), Extensions.FirstPartial(f)), -0.2, 0.2);
    }

    [Fact]
    public void Missing_fundamental_falls_back_to_the_coarse_estimate_without_octave_error()
    {
        var f = 55.0;
        var x = Signals.Pluck(f, 16384, fundamentalGain: 0, noise: 0.0005);
        var coarse = _d.Detect(x, Signals.Rate);
        Assert.InRange(Notes.Cents(coarse.Frequency, f), -10, 10); // not 110 Hz
        Assert.InRange(Notes.Cents(_d.RefineFundamental(x, Signals.Rate, coarse.Frequency), f), -10, 10);
    }

    [Fact]
    public void Silence_and_noise_are_not_pitched()
    {
        Assert.False(_d.Detect(new float[4096], Signals.Rate).IsValid);
        var rng = new Random(3);
        var noise = new float[4096];
        for (var i = 0; i < noise.Length; i++) noise[i] = (float)(0.3 * (rng.NextDouble() * 2 - 1));
        Assert.False(_d.Detect(noise, Signals.Rate).IsValid);
    }

    [Fact]
    public void Detect_does_not_allocate()
    {
        var x = Signals.Pluck(110, 16384);
        _d.RefineFundamental(x, Signals.Rate, _d.Detect(x, Signals.Rate).Frequency);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 20; i++) _d.RefineFundamental(x, Signals.Rate, _d.Detect(x, Signals.Rate).Frequency);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
