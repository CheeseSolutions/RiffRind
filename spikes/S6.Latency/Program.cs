using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using S6.Latency;

// S6: latency measurement without a loopback cable.
//   report    software-reported latency of the PipeWire graph (method b)
//   analyze   acoustic differential: pluck vs. amplified sound in one mic recording (method a)
//   synth     write a synthetic test recording
//   selftest  check the analyzer against synthetic recordings with known gaps

var cmd = args.FirstOrDefault() ?? "help";
string? Opt(string name) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }

switch (cmd)
{
    case "report": return Report(Opt("--in") ?? "ATR2100x", Opt("--out") ?? "ATR2100x", Opt("--quantum"));
    case "analyze": return Analyze(args[1], double.Parse(Opt("--distance-m") ?? "0"), double.Parse(Opt("--max-ms") ?? "80"));
    case "synth":
        {
            var gap = double.Parse(Opt("--gap-ms") ?? "7.5");
            Wav.WriteMonoFloat(args[1], Differential.Synthesize(48000, gap, 20), 48000);
            Console.WriteLine($"wrote {args[1]} with gap {gap} ms");
            return 0;
        }
    case "selftest": return SelfTest();
    default:
        Console.WriteLine("""
            S6.Latency report  [--in SUBSTR] [--out SUBSTR] [--quantum N]
            S6.Latency analyze <recording.wav> [--distance-m D] [--max-ms 80]
            S6.Latency synth   <out.wav> [--gap-ms 7.5]
            S6.Latency selftest
            """);
        return 0;
}

static int Analyze(string path, double distanceM, double maxMs)
{
    var (x, rate) = Wav.ReadMono(path);
    var events = Differential.Analyze(x, rate, maxGapMs: maxMs);
    Console.WriteLine($"{path}: {x.Length / (double)rate:0.0} s @ {rate} Hz, {events.Count} pluck/amp pairs");
    Console.WriteLine("   time s   gap ms   pluck dB   amp dB");
    foreach (var e in events) Console.WriteLine($"  {e.TimeS,7:0.000}  {e.GapMs,7:0.00}   {e.PluckDb,7:0.0}  {e.AmpDb,7:0.0}");
    if (events.Count == 0) return 1;
    var gaps = events.Select(e => e.GapMs).Order().ToArray();
    var median = gaps[gaps.Length / 2];
    var air = distanceM * 1000 / 343.0;
    Console.WriteLine($"median gap {median:0.00} ms (p10 {gaps[gaps.Length / 10]:0.00}, p90 {gaps[gaps.Length * 9 / 10]:0.00}); " +
                      $"minus {air:0.00} ms air time for {distanceM} m → guitar→speaker latency ≈ {median - air:0.00} ms");
    return 0;
}

static int SelfTest()
{
    var ok = true;
    foreach (var gap in new[] { 3.0, 5.33, 7.5, 12.0, 25.0, 45.0 })
    {
        var x = Differential.Synthesize(48000, gap, 30, seed: (int)(gap * 100));
        var ev = Differential.Analyze(x, 48000);
        var med = ev.Count == 0 ? double.NaN : ev.Select(e => e.GapMs).Order().ElementAt(ev.Count / 2);
        var pass = ev.Count >= 27 && Math.Abs(med - gap) < 0.3;
        ok &= pass;
        Console.WriteLine($"gap {gap,6:0.00} ms → detected {ev.Count,2}/30, median {med:0.00} ms {(pass ? "ok" : "FAIL")}");
    }
    return ok ? 0 : 1;
}

static int Report(string inSub, string outSub, string? quantumOverride)
{
    var meta = Run("pw-metadata", "-n settings 0");
    int Meta(string key, int dflt)
    {
        var m = Regex.Match(meta, $"key:'{Regex.Escape(key)}' value:'(\\d+)'");
        return m.Success ? int.Parse(m.Groups[1].Value) : dflt;
    }
    var rate = Meta("clock.rate", 48000);
    var force = Meta("clock.force-quantum", 0);
    Console.WriteLine($"graph: rate {rate}, default quantum {Meta("clock.quantum", 1024)}, min {Meta("clock.min-quantum", 32)}, forced {force}");

    using var dump = JsonDocument.Parse(Run("pw-dump", ""));
    double totalFrames = 0;
    int? q = quantumOverride is null ? null : int.Parse(quantumOverride);
    foreach (var (sub, mediaClass, dir) in new[] { (inSub, "Audio/Source", "Output"), (outSub, "Audio/Sink", "Input") })
    {
        var node = dump.RootElement.EnumerateArray().FirstOrDefault(o =>
            o.GetProperty("type").GetString() == "PipeWire:Interface:Node" &&
            o.GetProperty("info").GetProperty("props") is var p &&
            p.TryGetProperty("media.class", out var mc) && mc.GetString() == mediaClass &&
            (p.TryGetProperty("node.description", out var d) && d.GetString()!.Contains(sub) ||
             p.TryGetProperty("node.name", out var n) && n.GetString()!.Contains(sub)));
        if (node.ValueKind == JsonValueKind.Undefined) { Console.WriteLine($"no {mediaClass} matching '{sub}'"); continue; }
        var props = node.GetProperty("info").GetProperty("props");
        var name = props.GetProperty("node.name").GetString();
        var headroom = props.TryGetProperty("api.alsa.headroom", out var h) ? h.ToString() : "?";
        var period = props.TryGetProperty("api.alsa.period-size", out var ps) ? ps.ToString() : "?";
        // The node's Latency param for the direction data leaves the device toward the graph (capture) or arrives (playback).
        var lat = node.GetProperty("info").GetProperty("params").GetProperty("Latency").EnumerateArray()
            .First(l => l.GetProperty("direction").GetString() == dir);
        var minQ = lat.GetProperty("minQuantum").GetDouble();
        var minRate = lat.GetProperty("minRate").GetInt32();
        var minNs = lat.GetProperty("minNs").GetInt64();
        // Quantum the graph is running at for this device right now (from the driver's clock), unless overridden.
        var quantum = q ?? CurrentQuantum(dump, node);
        var frames = minQ * quantum + minRate + minNs * rate / 1e9;
        totalFrames += frames;
        Console.WriteLine($"{mediaClass}: {name}\n  ALSA period {period}, headroom {headroom}; Latency param: {minQ} quantum + {minRate} frames + {minNs} ns; " +
                          $"at quantum {quantum}: {frames:0} frames = {frames * 1000 / rate:0.00} ms");
    }
    Console.WriteLine($"software round trip (capture + playback, excl. converter/USB transfer): {totalFrames:0} frames = {totalFrames * 1000 / rate:0.00} ms");
    return 0;
}

static int CurrentQuantum(JsonDocument dump, JsonElement node)
{
    // Prefer the driver's live "clock.quantum" (only present while running); fall back to pw-top style guess.
    var props = node.GetProperty("info").GetProperty("props");
    if (props.TryGetProperty("clock.quantum", out var cq) && cq.TryGetInt32(out var v)) return v;
    var top = Run("pw-top", "-b -n 2");
    var name = props.GetProperty("node.name").GetString()!;
    // Use the last snapshot. Followers are printed as "+ name" under their driver and show quantum 0;
    // the graph quantum is on the driver's line.
    var lines = top.Split('\n');
    var lastHeader = Array.FindLastIndex(lines, l => l.TrimStart().StartsWith("S ") && l.Contains("QUANT"));
    var driverQuantum = 0;
    foreach (var l in lines.Skip(lastHeader + 1))
    {
        var cols = l.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (cols.Length < 3 || !int.TryParse(cols[2], out var quant)) continue;
        if (!l.Contains(" + ")) driverQuantum = quant; // a driver line
        if (l.Contains(name) && driverQuantum > 0) return driverQuantum;
    }
    return 1024;
}

static string Run(string file, string args)
{
    using var p = Process.Start(new ProcessStartInfo(file, args) { RedirectStandardOutput = true, RedirectStandardError = true })!;
    var s = p.StandardOutput.ReadToEnd();
    p.WaitForExit();
    return s;
}
