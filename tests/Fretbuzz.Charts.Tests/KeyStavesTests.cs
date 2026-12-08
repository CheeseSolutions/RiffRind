using Fretbuzz.Charts.Keyboard;
using Fretbuzz.Music.Notation;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Keyboard;

namespace Fretbuzz.Charts.Tests;

/// <summary>A keyboard chart written on a grand staff (<see cref="KeyStaves"/>).</summary>
public sealed class KeyStavesTests
{
    /// <summary>A song at 120 BPM in 4/4 (a beat is half a second) with these notes.</summary>
    private static Chart Chart(params KeyboardNote[] notes)
    {
        var part = new KeyboardPart { Notes = [.. notes] };
        return ChartFactory.Make(Song.Steady(new SongInfo { Title = "Staff" }, part, 120, 4, 32), part);
    }

    [Fact]
    public void Each_hand_has_its_staff_and_every_note_is_written_once()
    {
        var song = KeyboardDemo.Build();
        var chart = ChartFactory.Make(song, song.Parts[0]);
        var staves = KeyStaves.Of(chart);
        Assert.Same(staves, KeyStaves.Of(chart));
        var hands = KeyHands.Of(chart).Fingering.Hands;
        Assert.All(staves.Treble.Notes, n => Assert.Equal(KeyHand.Right, hands[n.Sound]));
        Assert.All(staves.Bass.Notes, n => Assert.Equal(KeyHand.Left, hands[n.Sound]));
        var written = staves.Treble.Notes.Concat(staves.Bass.Notes).Select(n => n.Sound).Order().ToArray();
        Assert.Equal(Enumerable.Range(0, chart.Sounds.Length), written); // (the demo has no tied notes)
        // Each staff's onsets take its notes in order, every one once.
        foreach (var staff in new[] { staves.Treble, staves.Bass })
        {
            var next = 0;
            foreach (var o in staff.Onsets.Where(o => !o.IsRest))
            {
                Assert.Equal(next, o.FirstNote);
                next += o.Count;
            }
            Assert.Equal(staff.Notes.Length, next);
        }
    }

    [Fact]
    public void Notes_are_spelled_in_the_key_with_the_accidentals_their_bar_needs()
    {
        // G major (G A B C D E F♯ G and its chords), then an F natural and an F♯ again in the next bar.
        int[] scale = [67, 69, 71, 72, 74, 76, 78, 79, 74, 71, 67, 74, 78, 74, 71, 67];
        var notes = scale.Select((p, i) => new KeyboardNote(i * 0.5, 0.5, p, Hand: KeyHand.Right)).ToList();
        notes.Add(new KeyboardNote(8.0, 0.5, 77, Hand: KeyHand.Right));  // F5 natural: bar 5
        notes.Add(new KeyboardNote(8.5, 0.5, 77, Hand: KeyHand.Right));  // again: the natural holds
        notes.Add(new KeyboardNote(9.0, 0.5, 78, Hand: KeyHand.Right));  // F♯5: a sharp undoes it
        notes.Add(new KeyboardNote(10.0, 0.5, 78, Hand: KeyHand.Right)); // the next bar: the signature again
        for (var i = 0; i < 4; i++) notes.Add(new KeyboardNote(i * 2.0, 2, 43, Hand: KeyHand.Left)); // G2 under it
        var chart = Chart([.. notes]);
        var staves = KeyStaves.Of(chart);
        Assert.Equal(1, staves.SignatureAt(0));
        var treble = staves.Treble.Notes;
        Assert.Equal(Staff.Place(4 * 7 + 4, Clef.Treble), treble[0].Place); // G4: the second line
        Assert.Equal(2, treble[0].Place);
        Assert.All(treble.Take(16), n => Assert.Null(n.Accidental));      // the scale needs none
        Assert.Equal([0, null, 1], treble[16..19].Select(n => n.Accidental));
        Assert.Null(treble[19].Accidental);
        Assert.All(staves.Bass.Notes, n => Assert.Equal(Staff.BottomLine, n.Place)); // G2: the bass staff's bottom line
    }
}
