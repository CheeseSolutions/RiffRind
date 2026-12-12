using RiffRind.Music.Notation;

namespace RiffRind.Music.Tests;

/// <summary>Notes on a staff: their spelling in the key, their place, the key signature and the bar's accidentals.</summary>
public class StaffTests
{
    private static MusicalKey Key(string tonic, bool minor = false) => new(Notes.Parse(tonic + "4") % 12, minor);

    [Theory]
    [InlineData("C", "C4", Clef.Treble, -2)]   // middle C: the ledger line under the treble staff
    [InlineData("C", "C4", Clef.Bass, 10)]     // … and over the bass staff
    [InlineData("C", "E4", Clef.Treble, 0)]
    [InlineData("C", "F5", Clef.Treble, 8)]
    [InlineData("C", "G2", Clef.Bass, 0)]
    [InlineData("C", "A3", Clef.Bass, 8)]
    [InlineData("F", "A#4", Clef.Treble, 4)]   // B♭ in F: the middle line
    [InlineData("D", "F#4", Clef.Treble, 1)]   // F♯ in D: the first space
    [InlineData("C#m", "C4", Clef.Treble, -3)] // B♯3 in C♯ minor (the raised seventh): a step under the ledger line
    public void A_note_goes_where_its_spelling_says(string key, string note, Clef clef, int place)
    {
        var midi = Notes.Parse(note);
        var spelling = Harmony.SpellingOf(Key(key.TrimEnd('m'), key.EndsWith('m')), midi % 12);
        Assert.Equal(place, Staff.Place(Staff.Step(midi, spelling), clef));
    }

    [Fact]
    public void Spellings_name_as_Spell_does()
    {
        foreach (var minor in new[] { false, true })
        {
            for (var tonic = 0; tonic < 12; tonic++)
            {
                for (var pc = 0; pc < 12; pc++)
                {
                    var key = new MusicalKey(tonic, minor);
                    var spelling = Harmony.SpellingOf(key, pc);
                    Assert.Equal(pc, spelling.PitchClass);
                    Assert.Equal(Harmony.Spell(key, pc), spelling.Name());
                }
            }
        }
    }

    [Fact]
    public void Key_signatures_go_in_their_order_and_places()
    {
        // D major: F♯ on the top line, C♯ in the third space; a bass staff a third lower.
        Assert.Equal(8, Staff.SignaturePlace(2, 0, Clef.Treble));
        Assert.Equal(5, Staff.SignaturePlace(2, 1, Clef.Treble));
        Assert.Equal(6, Staff.SignaturePlace(2, 0, Clef.Bass));
        // F major: B♭ on the middle line.
        Assert.Equal(4, Staff.SignaturePlace(-1, 0, Clef.Treble));
        Assert.Equal(1, Staff.SignatureAlter(2, 3));   // F in D major
        Assert.Equal(0, Staff.SignatureAlter(2, 4));   // G
        Assert.Equal(-1, Staff.SignatureAlter(-2, 2)); // E in B♭ major
    }

    [Fact]
    public void An_accidental_holds_to_the_bar_line()
    {
        var bar = new BarAccidentals();
        bar.Start(Harmony.Signature(Key("G")));
        var f = new Spelling(3, 0);
        var fSharp = new Spelling(3, 1);
        int F5 = 5 * 7 + 3, F4 = 4 * 7 + 3;
        Assert.Null(bar.Write(F5, fSharp));     // the signature says it
        Assert.Equal(0, bar.Write(F5, f));       // a natural sign
        Assert.Null(bar.Write(F5, f));           // … which holds
        Assert.Equal(1, bar.Write(F5, fSharp));  // and is undone
        Assert.Null(bar.Write(F4, fSharp));      // another octave keeps the signature
        bar.Start(Harmony.Signature(Key("G")));
        Assert.Equal(0, bar.Write(F5, f));       // a new bar forgets
        Assert.Equal(-1, bar.Write(4 * 7 + 6, new Spelling(6, -1))); // B♭ in G
    }
}
