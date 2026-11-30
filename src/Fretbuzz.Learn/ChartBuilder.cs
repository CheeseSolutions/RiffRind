using Fretbuzz.Music;
using Fretbuzz.Songs;

namespace Fretbuzz.Learn;

/// <summary>
/// Writes a lesson's chart in beats (quarter notes) for the lesson's instrument, then a <see cref="Song"/> with a
/// count-in in front (the metronome clicks it; nothing is played), the beat grid and one section. Beat 0 is the first
/// beat after the count-in. What is written here is in pitches and chords, placed by the instrument
/// (<see cref="LessonContext.Chart"/> makes its builder); an instrument's own builder adds its own entries (the
/// guitar's: strings, frets, fingers, techniques).
/// </summary>
public abstract class ChartBuilder(double bpm, int beatsPerBar, int countInBars)
{
    public double Bpm => bpm;
    public double SecondsPerBeat => 60 / bpm;
    public int BeatsPerBar => beatsPerBar;
    public int CountInBars => countInBars;
    /// <summary>The count-in, in beats.</summary>
    public int CountIn => countInBars * beatsPerBar;

    /// <summary>Chart seconds of beat <paramref name="beat"/>.</summary>
    public double Time(double beat) => (beat + CountIn) * SecondsPerBeat;

    /// <summary>A note of <paramref name="pitch"/> (MIDI) lasting <paramref name="beats"/>, where the instrument plays it most simply.</summary>
    public abstract ChartBuilder Play(double beat, int pitch, double beats = 1);

    /// <summary><paramref name="chord"/> as the instrument plays it most simply, lasting <paramref name="beats"/>.</summary>
    public abstract ChartBuilder Chord(double beat, ChordSymbol chord, double beats = 1);

    /// <summary>The part is written in <paramref name="scale"/> from <paramref name="root"/> (a pitch class): the views' scale outlines show it.</summary>
    public abstract ChartBuilder Scale(int root, Scale scale);

    /// <summary>
    /// A chord played under the exercise from <paramref name="beat"/> for <paramref name="beats"/>, struck on every beat
    /// (<paramref name="every"/> beats apart): backing, heard but not played or judged.
    /// </summary>
    public abstract ChartBuilder Backing(double beat, ChordSymbol chord, double beats, double every = 2);

    /// <summary>The root <paramref name="pitchClass"/>, low, struck once a bar from <paramref name="beat"/> for <paramref name="beats"/>: a drone under the exercise.</summary>
    public abstract ChartBuilder Drone(double beat, int pitchClass, double beats);

    /// <summary>The backing (<see cref="Backing"/>, <see cref="Drone"/>) as a part of its own; null when there is none.</summary>
    public abstract Part? BuildBacking();

    /// <summary>The chart as a song named <paramref name="title"/>, its one section called <paramref name="section"/>; one bar of rest after the last note.</summary>
    public abstract Song Build(string title, string section);
}
