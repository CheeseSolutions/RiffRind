using Fretbuzz.Analysis.Detection;

namespace Fretbuzz.Analysis.Tests;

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
}
