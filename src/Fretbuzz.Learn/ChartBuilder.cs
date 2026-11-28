using Fretbuzz.Songs;

namespace Fretbuzz.Learn;

/// <summary>
/// Writes a lesson's chart in beats (quarter notes) for the lesson's instrument: notes, where the hand is, then a
/// <see cref="Song"/> with a count-in bar in front (the metronome clicks it; nothing is played), the beat grid and one
/// section. Beat 0 is the first beat after the count-in.
/// </summary>
public sealed class ChartBuilder(LessonContext context, double bpm, int beatsPerBar = 4, int countInBars = 1)
{
    private readonly List<Note> _notes = [];
    private readonly List<HandPosition> _hands = [];
    private double _last;

    public LessonContext Context => context;
    public double Bpm => bpm;
    public double SecondsPerBeat => 60 / bpm;
    /// <summary>The count-in, in beats.</summary>
    public int CountIn => countInBars * beatsPerBar;

    /// <summary>Chart seconds of beat <paramref name="beat"/>.</summary>
    public double Time(double beat) => (beat + CountIn) * SecondsPerBeat;

    /// <summary>
    /// A note on string <paramref name="s"/> (0 the lowest) at <paramref name="fret"/>, lasting <paramref name="beats"/>.
    /// Notes of two beats or more ring (a tail to hold); shorter ones are just struck. Strings the instrument doesn't
    /// have are left out.
    /// </summary>
    public ChartBuilder Note(double beat, int s, int fret, double beats = 1, int finger = -1, Stroke stroke = Stroke.Unknown, Technique techniques = Technique.None)
    {
        if (s < 0 || s >= context.Strings) return this;
        var sustain = beats >= 2 ? (beats - 0.25) * SecondsPerBeat : 0;
        _notes.Add(new Note(Time(beat), s, fret) { Sustain = sustain, Finger = finger, Stroke = stroke, Techniques = techniques });
        _last = Math.Max(_last, beat + beats);
        return this;
    }

    /// <summary>Notes one after the other from <paramref name="beat"/>, each <paramref name="beats"/> long; returns the beat after them.</summary>
    /// <param name="alternate">Picked down, up, down, up (else every note down).</param>
    public double Run(double beat, double beats, ReadOnlySpan<(int String, int Fret)> notes, bool alternate = false)
    {
        for (var i = 0; i < notes.Length; i++)
        {
            Note(beat, notes[i].String, notes[i].Fret, beats, stroke: alternate && i % 2 == 1 ? Stroke.Up : Stroke.Down);
            beat += beats;
        }
        return beat;
    }

    /// <summary>As <see cref="Run(double, double, ReadOnlySpan{ValueTuple{int, int}}, bool)"/>, each note with its fretting finger.</summary>
    public double Run(double beat, double beats, ReadOnlySpan<(int String, int Fret, int Finger)> notes, bool alternate = false)
    {
        for (var i = 0; i < notes.Length; i++)
        {
            Note(beat, notes[i].String, notes[i].Fret, beats, notes[i].Finger, alternate && i % 2 == 1 ? Stroke.Up : Stroke.Down);
            beat += beats;
        }
        return beat;
    }

    /// <summary>The fretting hand covers <paramref name="width"/> frets from <paramref name="fret"/> from beat <paramref name="beat"/> on.</summary>
    public ChartBuilder Hand(double beat, int fret, int width = 4)
    {
        _hands.Add(new HandPosition(Math.Max(0, Time(beat) - SecondsPerBeat), Math.Max(1, fret), width));
        return this;
    }

    /// <summary>The chart as a song named <paramref name="title"/>, its one section called <paramref name="section"/>; one bar of rest after the last note.</summary>
    public Song Build(string title, string section)
    {
        var notes = _notes.OrderBy(n => n.Time).ThenBy(n => n.String).ToList();
        var track = new Track
        {
            Name = context.IsBass ? "Bass" : "Lead",
            Role = context.IsBass ? TrackRole.Bass : TrackRole.Lead,
            Instrument = context.Instrument,
            Tuning = [.. context.Tuning],
            Notes = notes,
            HandPositions = _hands.Count > 0 ? [.. _hands.OrderBy(h => h.Time)] : [new HandPosition(0, 1, 4)],
        };
        var bars = (int)Math.Ceiling((_last + 0.001) / beatsPerBar) + countInBars + 1;
        var song = new Song
        {
            Info = new SongInfo { Title = title, Artist = "Fretbuzz", Format = "lesson" },
            Tracks = [track],
        };
        for (var b = 0; b < bars * beatsPerBar; b++)
            song.Beats.Add(new Beat(b * SecondsPerBeat, b % beatsPerBar == 0 ? b / beatsPerBar + 1 : -1));
        song.Info = song.Info with { Length = bars * beatsPerBar * SecondsPerBeat };
        song.Tempos.Add(new TempoChange(0, bpm));
        song.TimeSignatures.Add(new TimeSignature(0, beatsPerBar, 4));
        song.Sections.Add(new Section(section, 0, song.Info.Length));
        return song;
    }
}
