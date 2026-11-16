using Fretbuzz.Analysis.Detection;

namespace Fretbuzz.Analysis.Tests;

/// <summary>Stage 4 checks on synthetic strings: sustains, bends, slides, tied notes, dead notes.</summary>
public class TechniqueTests
{
    private const int Rate = 48000;

    /// <summary>
    /// A plucked string whose pitch follows <paramref name="midiAt"/> (seconds since the pluck → MIDI), stopped
    /// (damped within 20 ms) after <paramref name="stopAfter"/> seconds.
    /// </summary>
    private static void String(float[] x, double time, Func<double, double> midiAt, double stopAfter = 3, double amplitude = 0.3, bool pick = true)
    {
        var start = (int)(time * Rate);
        var phases = new double[15];
        var random = new Random(7);
        for (var i = 0; start + i < x.Length && i < Rate * 3; i++)
        {
            var t = i / (double)Rate;
            var f0 = 440 * Math.Pow(2, (midiAt(t) - 69) / 12);
            var damp = t < stopAfter ? 1 : Math.Exp(-(t - stopAfter) * 250);
            double v = 0;
            for (var h = 1; h <= 14; h++)
            {
                var f = h * f0 * Math.Sqrt(1 + 0.00008 * h * h);
                phases[h] += 2 * Math.PI * f / Rate;
                if (f > 8000) continue;
                v += Math.Exp(-t * (1.2 + 0.5 * h)) * Math.Sin(phases[h] + h) / h;
            }
            var click = pick && i < Rate / 400 ? (random.NextDouble() * 2 - 1) * Math.Exp(-t * 3000) : 0;
            x[start + i] += (float)(amplitude * v * damp + 0.3 * click);
        }
    }

    private static long S(double t) => (long)Math.Round(t * Rate);

    private static List<Verdict> Run(float[] audio, Strictness strictness, IEnumerable<ExpectedGroup> groups, IEnumerable<ExpectedHold> holds)
    {
        var v = new NoteVerifier(Rate) { Preset = DetectionPreset.Of(strictness) };
        foreach (var g in groups) v.Expect(g);
        foreach (var h in holds) v.Expect(h);
        var verdicts = new List<Verdict>();
        for (var i = 0; i < audio.Length; i += 480) v.Push(audio.AsSpan(i, Math.Min(480, audio.Length - i)), verdicts);
        return verdicts;
    }

    private static Verdict Hold(List<Verdict> v, long id) => v.Single(x => x.Kind == VerdictKind.Hold && x.GroupId == id);

    [Theory]
    [InlineData(Strictness.Lenient)]
    [InlineData(Strictness.Normal)]
    [InlineData(Strictness.Strict)]
    public void A_sustain_passes_when_held_and_fails_when_stopped(Strictness strictness)
    {
        foreach (var midi in new[] { 45, 57, 69 })
        {
            var held = new float[Rate * 3];
            var stopped = new float[Rate * 3];
            String(held, 0.5, _ => midi);
            String(stopped, 0.5, _ => midi, stopAfter: 0.25);
            ExpectedGroup[] g = [new(1, S(0.5), S(0.5), long.MaxValue, [midi])];
            ExpectedHold[] h = [new(2, 1, S(0.5 + 1.0), midi, [])];
            Assert.True(Hold(Run(held, strictness, g, h), 2).Hit, $"held {midi}: {Hold(Run(held, strictness, g, h), 2).Features}");
            Assert.False(Hold(Run(stopped, strictness, g, h), 2).Hit, $"stopped {midi}: {Hold(Run(stopped, strictness, g, h), 2).Features}");
        }
    }

    [Theory]
    [InlineData(2.0)]
    [InlineData(1.0)]
    public void A_bend_passes_at_its_target_and_fails_unbent_or_half_way(double semitones)
    {
        const int midi = 62;   // G string, 7th fret
        // Bend over 0.15 s starting 0.2 s after the pluck, held.
        double Bent(double t, double amount) => midi + amount * Math.Clamp((t - 0.2) / 0.15, 0, 1);
        ExpectedGroup[] g = [new(1, S(0.5), S(0.5), long.MaxValue, [midi])];
        ExpectedHold[] h = [new(2, 1, S(0.5 + 0.45), midi + semitones, [])];
        var bent = new float[Rate * 3];
        String(bent, 0.5, t => Bent(t, semitones));
        var flat = new float[Rate * 3];
        String(flat, 0.5, _ => midi);
        var under = new float[Rate * 3];
        String(under, 0.5, t => Bent(t, semitones / 2));
        Assert.True(Hold(Run(bent, Strictness.Strict, g, h), 2).Hit);
        Assert.False(Hold(Run(flat, Strictness.Lenient, g, h), 2).Hit);
        Assert.False(Hold(Run(under, Strictness.Normal, g, h), 2).Hit, $"{Hold(Run(under, Strictness.Normal, g, h), 2).Features}");
    }

    [Fact]
    public void A_slide_passes_at_its_end_fret_and_a_tied_note_needs_no_attack()
    {
        // Fret 5 → 7 on the A string (50 → 52) over 0.3 s from 0.1 s, then the tied note at fret 7 rings on.
        double Slide(double t) => 50 + 2 * Math.Clamp((t - 0.1) / 0.3, 0, 1);
        ExpectedGroup[] g = [new(1, S(0.5), S(0.5), long.MaxValue, [50])];
        ExpectedHold[] h = [new(2, 1, S(0.5 + 0.38), 52, []), new(3, 1, S(0.5 + 0.4 + 0.06), 52, [])];
        var slid = new float[Rate * 3];
        String(slid, 0.5, Slide);
        var stayed = new float[Rate * 3];
        String(stayed, 0.5, _ => 50);
        var v = Run(slid, Strictness.Normal, g, h);
        Assert.True(Hold(v, 2).Hit && Hold(v, 3).Hit, $"{Hold(v, 2).Features} / {Hold(v, 3).Features}");
        v = Run(stayed, Strictness.Lenient, g, h);
        Assert.False(Hold(v, 2).Hit || Hold(v, 3).Hit);
    }

    [Fact]
    public void Holds_on_a_chord_skip_the_other_strings_partials()
    {
        int[] chord = [45, 52, 57];
        var audio = new float[Rate * 3];
        foreach (var m in chord) String(audio, 0.5, _ => m, amplitude: 0.15);
        ExpectedGroup[] g = [new(1, S(0.5), S(0.5), long.MaxValue, chord)];
        var holds = chord.Select((m, i) => new ExpectedHold(10 + i, 1, S(1.3), m, chord)).Append(new ExpectedHold(20, 1, S(1.3), 59, chord)).ToArray();
        var v = Run(audio, Strictness.Normal, g, holds);
        foreach (var m in chord) Assert.True(Hold(v, 10 + Array.IndexOf(chord, m)).Hit, $"{m}: {Hold(v, 10 + Array.IndexOf(chord, m)).Features}");
        Assert.False(Hold(v, 20).Hit);
    }

    [Fact]
    public void A_hold_moves_with_a_late_attack()
    {
        // Played 70 ms late: at the charted time + 0.3 s the bend has not arrived yet, at the player's it has.
        const int midi = 64;
        var audio = new float[Rate * 3];
        String(audio, 0.57, t => midi + 2 * Math.Clamp((t - 0.15) / 0.1, 0, 1));
        ExpectedGroup[] g = [new(1, S(0.5), S(0.5), long.MaxValue, [midi])];
        ExpectedHold[] h = [new(2, 1, S(0.5 + 0.3), midi + 2, [])];
        Assert.True(Hold(Run(audio, Strictness.Normal, g, h), 2).Hit);
    }

    [Fact]
    public void A_dead_note_needs_an_attack_but_no_pitch()
    {
        var audio = new float[Rate * 2];
        var random = new Random(1);
        var at = (int)(0.5 * Rate);
        for (var i = 0; i < Rate / 25; i++) audio[at + i] = (float)((random.NextDouble() * 2 - 1) * 0.4 * Math.Exp(-i / (Rate * 0.012)));
        ExpectedGroup[] g = [new(1, S(0.5), S(0.5), long.MaxValue, [45, 50], Kind: GroupKind.Onset), new(2, S(1.2), S(1.2), long.MaxValue, [45, 50], Kind: GroupKind.Onset)];
        var v = Run(audio, Strictness.Normal, g, []);
        Assert.True(v.Single(x => x.GroupId == 1).Hit, $"{v.Single(x => x.GroupId == 1).Features}");
        Assert.False(v.Single(x => x.GroupId == 2).Hit);
        Assert.Equal(-1, v[0].Midi);
    }
}
