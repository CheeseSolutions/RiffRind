namespace Fretbuzz.Music.Tests;

public sealed class ChordFingeringTests
{
    private static readonly Tuning Standard = TuningPresets.Default;

    private static Tuning Named(string name, Instrument instrument = Instrument.Guitar) =>
        TuningPresets.All.First(t => t.Name == name && t.Instrument == instrument);

    [Theory]
    [InlineData("C", "x32010", "x32x1x")]
    [InlineData("G", "320003", "21xxx3")]
    [InlineData("D", "xx0232", "xxx132")]
    [InlineData("E", "022100", "x231xx")]
    [InlineData("A", "x02220", "xx123x")]
    [InlineData("Am", "x02210", "xx231x")]
    [InlineData("Em", "022000", "x12xxx")]
    [InlineData("Dm", "xx0231", "xxx231")]
    [InlineData("F", "133211", "134211")]
    [InlineData("Bm", "x24432", "x13421")]
    [InlineData("B7", "x21202", "x213x4")]
    [InlineData("C7", "x32310", "x3241x")]
    [InlineData("G7", "320001", "32xxx1")]
    [InlineData("Am7", "x02010", "xx2x1x")]
    [InlineData("Dsus4", "xx0233", "xxx123")]
    [InlineData("E5", "022xxx", "x12xxx")]
    [InlineData("A5", "x022xx", "xx12xx")]
    [InlineData("F5", "133xxx", "134xxx")]
    [InlineData("D/F#", "200232", "1xx243")]
    public void The_first_fingering_is_the_one_in_the_chord_books(string name, string frets, string fingers)
    {
        var first = ChordFingerings.For(ChordSymbol.Parse(name)!.Value, Standard)[0];
        Assert.Equal(frets, first.ToString());
        Assert.Equal(fingers, string.Concat(first.Fingers.Select(f => f < 0 ? "x" : f.ToString())));
    }

    [Fact]
    public void The_other_fingerings_are_elsewhere_on_the_neck()
    {
        var all = ChordFingerings.For(ChordSymbol.Parse("A")!.Value, Standard);
        Assert.True(all.Count >= 2);
        Assert.Contains(all, f => f.ToString() == "577655"); // the barre at the fifth fret
        for (var i = 0; i < all.Count; i++)
            for (var j = i + 1; j < all.Count; j++) Assert.True(Math.Abs(all[i].Position - all[j].Position) >= 2);
    }

    [Fact]
    public void Every_fingering_sounds_the_chord_and_nothing_else()
    {
        foreach (var tuning in TuningPresets.All)
            foreach (var quality in ChordQuality.All)
                for (var root = 0; root < 12; root++)
                {
                    var chord = new ChordSymbol(root, quality);
                    foreach (var fingering in ChordFingerings.For(chord, tuning))
                    {
                        var sounding = new HashSet<int>();
                        var lowest = int.MaxValue;
                        for (var s = 0; s < tuning.StringCount; s++)
                        {
                            if (fingering.Frets[s] < 0) continue;
                            var note = tuning.Strings[s] + fingering.Frets[s];
                            sounding.Add(note % 12);
                            if (lowest == int.MaxValue) lowest = note;
                            Assert.True(note >= lowest);
                        }
                        Assert.Equal(root, lowest % 12);
                        // Notes a fingering may leave out (the fifth, the 9 and 11 of a 13, ...)
                        foreach (var t in quality.Tones)
                            if (ChordFingerings.MayLeaveOut(quality, t)) sounding.Add((root + t) % 12);
                        Assert.Equal(quality.Tones.Select(t => (root + t) % 12).Order(), sounding.Order());
                        Assert.True(fingering.Fingers.Max() <= 4);
                    }
                }
    }

    [Fact]
    public void Other_tunings_get_their_own_shapes()
    {
        Assert.Equal("000232", ChordFingerings.For(ChordSymbol.Parse("D")!.Value, Named("Drop D"))[0].ToString());
        Assert.Equal("000xxx", ChordFingerings.For(ChordSymbol.Parse("D5")!.Value, Named("Drop D"))[0].ToString());
        Assert.Equal("x00000", ChordFingerings.For(ChordSymbol.Parse("G")!.Value, Named("Open G"))[0].ToString());
        Assert.NotEmpty(ChordFingerings.For(ChordSymbol.Parse("E")!.Value, Named("Standard", Instrument.Bass)));
        Assert.NotEmpty(ChordFingerings.For(ChordSymbol.Parse("Am7")!.Value, Named("8-string standard")));
    }

    [Theory]
    [InlineData("Am", 9, "m", 9)]
    [InlineData("F#m7", 6, "m7", 6)]
    [InlineData("Bb", 10, "", 10)]
    [InlineData("B♭maj7", 10, "maj7", 10)]
    [InlineData("D/F♯", 2, "", 6)]
    [InlineData("Esus4", 4, "sus4", 4)]
    public void Chord_names_are_read(string name, int root, string suffix, int bass)
    {
        var chord = ChordSymbol.Parse(name)!.Value;
        Assert.Equal((root, suffix, bass), (chord.Root, chord.Quality.Suffix, chord.Bass));
    }

    [Fact]
    public void What_is_no_chord_is_not_read()
    {
        Assert.Null(ChordSymbol.Parse("H"));
        Assert.Null(ChordSymbol.Parse("Amadd13b5"));
        Assert.Null(ChordSymbol.Parse("C/"));
        Assert.Null(ChordSymbol.Parse(""));
    }

    [Fact]
    public void A_chord_writes_its_name()
    {
        Assert.Equal("D/F♯", new ChordSymbol(2, ChordQuality.Major, 6).Name());
        Assert.Equal("Ebm7", new ChordSymbol(3, ChordQuality.Find("m7")!).Name(flats: true, signs: false));
    }
}
