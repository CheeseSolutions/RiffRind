using System.Diagnostics;
using System.Runtime;
using System.Text;
using System.Text.RegularExpressions;
using S1.Engine;
using S1.GcStress;

// S1: can a managed JACK/PipeWire callback hold 64-128 frame buffers while the rest of the process
// hammers the GC? See docs/spikes/S1-gc-stress.md.

var opts = Options.Parse(args);
if (opts.Help) { Options.PrintHelp(); return 0; }

if (opts.ListPorts)
{
    foreach (var p in S1.Engine.Engine.ListPorts()) Console.WriteLine(p);
    return 0;
}

using IEngineHost engine = opts.Engine == "native"
    ? new NativeEngineHost(opts.NativeLibPath)
    : new ManagedEngineHost();
Console.WriteLine($"engine: {engine.Name}");
if (!engine.Start(opts.Frames, opts.WorkBiquads, opts.Mute ? 0f : opts.Gain, opts.InPattern, opts.OutPattern))
{
    Console.Error.WriteLine("engine start failed");
    return 1;
}

if (opts.LatencyMode is { } mode) GCSettings.LatencyMode = mode;
Console.WriteLine($"host GC: server={GCSettings.IsServerGC} concurrent={AppContext.GetData("System.GC.Concurrent") ?? "default"} " +
                  $"latencyMode={GCSettings.LatencyMode} gen0size={Environment.GetEnvironmentVariable("DOTNET_GCgen0size") ?? "default"}");
Console.WriteLine($"stress: allocThreads={opts.AllocThreads} gameAlloc={opts.GameAllocMbPerSec}MB/s heapMb={opts.HeapMb} forceGc={opts.ForceGc} work={opts.WorkBiquads} biquads/sample");
var stress = new Stress(opts.AllocThreads, opts.HeapMb, opts.ForceGc, opts.GameAllocMbPerSec);
stress.Start();

Thread.Sleep(TimeSpan.FromSeconds(3)); // warm-up: thread attach, tiering, first GCs
var gc0 = Snapshot.Take();
var sw = Stopwatch.StartNew();
engine.Recording = true;

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
while (!cts.IsCancellationRequested && sw.Elapsed.TotalSeconds < opts.DurationSeconds)
{
    cts.Token.WaitHandle.WaitOne(TimeSpan.FromSeconds(opts.ReportSeconds));
    Console.WriteLine(Report.Line(engine.Stats(), sw.Elapsed, gc0));
}

engine.Recording = false;
var final = engine.Stats();
var elapsed = sw.Elapsed;
stress.Stop();

var summary = Report.Summary(opts, engine.Name, final, elapsed, gc0);
Console.WriteLine();
Console.WriteLine(summary);
var dir = Path.Combine(AppContext.BaseDirectory, "../../../results");
Directory.CreateDirectory(dir);
var file = Path.GetFullPath(Path.Combine(dir, $"{DateTime.Now:yyyyMMdd-HHmmss}-{opts.Label}.md"));
File.WriteAllText(file, summary);
Console.WriteLine($"written {file}");
return final.Late == 0 && final.Xruns == 0 ? 0 : 2;

internal readonly record struct Snapshot(int Gen0, int Gen1, int Gen2, TimeSpan Pause)
{
    public static Snapshot Take() =>
        new(GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2), GC.GetTotalPauseDuration());
}

internal static class Report
{
    public static string Line(EngineStats e, TimeSpan t, Snapshot gc0)
    {
        var gc = Snapshot.Take();
        return $"[{t:hh\\:mm\\:ss}] cycles={e.Cycles} xruns={e.Xruns} late={e.Late} >50%={e.Late50} lost={e.Lost} " +
               $"dur p99={e.Duration.P99} max={e.Duration.Max} | end p99.9={e.EndOffset.P999} max={e.EndOffset.Max} " +
               $"(period {e.PeriodUsecs:0}us) | entry max={e.EntryDelay.Max} | " +
               $"host gc {gc.Gen0 - gc0.Gen0}/{gc.Gen1 - gc0.Gen1}/{gc.Gen2 - gc0.Gen2} pause={(gc.Pause - gc0.Pause).TotalMilliseconds:0}ms " +
               $"engine-gc={e.EngineRuntimeGcCount} alloc-in-cb={e.BytesAllocatedInCallback}";
    }

    public static string Summary(Options o, string engineName, EngineStats e, TimeSpan t, Snapshot gc0)
    {
        var gc = Snapshot.Take();
        var info = GC.GetGCMemoryInfo(GCKind.Any);
        var sb = new StringBuilder();
        sb.AppendLine($"## S1 run `{o.Label}` — {DateTime.Now:yyyy-MM-dd HH:mm}");
        sb.AppendLine();
        sb.AppendLine($"- Engine: {engineName}");
        sb.AppendLine($"- Buffer: {e.Frames} frames @ {e.SampleRate} Hz, period {e.PeriodUsecs:0} µs, recorded {t:hh\\:mm\\:ss}");
        sb.AppendLine($"- Host GC: server={GCSettings.IsServerGC}, concurrent={AppContext.GetData("System.GC.Concurrent") ?? "default"}, latencyMode={GCSettings.LatencyMode}, gen0size={Environment.GetEnvironmentVariable("DOTNET_GCgen0size") ?? "default"}");
        sb.AppendLine($"- Stress: allocThreads={o.AllocThreads}, gameAlloc={o.GameAllocMbPerSec} MB/s, heapMb={o.HeapMb}, forceGc={o.ForceGc}, work={o.WorkBiquads} biquads/sample");
        sb.AppendLine($"- Host GCs during run: gen0 {gc.Gen0 - gc0.Gen0}, gen1 {gc.Gen1 - gc0.Gen1}, gen2 {gc.Gen2 - gc0.Gen2}; total pause {(gc.Pause - gc0.Pause).TotalMilliseconds:0} ms; last pause {string.Join("/", info.PauseDurations.ToArray().Select(p => $"{p.TotalMilliseconds:0.00}"))} ms; heap {info.HeapSizeBytes / (1024 * 1024)} MB");
        sb.AppendLine($"- Engine runtime gen0 count at end: {e.EngineRuntimeGcCount}; clock skew Stopwatch vs jack_get_time: {e.ClockSkewUsecs} µs");
        sb.AppendLine();
        sb.AppendLine("| Metric | Value |");
        sb.AppendLine("|---|---|");
        sb.AppendLine($"| Cycles | {e.Cycles} |");
        sb.AppendLine($"| JACK xruns | {e.Xruns} |");
        sb.AppendLine($"| Late (end > period) | {e.Late} |");
        sb.AppendLine($"| End > 50 % of period | {e.Late50} |");
        sb.AppendLine($"| Lost cycles (gap > 1.5 periods) | {e.Lost} |");
        sb.AppendLine($"| Bytes allocated in callback | {e.BytesAllocatedInCallback} |");
        sb.AppendLine();
        sb.AppendLine("| µs | p50 | p99 | p99.9 | p99.99 | max |");
        sb.AppendLine("|---|---|---|---|---|---|");
        Row(sb, "Entry delay (cycle start → managed entry)", e.EntryDelay);
        Row(sb, "Callback duration", e.Duration);
        Row(sb, "End offset (cycle start → return)", e.EndOffset);
        Row(sb, "Interval between callbacks", e.Interval);
        return sb.ToString();
    }

    private static void Row(StringBuilder sb, string name, Dist d) =>
        sb.AppendLine($"| {name} | {d.P50} | {d.P99} | {d.P999} | {d.P9999} | {d.Max} |");
}

internal sealed class Options
{
    public int Frames = 128;
    public double DurationSeconds = 60;
    public int ReportSeconds = 10;
    public int AllocThreads;
    public int GameAllocMbPerSec;
    public int HeapMb;
    public bool ForceGc;
    public int WorkBiquads = 50;
    public GCLatencyMode? LatencyMode;
    public string InPattern = "ATR2100x.*capture";
    public string OutPattern = "ATR2100x.*playback";
    public bool Mute;
    public float Gain = 1f;
    public bool ListPorts;
    public bool Help;
    public string Label = "run";
    public string Engine = "managed";
    public string NativeLibPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../native-out/fretbuzz_s1_engine.so"));

    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (var i = 0; i < args.Length; i++)
        {
            string Next() => args[++i];
            switch (args[i])
            {
                case "--frames": o.Frames = int.Parse(Next()); break;
                case "--duration": o.DurationSeconds = double.Parse(Next()); break;
                case "--report": o.ReportSeconds = int.Parse(Next()); break;
                case "--alloc": o.AllocThreads = int.Parse(Next()); break;
                case "--game-alloc": o.GameAllocMbPerSec = int.Parse(Next()); break;
                case "--heap-mb": o.HeapMb = int.Parse(Next()); break;
                case "--force-gc": o.ForceGc = true; break;
                case "--work": o.WorkBiquads = int.Parse(Next()); break;
                case "--latency-mode": o.LatencyMode = Enum.Parse<GCLatencyMode>(Next(), ignoreCase: true); break;
                case "--in": o.InPattern = Next(); break;
                case "--out": o.OutPattern = Next(); break;
                case "--mute": o.Mute = true; break;
                case "--gain": o.Gain = float.Parse(Next()); break;
                case "--list": o.ListPorts = true; break;
                case "--label": o.Label = Regex.Replace(Next(), "[^A-Za-z0-9_.-]", "_"); break;
                case "--full-stress": o.AllocThreads = 2; o.HeapMb = 512; o.ForceGc = true; break;
                case "--engine": o.Engine = Next(); break;
                case "--native-lib": o.NativeLibPath = Next(); break;
                case "-h" or "--help": o.Help = true; break;
                default: throw new ArgumentException($"unknown option {args[i]}");
            }
        }
        return o;
    }

    public static void PrintHelp() => Console.WriteLine("""
        S1.GcStress [options]
          --frames N          buffer size (default 128; sets PIPEWIRE_QUANTUM unless already set)
          --duration S        seconds to record after a 3 s warm-up (default 60)
          --alloc N           N allocation-storm threads
          --game-alloc R      a rate-limited "game thread" allocating R MB/s of small objects
          --heap-mb M         keep an M MB live object graph (expensive gen2 marking)
          --force-gc          forced blocking gen0 every 50 ms, gen1 every 500 ms, compacting gen2 every 5 s
          --full-stress       = --alloc 2 --heap-mb 512 --force-gc
          --latency-mode X    GCLatencyMode (Batch, Interactive, LowLatency, SustainedLowLatency)
          --work N            biquads per sample of synthetic DSP load (default 50)
          --in REGEX          capture port to connect (default ATR2100x.*capture)
          --out REGEX         playback ports to connect (default ATR2100x.*playback)
          --mute / --gain G   output gain
          --list              list JACK ports and exit
          --label NAME        name for the results file
          --engine X          managed (option A, default) or native (option B: isolated NativeAOT .so)
          --native-lib PATH   path to fretbuzz_s1_engine.so (default spikes/native-out/)
        GC knobs via env: DOTNET_gcConcurrent=0/1, DOTNET_GCgen0size=<hex bytes>
        """);
}
