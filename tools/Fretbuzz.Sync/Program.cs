// Measures the automatic sync of a chart to a recording (AudioAligner).
// usage: dotnet run -c Release --project tools/Fretbuzz.Sync -- <chart file> [audio file] [--flatten] [--shift <s>] [--stretch <factor>] [--points]
//   Without an audio file the chart's own audio is used, and the chart's times are the truth to measure against.
//   --flatten: first put the chart on a constant tempo (what a Guitar Pro tab of the song would be): the aligner has
//              to find the recording's real beats again.
//   --shift / --stretch: move and stretch the chart first (the recording starts later, plays faster).
//   --seek-check <audio file>: decodes the file straight through and after seeks, and compares.
//   --export-xml <folder>: writes the chart (after --flatten, --shift, --stretch) as Rocksmith XML files without
//              audio and stops: a song to try "Add music" on in the app.
using System.Diagnostics;
using System.Globalization;
using Fretbuzz.Formats.GuitarPro;
using Fretbuzz.Formats.Rb3;
using Fretbuzz.Formats.Rocksmith;
using Fretbuzz.Game.Playback;
using Fretbuzz.Game.Sync;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;
using Fretbuzz.Songs.Sync;

var files = args.Where((a, i) => !a.StartsWith("--") && (i == 0 || args[i - 1] is not ("--shift" or "--stretch" or "--export-xml"))).ToArray();
if (files.Length == 0) { Console.WriteLine("usage: Fretbuzz.Sync <chart file> [audio file] [--flatten] [--shift <s>] [--stretch <factor>] [--points]"); return; }
double Number(string name, double fallback)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? double.Parse(args[i + 1], CultureInfo.InvariantCulture) : fallback;
}

if (args.Contains("--seek-check"))
{
    SeekCheck(files[0]);
    return;
}

var keys = RocksmithKeys.Load(RocksmithKeys.DefaultPath, out var keysError);
ISongFormat[] formats = [new RocksmithPsarcFormat(() => (keys, keysError)), new RocksmithXmlFormat(), new GuitarProFormat(), new Rb3Format()];
var song = formats.Import(files[0], [])[0];
Console.WriteLine($"{song.Info.Artist} – {song.Info.Title}: {song.Length:0.0} s, {song.Tracks.Count} parts, {song.Tracks.Sum(t => t.Notes.Count)} notes");

var watch = Stopwatch.StartNew();
using var reader = files.Length > 1 ? SongAudioDecoder.Open(files[1]) : SongAudioDecoder.Open(song.Audio ?? throw new InvalidOperationException("the chart has no audio: name a file"));
var (mono, rate) = SongAudioDecoder.ReadMono(reader);
Console.WriteLine($"audio: {mono.Length / (double)rate:0.0} s at {rate} Hz, decoded in {watch.Elapsed.TotalSeconds:0.0} s");

// The chart as the aligner gets it, and the map back to the truth (the chart's own times) when there is one.
var truth = files.Length == 1;
var changes = new List<SyncPoint>(); // true time → the time given to the aligner
if (args.Contains("--flatten"))
{
    var beat = (song.Beats[^1].Time - song.Beats[0].Time) / (song.Beats.Count - 1);
    changes = [.. song.Beats.Select((b, i) => new SyncPoint(b.Time, song.Beats[0].Time + i * beat))];
    Console.WriteLine($"flattened to {60 / beat:0.0} BPM (the recording's beats run {60 / song.Beats.Zip(song.Beats.Skip(1), (a, b) => b.Time - a.Time).Max():0.0}–{60 / song.Beats.Zip(song.Beats.Skip(1), (a, b) => b.Time - a.Time).Min():0.0})");
}
double shift = Number("--shift", 0), stretch = Number("--stretch", 1);
if (changes.Count == 0) changes = [new SyncPoint(0, 0), new SyncPoint(100, 100)];
var distort = new SyncMap(changes.Select(p => new SyncPoint(p.Chart, p.Audio * stretch + shift)));
var given = SongRetimer.Retime(song, distort);

if (Array.IndexOf(args, "--export-xml") is >= 0 and var export && export + 1 < args.Length)
{
    ExportXml(given, args[export + 1]);
    return;
}

watch.Restart();
var features = AudioFeatures.Compute(mono, rate);
var featureTime = watch.Elapsed.TotalSeconds;
watch.Restart();
var result = AudioAligner.Align(given, features);
Console.WriteLine($"features {featureTime:0.0} s, aligned in {watch.Elapsed.TotalSeconds:0.0} s: {result.Map.Points.Count} sync points, fit {result.Fit:0.00}, contrast {result.Contrast:0.00}{(result.Found ? "" : " (not sure)")}, recording {result.Semitones:+0;-0;0} semitones");
if (args.Contains("--points"))
    foreach (var p in result.Map.Points) Console.WriteLine($"  chart {p.Chart,8:0.000} → audio {p.Audio,8:0.000}  ({p.Audio - p.Chart:+0.000;-0.000})");

if (truth)
{
    // Every note: where the map puts it, against where the recording has it.
    var errors = new List<double>();
    foreach (var track in song.Tracks)
        foreach (var n in track.Notes) errors.Add(result.Map.Map(distort.Map(n.Time)) - n.Time);
    errors.Sort();
    var abs = errors.Select(Math.Abs).Order().ToList();
    double P(List<double> v, double p) => v[(int)Math.Min(v.Count - 1, p * v.Count)];
    Console.WriteLine($"error over {errors.Count} notes: median {P(errors, 0.5) * 1000:+0;-0} ms, |error| median {P(abs, 0.5) * 1000:0} ms, 90 % {P(abs, 0.9) * 1000:0} ms, 99 % {P(abs, 0.99) * 1000:0} ms, worst {abs[^1] * 1000:0} ms");
    // Where it is off, by half minutes.
    var line = "";
    for (var t = 0.0; t < song.Length; t += 30)
    {
        var part = song.Tracks.SelectMany(tr => tr.Notes).Where(n => n.Time >= t && n.Time < t + 30).Select(n => result.Map.Map(distort.Map(n.Time)) - n.Time).Order().ToList();
        line += part.Count == 0 ? "   –  " : $"{part[part.Count / 2] * 1000,5:+0;-0} ";
    }
    Console.WriteLine($"median error per 30 s (ms): {line}");
}

// The notes and beats only (chord notes as single notes): enough to play and to sync.
static void ExportXml(Song song, string folder)
{
    Directory.CreateDirectory(folder);
    static string F(double v) => v.ToString("0.000", CultureInfo.InvariantCulture);
    static System.Xml.Linq.XAttribute A(string name, object value) => new(name, value is double d ? F(d) : value);
    foreach (var track in song.Tracks)
    {
        var standard = track.Instrument == Fretbuzz.Music.Instrument.Bass ? new[] { 28, 33, 38, 43 } : [40, 45, 50, 55, 59, 64];
        var root = new System.Xml.Linq.XElement("song",
            new System.Xml.Linq.XElement("title", song.Info.Title + " (tab)"),
            new System.Xml.Linq.XElement("arrangement", track.Role == TrackRole.Bass ? "Bass" : track.Role == TrackRole.Rhythm ? "Rhythm" : "Lead"),
            new System.Xml.Linq.XElement("artistName", song.Info.Artist),
            new System.Xml.Linq.XElement("albumName", song.Info.Album),
            new System.Xml.Linq.XElement("albumYear", song.Info.Year),
            new System.Xml.Linq.XElement("songLength", F(song.Length)),
            new System.Xml.Linq.XElement("tuning", track.Tuning.Select((t, s) => A($"string{s}", s < standard.Length ? t - standard[s] : 0))),
            new System.Xml.Linq.XElement("capo", "0"),
            new System.Xml.Linq.XElement("centOffset", "0"),
            new System.Xml.Linq.XElement("ebeats", A("count", song.Beats.Count), song.Beats.Select(b => new System.Xml.Linq.XElement("ebeat", A("time", b.Time), A("measure", b.Measure)))),
            new System.Xml.Linq.XElement("levels", new System.Xml.Linq.XElement("level", A("difficulty", 0),
                new System.Xml.Linq.XElement("notes", A("count", track.Notes.Count), track.Notes.Select(n =>
                    new System.Xml.Linq.XElement("note", A("time", n.Time), A("string", n.String), A("fret", n.Fret), A("sustain", n.Sustain)))))));
        var name = $"{track.Name.ToLowerInvariant().Replace(' ', '-')}.xml";
        new System.Xml.Linq.XDocument(root).Save(Path.Combine(folder, name));
        Console.WriteLine($"wrote {Path.Combine(folder, name)}: {track.Notes.Count} notes");
    }
}

static void SeekCheck(string path)
{
    using var straight = SongAudioDecoder.Open(path);
    var all = Fretbuzz.Dsp.AudioReaderExtensions.ReadAll(straight);
    var channels = straight.Channels;
    Console.WriteLine($"{Path.GetFileName(path)}: {straight.Frames} frames declared, {all.Length / channels} decoded, {straight.SampleRate} Hz, {channels} ch");
    using var seeking = SongAudioDecoder.Open(path);
    var buffer = new float[4096 * channels];
    foreach (var second in new[] { 100.0, 12.345, 60.0, 0.5, 200.0 })
    {
        var frame = (long)(second * seeking.SampleRate);
        if ((frame + 4096) * channels > all.Length) continue;
        seeking.Position = frame;
        var reported = seeking.Position;
        var got = 0;
        while (got < 4096) { var n = seeking.Read(buffer.AsSpan(got * channels)); if (n == 0) break; got += n; }
        // Where in the straight decode this block really is: the best match within ±3000 frames.
        var bestShift = 0; var bestError = double.MaxValue;
        for (var s = -3000; s <= 3000; s++)
        {
            double e = 0;
            for (var i = 1024; i < 2048; i++) { var d = buffer[i * channels] - all[(frame + s + i) * channels]; e += d * d; }
            if (e < bestError) { bestError = e; bestShift = s; }
        }
        Console.WriteLine($"  seek to {second,7:0.000} s: lands {bestShift} frames off (reports {reported - frame}), residual {Math.Sqrt(bestError / 1024):0.00000}");
    }
}
