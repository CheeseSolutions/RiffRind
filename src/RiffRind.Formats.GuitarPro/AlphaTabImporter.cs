using AlphaTab.Core.EcmaScript;
using AlphaTab.Midi;
using RiffRind.Music;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;
using AtBeat = AlphaTab.Model.Beat;
using AtNote = AlphaTab.Model.Note;
using AtScore = AlphaTab.Model.Score;
using AtStaff = AlphaTab.Model.Staff;

namespace RiffRind.Formats.GuitarPro;

/// <summary>
/// Guitar Pro 3–7, MusicXML and AlphaTex through alphaTab (MPL-2.0). Repeats, alternate endings and tempo changes
/// are played out (alphaTab's MIDI generator gives the bar order), so the song is the linear performance.
/// Every stringed staff becomes a guitar part and every piano staff a keyboard part; drums and the rest are skipped.
/// </summary>
public static partial class AlphaTabImporter
{
    /// <summary>alphaTab's MIDI resolution (ticks per quarter note).</summary>
    private const double QuarterTicks = 960;

    public static readonly string[] Extensions = [".gp3", ".gp4", ".gp5", ".gpx", ".gp", ".musicxml", ".mxl", ".xml", ".atex", ".alphatex"];

    /// <summary>One import at a time: alphaTab is a port of a single-threaded library and nothing says its loaders
    /// and its MIDI generator keep no shared state, while the app imports on several threads (the library scan, the
    /// Learn index, a song being opened). An import takes tens of milliseconds.</summary>
    private static readonly Lock OneAtATime = new();

    public static Song Import(string path, List<string> warnings)
    {
        lock (OneAtATime) return ImportAlone(path, warnings);
    }

    /// <summary>Other alphaTab work (tests that load or export a score themselves) under the same lock: even
    /// <c>new AlphaTab.Settings()</c> fills shared engraving defaults on first use and isn't safe beside an import.</summary>
    internal static T Alone<T>(Func<T> work)
    {
        lock (OneAtATime) return work();
    }

    private static Song ImportAlone(string path, List<string> warnings)
    {
        var settings = new AlphaTab.Settings();
        var ext = Path.GetExtension(path).ToLowerInvariant();
        AtScore score;
        try
        {
            score = ext is ".atex" or ".alphatex"
                ? AlphaTab.Importer.ScoreLoader.LoadAlphaTex(File.ReadAllText(path), settings)
                : AlphaTab.Importer.ScoreLoader.LoadScoreFromBytes(new Uint8Array(File.ReadAllBytes(path)), settings);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            throw new InvalidDataException($"alphaTab couldn't read the file: {e.Message}", e);
        }
        var format = ext switch { ".musicxml" or ".mxl" or ".xml" => "musicxml", ".atex" or ".alphatex" => "alphatex", _ => "guitarpro" };
        return Convert(score, settings, path, format, warnings);
    }

    internal static Song Convert(AtScore score, AlphaTab.Settings settings, string path, string format, List<string> warnings)
    {
        // The bar order as played (repeats expanded) and the tempo along the way, in MIDI ticks.
        var midi = new AlphaTab.Midi.MidiFile();
        var generator = new MidiFileGenerator(score, settings, new AlphaSynthMidiFileHandler(midi, false));
        generator.Generate();
        var bars = generator.TickLookup.MasterBars;
        var clock = new TickClock(bars);

        var song = new Song
        {
            Info = new SongInfo
            {
                Title = Clean(score.Title),
                Artist = Clean(score.Artist),
                Album = Clean(score.Album),
                Charter = Clean(score.Tab),
                Format = format,
                SourcePath = path,
            },
        };

        // Beat grid, meter and sections from the played bars.
        var measure = 1;
        TimeSignature? lastSig = null;
        foreach (var lookup in bars)
        {
            var mb = lookup.MasterBar;
            var num = (int)mb.TimeSignatureNumerator;
            var den = (int)mb.TimeSignatureDenominator;
            var beatTicks = QuarterTicks * 4.0 / den;
            var count = Math.Max(1, (int)Math.Round((lookup.End - lookup.Start) / beatTicks));
            for (var k = 0; k < count; k++) song.Beats.Add(new Beat(clock.Seconds(lookup.Start + k * beatTicks), k == 0 ? measure : -1));
            if (lastSig is not { } l || l.Numerator != num || l.Denominator != den)
                song.TimeSignatures.Add((lastSig = new TimeSignature(clock.Seconds(lookup.Start), num, den)).Value);
            if (mb.IsSectionStart && mb.Section is { } section)
            {
                var name = Clean(string.IsNullOrWhiteSpace(section.Text) ? section.Marker : section.Text);
                if (song.Sections.Count > 0) song.Sections[^1] = song.Sections[^1] with { End = clock.Seconds(lookup.Start) };
                song.Sections.Add(new Section(name ?? "", clock.Seconds(lookup.Start), 0));
            }
            measure++;
        }
        var end = bars.Count > 0 ? clock.Seconds(bars[^1].End) : 0;
        if (song.Sections.Count > 0) song.Sections[^1] = song.Sections[^1] with { End = end };
        song.Tempos = clock.Changes;
        song.Info = song.Info with { Length = end };

        foreach (var track in score.Tracks)
        {
            if (track.IsPercussion) continue;
            if (KeyboardOf(track, bars, clock, warnings) is { } keyboard) song.Parts.Add(keyboard);
            foreach (var staff in track.Staves)
            {
                if (staff.IsPercussion || !staff.IsStringed || staff.Tuning.Count == 0) continue;
                var t = ConvertStaff(staff, bars, clock, warnings);
                var trackName = Clean(track.Name);
                t.Name = track.Staves.Count(s => s.IsStringed) > 1 ? $"{trackName} {staff.Index + 1}" : trackName;
                var program = (int)track.PlaybackInfo.Program;
                t.Instrument = program is >= 32 and <= 39 || track.Name.Contains("bass", StringComparison.OrdinalIgnoreCase) ? Instrument.Bass : Instrument.Guitar;
                // (General MIDI: 24 a nylon-string guitar, 25 a steel-string one, 26 to 31 electric ones.)
                t.Kind = t.Instrument == Instrument.Bass ? GuitarKind.Unknown : program switch { 24 => GuitarKind.Nylon, 25 => GuitarKind.Steel, >= 26 and <= 31 => GuitarKind.Electric, _ => GuitarKind.Unknown };
                t.Role = t.Instrument == Instrument.Bass ? PartRole.Bass : PartRole.Other;
                song.Parts.Add(t);
            }
        }
        if (song.Parts.Count == 0) warnings.Add("the file has no guitar or bass parts with tablature and no keyboard parts");
        song.CoverStart();
        return song;
    }

    /// <summary>alphaTab's MusicXML import turns spaces into non-breaking ones; titles and names want plain text.</summary>
    private static string Clean(string? text) => (text ?? "").Replace('\u00A0', ' ').Trim();

    private static GuitarPart ConvertStaff(AtStaff staff, IList<MasterBarTickLookup> bars, TickClock clock, List<string> warnings)
    {
        var strings = staff.Tuning.Count;
        var track = new GuitarPart
        {
            Tuning = [.. Enumerable.Range(1, strings).Select(s => (int)AtNote.GetStringTuning(staff, s))],
            Capo = (int)staff.Capo,
        };
        var notes = new List<GuitarNote>();
        var chords = new List<Chord>();
        var shapes = new Dictionary<string, int>();
        // Where each alphaTab note ended up, per played occurrence (for ties): bar occurrence + note → index.
        var placed = new Dictionary<(int Occurrence, AtNote Note), int>();
        var occurrenceOfBar = new Dictionary<int, int>();
        var bar = new List<BendPoint[]>();

        for (var o = 0; o < bars.Count; o++)
        {
            var lookup = bars[o];
            var barIndex = (int)lookup.MasterBar.Index;
            occurrenceOfBar[barIndex] = o;
            if (barIndex >= staff.Bars.Count) continue;
            foreach (var voice in staff.Bars[barIndex].Voices)
            {
                foreach (var beat in voice.Beats)
                {
                    var startTick = lookup.Start + beat.PlaybackStart;
                    var start = clock.Seconds(startTick);
                    var length = clock.Seconds(startTick + beat.PlaybackDuration) - start;
                    // The tremolo bar: the beat's curve, across the beat as a bend's is across its note (it moves whatever
                    // rings, a rest's ringing notes too). The part's bar joins the beats' curves (GuitarBar).
                    if (beat.WhammyBarPoints is { Count: > 0 } whammy)
                        bar.Add([.. whammy.Select(p => new BendPoint(start + p.Offset / 60.0 * length, p.Value / 2.0))]);
                    if (beat.IsRest || beat.Notes.Count == 0) continue;
                    var beatNotes = new List<int>();
                    foreach (var n in beat.Notes)
                    {
                        if (!n.IsStringed || n.String < 1 || n.String > strings) continue;
                        if (n.IsTieDestination && n.TieOrigin is { } origin && Find(placed, occurrenceOfBar, origin) is { } tiedTo)
                        {
                            // A tie extends the note it continues: one long note, which links into nothing (else the
                            // next note on its string, whatever and whenever it is, would count as its continuation).
                            var tied = notes[tiedTo];
                            notes[tiedTo] = tied with { Sustain = start + length - tied.Time };
                            placed[(o, n)] = tiedTo;
                            continue;
                        }
                        placed[(o, n)] = notes.Count;
                        beatNotes.Add(notes.Count);
                        notes.Add(ConvertNote(n, beat, start, length, track.Capo));
                    }
                    if (beatNotes.Count >= 2)
                    {
                        var frets = Enumerable.Repeat(-1, strings).ToArray();
                        var fingers = Enumerable.Repeat(-1, strings).ToArray();
                        foreach (var i in beatNotes) { frets[notes[i].String] = notes[i].Fret; fingers[notes[i].String] = notes[i].Finger; }
                        var name = beat.HasChord ? beat.Chord?.Name ?? "" : "";
                        var key = name + ":" + string.Join(",", frets);
                        if (!shapes.TryGetValue(key, out var shape))
                        {
                            shape = track.Shapes.Count;
                            shapes[key] = shape;
                            track.Shapes.Add(new ChordShape(name, frets, fingers));
                        }
                        var style = ChordStyle.None;
                        if (beat.PickStroke == AlphaTab.Model.PickStroke.Up || beat.BrushType is AlphaTab.Model.BrushType.BrushUp or AlphaTab.Model.BrushType.ArpeggioUp) style |= ChordStyle.StrumUp;
                        if (beat.PickStroke == AlphaTab.Model.PickStroke.Down || beat.BrushType is AlphaTab.Model.BrushType.BrushDown or AlphaTab.Model.BrushType.ArpeggioDown) style |= ChordStyle.StrumDown;
                        if (beat.IsPalmMute) style |= ChordStyle.PalmMute;
                        var chordIndex = chords.Count;
                        chords.Add(new Chord(start, shape, style, length));
                        foreach (var i in beatNotes) notes[i] = notes[i] with { Chord = chordIndex };
                    }
                }
            }
        }

        // Sort by time; chord indices point into the chord list, which is already in time order per voice.
        var order = notes.Select((n, i) => (n, i)).OrderBy(x => x.n.Time).ThenBy(x => x.n.String).ToList();
        track.Notes = [.. order.Select(x => x.n)];
        track.Bar = new GuitarBar(bar);
        var chordOrder = chords.Select((c, i) => (c, i)).OrderBy(x => x.c.Time).ToList();
        var remap = new int[chords.Count];
        for (var k = 0; k < chordOrder.Count; k++) remap[chordOrder[k].i] = k;
        track.Chords = [.. chordOrder.Select(x => x.c)];
        for (var k = 0; k < track.Notes.Count; k++)
            if (track.Notes[k].Chord >= 0) track.Notes[k] = track.Notes[k] with { Chord = remap[track.Notes[k].Chord] };
        return track;
    }

    private static int? Find(Dictionary<(int, AtNote), int> placed, Dictionary<int, int> occurrenceOfBar, AtNote origin)
    {
        var bar = (int)origin.Beat.Voice.Bar.Index;
        return occurrenceOfBar.TryGetValue(bar, out var o) && placed.TryGetValue((o, origin), out var i) ? i : null;
    }

    private static GuitarNote ConvertNote(AtNote n, AtBeat beat, double start, double length, int capo)
    {
        var t = Technique.None;
        if (n.IsHammerPullDestination && n.HammerPullOrigin is { } origin) t |= n.Fret >= origin.Fret ? Technique.HammerOn : Technique.PullOff;
        if (n.IsPalmMute || beat.IsPalmMute) t |= Technique.PalmMute;
        if (n.IsDead) t |= Technique.Mute;
        if (n.IsGhost) t |= Technique.Ghost;
        if (n.HarmonicType == AlphaTab.Model.HarmonicType.Pinch) t |= Technique.PinchHarmonic;
        else if (n.HarmonicType != AlphaTab.Model.HarmonicType.None) t |= Technique.Harmonic;
        if (n.Vibrato != AlphaTab.Model.VibratoType.None || beat.Vibrato != AlphaTab.Model.VibratoType.None) t |= Technique.Vibrato;
        if (n.Accentuated != AlphaTab.Model.AccentuationType.None) t |= Technique.Accent;
        if (n.IsLetRing || beat.IsLetRing) t |= Technique.LetRing;
        if (n.IsStaccato) t |= Technique.Staccato;
        if (beat.Tap || n.IsLeftHandTapped) t |= Technique.Tap;
        if (n.IsLeftHandTapped) t |= Technique.FretHandTap;
        if (beat.Slap) t |= Technique.Slap;
        if (beat.Pop) t |= Technique.Pop;
        if (beat.IsTremolo) t |= Technique.Tremolo;

        // The file counts frets from the capo; a part's frets are counted from the nut (GuitarPart.Capo).
        var fret = (int)n.Fret + capo;
        int slideTo = -1, unpitched = -1;
        switch (n.SlideOutType)
        {
            case AlphaTab.Model.SlideOutType.Shift or AlphaTab.Model.SlideOutType.Legato when n.SlideTarget is { } target:
                slideTo = (int)target.Fret + capo;
                break;
            case AlphaTab.Model.SlideOutType.OutUp:
                unpitched = fret + 5;
                break;
            case AlphaTab.Model.SlideOutType.OutDown:
                unpitched = Math.Max(capo + 1, fret - 5);
                break;
        }

        BendPoint[]? bend = null;
        double maxBend = 0;
        if (n.HasBend && n.BendPoints is { Count: > 0 } points)
        {
            // alphaTab: offset 0–60 across the note, value in quarter tones.
            bend = [.. points.Select(p => new BendPoint(start + p.Offset / 60.0 * length, p.Value / 2.0))];
            maxBend = bend.Max(b => b.Semitones);
        }

        var finger = n.LeftHandFinger switch
        {
            AlphaTab.Model.Fingers.Thumb => 0,
            AlphaTab.Model.Fingers.IndexFinger => 1,
            AlphaTab.Model.Fingers.MiddleFinger => 2,
            AlphaTab.Model.Fingers.AnnularFinger => 3,
            AlphaTab.Model.Fingers.LittleFinger => 4,
            _ => -1,
        };
        return new GuitarNote(start, (int)n.String - 1, fret)
        {
            Sustain = n.IsDead || n.IsStaccato ? 0 : length,
            Techniques = t,
            SlideTo = slideTo,
            UnpitchedSlideTo = unpitched,
            Bend = bend,
            MaxBend = maxBend,
            Finger = finger,
            Stroke = beat.PickStroke switch { AlphaTab.Model.PickStroke.Up => Stroke.Up, AlphaTab.Model.PickStroke.Down => Stroke.Down, _ => Stroke.Unknown },
            Pluck = n.RightHandFinger switch
            {
                AlphaTab.Model.Fingers.Thumb => Pluck.Thumb,
                AlphaTab.Model.Fingers.IndexFinger => Pluck.Index,
                AlphaTab.Model.Fingers.MiddleFinger => Pluck.Middle,
                AlphaTab.Model.Fingers.AnnularFinger => Pluck.Ring,
                AlphaTab.Model.Fingers.LittleFinger => Pluck.Little,
                _ => Pluck.Unknown,
            },
        };
    }

    /// <summary>MIDI ticks → seconds over the played bars' tempos.</summary>
    private sealed class TickClock
    {
        private readonly List<(double Tick, double Seconds, double Bpm)> _points = [];
        public List<TempoChange> Changes { get; } = [];

        public TickClock(IList<MasterBarTickLookup> bars)
        {
            var changes = new List<(double Tick, double Bpm)>();
            foreach (var b in bars)
                foreach (var c in b.TempoChanges) changes.Add((c.Tick, c.Tempo));
            if (changes.Count == 0) changes.Add((0, 120));
            changes.Sort((a, b) => a.Tick.CompareTo(b.Tick));
            double tick = 0, seconds = 0, bpm = changes[0].Bpm > 0 ? changes[0].Bpm : 120;
            _points.Add((0, 0, bpm));
            Changes.Add(new TempoChange(0, bpm));
            foreach (var (t, b) in changes)
            {
                if (b <= 0 || b == bpm) continue;
                seconds += (t - tick) / QuarterTicks * 60 / bpm;
                tick = t;
                bpm = b;
                _points.Add((tick, seconds, bpm));
                Changes.Add(new TempoChange(seconds, bpm));
            }
        }

        public double Seconds(double tick)
        {
            var p = _points[0];
            foreach (var q in _points)
            {
                if (q.Tick > tick) break;
                p = q;
            }
            return p.Seconds + (tick - p.Tick) / QuarterTicks * 60 / p.Bpm;
        }
    }
}
