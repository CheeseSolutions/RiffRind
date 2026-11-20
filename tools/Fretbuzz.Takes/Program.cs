// Replays takes recorded in the Play tab ("record take") through note detection, as if played live, and reports
// per technique: how many played notes each strictness accepts, and how many wrong pitches it rejects (the expected
// pitch moved ±1/±2 semitones, a bend checked unbent, a slide checked at its start fret).
// The positives assume the take was played as charted; the misses are listed so you can check them by ear.
// usage: dotnet run -c Release --project tools/Fretbuzz.Takes -- [takes folder or .json] [--misses] [--false] [--omitted]
using Fretbuzz.Analysis.Detection;
using Fretbuzz.Formats.GuitarPro;
using Fretbuzz.Formats.Rb3;
using Fretbuzz.Formats.Rocksmith;
using Fretbuzz.Formats.Wav;
using Fretbuzz.Game;
using Fretbuzz.Game.Takes;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;

var target = args.FirstOrDefault(a => !a.StartsWith("--")) ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "Fretbuzz", "Takes");
var showMisses = args.Contains("--misses");
var showFalse = args.Contains("--false");   // wrong pitches that were accepted
// The takes skipped the techniques on purpose (no bends or slides, notes muted early): their holds should fail.
var omitted = args.Contains("--omitted");
var files = File.Exists(target) ? [target] : Directory.GetFiles(target, "*.json").Order().ToArray();
if (files.Length == 0) { Console.WriteLine($"No takes in {target}"); return; }
var keys = RocksmithKeys.Load(RocksmithKeys.DefaultPath, out var keysError);
ISongFormat[] formats = [new RocksmithPsarcFormat(() => (keys, keysError)), new RocksmithXmlFormat(), new GuitarProFormat(), new Rb3Format()];

// --open-strings: what the open string detector (guitar navigation, ADR 0013) makes of the takes: how many charted
// single open-string notes it names, and how often other playing presses a "button".
if (args.Contains("--open-strings"))
{
    foreach (var file in files)
        if (Take.Load(file, formats) is { } t) OpenStrings(t, Path.GetFileName(file), args.Contains("--list"));
    return;
}

var all = new Dictionary<Strictness, List<Check>>();
foreach (var s in Enum.GetValues<Strictness>()) all[s] = [];
foreach (var file in files)
{
    var take = Take.Load(file, formats);
    if (take is null) continue;
    Console.WriteLine($"{Path.GetFileName(file)}: {take.Title} / {take.Track.Name}, {take.Audio.Length / (double)take.Rate:0} s, charted {take.From:0.0}-{take.To:0.0} s");
    foreach (var s in Enum.GetValues<Strictness>())
    {
        var checks = Replay(take, s, omitted);
        all[s].AddRange(checks);
        if (showFalse && s == Strictness.Lenient)
            foreach (var c in checks.Where(c => !c.Positive && c.Hit).Take(60))
                Console.WriteLine($"    accepted wrong {(int)c.Time / 60}:{c.Time % 60:00.00} {c.Category,-12} {c.Negative} {c.What} {c.Midi:0.0}  {c.Features}");
        if (showMisses && s == Strictness.Normal)
            foreach (var c in checks.Where(c => c.Positive && !c.Hit).Take(60))
                Console.WriteLine($"    missed {(int)c.Time / 60}:{c.Time % 60:00.00} {c.Category,-12} {c.What}  {c.Features}");
    }
}

// --levels: how loud played notes are over the noise floor and how many had their own detected onset (what the
// practice mode's "wait for the right note" asks of the note that releases the song).
if (args.Contains("--levels"))
{
    var played = all[Strictness.Lenient].Where(c => c.Positive && !c.Category.StartsWith("hold") && double.IsFinite(c.Level)).ToArray();
    foreach (var category in played.Select(c => c.Category).Distinct().Order())
    {
        var levels = played.Where(c => c.Category == category).Select(c => c.Level).Order().ToArray();
        double P(double q) => levels[(int)Math.Clamp(q * (levels.Length - 1), 0, levels.Length - 1)];
        var onsets = played.Count(c => c.Category == category && Math.Abs(c.Onset) <= 0.1);
        Console.WriteLine($"  {category,-12} {levels.Length,5} notes, dB over noise: 1 % {P(0.01):0.0}  5 % {P(0.05):0.0}  10 % {P(0.1):0.0}  50 % {P(0.5):0.0} | own onset within 100 ms {Percent(onsets, levels.Length)}");
    }
}

foreach (var (s, checks) in all)
{
    Console.WriteLine($"\n== {s}");
    foreach (var category in checks.Select(c => c.Category).Distinct().Order())
    {
        var c = checks.Where(x => x.Category == category).ToArray();
        var pos = c.Where(x => x.Positive).ToArray();
        var line = $"  {category,-14} played {pos.Length,5}: accepted {Percent(pos.Count(x => x.Hit), pos.Length)}";
        foreach (var neg in c.Where(x => !x.Positive).GroupBy(x => x.Negative).OrderBy(g => g.Key))
            line += $" | rejects {neg.Key} {Percent(neg.Count(x => !x.Hit), neg.Count())} of {neg.Count()}";
        Console.WriteLine(line);
    }
}

static string Percent(int n, int of) => of == 0 ? "  -  " : $"{100.0 * n / of,5:0.0} %";

static List<Check> Replay(Take take, Strictness strictness, bool omitted)
{
    var chart = take.Chart;
    var rate = take.Rate;
    var verifier = new NoteVerifier(rate, historySeconds: 8) { Preset = DetectionPreset.Of(strictness), KnownNoiseFloor = take.NoiseRms };
    var meaning = new Dictionary<long, Check>();
    var holdMeaning = new Dictionary<long, Check>();
    long id = 0;
    var cents = chart.Track.CentOffset + take.TuningOffset;
    bool Inside(double t) => t >= take.From + 0.2 && t <= take.To;

    for (var g = 0; g < chart.Groups.Length; g++)
    {
        var group = chart.Groups[g];
        if (!Inside(group.Time)) continue;
        var start = take.SampleAt(group.Time);
        var next = g + 1 < chart.Groups.Length ? take.SampleAt(chart.Groups[g + 1].Time) : long.MaxValue;
        var size = group.Unpitched ? "dead notes" : group.Midis.Length switch { 1 => "single", 2 => "dyad", _ => "chord" };
        var harmonic = Enumerable.Range(group.First, group.Count).Any(i => chart.GroupOfNote[i] == g && chart.Notes[i].Has(Technique.Harmonic));
        var category = harmonic ? "harmonic" : size;
        verifier.Expect(new ExpectedGroup(g, start, start, next, group.Midis, cents, group.Unpitched ? GroupKind.Onset : GroupKind.Pitch));
        foreach (var m in group.Midis) meaning[Key(g, m)] = new Check(group.Time, category, true, "", $"{Fretbuzz.Music.Notes.Name(m)}");
        if (group.Unpitched) { meaning[Key(g, -1)] = new Check(group.Time, category, true, "", "dead"); continue; }
        // Wrong pitches: one note of the group moved. Ids above the real groups'.
        foreach (var m in group.Midis)
            foreach (var d in new[] { -2, -1, 1, 2 })
            {
                if (group.Midis.Contains(m + d)) continue;
                var gid = 1_000_000 + id++;
                verifier.Expect(new ExpectedGroup(gid, start, start, next, [.. group.Midis.Select(x => x == m ? x + d : x)], cents));
                meaning[Key(gid, m + d)] = new Check(group.Time, category, false, Math.Abs(d) == 1 ? "±1" : "±2", "");
            }
    }

    for (var h = 0; h < chart.Holds.Length; h++)
    {
        var hold = chart.Holds[h];
        if (!Inside(hold.Time)) continue;
        var at = take.SampleAt(hold.Time);
        var note = chart.Notes[hold.Note];
        var category = $"hold {hold.Kind.ToString().ToLowerInvariant()}";
        var what = $"string {note.String} fret {note.Fret}";
        void Add(double midi, bool positive, string negative)
        {
            var hid = id++;
            verifier.Expect(new ExpectedHold(hid, hold.Group, at, midi, hold.Others, cents));
            holdMeaning[hid] = new Check(hold.Time, category, positive, negative, what) { Midi = midi };
        }
        if (omitted && hold.Kind != HoldKind.Tie) { Add(hold.Midi, false, "omitted"); continue; }
        Add(hold.Midi, true, "");
        foreach (var d in new[] { -2, -1, 1, 2 })
            if (!hold.Others.Contains((int)Math.Round(hold.Midi + d))) Add(hold.Midi + d, false, Math.Abs(d) == 1 ? "±1" : "±2");
        var played = chart.Track.Pitch(note);
        if (hold.Kind is HoldKind.Bend or HoldKind.Slide && Math.Abs(played - hold.Midi) >= 0.75)
            Add(played, false, hold.Kind == HoldKind.Bend ? "unbent" : "not slid");
    }

    var verdicts = new List<Verdict>();
    var audio = take.Audio;
    for (var i = 0; i < audio.Length; i += 512) verifier.Push(audio.AsSpan(i, Math.Min(512, audio.Length - i)), verdicts);
    verifier.Push(new float[rate], verdicts);
    var checks = new List<Check>();
    foreach (var v in verdicts)
    {
        var found = v.Kind == VerdictKind.Hold ? holdMeaning.TryGetValue(v.GroupId, out var c) : meaning.TryGetValue(Key(v.GroupId, v.Midi), out c);
        if (found) checks.Add(c! with { Hit = v.Hit, Features = v.Features.ToString(), Level = v.Features.Level, Onset = v.Features.Onset, Strike = v.Features.Strike });
    }
    return checks;
}

static void OpenStrings(Take take, string name, bool list)
{
    var chart = take.Chart;
    var tuning = chart.Track.Tuning;
    var detector = new OpenStringDetector(take.Rate, tuning) { Cents = chart.Track.CentOffset + take.TuningOffset };
    var readings = new List<OpenStringReading>();
    var plucked = new List<int>();
    for (var i = 0; i < take.Audio.Length; i += 512)
    {
        var before = detector.Last;
        detector.Process(take.Audio.AsSpan(i, Math.Min(512, take.Audio.Length - i)), plucked);
        if (detector.Last != before) readings.Add(detector.Last);
    }
    // What the chart has at each onset: a single open string, a single fretted note at an open string's pitch
    // (can't be told apart), or something else.
    int openHit = 0, openMissed = 0, openWrong = 0, samePitch = 0, samePitchPressed = 0, other = 0, otherPressed = 0;
    foreach (var r in readings)
    {
        var expected = -1;
        var kind = "other";
        var what = "";
        var nearest = double.MaxValue;
        foreach (var group in chart.Groups)
        {
            var d = (r.Sample - take.SampleAt(group.Time)) * 1000.0 / take.Rate;
            if (Math.Abs(d) >= Math.Abs(nearest)) continue;
            nearest = d;
            var n = chart.Notes[group.First];
            what = $"{group.Midis.Length} note(s), string {n.String} fret {n.Fret} {n.Techniques}";
        }
        for (var g = 0; g < chart.Groups.Length; g++)
        {
            var group = chart.Groups[g];
            if (Math.Abs(take.SampleAt(group.Time) - r.Sample) > 0.1 * take.Rate) continue;
            if (group.Unpitched || group.Midis.Length != 1) { kind = "other"; break; }
            var note = chart.Notes[group.First];
            var open = Array.IndexOf(tuning, group.Midis[0]);
            kind = note.Fret == 0 && !note.Has(Technique.Harmonic) ? "open" : open >= 0 ? "same pitch" : "other";
            expected = kind == "other" ? -1 : kind == "open" ? note.String : open;
            break;
        }
        var time = (r.Sample - take.Anchors[0].Sample) / (double)take.Rate + take.Anchors[0].Chart;
        var line = $"    {(int)time / 60}:{time % 60:00.00} {kind,-10} expected {expected,2} heard {r.String,2}  salience {r.Salience:0.00} rise {r.Rise:0.00} odd {r.Odd:0.00} margin {r.Margin:0.00}  | {nearest:+0;-0} ms from: {what}";
        switch (kind)
        {
            case "open":
                if (r.String == expected) openHit++; else if (r.String < 0) openMissed++; else openWrong++;
                if (list) Console.WriteLine(line);
                break;
            case "same pitch":
                samePitch++;
                if (r.String >= 0) samePitchPressed++;
                break;
            default:
                other++;
                if (r.String >= 0) { otherPressed++; if (list) Console.WriteLine(line); }
                break;
        }
    }
    var minutes = take.Audio.Length / (double)take.Rate / 60;
    Console.WriteLine($"{name}: {minutes:0.0} min, {readings.Count} onsets");
    Console.WriteLine($"  open strings charted alone: {openHit + openMissed + openWrong}: named {openHit}, not heard {openMissed}, wrong string {openWrong}");
    Console.WriteLine($"  fretted at an open string's pitch: {samePitch}: pressed {samePitchPressed} (can't be told apart)");
    Console.WriteLine($"  everything else: {other} onsets: pressed {otherPressed} ({otherPressed / minutes:0.0} per minute)");
}

static long Key(long group, int midi) => group * 256 + midi + 1;

sealed record Check(double Time, string Category, bool Positive, string Negative, string What)
{
    public double Midi { get; init; }
    public bool Hit { get; init; }
    public string Features { get; init; } = "";
    public double Level { get; init; }
    public double Onset { get; init; } = double.MaxValue;
    public double Strike { get; init; }
}

sealed class Take
{
    public required string Title { get; init; }
    public required Track Track { get; init; }
    public required ChartData Chart { get; init; }
    public required float[] Audio { get; init; }
    public required int Rate { get; init; }
    public required (double Chart, long Sample)[] Anchors { get; init; }
    public double TuningOffset { get; init; }
    public double NoiseRms { get; init; }
    public double From => Anchors[0].Chart;
    public double To => Anchors[^1].Chart + 1;

    /// <summary>The WAV sample where chart time <paramref name="t"/> was played: from the last anchor at or before it.</summary>
    public long SampleAt(double t)
    {
        var a = Anchors[0];
        foreach (var x in Anchors)
            if (x.Chart <= t) a = x;
        return a.Sample + (long)Math.Round((t - a.Chart) * Rate);
    }

    public static Take? Load(string json, IReadOnlyList<ISongFormat> formats)
    {
        var sidecar = TakeSidecar.Read(json);
        if (sidecar.Anchors.Count == 0) { Console.WriteLine($"{Path.GetFileName(json)}: no alignment (the song never played while recording)"); return null; }
        Song song;
        try
        {
            var songs = formats.Import(sidecar.SongPath, []);
            song = sidecar.SongIndex < songs.Count ? songs[sidecar.SongIndex] : throw new InvalidDataException("the song file changed");
        }
        catch (Exception e) { Console.WriteLine($"{Path.GetFileName(json)}: can't open {sidecar.SongPath}: {e.Message}"); return null; }
        var track = song.Tracks.FirstOrDefault(t => t.Name == sidecar.Track) ?? song.Tracks[0];
        var samples = new List<float>();
        using (var reader = new WavReader(File.OpenRead(Path.ChangeExtension(json, ".wav"))))
        {
            var buffer = new float[8192 * reader.Channels];
            int n;
            while ((n = reader.Read(buffer)) > 0)
                for (var i = 0; i < n; i++) samples.Add(buffer[i * reader.Channels]);
        }
        return new Take
        {
            Title = sidecar.Title,
            Track = track,
            Chart = new ChartData(song, track),
            Audio = [.. samples],
            Rate = sidecar.SampleRate,
            Anchors = [.. sidecar.Anchors],
            TuningOffset = sidecar.TuningOffsetCents,
            NoiseRms = sidecar.NoiseRms,
        };
    }
}
