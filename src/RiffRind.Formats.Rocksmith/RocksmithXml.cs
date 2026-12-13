using System.Globalization;
using System.Xml.Linq;
using RiffRind.Songs;

namespace RiffRind.Formats.Rocksmith;

/// <summary>
/// Rocksmith 2014 arrangement XML: the unencrypted source format CDLC tools (EOF, DLC Builder, the toolkit) write.
/// Read into the same intermediate as SNG files so both convert the same way. No keys needed.
/// </summary>
public static class RocksmithXml
{
    /// <summary>An arrangement's four tone slots in its XML.</summary>
    private static readonly string[] ToneElements = ["tonea", "toneb", "tonec", "toned"];

    /// <summary>Imports one arrangement file as a song with one track (null for vocals/show lights files).</summary>
    public static Song? Import(string path)
    {
        var doc = XDocument.Load(path);
        if (doc.Root?.Name.LocalName != "song") return null;
        var (sng, info, songInfo) = Read(doc.Root);
        var song = new Song { Info = songInfo with { SourcePath = path } };
        RocksmithConvert.FillGrid(song, sng);
        song.Parts.Add(RocksmithConvert.ToPart(sng, info));
        return song;
    }

    /// <summary>Imports several arrangement files of the same song (a CDLC project folder) as one song.</summary>
    /// <summary>The words of a vocals file: <c>&lt;vocal time length lyric/&gt;</c> elements.</summary>
    public static List<Lyric> ReadLyrics(string path)
    {
        var doc = System.Xml.Linq.XDocument.Load(path);
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        var list = new List<Lyric>();
        foreach (var v in doc.Root?.Elements("vocal") ?? [])
        {
            if ((string?)v.Attribute("time") is not { } time || (string?)v.Attribute("lyric") is not { Length: > 0 } text) continue;
            var length = (string?)v.Attribute("length") is { } l ? double.Parse(l, culture) : 0;
            list.Add(RocksmithVocals.Lyric(double.Parse(time, culture), length, text));
        }
        list.Sort(static (a, b) => a.Time.CompareTo(b.Time));
        return list;
    }

    public static Song? ImportFolder(IEnumerable<string> paths, List<string> warnings)
    {
        Song? song = null;
        foreach (var path in paths.OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            Song? one;
            try { one = Import(path); }
            catch (Exception e) when (e is System.Xml.XmlException or InvalidDataException or FormatException)
            {
                warnings.Add($"{Path.GetFileName(path)}: {e.Message}");
                continue;
            }
            if (one is null) continue;
            if (song is null) song = one;
            else song.Parts.AddRange(one.Parts);
        }
        if (song is not null && song.Audio is null && paths.FirstOrDefault() is { } first)
            song.Audio = FolderAudio(Path.GetDirectoryName(Path.GetFullPath(first))!);
        if (song is not null)
        {
            song.Parts = [.. song.Parts.OrderBy(t => (t.IsAlternate ? 10 : 0) + t.Role switch
                { PartRole.Lead => 0, PartRole.Rhythm => 1, PartRole.Combo => 2, PartRole.Bass => 3, _ => 4 })];
        }

        return song;
    }

    /// <summary>
    /// The audio for an XML chart folder: an .ogg or .wav next to the XML (not a preview), timed to the chart like
    /// Rocksmith's. XML has no audio of its own; DLC Builder folders and generated songs keep it here.
    /// </summary>
    private static SongAudio? FolderAudio(string folder)
    {
        var file = Directory.EnumerateFiles(folder)
            .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".ogg" or ".wav" && !Path.GetFileNameWithoutExtension(f).Contains("preview", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => Path.GetExtension(f).Equals(".ogg", StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
        return file is null ? null : new SongAudio { Format = Path.GetExtension(file).TrimStart('.').ToLowerInvariant(), Name = Path.GetFileName(file), Open = () => File.OpenRead(file) };
    }

    internal static (Sng Sng, RsArrangementInfo Info, SongInfo Song) Read(XElement root)
    {
        var sng = new Sng();
        string Text(string name) => root.Element(name)?.Value.Trim() ?? "";
        var songLength = F(root.Element("songLength")?.Value);

        // Beats: measure on downbeats, -1 elsewhere; SNG keeps the beat number within the bar.
        var beats = new List<SngBeat>();
        short measure = 0, beat = 0;
        foreach (var e in Items(root, "ebeats", "ebeat"))
        {
            var m = I(e, "measure", -1);
            if (m >= 0) { measure = (short)m; beat = 0; }
            else
            {
                beat++;
            }

            beats.Add(new SngBeat((float)F(e, "time"), measure, beat, -1, 0));
        }
        sng.Beats = [.. beats];

        sng.Phrases = [.. Items(root, "phrases", "phrase").Select(e => new SngPhrase(I(e, "solo") != 0, I(e, "ignore") != 0, I(e, "maxDifficulty"), e.Attribute("name")?.Value ?? ""))];
        var iterations = Items(root, "phraseIterations", "phraseIteration").Select(e => (Time: F(e, "time"), Phrase: I(e, "phraseId"))).ToList();
        sng.PhraseIterations = [.. iterations.Select((it, i) => new SngPhraseIteration(it.Phrase, (float)it.Time,
            (float)(i + 1 < iterations.Count ? iterations[i + 1].Time : songLength)))];
        int IterationAt(double time)
        {
            var k = -1;
            for (var i = 0; i < iterations.Count && iterations[i].Time <= time + 1e-4; i++) k = i;
            return k;
        }

        sng.ChordTemplates = [.. Items(root, "chordTemplates", "chordTemplate").Select(e => new SngChordTemplate(
            (e.Attribute("displayName")?.Value ?? "").EndsWith("-arp", StringComparison.Ordinal) ? SngMask.TemplateArpeggio : 0,
            [.. Enumerable.Range(0, 6).Select(s => (sbyte)I(e, $"fret{s}", -1))],
            [.. Enumerable.Range(0, 6).Select(s => (sbyte)I(e, $"finger{s}", -1))],
            e.Attribute("chordName")?.Value ?? ""))];

        var sections = Items(root, "sections", "section").Select(e => (Name: e.Attribute("name")?.Value ?? "", Start: F(e, "startTime"))).ToList();
        sng.Sections = [.. sections.Select((s, i) => new SngSection(s.Name, (float)s.Start, (float)(i + 1 < sections.Count ? sections[i + 1].Start : songLength)))];

        var toneNames = ToneElements.Select(Text).ToArray();
        sng.Tones = [.. Items(root, "tones", "tone").Select(e =>
        {
            var id = I(e, "id", -1);
            if (id < 0) id = Array.IndexOf(toneNames, e.Attribute("name")?.Value ?? "");
            return new SngTone((float)F(e, "time"), id);
        })];

        var chordNotes = new List<SngChordNotes>();
        sng.Levels = [.. Items(root, "levels", "level").Select(level =>
        {
            var notes = new List<SngNote>();
            foreach (var n in Items(level, "notes", "note"))
            {
                var time = F(n, "time");
                var bends = Bends(n);
                notes.Add(new SngNote(NoteMask(n) | SngMask.Single, (float)time, (sbyte)I(n, "string"), (sbyte)I(n, "fret"), -1, -1, -1, IterationAt(time),
                    (sbyte)I(n, "slideTo", -1), (sbyte)I(n, "slideUnpitchTo", -1), (sbyte)I(n, "leftHand", -1), (short)I(n, "vibrato"),
                    (float)F(n, "sustain"), bends.Length > 0 ? bends.Max(b => b.Step) : (float)F(n, "bend"), bends) { Pick = (sbyte)I(n, "pickDirection", -1) });
            }
            foreach (var c in Items(level, "chords", "chord"))
            {
                var time = F(c, "time");
                var mask = SngMask.Chord;
                if (I(c, "strum") != 0 || c.Attribute("strum")?.Value is "up" or "down") mask |= SngMask.Strum;
                if (I(c, "highDensity") != 0) mask |= SngMask.HighDensity;
                if (I(c, "palmMute") != 0) mask |= SngMask.PalmMute;
                if (I(c, "fretHandMute") != 0) mask |= SngMask.FretHandMute;
                if (I(c, "accent") != 0) mask |= SngMask.Accent;
                if (I(c, "linkNext") != 0) mask |= SngMask.Parent;
                if (I(c, "ignore") != 0) mask |= SngMask.Ignore;
                var children = c.Elements("chordNote").ToList();
                var cnIndex = -1;
                var sustain = 0.0;
                if (children.Count > 0)
                {
                    var masks = new uint[6];
                    var bends = Enumerable.Range(0, 6).Select(_ => Array.Empty<SngBendValue>()).ToArray();
                    var slide = Enumerable.Repeat((sbyte)-1, 6).ToArray();
                    var unpitched = Enumerable.Repeat((sbyte)-1, 6).ToArray();
                    foreach (var cn in children)
                    {
                        var s = I(cn, "string");
                        if (s is < 0 or > 5) continue;
                        masks[s] = NoteMask(cn);
                        bends[s] = Bends(cn);
                        slide[s] = (sbyte)I(cn, "slideTo", -1);
                        unpitched[s] = (sbyte)I(cn, "slideUnpitchTo", -1);
                        sustain = Math.Max(sustain, F(cn, "sustain"));
                    }
                    cnIndex = chordNotes.Count;
                    chordNotes.Add(new SngChordNotes(masks, bends, slide, unpitched));
                }
                notes.Add(new SngNote(mask, (float)time, -1, -1, I(c, "chordId"), cnIndex, -1, IterationAt(time), -1, -1, -1, 0, (float)sustain, 0, []));
            }
            notes.Sort((a, b) => a.Time.CompareTo(b.Time));
            var anchors = Items(level, "anchors", "anchor").Select(e => (Time: F(e, "time"), Fret: I(e, "fret"), Width: (int)F(e, "width", 4))).ToList();
            var shapes = Items(level, "handShapes", "handShape").Select(e => new SngFingerprint(I(e, "chordId"), (float)F(e, "startTime"), (float)F(e, "endTime"))).ToList();
            bool IsArp(SngFingerprint f) => f.Chord >= 0 && f.Chord < sng.ChordTemplates.Length && (sng.ChordTemplates[f.Chord].Mask & SngMask.TemplateArpeggio) != 0;
            return new SngLevel(I(level, "difficulty"),
                [.. anchors.Select((a, i) => new SngAnchor((float)a.Time, (float)(i + 1 < anchors.Count ? anchors[i + 1].Time : songLength), (sbyte)a.Fret, a.Width))],
                [.. shapes.Where(f => !IsArp(f))], [.. shapes.Where(IsArp)], [.. notes]);
        })];
        sng.ChordNotes = [.. chordNotes];

        var tuning = root.Element("tuning");
        var offsets = Enumerable.Range(0, 6).Select(i => tuning is null ? 0 : I(tuning, $"string{i}")).ToArray();
        sng.Metadata = new SngMetadata { SongLength = (float)songLength, Tuning = offsets, Capo = (sbyte)Math.Max(0, (int)F(root.Element("capo")?.Value)) };

        var arrangement = Text("arrangement");
        var props = root.Element("arrangementProperties");
        bool Prop(string name) => props is not null && I(props, name) != 0;
        var isBass = Prop("pathBass") || arrangement.Contains("bass", StringComparison.OrdinalIgnoreCase);
        var role = isBass ? PartRole.Bass
            : arrangement.Contains("lead", StringComparison.OrdinalIgnoreCase) || Prop("pathLead") ? PartRole.Lead
            : arrangement.Contains("rhythm", StringComparison.OrdinalIgnoreCase) || Prop("pathRhythm") ? PartRole.Rhythm
            : arrangement.Contains("combo", StringComparison.OrdinalIgnoreCase) ? PartRole.Combo : PartRole.Other;
        var name = arrangement.Length > 0 ? char.ToUpperInvariant(arrangement[0]) + arrangement[1..] : role.ToString();
        var alternate = props is not null && (props.Attribute("represent")?.Value == "0" || Prop("bonusArr"));
        var info = new RsArrangementInfo(name, role, isBass, alternate, offsets, F(root.Element("centOffset")?.Value), sng.Metadata.Capo, toneNames, Text("tonebase"));
        var songInfo = new SongInfo
        {
            Title = Text("title"),
            Artist = Text("artistName"),
            Album = Text("albumName"),
            Year = int.TryParse(Text("albumYear"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var y) ? y : 0,
            Length = songLength,
            Format = "rocksmith-xml",
        };
        return (sng, info, songInfo);
    }

    private static SngBendValue[] Bends(XElement note) =>
        [.. note.Element("bendValues")?.Elements("bendValue").Select(b => new SngBendValue((float)F(b, "time"), (float)F(b, "step"))) ?? []];

    private static uint NoteMask(XElement n)
    {
        uint m = 0;
        // (The toolkit writes slap="-1" and pluck="-1" for "not set".)
        void Flag(string attribute, uint bit) { if (I(n, attribute) > 0) m |= bit; }
        Flag("hammerOn", SngMask.HammerOn);
        Flag("pullOff", SngMask.PullOff);
        Flag("palmMute", SngMask.PalmMute);
        Flag("mute", SngMask.FretHandMute);
        Flag("harmonic", SngMask.Harmonic);
        Flag("harmonicPinch", SngMask.PinchHarmonic);
        Flag("tremolo", SngMask.Tremolo);
        Flag("accent", SngMask.Accent);
        Flag("tap", SngMask.Tap);
        Flag("slap", SngMask.Slap);
        Flag("pluck", SngMask.Pluck);
        Flag("linkNext", SngMask.Parent);
        Flag("ignore", SngMask.Ignore);
        if (I(n, "vibrato") != 0) m |= SngMask.Vibrato;
        if (I(n, "slideTo", -1) >= 0) m |= SngMask.Slide;
        if (I(n, "slideUnpitchTo", -1) >= 0) m |= SngMask.UnpitchedSlide;
        if (F(n, "sustain") > 0) m |= SngMask.Sustain;
        if (F(n, "bend") > 0 || n.Element("bendValues") is not null) m |= SngMask.Bend;
        return m;
    }

    private static IEnumerable<XElement> Items(XElement parent, string list, string item) => parent.Element(list)?.Elements(item) ?? [];

    private static int I(XElement e, string attribute, int fallback = 0)
    {
        var v = e.Attribute(attribute)?.Value;
        if (v is null) return fallback;
        if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i)) return i;
        return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? (int)d : fallback;
    }

    private static double F(XElement e, string attribute, double fallback = 0) => F(e.Attribute(attribute)?.Value, fallback);

    private static double F(string? v, double fallback = 0) =>
        double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : fallback;
}
