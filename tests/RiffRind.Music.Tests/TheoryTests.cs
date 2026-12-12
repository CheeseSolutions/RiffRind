using RiffRind.Music;
using RiffRind.Music.Guitar;

namespace RiffRind.Music.Tests;

public class TheoryTests
{
    private static readonly Tuning Standard = TuningPresets.Default;

    /// <summary>Sounding notes of a shape written "x02210" in standard tuning.</summary>
    private static int[] Shape(string frets) =>
        [.. frets.Select((c, s) => (c, s)).Where(p => p.c != 'x').Select(p => Standard.Strings[p.s] + (p.c - '0'))];

    [Theory]
    [InlineData("x32010", "C")]
    [InlineData("x02210", "Am")]
    [InlineData("022000", "Em")]
    [InlineData("320003", "G")]
    [InlineData("xx0232", "D")]
    [InlineData("x02020", "A7")]
    [InlineData("x32310", "C7")]       // the fifth left out
    [InlineData("x0221x", "Am")]
    [InlineData("x02013", "Am7")]
    [InlineData("355xxx", "G5")]
    [InlineData("x355xx", "C5")]
    [InlineData("2x0232", "D/F#")]
    [InlineData("x32033", "Cadd9")]
    [InlineData("xx0201", "Dm6")]      // D A B F: not Bm7♭5 over D
    [InlineData("x3x555", "C6")]       // C E A: the fifth left out, not Am/C
    public void Names_a_chord_from_its_frets(string frets, string name)
    {
        var chord = ChordNamer.FromPitches(Shape(frets));
        Assert.NotNull(chord);
        Assert.Equal(name, chord.Value.Name(signs: false));
    }

    [Fact]
    public void Prefers_the_chord_on_its_lowest_note_over_a_slash_chord()
    {
        // C E G A: C6 with C below, Am7 with A below.
        Assert.Equal("C6", ChordNamer.FromPitches([48, 52, 55, 57])!.Value.Name(signs: false));
        Assert.Equal("Am7", ChordNamer.FromPitches([45, 52, 55, 60])!.Value.Name(signs: false));
        // An inverted power chord (fifth below).
        Assert.Equal("A5/E", ChordNamer.FromPitches([40, 45])!.Value.Name(signs: false));
    }

    [Fact]
    public void Single_notes_octaves_and_unknown_clusters_have_no_name()
    {
        Assert.Null(ChordNamer.FromPitches([40]));
        Assert.Null(ChordNamer.FromPitches([40, 52, 64]));
        Assert.Null(ChordNamer.FromPitches([60, 61, 62]));
    }

    [Theory]
    [InlineData(7, false, "G", "I")]
    [InlineData(7, false, "C", "IV")]
    [InlineData(7, false, "Bm", "iii")]
    [InlineData(7, false, "Em", "vi")]
    [InlineData(7, false, "D7", "V7")]
    [InlineData(7, false, "F", "♭VII")]
    [InlineData(7, false, "F#dim", "vii°")]
    [InlineData(7, false, "G5", "I5")]
    [InlineData(7, false, "A5", "ii5")]
    [InlineData(7, false, "F5", "♭VII5")]
    [InlineData(4, true, "E5", "i5")]
    [InlineData(4, true, "A5", "iv5")]
    [InlineData(4, true, "C5", "VI5")]
    [InlineData(7, false, "Dsus4", "Vsus4")]
    [InlineData(9, true, "Am", "i")]
    [InlineData(9, true, "C", "III")]
    [InlineData(9, true, "Dm", "iv")]
    [InlineData(9, true, "E7", "V7")]
    [InlineData(9, true, "G", "VII")]
    [InlineData(9, true, "G#dim", "vii°")]
    [InlineData(9, true, "Bm7b5", "iiø7")]
    [InlineData(0, false, "F#dim", "♯iv°")]
    [InlineData(0, false, "Bb", "♭VII")]
    [InlineData(0, false, "Ab", "♭VI")]
    public void Numerals_follow_the_key(int tonic, bool minor, string chord, string numeral) =>
        Assert.Equal(numeral, new MusicalKey(tonic, minor).Numeral(ChordSymbol.Parse(chord)!.Value));

    [Fact]
    public void Keys_are_spelt_like_their_key_signature()
    {
        Assert.Equal("E♭ major", new MusicalKey(3, false).Name());
        Assert.Equal("F♯ minor", new MusicalKey(6, true).Name());
        Assert.Equal("C minor", new MusicalKey(0, true).Name());
        Assert.True(new MusicalKey(2, true).PrefersFlats);   // D minor has a B♭
        Assert.False(new MusicalKey(4, true).PrefersFlats);  // E minor has an F♯
        Assert.Equal(new MusicalKey(9, true), new MusicalKey(0, false).Relative);
    }

    [Fact]
    public void Finds_the_key_of_a_scale_with_its_tonic_weighted()
    {
        var weights = new double[12];
        // G major scale, G, B and D longer.
        foreach (var pc in new[] { 7, 9, 11, 0, 2, 4, 6 }) weights[pc] = 1;
        weights[7] = weights[11] = weights[2] = 3;
        Assert.Equal(new MusicalKey(7, false), KeyFinder.Best(weights)!.Value.Key);
        // A minor: A, C and E long, G♯ (the leading tone) there too.
        Array.Clear(weights);
        foreach (var pc in new[] { 9, 11, 0, 2, 4, 5, 8 }) weights[pc] = 1;
        weights[9] = weights[0] = weights[4] = 3;
        Assert.Equal(new MusicalKey(9, true), KeyFinder.Best(weights)!.Value.Key);
        Assert.Null(KeyFinder.Best(new double[12]));
    }
}

public class ScaleTests
{
    private static double[] Weights(params int[] pitchClasses)
    {
        var w = new double[12];
        foreach (var pc in pitchClasses) w[pc] += 1;
        return w;
    }

    private static string Name((int Root, Scale Scale)? found) => found is { } f ? $"{Notes.PitchClass(f.Root)} {f.Scale.Name}" : "none";

    [Fact]
    public void Picks_the_smallest_scale_on_the_tonic()
    {
        var aMinor = new MusicalKey(9, true);
        Assert.Equal("A minor pentatonic", Name(ScaleFinder.Best(Weights(9, 0, 2, 4, 7), aMinor)));
        Assert.Equal("A blues", Name(ScaleFinder.Best(Weights(9, 0, 2, 3, 4, 7), aMinor)));
        Assert.Equal("A natural minor", Name(ScaleFinder.Best(Weights(9, 11, 0, 2, 4, 5, 7), aMinor)));
        // The same notes in C major are C major pentatonic.
        Assert.Equal("C major pentatonic", Name(ScaleFinder.Best(Weights(9, 0, 2, 4, 7), new MusicalKey(0, false))));
        Assert.Equal("G mixolydian", Name(ScaleFinder.Best(Weights(7, 9, 11, 0, 2, 4, 5), new MusicalKey(7, false))));
    }

    [Fact]
    public void A_passing_note_is_allowed_but_too_few_notes_name_nothing()
    {
        // E minor pentatonic with a short F♯ passing note.
        var w = Weights(4, 7, 9, 11, 2, 4, 7, 9, 11, 2, 4, 7, 9, 11, 2);
        w[6] = 0.5;
        Assert.Equal("E minor pentatonic", Name(ScaleFinder.Best(w, new MusicalKey(4, true))));
        Assert.Null(ScaleFinder.Best(Weights(4, 7, 9), new MusicalKey(4, true)));
        Assert.Null(ScaleFinder.Best(Weights(0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11), null));
    }
}
