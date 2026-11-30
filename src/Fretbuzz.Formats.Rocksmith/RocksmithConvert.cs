using Fretbuzz.Music.Guitar;
using Fretbuzz.Songs.Guitar;
using Fretbuzz.Music;
using Fretbuzz.Songs;

namespace Fretbuzz.Formats.Rocksmith;

/// <summary>What the manifest (or XML header) says about an arrangement.</summary>
internal sealed record RsArrangementInfo(string Name, PartRole Role, bool IsBass, bool IsAlternate, int[] TuningOffsets,
    double CentOffset, int Capo, string[] ToneNames, string BaseTone = "");

/// <summary>Turns a parsed SNG (or Rocksmith XML read into the same shape) into a <see cref="GuitarPart"/> and the song grid.</summary>
internal static class RocksmithConvert
{
    public static readonly int[] GuitarStandard = TuningPresets.StandardPitches(Instrument.Guitar, 6);
    public static readonly int[] BassStandard = TuningPresets.StandardPitches(Instrument.Bass, 4);

    public static GuitarPart ToTrack(Sng sng, RsArrangementInfo info)
    {
        var baseTuning = info.IsBass ? BassStandard : GuitarStandard;
        var offsets = info.TuningOffsets.Length > 0 ? info.TuningOffsets : sng.Metadata.Tuning;
        var tuning = baseTuning.Select((p, i) => p + (i < offsets.Length ? offsets[i] : 0)).ToArray();
        var track = new GuitarPart
        {
            Name = info.Name,
            Role = info.Role,
            Instrument = info.IsBass ? Instrument.Bass : Instrument.Guitar,
            Tuning = tuning,
            CentOffset = info.CentOffset,
            Capo = Math.Max(0, info.Capo > 0 ? info.Capo : sng.Metadata.Capo),
            IsAlternate = info.IsAlternate,
        };
        var strings = tuning.Length;
        track.Shapes = [.. sng.ChordTemplates.Select(t => new ChordShape(t.Name,
            [.. t.Frets.Take(strings).Select(f => (int)f)], [.. t.Fingers.Take(strings).Select(f => (int)f)], (t.Mask & SngMask.TemplateArpeggio) != 0))];

        // Phrases: each iteration plays at its phrase's top level in the full chart.
        var iterations = sng.PhraseIterations;
        for (var i = 0; i < iterations.Length; i++)
        {
            var it = iterations[i];
            var phrase = it.Phrase >= 0 && it.Phrase < sng.Phrases.Length ? sng.Phrases[it.Phrase] : default;
            var end = it.Next > it.Start ? it.Next : i + 1 < iterations.Length ? iterations[i + 1].Start : sng.Metadata.SongLength;
            track.Phrases.Add(new Phrase(phrase.Name ?? "", it.Start, end, phrase.MaxDifficulty, phrase.Solo));
        }

        var levels = sng.Levels.OrderBy(l => l.Difficulty).ToArray();
        SngLevel LevelFor(int iteration)
        {
            var max = iteration >= 0 && iteration < track.Phrases.Count ? track.Phrases[iteration].MaxLevel : int.MaxValue;
            return levels.LastOrDefault(l => l.Difficulty <= max) ?? levels[0];
        }
        int IterationAt(double time)
        {
            var k = -1;
            for (var i = 0; i < iterations.Length && iterations[i].Start <= time + 1e-4; i++) k = i;
            return k;
        }

        if (levels.Length > 0)
        {
            var notes = new List<GuitarNote>();
            var chords = new List<Chord>();
            if (iterations.Length == 0) AddNotes(sng, levels[^1].Notes, strings, notes, chords);
            else
                for (var i = 0; i < iterations.Length; i++)
                {
                    var level = LevelFor(i);
                    // Notes without an iteration go by time; ones before the first iteration count as the first.
                    AddNotes(sng, level.Notes.Where(n => (n.Iteration >= 0 ? n.Iteration : Math.Max(0, IterationAt(n.Time))) == i), strings, notes, chords);
                }
            track.Chords = chords;
            track.Notes = Sorted(notes);

            foreach (var level in levels)
            {
                var levelNotes = new List<GuitarNote>();
                AddNotes(sng, level.Notes, strings, levelNotes, null);
                track.Levels.Add(Sorted(levelNotes));
            }

            // Hand positions and shapes from the level each part of the song is played at.
            foreach (var level in levels)
            {
                foreach (var a in level.Anchors)
                    if (LevelFor(IterationAt(a.Start)) == level) track.HandPositions.Add(new HandPosition(a.Start, a.Fret, a.Width));
                foreach (var h in level.HandShapes)
                    if (LevelFor(IterationAt(h.Start)) == level) track.ShapeSpans.Add(new ShapeSpan(h.Start, h.End, h.Chord, false));
                foreach (var h in level.Arpeggios)
                    if (LevelFor(IterationAt(h.Start)) == level) track.ShapeSpans.Add(new ShapeSpan(h.Start, h.End, h.Chord, true));
            }
            track.HandPositions.Sort((a, b) => a.Time.CompareTo(b.Time));
            track.ShapeSpans.Sort((a, b) => a.Start.CompareTo(b.Start));
        }

        track.BaseTone = info.BaseTone;
        foreach (var t in sng.Tones)
            track.Tones.Add(new ToneChange(t.Time, t.Id >= 0 && t.Id < info.ToneNames.Length ? info.ToneNames[t.Id] : $"Tone {(char)('A' + t.Id)}"));
        return track;
    }

    private static List<GuitarNote> Sorted(List<GuitarNote> notes)
    {
        notes.Sort((a, b) => a.Time != b.Time ? a.Time.CompareTo(b.Time) : a.String.CompareTo(b.String));
        return notes;
    }

    private static void AddNotes(Sng sng, IEnumerable<SngNote> source, int strings, List<GuitarNote> notes, List<Chord>? chords)
    {
        foreach (var n in source)
        {
            if ((n.Mask & SngMask.Chord) != 0 && n.Chord >= 0 && n.Chord < sng.ChordTemplates.Length)
            {
                var template = sng.ChordTemplates[n.Chord];
                var chordIndex = chords?.Count ?? -1;
                var style = ChordStyle.None;
                if ((n.Mask & SngMask.Arpeggio) != 0 || (template.Mask & SngMask.TemplateArpeggio) != 0) style |= ChordStyle.Arpeggio;
                if ((n.Mask & SngMask.HighDensity) != 0) style |= ChordStyle.HighDensity;
                if ((n.Mask & SngMask.PalmMute) != 0) style |= ChordStyle.PalmMute;
                if ((n.Mask & SngMask.FretHandMute) != 0) style |= ChordStyle.Mute;
                if ((n.Mask & SngMask.Accent) != 0) style |= ChordStyle.Accent;
                if ((n.Mask & SngMask.Parent) != 0) style |= ChordStyle.LinkNext;
                if ((n.Mask & SngMask.Ignore) != 0) style |= ChordStyle.Ignore;
                chords?.Add(new Chord(n.Time, n.Chord, style, n.Sustain));
                SngChordNotes? cn = n.ChordNotes >= 0 && n.ChordNotes < sng.ChordNotes.Length ? sng.ChordNotes[n.ChordNotes] : null;
                for (var s = 0; s < Math.Min(strings, template.Frets.Length); s++)
                {
                    if (template.Frets[s] < 0) continue;
                    var mask = (cn?.Masks[s] ?? 0) | n.Mask & (SngMask.PalmMute | SngMask.FretHandMute | SngMask.Accent | SngMask.Ignore | SngMask.HighDensity);
                    var bends = cn?.Bends[s] ?? [];
                    notes.Add(new GuitarNote(n.Time, s, template.Frets[s])
                    {
                        Sustain = n.Sustain,
                        Techniques = Techniques(mask) | Technique.ChordNote | ((style & ChordStyle.Arpeggio) != 0 ? Technique.Arpeggio : 0),
                        SlideTo = cn is { } c1 && c1.SlideTo[s] >= 0 ? c1.SlideTo[s] : -1,
                        UnpitchedSlideTo = cn is { } c2 && c2.UnpitchedSlideTo[s] >= 0 ? c2.UnpitchedSlideTo[s] : -1,
                        Bend = bends.Length > 0 ? [.. bends.Select(b => new BendPoint(b.Time, b.Step))] : null,
                        MaxBend = bends.Length > 0 ? bends.Max(b => b.Step) : 0,
                        Finger = template.Fingers[s] >= 0 ? template.Fingers[s] : -1,
                        Chord = chordIndex,
                    });
                }
                continue;
            }
            if (n.String < 0 || n.String >= strings) continue;
            notes.Add(new GuitarNote(n.Time, n.String, n.Fret)
            {
                Sustain = n.Sustain,
                Techniques = Techniques(n.Mask),
                SlideTo = n.SlideTo >= 0 ? n.SlideTo : -1,
                UnpitchedSlideTo = n.UnpitchedSlideTo >= 0 ? n.UnpitchedSlideTo : -1,
                // Rocksmith bend steps are half steps (semitones): 2 is a full bend.
                MaxBend = n.MaxBend,
                Bend = n.Bends.Length > 0 ? [.. n.Bends.Select(b => new BendPoint(b.Time, b.Step))] : null,
                Finger = n.LeftHand >= 0 ? n.LeftHand : -1,
                Stroke = n.Pick == 1 ? Stroke.Up : Stroke.Unknown,
            });
        }
    }

    public static Technique Techniques(uint m)
    {
        var t = Technique.None;
        if ((m & SngMask.HammerOn) != 0) t |= Technique.HammerOn;
        if ((m & SngMask.PullOff) != 0) t |= Technique.PullOff;
        if ((m & SngMask.PalmMute) != 0) t |= Technique.PalmMute;
        if ((m & (SngMask.FretHandMute | SngMask.Mute)) != 0) t |= Technique.Mute;
        if ((m & SngMask.Harmonic) != 0) t |= Technique.Harmonic;
        if ((m & SngMask.PinchHarmonic) != 0) t |= Technique.PinchHarmonic;
        if ((m & SngMask.Tremolo) != 0) t |= Technique.Tremolo;
        if ((m & SngMask.Vibrato) != 0) t |= Technique.Vibrato;
        if ((m & SngMask.Accent) != 0) t |= Technique.Accent;
        if ((m & SngMask.Tap) != 0) t |= Technique.Tap;
        if ((m & SngMask.Slap) != 0) t |= Technique.Slap;
        if ((m & SngMask.Pluck) != 0) t |= Technique.Pop;
        if ((m & SngMask.Parent) != 0) t |= Technique.LinkNext;
        if ((m & SngMask.Ignore) != 0) t |= Technique.Ignore;
        if ((m & SngMask.HighDensity) != 0) t |= Technique.HighDensity;
        return t;
    }

    /// <summary>The beat grid, tempo changes (from beat spacing) and sections.</summary>
    public static void FillGrid(Song song, Sng sng)
    {
        song.Beats = [.. sng.Beats.Select(b => new Beat(b.Time, b.Beat == 0 ? b.Measure : -1))];
        song.Tempos = SongTiming.TemposFromBeats(song.Beats);
        song.TimeSignatures = SongTiming.SignaturesFromBeats(song.Beats);
        song.Sections = Sections(sng);
    }

    /// <summary>An arrangement's sections, named for people.</summary>
    public static List<Section> Sections(Sng sng) => [.. sng.Sections.Select(s => new Section(Pretty(s.Name), s.Start, s.End))];

    /// <summary>"chorus" → "Chorus", "preverse" → "Pre-verse" (Rocksmith's section names are fixed lowercase words).</summary>
    public static string Pretty(string name)
    {
        if (name.Length == 0) return name;
        if (name.StartsWith("pre", StringComparison.Ordinal) && name.Length > 3 && name != "prechorus") name = "pre-" + name[3..];
        if (name == "prechorus") name = "pre-chorus";
        if (name == "noguitar") name = "no guitar";
        name = name.Replace("brdg", "bridge", StringComparison.Ordinal); // "prebrdg"
        return char.ToUpperInvariant(name[0]) + name[1..];
    }
}
