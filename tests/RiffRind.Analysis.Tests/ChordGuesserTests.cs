using RiffRind.Music;

namespace RiffRind.Analysis.Tests;

public sealed class ChordGuesserTests
{
    private const int Rate = 48000;

    /// <summary>Strings sounding together, each with a plucked string's falling harmonics, slightly detuned from each other.</summary>
    private static float[] Strum(params string[] notes)
    {
        var x = new float[ChordGuesser.Size + 1000];
        var random = new Random(7);
        foreach (var note in notes)
        {
            var f = Notes.Frequency(Notes.Parse(note)) * Math.Pow(2, (random.NextDouble() - 0.5) * 8 / 1200);
            var phase = random.NextDouble() * 6;
            for (var h = 1; h <= 12 && f * h < 9000; h++)
                for (var i = 0; i < x.Length; i++) x[i] += (float)(0.08 / Math.Pow(h, 1.2) * Math.Sin(phase * h + 2 * Math.PI * f * h * i / Rate));
        }
        return x;
    }

    [Theory]
    [InlineData("E", "E2 B2 E3 G#3 B3 E4")]
    [InlineData("Am", "A2 E3 A3 C4 E4")]
    [InlineData("D", "D3 A3 D4 F#4")]
    [InlineData("G", "G2 B2 D3 G3 B3 G4")]
    [InlineData("C", "C3 E3 G3 C4 E4")]
    [InlineData("Em", "E2 B2 E3 G3 B3 E4")]
    [InlineData("Dm", "D3 A3 D4 F4")]
    [InlineData("E5", "E2 B2 E3")]
    [InlineData("A5", "A2 E3")]
    [InlineData("C7", "C3 E3 A#3 C4 E4")]
    [InlineData("Am7", "A2 E3 G3 C4 E4")]
    [InlineData("Dsus4", "D3 A3 D4 G4")]
    [InlineData("D/F♯", "F#2 A2 D3 A3 D4 F#4")]
    [InlineData("F", "F2 C3 F3 A3 C4 F4")]
    public void Names_common_chords(string expected, string notes)
    {
        var guesser = new ChordGuesser();
        var guess = guesser.Guess(Strum(notes.Split(' ')), Rate);
        Assert.True(expected == guess?.Name, $"{guess?.Name ?? "nothing"}, from {string.Join(' ', guesser.Notes.Select(n => Notes.Name(n)))}");
    }

    [Fact]
    public void A_single_string_or_silence_is_no_chord()
    {
        var guesser = new ChordGuesser();
        Assert.Null(guesser.Guess(Strum("E2"), Rate));
        Assert.Null(guesser.Guess(Strum("A3"), Rate));
        Assert.Null(guesser.Guess(new float[ChordGuesser.Size], Rate));
        Assert.Null(guesser.Guess(new float[100], Rate));
    }

    [Fact]
    public void Flats_are_spelled_when_asked_for()
    {
        var guesser = new ChordGuesser();
        var guess = guesser.Guess(Strum("D#3", "G3", "A#3"), Rate, flats: true);
        Assert.True("E♭" == guess?.Name, $"{guess?.Name ?? "nothing"}, from {string.Join(' ', guesser.Notes.Select(n => Notes.Name(n)))}");
    }
}
