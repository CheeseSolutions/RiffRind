using System.Diagnostics;
using S2.Backends;

// S2: compare Linux backends (JACK API on PipeWire, native PipeWire pw_filter, miniaudio) for
// scheduling behaviour, reported latency and, with --loopback, acoustic round-trip latency.

var o = BackendOptions.Parse(args);
if (o.Help) { BackendOptions.PrintHelp(); return 0; }

using IBackend backend = o.Backend switch
{
    "jack" => new JackBackend(),
    "pipewire" or "pw" => new PipeWireBackend(),
    "ma-pulse" => new MiniaudioBackend(0),
    "ma-alsa" => new MiniaudioBackend(1),
    "ma-jack" => new MiniaudioBackend(2),
    _ => throw new ArgumentException($"unknown backend {o.Backend}"),
};

ProbeDsp.Loopback = o.Loopback;
ProbeDsp.Gain = o.Mute ? 0f : 1f;
ProbeDsp.ClickAmplitude = o.ClickAmplitude;
Console.WriteLine($"backend: {backend.Name}; requested {o.Frames} frames{(o.Loopback ? "; LOOPBACK (plays clicks)" : "")}");
if (!backend.Start(o)) return 1;

Thread.Sleep(2000);
ProbeDsp.Recording = true;
var sw = Stopwatch.StartNew();
Console.WriteLine(backend.LatencyReport());
while (sw.Elapsed.TotalSeconds < o.DurationSeconds)
{
    Thread.Sleep(TimeSpan.FromSeconds(Math.Min(5, o.DurationSeconds)));
    Console.WriteLine($"[{sw.Elapsed:mm\\:ss}] frames/cycle={ProbeDsp.LastFrames} cycles={ProbeDsp.Cycles} xruns={ProbeDsp.Xruns} late={ProbeDsp.Late} " +
                      $"end p99.9={ProbeDsp.EndOffset.Percentile(0.999)} max={ProbeDsp.EndOffset.MaxMicros} interval max={ProbeDsp.Interval.MaxMicros}" +
                      (o.Loopback ? $" | loopback n={ProbeDsp.DelayCount} misses={ProbeDsp.Misses} last={LastDelayMs():0.00} ms" : ""));
}
ProbeDsp.Recording = false;

var report = new System.Text.StringBuilder();
report.AppendLine($"## S2 `{o.Backend}` — {DateTime.Now:yyyy-MM-dd HH:mm}");
report.AppendLine();
report.AppendLine($"- Backend: {backend.Name}");
report.AppendLine($"- Requested {o.Frames} frames; observed {ProbeDsp.LastFrames} frames/callback; {sw.Elapsed:mm\\:ss} recorded; cycles {ProbeDsp.Cycles}; xruns {ProbeDsp.Xruns}; late {ProbeDsp.Late}");
report.AppendLine($"- {backend.LatencyReport()}");
report.AppendLine($"- Callback interval µs: p50 {ProbeDsp.Interval.Percentile(0.5)}, p99.9 {ProbeDsp.Interval.Percentile(0.999)}, max {ProbeDsp.Interval.MaxMicros}");
if (ProbeDsp.EndOffset.Count > 0)
    report.AppendLine($"- End offset (cycle start → return) µs: p50 {ProbeDsp.EndOffset.Percentile(0.5)}, p99.9 {ProbeDsp.EndOffset.Percentile(0.999)}, max {ProbeDsp.EndOffset.MaxMicros}");
if (o.Loopback)
{
    var n = Math.Min(ProbeDsp.DelayCount, ProbeDsp.Delays.Length);
    var d = ProbeDsp.Delays.Take(n).Order().ToArray();
    if (d.Length > 0)
    {
        double Ms(long f) => f * 1000.0 / ProbeDsp.SampleRate;
        report.AppendLine($"- **Acoustic loopback round trip** (n={d.Length}, misses={ProbeDsp.Misses}): median {Ms(d[d.Length / 2]):0.00} ms, " +
                          $"p10 {Ms(d[d.Length / 10]):0.00}, p90 {Ms(d[d.Length * 9 / 10]):0.00}, min {Ms(d[0]):0.00}, max {Ms(d[^1]):0.00} " +
                          $"(includes speaker→mic air time ≈ 2.9 ms/m and the mic's own input latency)");
    }
    else report.AppendLine($"- Acoustic loopback: no bursts detected (misses={ProbeDsp.Misses}). Turn the speaker up or move the mic closer.");
}
Console.WriteLine();
Console.WriteLine(report);
var dir = Path.Combine(AppContext.BaseDirectory, "../../../results");
Directory.CreateDirectory(dir);
var file = Path.GetFullPath(Path.Combine(dir, $"{DateTime.Now:yyyyMMdd-HHmmss}-{o.Backend}{(o.Loopback ? "-loopback" : "")}-{o.Frames}.md"));
File.WriteAllText(file, report.ToString());
Console.WriteLine($"written {file}");
return 0;

static double LastDelayMs()
{
    var n = ProbeDsp.DelayCount;
    return n == 0 ? 0 : ProbeDsp.Delays[Math.Min(n, ProbeDsp.Delays.Length) - 1] * 1000.0 / ProbeDsp.SampleRate;
}

internal interface IBackend : IDisposable
{
    string Name { get; }
    bool Start(BackendOptions o);
    string LatencyReport();
}

internal sealed class BackendOptions
{
    public string Backend = "jack";
    public int Frames = 128;
    public int Periods = 2;
    public double DurationSeconds = 30;
    public bool Loopback;
    public bool Mute;
    public float ClickAmplitude = 0.3f;
    public string InPattern = "ATR2100x.*capture_FL";
    public string OutPattern = "ATR2100x.*playback";
    public string MaCapture = "ATR2100x";
    public string MaPlayback = "ATR2100x";
    public bool Help;

    public static BackendOptions Parse(string[] args)
    {
        var o = new BackendOptions();
        for (var i = 0; i < args.Length; i++)
        {
            string Next() => args[++i];
            switch (args[i])
            {
                case "--backend": o.Backend = Next(); break;
                case "--frames": o.Frames = int.Parse(Next()); break;
                case "--periods": o.Periods = int.Parse(Next()); break;
                case "--duration": o.DurationSeconds = double.Parse(Next()); break;
                case "--loopback": o.Loopback = true; break;
                case "--click": o.ClickAmplitude = float.Parse(Next()); break;
                case "--mute": o.Mute = true; break;
                case "--in": o.InPattern = Next(); break;
                case "--out": o.OutPattern = Next(); break;
                case "--ma-capture": o.MaCapture = Next(); break;
                case "--ma-playback": o.MaPlayback = Next(); break;
                case "-h" or "--help": o.Help = true; break;
                default: throw new ArgumentException($"unknown option {args[i]}");
            }
        }
        return o;
    }

    public static void PrintHelp() => Console.WriteLine("""
        S2.Backends --backend jack|pipewire|ma-pulse|ma-alsa|ma-jack [options]
          --frames N         buffer / quantum (default 128)
          --periods N        miniaudio periods (default 2)
          --duration S       seconds (default 30)
          --mute             pass-through gain 0
          --loopback         play a 2 ms tone burst every ~0.5 s and time its return through the mic
          --click A          burst amplitude (default 0.3)
          --in / --out REGEX JACK / PipeWire port patterns (default ATR2100x capture / playback)
          --ma-capture / --ma-playback SUBSTRING   miniaudio device name filters
        """);
}
