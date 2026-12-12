using RiffRind.Music;

namespace RiffRind.Music.Tests;

/// <summary>Chords and notes as a key spells them: by the degree their numeral names.</summary>
public class SpellingTests
{
    private static MusicalKey Key(string tonic, bool minor) => new(Notes.Parse(tonic + "4") % 12, minor);

    [Theory]
    [InlineData("G", false, "D#", "", "E♭")]    // ♭VI, not D♯
    [InlineData("G", false, "F", "", "F")]      // ♭VII
    [InlineData("D", false, "A#", "5", "B♭5")]  // ♭VI5
    [InlineData("A", true, "G#", "", "G♯")]     // the major V's third... as a root: ♯VII
    [InlineData("A", true, "E", "7", "E7")]
    [InlineData("E", true, "F", "", "F")]       // ♭II, not E♯
    [InlineData("B", false, "F", "m7", "E♯m7")] // ♯iv7
    [InlineData("F#", false, "E#", "dim", "E♯dim")] // the key's own vii°
    [InlineData("A", true, "B", "m7b5", "Bm7♭5")]
    public void Chords_are_spelled_by_their_degree(string tonic, bool minor, string root, string suffix, string expected)
    {
        var chord = new ChordSymbol(Notes.Parse(root + "4") % 12, ChordQuality.Find(suffix)!);
        Assert.Equal(expected, chord.Name(Key(tonic, minor)));
    }

    [Fact]
    public void A_bass_that_is_a_chord_tone_is_spelled_as_the_chords()
    {
        var chord = ChordSymbol.Parse("D#5/A#")!.Value;
        Assert.Equal("D♯5/A♯", chord.Name(Key("E", true)));
    }

    [Fact]
    public void Written_names_read_back()
    {
        foreach (var quality in ChordQuality.All)
        {
            for (var root = 0; root < 12; root++)
            {
                var chord = new ChordSymbol(root, quality);
                Assert.Equal(chord, ChordSymbol.Parse(chord.Name()));
                Assert.Equal(chord, ChordSymbol.Parse(chord.Name(new MusicalKey(root, false))));
            }
        }
    }
}

public class ChordDegreeTests
{
    [Theory]
    [InlineData("", "1 3 5")]
    [InlineData("m7", "1 ♭3 5 ♭7")]
    [InlineData("aug", "1 3 ♯5")]
    [InlineData("m7b5", "1 ♭3 ♭5 ♭7")]
    [InlineData("dim7", "1 ♭3 ♭5 𝄫7")]
    [InlineData("add9", "1 9 3 5")]
    [InlineData("sus2", "1 2 5")]
    [InlineData("7#9", "1 ♯9 3 5 ♭7")]
    [InlineData("13", "1 9 3 5 13 ♭7")]
    [InlineData("6", "1 3 5 6")]
    public void Chord_tones_are_named_as_the_chords(string suffix, string expected)
    {
        var q = ChordQuality.Find(suffix)!;
        Assert.Equal(expected, string.Join(' ', q.Tones.Order().Select(q.Degree)));
    }

    [Fact]
    public void A_key_prints_as_its_name()
    {
        Assert.Equal(new MusicalKey(9, true).Name(), new MusicalKey(9, true).ToString()); // once without end, through its relative
        Assert.Equal(new MusicalKey(0, false).Name(), $"{new MusicalKey(0, false)}");
    }
}
