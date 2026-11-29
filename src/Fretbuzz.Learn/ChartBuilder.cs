using Fretbuzz.Music;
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
    private readonly List<ChordShape> _shapes = [];
    private readonly List<Chord> _chords = [];
    private readonly List<Note> _backing = [];
    private PartScale? _scale;
    private int _capo;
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
        _lastBeat = beat;
        _lastBeats = beats;
        return this;
    }

    private double _lastBeat, _lastBeats;

    /// <summary>The note added last, changed by <paramref name="change"/>; it rings for its length (a technique needs the tail).</summary>
    public ChartBuilder Last(Func<Note, Note> change)
    {
        if (_notes.Count == 0) return this;
        var note = _notes[^1];
        _notes[^1] = change(note with { Sustain = Math.Max(note.Sustain, (_lastBeats - 0.1) * SecondsPerBeat) });
        return this;
    }

    /// <summary>
    /// The last note bent: <paramref name="points"/> are (beats after its start, semitones), eased between, as a chart
    /// writes them. A bend up and back: (0.5, 1), (1.5, 1), (2, 0). A pre-bend starts at (0, x).
    /// </summary>
    public ChartBuilder Bend(params (double Beat, double Semitones)[] points)
    {
        var start = Time(_lastBeat);
        return Last(n => n with
        {
            Bend = [.. points.Select(p => new BendPoint(start + p.Beat * SecondsPerBeat, p.Semitones))],
            MaxBend = points.Max(p => p.Semitones),
        });
    }

    /// <summary>The last note slides to <paramref name="fret"/> over its tail (<paramref name="unpitched"/>: to nowhere in particular, an unpitched slide).</summary>
    public ChartBuilder Slide(int fret, bool unpitched = false) =>
        Last(n => unpitched ? n with { UnpitchedSlideTo = fret } : n with { SlideTo = fret });

    /// <summary>Adds <paramref name="techniques"/> to the last note, which rings for its length.</summary>
    public ChartBuilder With(Technique techniques) => Last(n => n with { Techniques = n.Techniques | techniques });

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

    /// <summary>
    /// Chord <paramref name="name"/> struck as <paramref name="shape"/> (fret per string, lowest first, −1 not played;
    /// <paramref name="fingers"/> likewise), lasting <paramref name="beats"/>. <paramref name="stroke"/> down sweeps
    /// toward the highest string.
    /// </summary>
    public ChartBuilder Chord(double beat, string name, IReadOnlyList<int> shape, IReadOnlyList<int>? fingers = null, double beats = 1, Stroke stroke = Stroke.Down, Technique techniques = Technique.None)
    {
        var frets = new int[context.Strings];
        var finger = new int[context.Strings];
        Array.Fill(frets, -1);
        Array.Fill(finger, -1);
        for (var s = 0; s < shape.Count && s < context.Strings; s++)
        {
            frets[s] = shape[s];
            finger[s] = fingers is not null && s < fingers.Count ? fingers[s] : -1;
        }
        var index = _shapes.FindIndex(x => x.Name == name && x.Frets.AsSpan().SequenceEqual(frets));
        if (index < 0) { index = _shapes.Count; _shapes.Add(new ChordShape(name, frets, finger)); }
        var sustain = beats >= 2 ? (beats - 0.25) * SecondsPerBeat : 0;
        var style = stroke == Stroke.Up ? ChordStyle.StrumUp : ChordStyle.StrumDown;
        if (techniques.HasFlag(Technique.PalmMute)) style |= ChordStyle.PalmMute;
        _chords.Add(new Chord(Time(beat), index, style, sustain));
        for (var s = 0; s < context.Strings; s++)
        {
            if (frets[s] < 0) continue;
            _notes.Add(new Note(Time(beat), s, frets[s])
            {
                Sustain = sustain, Finger = finger[s], Stroke = stroke, Chord = _chords.Count - 1,
                Techniques = techniques | Technique.ChordNote,
            });
        }
        _last = Math.Max(_last, beat + beats);
        return this;
    }

    /// <summary>
    /// <paramref name="chord"/> as the instrument plays it: on a guitar its easiest fingering (the
    /// <paramref name="voicing"/>-th), on a bass its root, low on the neck.
    /// </summary>
    public ChartBuilder Chord(double beat, ChordSymbol chord, double beats = 1, Stroke stroke = Stroke.Down, int voicing = 0, Technique techniques = Technique.None)
    {
        if (context.IsBass)
        {
            var (s, f) = context.Lowest(chord.Bass % 12);
            return Note(beat, s, f, beats, stroke: Stroke.Down, techniques: techniques);
        }
        var shape = context.Fingering(chord, voicing) ?? context.Fingering(chord);
        if (shape is null) return this;
        context.Chords?.Played(this, beat, shape.Frets);
        return Chord(beat, chord.Name(), shape.Frets, shape.Fingers, beats, stroke, techniques);
    }

    /// <summary>The part is written in <paramref name="scale"/> from <paramref name="root"/> (a pitch class): the highway's scale outlines show it.</summary>
    public ChartBuilder Scale(int root, Music.Scale scale)
    {
        _scale = new PartScale(((root % 12) + 12) % 12, scale.Intervals, scale.Name);
        return this;
    }

    /// <summary>A capo at <paramref name="fret"/>: frets stay absolute (the capo's fret plays the open string).</summary>
    public ChartBuilder Capo(int fret)
    {
        _capo = fret;
        return this;
    }

    /// <summary>
    /// A chord played under the exercise from <paramref name="beat"/> for <paramref name="beats"/>, struck on every beat
    /// (<paramref name="every"/> beats apart): backing, heard but not played or judged.
    /// </summary>
    public ChartBuilder Backing(double beat, ChordSymbol chord, double beats, double every = 2)
    {
        if (context.Fingering(chord) is not { } shape) return this;
        for (var at = beat; at < beat + beats - 1e-6; at += every)
            for (var s = 0; s < shape.Frets.Length && s < context.Strings; s++)
                if (shape.Frets[s] >= 0)
                    _backing.Add(new Note(Time(at), s, shape.Frets[s]) { Sustain = Math.Min(every, beat + beats - at) * SecondsPerBeat * 0.95 });
        return this;
    }

    /// <summary>The root <paramref name="pitchClass"/>, low, struck once a bar from <paramref name="beat"/> for <paramref name="beats"/>: a drone under the exercise.</summary>
    public ChartBuilder Drone(double beat, int pitchClass, double beats)
    {
        var (s, fret) = context.Lowest(((pitchClass % 12) + 12) % 12, 7);
        for (var at = beat; at < beat + beats - 1e-6; at += beatsPerBar)
            _backing.Add(new Note(Time(at), s, fret) { Sustain = Math.Min(beatsPerBar, beat + beats - at) * SecondsPerBeat * 0.98 });
        return this;
    }

    /// <summary>The backing (<see cref="Backing"/>, <see cref="Drone"/>) as a track of its own; null when there is none.</summary>
    public Track? BuildBacking() => _backing.Count == 0 ? null : new Track
    {
        Name = "Backing", Role = TrackRole.Rhythm, Instrument = context.Instrument, Tuning = [.. context.Tuning],
        Notes = [.. _backing.OrderBy(n => n.Time).ThenBy(n => n.String)],
    };

    /// <summary>The fretting hand covers <paramref name="width"/> frets from <paramref name="fret"/> from beat <paramref name="beat"/> on.</summary>
    public ChartBuilder Hand(double beat, int fret, int width = 4)
    {
        _hands.Add(new HandPosition(Math.Max(0, Time(beat) - SecondsPerBeat), Math.Max(1, fret), width));
        return this;
    }

    /// <summary>The chart as a song named <paramref name="title"/>, its one section called <paramref name="section"/>; one bar of rest after the last note.</summary>
    public Song Build(string title, string section)
    {
        // Chords in time order; the notes follow their chord to its new index.
        var order = Enumerable.Range(0, _chords.Count).OrderBy(i => _chords[i].Time).ToArray();
        var moved = new int[order.Length];
        for (var k = 0; k < order.Length; k++) moved[order[k]] = k;
        var notes = _notes.Select(n => n.Chord >= 0 ? n with { Chord = moved[n.Chord] } : n).OrderBy(n => n.Time).ThenBy(n => n.String).ToList();
        var track = new Track
        {
            Name = context.IsBass ? "Bass" : "Lead",
            Role = context.IsBass ? TrackRole.Bass : TrackRole.Lead,
            Instrument = context.Instrument,
            Tuning = [.. context.Tuning],
            Notes = notes,
            Shapes = [.. _shapes],
            Chords = [.. order.Select(i => _chords[i])],
            // (No hand positions unless the lesson says: the fingering plan works them out; a made-up one would hold the
            // hand at the nut.)
            HandPositions = [.. _hands.OrderBy(h => h.Time)],
            Scale = _scale,
            Capo = _capo,
        };
        var last = _backing.Count > 0 ? Math.Max(_last, _backing.Max(n => n.Time + n.Sustain) / SecondsPerBeat - CountIn) : _last;
        var bars = (int)Math.Ceiling((last + 0.001) / beatsPerBar) + countInBars + 1;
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
