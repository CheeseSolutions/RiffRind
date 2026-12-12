using RiffRind.Music.Guitar;

namespace RiffRind.Music.Tests;

public class HarmonyTests
{
    private static readonly int[] Standard = [40, 45, 50, 55, 59, 64];

    private static string Names(IEnumerable<ChordSymbol> chords, bool flats = false) => string.Join(' ', chords.Select(c => c.Name(flats, signs: false)));

    [Fact]
    public void Harmonizes_major_and_minor_keys()
    {
        Assert.Equal("G Am Bm C D Em F#dim", Names(Harmony.ChordsOf(new MusicalKey(7, false))));
        Assert.Equal("Am Bdim C Dm Em F G", Names(Harmony.ChordsOf(new MusicalKey(9, true))));
        Assert.Equal("Cmaj7 Dm7 Em7 Fmaj7 G7 Am7 Bm7b5", Names(Harmony.ChordsOf(new MusicalKey(0, false), sevenths: true)));
    }

    [Theory]
    [InlineData(6, false, "F# G# A# B C# D# E#")]
    [InlineData(5, false, "F G A Bb C D E")]
    [InlineData(3, true, "Eb F Gb Ab Bb Cb Db")]
    [InlineData(4, false, "E F# G# A B C# D#")]
    public void Spells_each_letter_once(int tonic, bool minor, string notes) =>
        Assert.Equal(notes, string.Join(' ', Harmony.Spelled(new MusicalKey(tonic, minor), signs: false)));

    [Theory]
    [InlineData(7, false, 5, "F")]
    [InlineData(7, false, 3, "Eb")]
    [InlineData(7, false, 10, "Bb")]
    [InlineData(9, true, 8, "G#")]
    [InlineData(2, true, 1, "C#")]
    [InlineData(5, false, 3, "Eb")]
    [InlineData(5, false, 8, "Ab")]
    public void Spells_notes_outside_the_key_as_borrowed_or_raised_degrees(int tonic, bool minor, int pc, string name) =>
        Assert.Equal(name, Harmony.Spell(new MusicalKey(tonic, minor), pc, signs: false));

    [Theory]
    [InlineData(0, false, 0)]
    [InlineData(7, false, 1)]
    [InlineData(4, false, 4)]
    [InlineData(5, false, -1)]
    [InlineData(10, false, -2)]
    [InlineData(9, true, 0)]
    [InlineData(4, true, 1)]
    [InlineData(2, true, -1)]
    public void Knows_the_key_signature(int tonic, bool minor, int signature) =>
        Assert.Equal(signature, Harmony.Signature(new MusicalKey(tonic, minor)));

    [Theory]
    [InlineData("IV", "C")]
    [InlineData("vi", "Em")]
    [InlineData("bVII", "F")]
    [InlineData("V7", "D7")]
    [InlineData("vii°", "F#dim")]
    [InlineData("ii7", "Am7")]
    public void Reads_numerals(string numeral, string chord) =>
        Assert.Equal(chord, Harmony.FromNumeral(new MusicalKey(7, false), numeral)!.Value.Name(signs: false));

    [Fact]
    public void Numerals_go_both_ways()
    {
        foreach (var tonic in Enumerable.Range(0, 12))
        {
            foreach (var minor in new[] { false, true })
            {
                var key = new MusicalKey(tonic, minor);
                foreach (var chord in Harmony.ChordsOf(key))
                    Assert.Equal(chord, Harmony.FromNumeral(key, key.Numeral(chord)));
                // Every kind on every root, in and out of the key, with signs and without.
                foreach (var quality in ChordQuality.All)
                {
                    foreach (var root in Enumerable.Range(0, 12))
                    {
                        var chord = new ChordSymbol(root, quality);
                        Assert.Equal(chord, Harmony.FromNumeral(key, key.Numeral(chord)));
                        Assert.Equal(chord, Harmony.FromNumeral(key, key.Numeral(chord, signs: false)));
                    }
                }
            }
        }
    }

    [Theory]
    [InlineData("G#dim", "vii°")]
    [InlineData("Gdim", "♭vii°")]
    [InlineData("G#dim7", "vii°7")]
    [InlineData("G", "VII")]
    [InlineData("E", "V")]
    public void Minor_keys_count_diminished_sevenths_from_the_raised_seventh(string chord, string numeral)
    {
        var aMinor = new MusicalKey(9, true);
        Assert.Equal(numeral, aMinor.Numeral(ChordSymbol.Parse(chord)!.Value));
        Assert.Equal(ChordSymbol.Parse(chord), Harmony.FromNumeral(aMinor, numeral));
    }

    [Fact]
    public void Pentatonic_boxes_are_the_known_ones_in_standard_tuning()
    {
        // A minor pentatonic, box 1 at the 5th fret and box 2 from the 8th.
        var shapes = ScaleShapes.For(Standard, 9, [0, 3, 5, 7, 10]);
        Assert.Equal("5 8 5 7 5 7 5 7 5 8 5 8", string.Join(' ', shapes[0].Notes.Select(n => n.Fret)));
        Assert.Equal("8 10 7 10 7 10 7 9 8 10 8 10", string.Join(' ', shapes[1].Notes.Select(n => n.Fret)));
        Assert.Equal([5, 7, 9, 12, 14], shapes.Select(s => s.LowFret));
    }

    [Fact]
    public void Caged_shapes_hold_every_note_in_a_hand_span()
    {
        int[][] tunings = [Standard, [38, 45, 50, 55, 59, 64], [35, 40, 45, 50, 55, 59, 64], [28, 33, 38, 43]];
        foreach (var tuning in tunings)
        {
            for (var root = 0; root < 12; root++)
            {
                var shapes = ScaleShapes.For(tuning, root, [0, 2, 4, 5, 7, 9, 11]);
                Assert.Equal(5, shapes.Count);
                foreach (var shape in shapes)
                {
                    var pitches = shape.Notes.Select(n => tuning[n.String] + n.Fret).ToArray();
                    // Every pitch from the lowest to the highest that is in the scale, once, in order string by string.
                    var expected = Enumerable.Range(pitches.Min(), pitches.Max() - pitches.Min() + 1).Where(p => new[] { 0, 2, 4, 5, 7, 9, 11 }.Contains(((p - root) % 12 + 12) % 12)).ToArray();
                    Assert.Equal(expected, pitches);
                    // A drop tuning's low string lies two frets further up: its shapes stretch.
                    Assert.True(shape.HighFret - shape.LowFret <= (tuning[1] - tuning[0] == 7 ? 7 : 5), $"{string.Join(',', tuning)} root {root} shape {shape.Index}: frets {shape.LowFret}-{shape.HighFret}");
                    Assert.All(shape.Notes.GroupBy(n => n.String), g => Assert.InRange(g.Count(), 2, 3));
                }
            }
        }
    }

    [Fact]
    public void The_blues_box_adds_the_blue_note_to_box_1()
    {
        var box = ScaleShapes.For(Standard, 9, [0, 3, 5, 6, 7, 10])[0];
        Assert.Equal("0:5 0:8 1:5 1:6 1:7 2:5 2:7 3:5 3:7 3:8 4:5 4:8 5:5 5:8", string.Join(' ', box.Notes.Select(n => $"{n.String}:{n.Fret}")));
    }

    [Fact]
    public void Caged_letters_on_a_standard_guitar()
    {
        var shapes = ScaleShapes.For(Standard, 7, [0, 2, 4, 5, 7, 9, 11]);
        Assert.Equal("EDCAG", string.Concat(shapes.Select(s => s.Caged(Standard))));
        Assert.Equal(2, shapes[0].LowFret); // G major, E shape: F♯ at the 2nd fret
    }
}

public class ExtendedChordTests
{
    [Theory]
    [InlineData("7#9")]
    [InlineData("7b9")]
    [InlineData("m9")]
    [InlineData("maj9")]
    [InlineData("11")]
    [InlineData("13")]
    public void Extended_chords_have_fingerings_in_every_key(string suffix)
    {
        var quality = ChordQuality.Find(suffix)!;
        for (var root = 0; root < 12; root++)
            Assert.NotEmpty(ChordFingerings.For(new ChordSymbol(root, quality), TuningPresets.All[0], 2));
    }
}

public class ScaleShapeNoteTests
{
    [Theory]
    [InlineData("locrian")]
    [InlineData("harmonic minor")]
    [InlineData("melodic minor")]
    [InlineData("phrygian dominant")]
    [InlineData("dorian")]
    [InlineData("lydian")]
    public void Every_shape_holds_only_the_scale_and_all_of_it(string name)
    {
        var scale = Scale.All.First(x => x.Name == name);
        int[] tuning = [40, 45, 50, 55, 59, 64];
        foreach (var shape in ScaleShapes.For(tuning, 9, scale.Intervals))
        {
            Assert.All(shape.Notes, n => Assert.True(scale.Has(n.Interval), $"{name}: {n.Interval}"));
            Assert.All(shape.Notes, n => Assert.Equal(((tuning[n.String] + n.Fret - 9) % 12 + 12) % 12, n.Interval));
            Assert.Equal(scale.Intervals.Order(), shape.Notes.Select(n => n.Interval).Distinct().Order());
        }
    }
}
