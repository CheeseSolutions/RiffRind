// The technique tour: a chart that walks through every technique the app charts and detects, lesson by lesson.
// Each lesson is two bars to read what's coming ("get ready"), two bars played for you ("listen": synthesized guitar,
// notes shown but not scored), a bar to get your hands ready, and the same two bars for you ("your turn": clicks only,
// scored). Lessons are deliberately sparse: a note or chord every bar half at most. Writes a Rocksmith XML chart (the importer reads
// every technique from it), a WAV next to it (picked up as the song's audio) and a README with what each mark means.
// usage: dotnet run -c Release --project tools/Fretbuzz.TechniqueTour -- [output folder] [--bpm 70]
using System.Globalization;
using System.Xml.Linq;
using Fretbuzz.TechniqueTour;

var folder = args.FirstOrDefault(a => !a.StartsWith("--") && !double.TryParse(a, out _))
             ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "Fretbuzz", "Songs", "Fretbuzz Technique Tour");
var bpmIndex = Array.IndexOf(args, "--bpm");
var bpm = bpmIndex >= 0 ? double.Parse(args[bpmIndex + 1], CultureInfo.InvariantCulture) : 70;
Directory.CreateDirectory(folder);

var tour = Tour.Build(bpm);
File.WriteAllText(Path.Combine(folder, "technique-tour_lead.xml"), tour.Xml().ToString());
Wav.WriteMono16(Path.Combine(folder, "technique-tour.wav"), Synth.Render(tour), Synth.Rate);
File.WriteAllText(Path.Combine(folder, "README.md"), tour.Readme());
Console.WriteLine($"{Tour.Lessons.Length} lessons, {tour.Notes.Count} notes, {(int)tour.Length / 60}:{(int)tour.Length % 60:00} at {bpm} bpm → {folder}");
if (args.Contains("--take"))
{
    // A perfect take: the synthesized guitar plays the "your turn" parts too. tools/Fretbuzz.Takes replays it,
    // which checks the chain from the chart to detection for every technique.
    var takes = Path.Combine(folder, "take");
    Directory.CreateDirectory(takes);
    Wav.WriteMono16(Path.Combine(takes, "technique-tour-take.wav"), Synth.Render(tour, everything: true), Synth.Rate);
    var anchors = string.Join(", ", Enumerable.Range(0, (int)tour.Length).Select(t => $"[{t}, {t * Synth.Rate}]"));
    File.WriteAllText(Path.Combine(takes, "technique-tour-take.json"), $$"""
        { "songPath": "{{Path.GetFullPath(Path.Combine(folder, "technique-tour_lead.xml"))}}", "songIndex": 0, "songFormat": "rocksmith-xml",
          "title": "Fretbuzz Technique Tour", "track": "Lead", "sampleRate": {{Synth.Rate}}, "strictness": "Lenient",
          "tuningOffsetCents": 0, "noiseRms": 0, "anchors": [{{anchors}}], "verdicts": [] }
        """);
    Console.WriteLine($"perfect take → {takes}");
}

namespace Fretbuzz.TechniqueTour
{
    /// <summary>A placed note (seconds), its part (listen notes are ignored by scoring) and its chord, if any.</summary>
    sealed record Placed(double Time, N Note, bool Listen, int Chord = -1, bool ChordMute = false, bool ChordPalm = false, bool ChordAccent = false);

    sealed record PlacedChord(double Time, string Shape, double Sustain, bool Listen, C Source);

    sealed class Tour
    {
        public static Lesson[] Lessons => Fretbuzz.TechniqueTour.Lessons.All;
        public const int IntroBars = 2, ReadBars = 2, PartBars = 2, PrepareBars = 1, BeatsPerBar = 4;

        public double Bpm { get; private init; }
        public double Beat => 60 / Bpm;
        public double Length { get; private set; }
        public List<Placed> Notes { get; } = [];
        public List<PlacedChord> Chords { get; } = [];
        public List<(double Time, string Name)> Sections { get; } = [];
        public List<(double Time, int Fret, int Width)> Anchors { get; } = [];
        public string[] Shapes { get; } = [.. Fretbuzz.TechniqueTour.Lessons.Chords.Keys];

        public static Tour Build(double bpm)
        {
            var t = new Tour { Bpm = bpm };
            var bar = BeatsPerBar * t.Beat;
            t.Sections.Add((0, "Count-in"));
            t.Anchors.Add((0, 1, 4));
            var time = IntroBars * bar;
            foreach (var lesson in Lessons)
            {
                t.Sections.Add((time, $"{lesson.Name}: get ready"));
                t.Anchors.Add((time, lesson.AnchorFret, lesson.AnchorWidth));
                time += ReadBars * bar;
                foreach (var listen in new[] { true, false })
                {
                    if (!listen)
                    {
                        t.Sections.Add((time, $"{lesson.Name}: your turn next"));
                        time += PrepareBars * bar;
                    }
                    t.Sections.Add((time, $"{lesson.Name}: {(listen ? "listen" : "your turn")}"));
                    t.Anchors.Add((time, lesson.AnchorFret, lesson.AnchorWidth));
                    foreach (var e in lesson.Events)
                    {
                        var at = time + (e is N n ? n.Beat : ((C)e).Beat) * t.Beat;
                        if (e is N note) t.Notes.Add(new Placed(at, note with { Len = note.Len * t.Beat }, listen));
                        else if (e is C c)
                        {
                            var chord = t.Chords.Count;
                            t.Chords.Add(new PlacedChord(at, c.Shape, c.Len * t.Beat, listen, c));
                            var (frets, _) = Fretbuzz.TechniqueTour.Lessons.Chords[c.Shape];
                            for (var s = 0; s < 6; s++)
                                if (frets[s] >= 0)
                                    t.Notes.Add(new Placed(at, new N(0, s, frets[s]) { Len = c.Len >= 2 ? c.Len * t.Beat : 0, Mute = c.Mute, PalmMute = c.PalmMute, Accent = c.Accent }, listen, chord, c.Mute, c.PalmMute, c.Accent));
                        }
                    }
                    time += PartBars * bar;
                }
            }
            t.Sections.Add((time, "End"));
            t.Length = time + bar;
            return t;
        }

        static string F(double v) => v.ToString("0.#####", CultureInfo.InvariantCulture);
        static XAttribute A(string name, double v) => new(name, F(v));
        static XAttribute A(string name, int v) => new(name, v.ToString(CultureInfo.InvariantCulture));
        static XAttribute A(string name, bool v) => new(name, v ? "1" : "0");

        XElement NoteAttributes(XElement e, N n, bool ignore, double time)
        {
            e.Add(A("time", time), A("string", n.String), A("fret", n.Fret), A("sustain", n.Len),
                A("hammerOn", n.HammerOn), A("pullOff", n.PullOff), A("palmMute", n.PalmMute), A("mute", n.Mute),
                A("harmonic", n.Harmonic), A("harmonicPinch", n.Pinch), A("tremolo", n.Tremolo), A("tap", n.Tap),
                A("accent", n.Accent), A("linkNext", n.Link), A("ignore", ignore), A("vibrato", n.Vibrato ? 80 : 0),
                A("slideTo", n.SlideTo), A("slideUnpitchTo", n.SlideOut));
            if (n.Bend is { Length: > 0 } bend)
            {
                e.Add(A("bend", bend.Max(b => b.Step)));
                e.Add(new XElement("bendValues", A("count", bend.Length),
                    bend.Select(b => new XElement("bendValue", A("time", time + b.Beat * Beat), A("step", b.Step)))));
            }
            return e;
        }

        public XDocument Xml()
        {
            var beats = new List<XElement>();
            var count = (int)Math.Ceiling(Length / Beat);
            for (var i = 0; i < count; i++)
                beats.Add(new XElement("ebeat", A("time", i * Beat), A("measure", i % BeatsPerBar == 0 ? i / BeatsPerBar + 1 : -1)));
            var phraseNames = Sections.Select(s => s.Name).ToList();
            var notes = Notes.Where(p => p.Chord < 0).OrderBy(p => p.Time).ThenBy(p => p.Note.String)
                .Select(p => NoteAttributes(new XElement("note"), p.Note, p.Listen, p.Time));
            var chords = Chords.Select((c, i) => new XElement("chord", A("time", c.Time), A("chordId", Array.IndexOf(Shapes, c.Shape)), A("strum", 1),
                A("palmMute", c.Source.PalmMute), A("fretHandMute", c.Source.Mute), A("accent", c.Source.Accent), A("ignore", c.Listen),
                Notes.Where(p => p.Chord == i).Select(p => NoteAttributes(new XElement("chordNote"), p.Note, p.Listen, p.Time))));
            var root = new XElement("song",
                new XElement("title", "Fretbuzz Technique Tour"),
                new XElement("arrangement", "Lead"),
                new XElement("artistName", "Fretbuzz"),
                new XElement("albumName", "Lessons"),
                new XElement("albumYear", "2026"),
                new XElement("songLength", F(Length)),
                new XElement("averageTempo", F(Bpm)),
                new XElement("tuning", Enumerable.Range(0, 6).Select(s => A($"string{s}", 0))),
                new XElement("capo", "0"),
                new XElement("centOffset", "0"),
                new XElement("arrangementProperties", A("pathLead", 1), A("represent", 1)),
                new XElement("ebeats", A("count", beats.Count), beats),
                new XElement("phrases", phraseNames.Select(n => new XElement("phrase", new XAttribute("name", n), A("maxDifficulty", 0), A("ignore", 0), A("solo", 0)))),
                new XElement("phraseIterations", Sections.Select((s, i) => new XElement("phraseIteration", A("time", s.Time), A("phraseId", i)))),
                new XElement("chordTemplates", Shapes.Select(name =>
                {
                    var (frets, fingers) = Fretbuzz.TechniqueTour.Lessons.Chords[name];
                    var e = new XElement("chordTemplate", new XAttribute("chordName", name), new XAttribute("displayName", name));
                    for (var s = 0; s < 6; s++) e.Add(A($"fret{s}", frets[s]), A($"finger{s}", fingers[s]));
                    return e;
                })),
                new XElement("sections", Sections.Select((s, i) => new XElement("section", new XAttribute("name", s.Name), A("number", i + 1), A("startTime", s.Time)))),
                new XElement("levels", new XElement("level", A("difficulty", 0),
                    new XElement("notes", notes),
                    new XElement("chords", chords),
                    new XElement("anchors", Anchors.Select(a => new XElement("anchor", A("time", a.Time), A("fret", a.Fret), A("width", a.Width)))),
                    new XElement("handShapes", Chords.Select(c => new XElement("handShape", A("chordId", Array.IndexOf(Shapes, c.Shape)),
                        A("startTime", c.Time), A("endTime", c.Time + Math.Max(c.Sustain, Beat * 0.5))))))));
            return new XDocument(new XDeclaration("1.0", "utf-8", null), root);
        }

        public string Readme()
        {
            var lines = new List<string>
            {
                "# Fretbuzz Technique Tour",
                "",
                $"Generated by `tools/Fretbuzz.TechniqueTour` ({F(Bpm)} bpm, standard tuning). Open it from the Songs tab like any song.",
                "",
                "Every lesson goes: **get ready** (2 bars of clicks to read what's coming), **listen** (the notes are played for you and",
                "shown, but not scored), **your turn next** (1 bar to get your hands ready) and **your turn** (the same notes with clicks",
                "only, scored). With \"record take\" on, a run through the tour is a good take for tuning detection.",
                "",
            };
            foreach (var (lesson, i) in Lessons.Select((l, i) => (l, i)))
            {
                var start = Sections.First(s => s.Name.StartsWith(lesson.Name + ":", StringComparison.Ordinal)).Time;
                lines.Add($"## {i + 1}. {lesson.Name} ({(int)start / 60}:{start % 60:00})");
                lines.Add("");
                lines.Add($"- **What it looks like:** {lesson.HowItLooks}");
                lines.Add($"- **How to play it:** {lesson.HowToPlay}");
                lines.Add("");
            }
            return string.Join('\n', lines);
        }
    }

    static class Wav
    {
        public static void WriteMono16(string path, float[] samples, int rate)
        {
            using var w = new BinaryWriter(File.Create(path));
            w.Write("RIFF"u8);
            w.Write(36 + samples.Length * 2);
            w.Write("WAVEfmt "u8);
            w.Write(16);
            w.Write((short)1);
            w.Write((short)1);
            w.Write(rate);
            w.Write(rate * 2);
            w.Write((short)2);
            w.Write((short)16);
            w.Write("data"u8);
            w.Write(samples.Length * 2);
            foreach (var s in samples) w.Write((short)Math.Round(Math.Clamp(s, -1, 1) * 32767));
        }
    }
}
