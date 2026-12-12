using RiffRind.Analysis.Detection;

namespace RiffRind.Analysis.Tests;

public class FollowTests
{
    private const int Rate = 48000;

    private static List<Verdict> Run(float[] audio, FollowNote[] notes, out NoteVerifier verifier)
    {
        verifier = new NoteVerifier(Rate) { Preset = DetectionPreset.Lenient, KnownNoiseFloor = 0.0005 / Math.Sqrt(3) };
        verifier.Follow(notes, 0, notes.Length);
        var verdicts = new List<Verdict>();
        for (var i = 0; i < audio.Length; i += 480) verifier.Push(audio.AsSpan(i, Math.Min(480, audio.Length - i)), verdicts);
        return verdicts;
    }

    private static float[] Noise(double seconds)
    {
        var audio = new float[(int)(Rate * seconds)];
        var random = new Random(3);
        for (var i = 0; i < audio.Length; i++) audio[i] = (float)((random.NextDouble() * 2 - 1) * 0.0005);
        return audio;
    }

    [Fact]
    public void Notes_played_in_turn_are_followed_and_wrong_ones_change_nothing()
    {
        // The chart: E4 F#4 G4. Played: E4, a wrong A4, F#4, the octave of G4 (G5), G4.
        var audio = Noise(4);
        NoteVerifierTests.Pluck(audio, 0.3, 64);
        NoteVerifierTests.Pluck(audio, 0.8, 69);
        NoteVerifierTests.Pluck(audio, 1.3, 66);
        NoteVerifierTests.Pluck(audio, 1.8, 79);
        NoteVerifierTests.Pluck(audio, 2.3, 67);
        var verdicts = Run(audio, [new(0, [64]), new(1, [66]), new(2, [67])], out var verifier);
        var played = verdicts.Where(v => v.Hit).Select(v => (v.GroupId, Math.Round(v.Attack / (double)Rate, 1))).ToArray();
        Assert.Equal([(0L, 0.3), (1L, 1.3), (2L, 2.3)], played);
        Assert.Equal(3, verifier.FollowPosition);
    }

    /// <summary>A pluck whose pitch bends up by <paramref name="semitones"/> over <paramref name="bendSeconds"/> from the attack.</summary>
    private static void BentPluck(float[] x, double time, int midi, double semitones, double bendSeconds, double amplitude = 0.3)
    {
        var start = (int)(time * Rate);
        var random = new Random(midi);
        double phase = 0;
        for (var i = 0; start + i < x.Length && i < Rate; i++)
        {
            var t = i / (double)Rate;
            var f0 = RiffRind.Music.Notes.Frequency(midi + semitones * (bendSeconds <= 0 ? 1 : Math.Min(1, t / bendSeconds)));
            phase += 2 * Math.PI * f0 / Rate;
            double v = 0;
            for (var h = 1; h <= 14 && h * f0 < 8000; h++) v += Math.Exp(-t * (2 + 0.8 * h)) * Math.Sin(h * phase + h) / h;
            var click = i < Rate / 400 ? (random.NextDouble() * 2 - 1) * Math.Exp(-t * 3000) : 0;
            x[start + i] += (float)(amplitude * v + 0.3 * click);
        }
    }

    [Theory]
    [InlineData(0.12)]  // picked, then bent up a whole tone, there 0.12 s later (Hurricane's high D6 bends)
    [InlineData(0.06)]
    [InlineData(0.03)]
    [InlineData(0.0)]   // bent before the pick
    public void A_bent_note_is_followed(double bendSeconds)
    {
        var audio = Noise(2);
        BentPluck(audio, 0.4, 86, 2, bendSeconds);
        // As the chart has it: a bend up from D6, or a pre-bend sounding E6 at the attack.
        var note = bendSeconds <= 0 ? new FollowNote(0, [88]) { BendLow = -2 } : new FollowNote(0, [86]) { BendHigh = 2 };
        var verdicts = Run(audio, [note], out var verifier);
        Assert.True(verifier.FollowPosition == 1, string.Join("\n", verdicts.Select(v => v.ToString())));
    }

    [Theory]
    [InlineData(84)]  // two frets low
    [InlineData(81)]
    [InlineData(74)]  // the octave below
    public void A_wrong_note_does_not_play_a_bend(int played)
    {
        var audio = Noise(2);
        NoteVerifierTests.Pluck(audio, 0.4, played);
        var verdicts = Run(audio, [new FollowNote(0, [86]) { BendHigh = 2 }], out var verifier);
        Assert.True(verifier.FollowPosition == 0, string.Join("\n", verdicts.Select(v => v.ToString())));
    }
}
