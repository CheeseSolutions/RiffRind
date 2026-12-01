using Fretbuzz.Music.Guitar;


namespace Fretbuzz.Music.Tests;

public class NotesAndTuningTests
{
    [Theory]
    [InlineData("A4", 69)]
    [InlineData("E2", 40)]
    [InlineData("B0", 23)]
    [InlineData("C#3", 49)]
    [InlineData("Eb1", 27)]
    [InlineData("F#1", 30)]
    [InlineData("c4", 60)]
    public void Parses_note_names(string name, int midi) => Assert.Equal(midi, Notes.Parse(name));

    [Fact]
    public void Names_round_trip_and_frequencies_follow_the_reference()
    {
        Assert.Equal("Eb2", Notes.Name(39, flats: true));
        Assert.Equal("D#2", Notes.Name(39));
        Assert.Equal("E♭2", Notes.Name(39, flats: true, signs: true));
        Assert.Equal(39, Notes.Parse("E♭2"));
        Assert.Equal(39, Notes.Parse("D♯2"));
        Assert.Equal(82.4069, Notes.Frequency(40), 3);
        Assert.Equal(432.0, Notes.Frequency(69, a4: 432), 9);
        Assert.Equal(100.0, Notes.Cents(Notes.Frequency(41), Notes.Frequency(40)), 9);
    }

    [Fact]
    public void Presets_cover_the_planned_instruments_low_to_high()
    {
        var p = TuningPresets.All;
        Assert.Equal("E2 A2 D3 G3 B3 E4", TuningPresets.Default.Describe());
        Assert.Contains(p, t => t.Instrument == Instrument.Bass && t.StringCount == 5 && t.Strings[0] == Notes.Parse("B0"));
        Assert.Contains(p, t => t.StringCount == 7);
        Assert.Contains(p, t => t.StringCount == 8);
        Assert.All(p, t => Assert.True(t.Strings.Zip(t.Strings.Skip(1)).All(z => z.First < z.Second), $"{t.Name} not ascending"));
        Assert.Equal(p.Count, p.Select(t => t.Id).Distinct().Count());
    }

    [Fact]
    public void Nearest_string_and_offset()
    {
        var dropD = TuningPresets.All.Single(t => t.Name == "Drop D" && t.Instrument == Instrument.Guitar);
        var (index, cents) = dropD.Nearest(Notes.Frequency(Notes.Parse("D2") + 0.1));
        Assert.Equal(0, index);
        Assert.Equal(10, cents, 6);
        // Way flat low E on a standard-tuned guitar still maps to the low string, with a large offset.
        var (i2, c2) = TuningPresets.Default.Nearest(Notes.Frequency(Notes.Parse("E2") - 1.4));
        Assert.Equal(0, i2);
        Assert.Equal(-140, c2, 6);
    }

    [Theory]
    [InlineData("guitar", 6, new[] { 40, 45, 50, 55, 59, 64 })]
    [InlineData("guitar", 7, new[] { 35, 40, 45, 50, 55, 59, 64 })]
    [InlineData("guitar", 8, new[] { 30, 35, 40, 45, 50, 55, 59, 64 })]
    [InlineData("bass", 4, new[] { 28, 33, 38, 43 })]
    [InlineData("bass", 5, new[] { 23, 28, 33, 38, 43 })]
    [InlineData("bass", 6, new[] { 23, 28, 33, 38, 43, 48 })]
    [InlineData("guitar", 9, new[] { 40, 45, 50, 55, 59, 64 })]
    public void Standard_pitches_for_every_string_count(string id, int strings, int[] expected)
    {
        var instrument = Instrument.Find(id)!;
        var pitches = TuningPresets.StandardPitches(instrument, strings);
        Assert.Equal(expected, pitches);
        pitches[0] = 0; // a copy: the presets stay as they are
        Assert.Equal(expected[0], TuningPresets.StandardPitches(instrument, strings)[0]);
    }
}

public class InstrumentTests
{
    [Fact]
    public void An_instrument_is_stored_as_its_id_and_read_back_as_itself()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(Instrument.Bass);
        Assert.Equal("\"bass\"", json);
        Assert.Same(Instrument.Bass, System.Text.Json.JsonSerializer.Deserialize<Instrument>(json));
        Assert.Same(Instrument.Bass, System.Text.Json.JsonSerializer.Deserialize<Instrument>("\"Bass\"")); // as an enum wrote it
        Assert.Same(Instrument.Guitar, System.Text.Json.JsonSerializer.Deserialize<Instrument>("\"theremin\""));
        Assert.Equal([0, 1, 2], Instrument.All.Select(i => i.Index));
        Assert.Equal([Instrument.Guitar, Instrument.Bass], Instrument.Of(InstrumentKind.Guitar));
        Assert.Equal([Instrument.Keyboard], Instrument.Of(InstrumentKind.Keyboard));
    }
}
