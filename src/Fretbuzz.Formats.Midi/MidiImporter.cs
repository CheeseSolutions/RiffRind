using Fretbuzz.Songs;
using Fretbuzz.Songs.Keyboard;

namespace Fretbuzz.Formats.Midi;

/// <summary>
/// A MIDI file as a song for a keyboard (docs/keyboard.md). Every voice of the file (a track's channel) that plays
/// a keyboard instrument becomes a <see cref="KeyboardPart"/>; a piece written as two voices of one instrument (the
/// usual piano file: a track or a channel per hand) becomes one part with its hands. A file that names no keyboard
/// instrument gives every pitched voice as a part, so that there is something to play. Drums are left out. The tempo
/// map gives the beats; markers give the sections. A MIDI file has no audio.
/// </summary>
public static class MidiImporter
{
    /// <summary>General MIDI's percussion channel (the tenth).</summary>
    private const int Drums = 9;

    private static readonly string[] Families =
    [
        "Piano", "Chromatic percussion", "Organ", "Guitar", "Bass", "Strings", "Ensemble", "Brass",
        "Reed", "Pipe", "Synth lead", "Synth pad", "Synth effects", "Ethnic", "Percussive", "Sound effects",
    ];

    /// <summary>A voice of the file: the notes of one channel of one track.</summary>
    private sealed record Voice(int Track, int Channel, string Name, int Program, bool Named, List<MidiSpan> Notes)
    {
        public double Middle => Notes.Average(n => n.Key);
    }

    public static Song Import(string path, List<string> warnings) =>
        Import(MidiFile.Parse(File.ReadAllBytes(path)), Path.GetFileNameWithoutExtension(path), path, warnings);

    public static Song Import(MidiFile midi, string title, string sourcePath, List<string> warnings)
    {
        if (midi.Format == 2) throw new NotSupportedException("MIDI files of independent patterns (format 2) aren't supported");
        var clock = new MidiClock(midi);
        var signatures = MidiClock.Signatures(midi);
        var voices = Voices(midi);
        var drums = voices.RemoveAll(v => v.Channel == Drums);
        if (drums > 0) warnings.Add("the drums are left out");

        var keys = voices.Where(v => v.Named && GeneralMidi.OnKeys(v.Program)).ToList();
        if (keys.Count == 0)
        {
            // Nothing says "keyboard": a file without instruments is a piano piece by convention; one with other
            // instruments is offered voice by voice.
            keys = voices;
            if (voices.Any(v => v.Named)) warnings.Add("no keyboard instrument in the file: every voice is offered as a part");
        }
        else if (keys.Count < voices.Count)
            warnings.Add($"left out: {string.Join(", ", voices.Except(keys).Select(v => v.Name).Distinct())}");

        var lastTick = midi.Tracks.SelectMany(t => t.Events).Select(e => e.Tick).DefaultIfEmpty().Max();
        var song = new Song
        {
            Info = new SongInfo { Title = title, Format = "midi", SourcePath = sourcePath, Length = clock.Seconds(lastTick) },
            Tempos = [.. clock.Tempos],
            TimeSignatures = clock.TimeSignatures(signatures),
            Beats = clock.Beats(signatures, lastTick),
        };

        // Two voices of one keyboard instrument are a piece's two hands; anything else is a part per voice.
        if (keys.Count == 2 && keys[0].Program == keys[1].Program)
        {
            var (right, left) = Hands(keys[0], keys[1]);
            var part = new KeyboardPart { Name = Shared(right.Name, left.Name) };
            Add(part, right, clock, KeyHand.Right);
            Add(part, left, clock, KeyHand.Left);
            part.Pedal = Pedal(midi, clock, lastTick, right.Channel, left.Channel);
            song.Parts.Add(part);
        }
        else
        {
            foreach (var voice in keys)
            {
                var name = voice.Name;
                for (var n = 2; song.Parts.Any(p => p.Name == name); n++) name = $"{voice.Name} {n}";
                var part = new KeyboardPart { Name = name };
                Add(part, voice, clock, KeyHand.None);
                part.Pedal = Pedal(midi, clock, lastTick, voice.Channel);
                song.Parts.Add(part);
            }
        }
        foreach (var part in song.Parts.OfType<KeyboardPart>()) part.Notes.Sort(static (a, b) => a.Time != b.Time ? a.Time.CompareTo(b.Time) : a.Pitch.CompareTo(b.Pitch));
        if (song.Parts.Count == 0) warnings.Add("the file has no notes to play");

        // Markers are the piece's sections.
        var markers = midi.Tracks.SelectMany(t => t.Meta).Where(m => m.Type == 0x06 && m.Text.Trim().Length > 0).OrderBy(m => m.Tick).ToList();
        for (var i = 0; i < markers.Count; i++)
            song.Sections.Add(new Section(markers[i].Text.Trim(), clock.Seconds(markers[i].Tick), clock.Seconds(i + 1 < markers.Count ? markers[i + 1].Tick : lastTick)));
        song.CoverStart();
        return song;
    }

    /// <summary>The file's voices with notes, in the file's order: per track, per channel.</summary>
    private static List<Voice> Voices(MidiFile midi)
    {
        var voices = new List<Voice>();
        for (var t = 0; t < midi.Tracks.Count; t++)
        {
            var track = midi.Tracks[t];
            var spans = track.Spans();
            foreach (var channel in spans.Select(s => s.Channel).Distinct().Order())
            {
                var notes = spans.Where(s => s.Channel == channel).ToList();
                // The instrument when the voice starts playing: set on its own track, or (format 0, or a setup track) anywhere.
                var first = notes[0].Start;
                var programs = track.Programs.Where(p => p.Channel == channel).ToList();
                if (programs.Count == 0) programs = [.. midi.Tracks.SelectMany(x => x.Programs).Where(p => p.Channel == channel).OrderBy(p => p.Tick)];
                var named = programs.Count > 0;
                var before = programs.FindLastIndex(p => p.Tick <= first);
                var program = named ? programs[Math.Max(0, before)].Program : 0;
                var several = spans.Select(s => s.Channel).Distinct().Count() > 1;
                var name = track.Name.Trim().Length > 0 && !several ? track.Name.Trim() : channel == Drums ? "Drums" : Families[Math.Clamp(program / 8, 0, Families.Length - 1)];
                voices.Add(new Voice(t, channel, name, program, named, notes));
            }
        }
        return voices;
    }

    /// <summary>Which of two voices is the right hand: the one named so, else the higher one.</summary>
    private static (Voice Right, Voice Left) Hands(Voice a, Voice b)
    {
        static int Side(string name)
        {
            var n = name.ToLowerInvariant();
            return n.Contains("right") || n.Contains("rh") || n.Contains("treble") ? 1 : n.Contains("left") || n.Contains("lh") || n.Contains("bass") ? -1 : 0;
        }
        var (sa, sb) = (Side(a.Name), Side(b.Name));
        if (sa != sb && (sa > 0 || sb < 0)) return (a, b);
        if (sa != sb && (sb > 0 || sa < 0)) return (b, a);
        return a.Middle >= b.Middle ? (a, b) : (b, a);
    }

    /// <summary>What two hands' names have in common ("Piano right", "Piano left" → "Piano"), else the family's name.</summary>
    private static string Shared(string a, string b)
    {
        var n = 0;
        while (n < a.Length && n < b.Length && char.ToLowerInvariant(a[n]) == char.ToLowerInvariant(b[n])) n++;
        var common = a[..n].Trim(' ', '-', '_', ':', '(', ',');
        return common.Length >= 3 ? common : "Piano";
    }

    /// <summary>When the sustain pedal of <paramref name="channels"/> is down (controller 64, on whatever track it
    /// is written: a pedal is the instrument's, not a hand's).</summary>
    private static List<PedalSpan> Pedal(MidiFile midi, MidiClock clock, long lastTick, params int[] channels)
    {
        var spans = new List<PedalSpan>();
        long? down = null;
        foreach (var c in midi.Tracks.SelectMany(t => t.Controls).Where(c => c.Controller == MidiControl.Sustain && channels.Contains(c.Channel)).OrderBy(c => c.Tick))
        {
            if (c.Value >= MidiControl.Down) down ??= c.Tick;
            else if (down is { } from)
            {
                if (c.Tick > from) spans.Add(new PedalSpan(clock.Seconds(from), clock.Seconds(c.Tick)));
                down = null;
            }
        }
        if (down is { } held && lastTick > held) spans.Add(new PedalSpan(clock.Seconds(held), clock.Seconds(lastTick)));
        return spans;
    }

    private static void Add(KeyboardPart part, Voice voice, MidiClock clock, KeyHand hand)
    {
        foreach (var n in voice.Notes)
        {
            var start = clock.Seconds(n.Start);
            part.Notes.Add(new KeyboardNote(start, Math.Max(0.02, clock.Seconds(n.End) - start), n.Key, Math.Clamp(n.Velocity, 1, 127), hand));
        }
    }
}
