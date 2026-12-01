using Fretbuzz.Music;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Keyboard;

namespace Fretbuzz.Learn.Keyboard;

/// <summary>
/// A keyboard a lesson is built for. So far it brings what every instrument's lessons need (its word, charts written
/// in pitches); lessons of its own (hands, fingers, positions) come with their milestone.
/// </summary>
public sealed record KeyboardContext() : LessonContext(Instrument.Keyboard)
{
    public static KeyboardContext Standard { get; } = new();

    public override string InstrumentWord => "keyboard";
    public override LessonContext Sounds => this;
    /// <summary>Middle C.</summary>
    public override int Comfortable => 60;
    public override ChartBuilder Chart(double bpm, int beatsPerBar = 4, int countInBars = 1) => new KeyboardChartBuilder(bpm, beatsPerBar, countInBars);
    /// <summary>A keyboard plays a keyboard's parts, whatever its size (a part that runs off its ends is still its part).</summary>
    public override PartFit? Fit(Index.PartFacts part) => part.Instrument.Kind == InstrumentKind.Keyboard ? new PartFit(AsSetUp: true, Nearly: true, Chords: true) : null;
}

/// <summary>Writes a lesson's chart for a keyboard: every pitch is its key, a chord its tones from the C below middle C up.</summary>
public sealed class KeyboardChartBuilder(double bpm, int beatsPerBar, int countInBars) : ChartBuilder(bpm, beatsPerBar, countInBars)
{
    /// <summary>The octave chords are built in (the C below middle C, MIDI).</summary>
    private const int ChordOctave = 48;
    private readonly KeyboardPart _part = new() { Name = "Keys" };
    private double _last;

    public override ChartBuilder Play(double beat, int pitch, double beats = 1)
    {
        _part.Notes.Add(new KeyboardNote(Time(beat), beats * SecondsPerBeat, pitch));
        _last = Math.Max(_last, beat + beats);
        return this;
    }

    public override ChartBuilder Chord(double beat, ChordSymbol chord, double beats = 1)
    {
        foreach (var tone in chord.Quality.Tones) Play(beat, ChordOctave + chord.Root + tone, beats);
        _part.ChordNames.Add((Time(beat), chord.Name()));
        return this;
    }

    public override ChartBuilder Scale(int root, Music.Scale scale)
    {
        _part.Scale = new PartScale(((root % 12) + 12) % 12, scale.Intervals, scale.Name);
        return this;
    }

    // (Backing and drones come with the keyboard's own lessons.)
    public override ChartBuilder Backing(double beat, ChordSymbol chord, double beats, double every = 2) => this;
    public override ChartBuilder Drone(double beat, int pitchClass, double beats) => this;
    public override Part? BuildBacking() => null;

    public override Song Build(string title, string section)
    {
        var bars = (int)Math.Ceiling((_last + 0.001) / BeatsPerBar) + CountInBars + 1;
        var length = bars * BeatsPerBar * SecondsPerBeat;
        var song = Song.Steady(new SongInfo { Title = title, Format = "lesson", Length = length }, _part, Bpm, BeatsPerBar, bars * BeatsPerBar);
        song.Sections.Add(new Section(section, 0, length));
        return song;
    }
}
