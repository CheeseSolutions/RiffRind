using Fretbuzz.Music;

namespace Fretbuzz.Songs;

/// <summary>
/// A song in Fretbuzz's own terms: every importer (Rocksmith, Guitar Pro, MusicXML, RB3 MIDI) produces this.
/// Times are seconds from the start of the song's audio (or of the chart when there is no audio). A chart without
/// audio can get the user's own music: the library then hands out the song retimed to it (<see cref="Sync.AddedAudioFile"/>).
/// </summary>
public sealed class Song
{
    public SongInfo Info { get; set; } = new();
    /// <summary>Beats with their bar positions; the grid every view draws.</summary>
    public List<Beat> Beats { get; set; } = [];
    public List<TempoChange> Tempos { get; set; } = [];
    public List<TimeSignature> TimeSignatures { get; set; } = [];
    public List<Section> Sections { get; set; } = [];
    public List<Track> Tracks { get; set; } = [];

    /// <summary>
    /// A song made in code (a lesson's chart, the demo) at one steady tempo: <paramref name="beats"/> beats of
    /// <paramref name="bpm"/> from 0, a bar every <paramref name="beatsPerBar"/> (bars numbered from 1), in /4.
    /// </summary>
    public static Song Steady(SongInfo info, Track track, double bpm, int beatsPerBar, int beats)
    {
        var song = new Song { Info = info, Tracks = [track] };
        var secondsPerBeat = 60 / bpm;
        for (var b = 0; b < beats; b++) song.Beats.Add(new Beat(b * secondsPerBeat, b % beatsPerBar == 0 ? b / beatsPerBar + 1 : -1));
        song.Tempos.Add(new TempoChange(0, bpm));
        song.TimeSignatures.Add(new TimeSignature(0, beatsPerBar, 4));
        return song;
    }
    /// <summary>The words as they are sung, syllable by syllable, in time order; empty when the source has none.</summary>
    public List<Lyric> Lyrics { get; set; } = [];
    /// <summary>Where the backing audio comes from, if the source has any.</summary>
    public SongAudio? Audio { get; set; }

    /// <summary>
    /// Makes the sections start where the first note is: a chart that marks its first section after notes that are
    /// played (a Guitar Pro intro without a marker) gets an "Intro" in front, so practice can start from the top.
    /// Importers call it after filling the sections.
    /// </summary>
    public void CoverStart()
    {
        if (Sections.Count == 0) return;
        var first = double.MaxValue;
        foreach (var track in Tracks)
            if (track.Notes.Count > 0) first = Math.Min(first, track.Notes.Min(n => n.Time));
        var start = Sections[0].Start;
        if (first >= start - 0.01) return;
        var name = Sections.Exists(s => s.Name.Equals("Intro", StringComparison.OrdinalIgnoreCase)) ? "Start" : "Intro";
        Sections.Insert(0, new Section(name, Math.Min(0, first), start));
    }

    /// <summary>The sections of a part: its own (<see cref="Track.Sections"/>) or else the song's.</summary>
    public List<Section> SectionsOf(Track? track) => track?.Sections is { Count: > 0 } own ? own : Sections;

    /// <summary>The end of the last note, beat or section, or the declared length.</summary>
    public double Length => Math.Max(Info.Length, Math.Max(
        Beats.Count > 0 ? Beats[^1].Time : 0,
        Tracks.Count > 0 ? Tracks.Max(t => t.End) : 0));
}

public sealed record SongInfo
{
    public string Title { get; init; } = "";
    public string Artist { get; init; } = "";
    public string Album { get; init; } = "";
    public int Year { get; init; }
    /// <summary>Seconds, as the source declares it (0: unknown).</summary>
    public double Length { get; init; }
    /// <summary>Where the song was imported from ("rocksmith", "guitarpro", "musicxml", "rb3").</summary>
    public string Format { get; init; } = "";
    /// <summary>The file it was imported from.</summary>
    public string SourcePath { get; init; } = "";
    /// <summary>Who charted it (CDLC author, Guitar Pro tab author).</summary>
    public string Charter { get; init; } = "";
}

/// <summary>A beat. <see cref="Measure"/> is the bar number on the first beat of a bar (from 1), otherwise -1.</summary>
public readonly record struct Beat(double Time, int Measure)
{
    public bool IsDownbeat => Measure >= 0;
}

/// <summary>
/// One sung syllable or word. <see cref="JoinsNext"/>: the next one continues the same word (no space between them);
/// <see cref="EndsLine"/>: the line ends after it.
/// </summary>
public readonly record struct Lyric(double Time, double Length, string Text, bool JoinsNext = false, bool EndsLine = false);

public readonly record struct TempoChange(double Time, double Bpm);

public readonly record struct TimeSignature(double Time, int Numerator, int Denominator);

/// <summary>A named part of the song ("Verse", "Chorus", "Solo").</summary>
public sealed record Section(string Name, double Start, double End);

public enum TrackRole { Lead, Rhythm, Bass, Combo, Other }

/// <summary>A scale given with a part: its root (pitch class, 0 = C), its notes as half steps above the root, its name ("dorian").</summary>
public sealed record PartScale(int Root, int[] Intervals, string Name);

/// <summary>One playable part for a fretted instrument.</summary>
public sealed class Track
{
    public string Name { get; set; } = "";
    public TrackRole Role { get; set; }
    public Instrument Instrument { get; set; }
    /// <summary>Open string pitches (MIDI note numbers), lowest string first. The string count comes from here.</summary>
    public int[] Tuning { get; set; } = [];
    /// <summary>Pitch offset of the whole track in cents from A=440 (Rocksmith's cent offset; 0 for most songs).</summary>
    public double CentOffset { get; set; }
    /// <summary>Capo fret (0: none). Fret numbers in notes are absolute (a capo at 2 makes open strings fret 2).</summary>
    public int Capo { get; set; }
    /// <summary>A secondary part (alternate/bonus arrangement).</summary>
    public bool IsAlternate { get; set; }
    /// <summary>
    /// The scale the part is written in, when its maker says (a lesson's exercise): its passages are named by it instead
    /// of the scale found in their notes. Null for songs.
    /// </summary>
    public PartScale? Scale { get; set; }

    /// <summary>Every note at full difficulty, single notes and chord notes alike, sorted by time then string.</summary>
    public List<Note> Notes { get; set; } = [];
    /// <summary>Chords: notes played together that belong to a chord shape (their notes are in <see cref="Notes"/> too).</summary>
    public List<Chord> Chords { get; set; } = [];
    public List<ChordShape> Shapes { get; set; } = [];
    /// <summary>Where the fretting hand sits (Rocksmith anchors); empty when the source has none.</summary>
    public List<HandPosition> HandPositions { get; set; } = [];
    /// <summary>Held chord shapes and arpeggios over time (Rocksmith handshapes).</summary>
    public List<ShapeSpan> ShapeSpans { get; set; } = [];
    /// <summary>The tone the track starts with (a Rocksmith tone name); empty when the source names none.</summary>
    public string BaseTone { get; set; } = "";
    /// <summary>Tone changes (Rocksmith tone names) over time.</summary>
    public List<ToneChange> Tones { get; set; } = [];
    /// <summary>
    /// What the chart says its tones are made of, by tone name (a Rocksmith tone's gear, translated to Fretbuzz
    /// effects); empty when the source only names its tones or has none.
    /// </summary>
    public List<SongTone> ToneDefinitions { get; set; } = [];
    /// <summary>
    /// The part's own sections where they differ from the song's (each Rocksmith arrangement has its own: the rhythm
    /// part plays a "Verse" where the bass has "No guitar"); null to use <see cref="Song.Sections"/>.
    /// See <see cref="Song.SectionsOf"/>.
    /// </summary>
    public List<Section>? Sections { get; set; }

    /// <summary>Every tone the track names, the base tone first, each once.</summary>
    public IReadOnlyList<string> ToneNames
    {
        get
        {
            var names = new List<string>();
            if (BaseTone.Length > 0) names.Add(BaseTone);
            foreach (var t in Tones)
                if (t.Name.Length > 0 && !names.Contains(t.Name)) names.Add(t.Name);
            return names;
        }
    }

    /// <summary>The tone at <paramref name="time"/>: the last change at or before it, else the base tone ("" when there is none).</summary>
    public string ToneAt(double time)
    {
        var name = BaseTone;
        foreach (var t in Tones)
        {
            if (t.Time > time) break;
            name = t.Name;
        }
        return name;
    }
    /// <summary>Practice/difficulty phrases; dynamic difficulty works per phrase. Empty when the source has no levels.</summary>
    public List<Phrase> Phrases { get; set; } = [];
    /// <summary>Notes per difficulty level (Rocksmith); empty when the source has only the full chart.</summary>
    public List<List<Note>> Levels { get; set; } = [];

    public int StringCount => Tuning.Length;
    public double End => Notes.Count > 0 ? Notes.Max(n => n.Time + n.Sustain) : 0;

    /// <summary>The note's pitch as a MIDI note number (ignoring <see cref="CentOffset"/>).</summary>
    public int Pitch(in Note note) => Tuning[note.String] + note.Fret;

    /// <summary>A natural harmonic's pitch above the open string by fret (nodes at 1/2, 1/3, 1/4, 1/5 of the string); −1 if none.</summary>
    public static int HarmonicInterval(int fret) => fret switch
    {
        12 => 12,
        7 or 19 => 19,
        5 or 24 => 24,
        4 or 9 or 16 => 28,
        3 => 31,
        _ => -1,
    };

    /// <summary>
    /// The pitch a note sounds at its attack (MIDI): natural harmonics at their node, pre-bends bent. Null when it has
    /// none to speak of (dead notes, pinch harmonics, unknown harmonic nodes).
    /// </summary>
    public int? AttackPitch(in Note n)
    {
        if (n.String >= Tuning.Length || n.Has(Technique.Mute) || n.Has(Technique.PinchHarmonic)) return null;
        if (n.Has(Technique.Harmonic))
        {
            var interval = HarmonicInterval(n.Fret);
            return interval < 0 ? null : Tuning[n.String] + interval;
        }
        var pitch = Pitch(n);
        // A pre-bend sounds bent from the attack.
        if (n.PreBent) pitch += (int)Math.Round(n.PreBend);
        return pitch;
    }
}

[Flags]
public enum Technique : uint
{
    None = 0,
    HammerOn = 1 << 0,
    PullOff = 1 << 1,
    PalmMute = 1 << 2,
    /// <summary>Fret-hand mute: a dead note.</summary>
    Mute = 1 << 3,
    Harmonic = 1 << 4,
    PinchHarmonic = 1 << 5,
    Tremolo = 1 << 6,
    Vibrato = 1 << 7,
    Accent = 1 << 8,
    Tap = 1 << 9,
    Slap = 1 << 10,
    Pop = 1 << 11,
    /// <summary>Tied into the next note on the same string (no new attack).</summary>
    LinkNext = 1 << 12,
    /// <summary>Not scored (Rocksmith "ignore").</summary>
    Ignore = 1 << 13,
    LetRing = 1 << 14,
    Ghost = 1 << 15,
    Staccato = 1 << 16,
    /// <summary>Part of a chord.</summary>
    ChordNote = 1 << 17,
    /// <summary>Played as part of an arpeggio shape.</summary>
    Arpeggio = 1 << 18,
    /// <summary>A repeated chord drawn without frets (Rocksmith high density).</summary>
    HighDensity = 1 << 19,
    /// <summary>With <see cref="Tap"/>: tapped by the fretting hand (a hammer-on from nowhere), not the picking hand.</summary>
    FretHandTap = 1 << 20,
}

/// <summary>The picking hand's stroke: down is toward the highest string.</summary>
public enum Stroke : byte { Unknown, Down, Up }

/// <summary>A point of a bend: <see cref="Time"/> in seconds from the song start, <see cref="Semitones"/> above the fretted pitch.</summary>
public readonly record struct BendPoint(double Time, double Semitones);

/// <summary>One note on one string. <see cref="String"/> 0 is the lowest-pitched string.</summary>
public readonly record struct Note(double Time, int String, int Fret)
{
    public double Sustain { get; init; }
    public Technique Techniques { get; init; }
    /// <summary>Fret a pitched slide ends on (-1: no slide).</summary>
    public int SlideTo { get; init; } = -1;
    /// <summary>Fret an unpitched slide ends on (-1: none).</summary>
    public int UnpitchedSlideTo { get; init; } = -1;
    /// <summary>Where the note slides to, pitched or not (the pitched slide when both are set); -1: no slide.</summary>
    public int SlideTarget => SlideTo >= 0 ? SlideTo : UnpitchedSlideTo;
    /// <summary>The largest bend in semitones (0: none); the curve is in <see cref="Bend"/>.</summary>
    public double MaxBend { get; init; }
    public BendPoint[]? Bend { get; init; }
    /// <summary>Fretting finger 1–4 (index–pinky), 0 thumb, -1 unknown.</summary>
    public int Finger { get; init; } = -1;
    /// <summary>How the note is picked, when the chart says.</summary>
    public Stroke Stroke { get; init; }
    /// <summary>Index into <see cref="Track.Chords"/> when this note belongs to a chord, else -1.</summary>
    public int Chord { get; init; } = -1;

    public bool Has(Technique t) => (Techniques & t) != 0;

    /// <summary>A bend whose first point comes this soon after the attack starts there: the string is up when struck.</summary>
    public const double PreBendWithin = 0.01;

    /// <summary>Bent before it is struck: the bend's first point, at the attack, is above the fretted pitch.</summary>
    public bool PreBent => Bend is { Length: > 0 } bend && bend[0].Time <= Time + PreBendWithin && bend[0].Semitones > 0;

    /// <summary>How far a pre-bent note is bent when struck, semitones (0: not pre-bent).</summary>
    public double PreBend => PreBent ? Bend![0].Semitones : 0;

    /// <summary>
    /// The bend in semitones at <paramref name="time"/>, as the highway draws it, the synth plays it and the lessons
    /// measure against: eased between the chart's points (a string rises and settles, it doesn't move in straight
    /// lines). A bend whose first point comes after the attack rises to it over a moment before; a bend without a
    /// curve rises to its largest value early in the sustain. Before the attack: 0 (a pre-bend: already up).
    /// </summary>
    public double BendAt(double time)
    {
        if (Bend is not { Length: > 0 } bend)
            return MaxBend <= 0 ? 0 : MaxBend * Easing.Smooth((time - Time) / Math.Max(1e-3, Math.Min(BendRiseLongest, Sustain / 3)));
        var first = bend[0];
        if (time <= first.Time)
        {
            if (PreBent) return first.Semitones;
            if (first.Time <= Time + PreBendWithin) return 0;
            var rise = Math.Min(BendRiseBefore, first.Time - Time);
            return first.Semitones * Easing.Smooth((time - (first.Time - rise)) / rise);
        }
        for (var i = 1; i < bend.Length; i++)
            if (time <= bend[i].Time)
            {
                var (a, b) = (bend[i - 1], bend[i]);
                return a.Semitones + (b.Semitones - a.Semitones) * Easing.Smooth((time - a.Time) / Math.Max(1e-6, b.Time - a.Time));
            }
        return bend[^1].Semitones;
    }

    /// <summary>Slides to a fretted note over a sustain (a slide to the open string isn't drawn or played as one).</summary>
    public bool Slides => SlideTarget > 0 && Sustain > 0;

    /// <summary>How far along its slide the note is at <paramref name="time"/> (0 at the attack, 1 at the target): it
    /// waits a moment, glides and settles (<see cref="Easing.Slide"/>) over the sustain. 0 for a note that doesn't slide.</summary>
    public double SlideShare(double time) => Slides ? Easing.Slide((time - Time) / Sustain) : 0;

    /// <summary>The fret the note sounds from at <paramref name="time"/>, moved along by its slide.</summary>
    public double FretAt(double time) => Fret + (SlideTarget - Fret) * SlideShare(time);

    /// <summary>A vibrato's rate (Hz), the time it swells in over (s), and how far the string is pushed at the top of a
    /// swing (semitones).</summary>
    public const double VibratoHz = 5.5, VibratoSwell = 0.2, VibratoDepth = 0.4;

    /// <summary>
    /// How far a vibrato pushes the string at <paramref name="time"/>, 0 to 1 (of <see cref="VibratoDepth"/>): small
    /// bends that swell in as the hand starts shaking, pushing the string up and letting it back (a string is only ever
    /// pushed one way). 0 for a note without vibrato.
    /// </summary>
    public double VibratoAt(double time)
    {
        if (!Has(Technique.Vibrato)) return 0;
        var since = time - Time;
        return Easing.Smooth(since / VibratoSwell) * 0.5 * (1 - Math.Cos(since * Math.PI * 2 * VibratoHz));
    }

    /// <summary>A bend without a curve reaches its top within this (or a third of the sustain); one whose first point
    /// comes after the attack rises to it over this before it, seconds.</summary>
    private const double BendRiseLongest = 0.15, BendRiseBefore = 0.12;
}

/// <summary>A chord shape: fret (-1 not played) and finger per string, lowest string first.</summary>
public sealed record ChordShape(string Name, int[] Frets, int[] Fingers, bool IsArpeggio = false);

[Flags]
public enum ChordStyle { None = 0, StrumUp = 1, StrumDown = 2, Arpeggio = 4, HighDensity = 8, PalmMute = 16, Mute = 32, Accent = 64, LinkNext = 128, Ignore = 256 }

/// <summary>Notes struck together as <see cref="Shape"/> (index into <see cref="Track.Shapes"/>).</summary>
public readonly record struct Chord(double Time, int Shape, ChordStyle Style, double Sustain);

/// <summary>The fretting hand covers <see cref="Width"/> frets starting at <see cref="Fret"/>, from <see cref="Time"/>.</summary>
public readonly record struct HandPosition(double Time, int Fret, int Width);

public readonly record struct ShapeSpan(double Start, double End, int Shape, bool IsArpeggio);

public readonly record struct ToneChange(double Time, string Name);

/// <summary>
/// A tone as a chart describes it: effect blocks in signal order. <see cref="SongToneBlock.Type"/> and the parameter
/// ids are those of Fretbuzz's built-in effects (as a stored chain names them), values in the effects' own units.
/// </summary>
public sealed record SongTone(string Name, IReadOnlyList<SongToneBlock> Blocks);

/// <param name="Source">What the block stands for in the chart (a Rocksmith gear key), for display.</param>
public sealed record SongToneBlock(string Type, IReadOnlyDictionary<string, float> Params, string Source);

/// <summary>A phrase occurrence: dynamic difficulty raises or lowers <see cref="MaxLevel"/> phrase by phrase.</summary>
public sealed record Phrase(string Name, double Start, double End, int MaxLevel, bool IsSolo = false);

/// <summary>The song's backing audio: a file, or a stream inside an archive (opened on demand).</summary>
public sealed class SongAudio
{
    /// <summary>What the stream contains ("ogg", "wem", "wav", "mp3").</summary>
    public required string Format { get; init; }
    /// <summary>A description for messages (file or archive entry).</summary>
    public required string Name { get; init; }
    public required Func<Stream> Open { get; init; }
    /// <summary>Seconds to add to chart times to get audio times (0 for Rocksmith, which times charts to the audio).</summary>
    public double Offset { get; init; }
    /// <summary>The user added this music to a chart that came without any (see <see cref="Sync.AddedAudio"/>).</summary>
    public bool Added { get; init; }
}
