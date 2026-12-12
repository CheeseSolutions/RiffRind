using RiffRind.Audio.Engine;
using RiffRind.Audio.Engine.InProcess;

// Backend: --jack, or --backend pipewire|jack|wasapi|asio|coreaudio (default: PipeWire on Linux, WASAPI on Windows).
// rrprobe [--native] [--jack] list
// rrprobe [--native] [--jack] run --in <device>[@channel] [--in <device2>[@channel] ...] --out <device> [--frames N] [--seconds S] [--gain dB] [--vol dB] [--mute]
var a = args.ToList();
bool Flag(string f) => a.Remove(f);
string? Opt(string o) { var i = a.IndexOf(o); if (i < 0 || i + 1 >= a.Count) return null; var v = a[i + 1]; a.RemoveRange(i, 2); return v; }

var native = Flag("--native");
var backend = Opt("--backend") is { } name ? Enum.Parse<BackendKind>(name, ignoreCase: true)
    : Flag("--jack") ? BackendKind.Jack
    : OperatingSystem.IsWindows() ? BackendKind.Wasapi : BackendKind.PipeWire;
IEngine engine;
if (native)
{
    engine = NativeEngine.TryLoad(out var err) ?? throw new InvalidOperationException(err);
}
else
{
    engine = new InProcessEngine();
}

Console.WriteLine($"engine: {engine.Mode}, backend {backend}, available={engine.IsBackendAvailable(backend)}");

var command = a.FirstOrDefault(x => x is "list" or "run" or "tune") ?? "list";
a.Remove(command);
if (command == "list")
{
    foreach (var d in engine.ListDevices(backend))
        Console.WriteLine($"{d.Direction,-6} {d.Id,-80} [{d.Channels}] {d.Description}");
    engine.Dispose();
    return;
}

var config = new EngineConfig
{
    Backend = backend,
    Frames = int.Parse(Opt("--frames") ?? "64"),
    Flags = Flag("--shared") ? EngineFlags.AllowSharedMode : EngineFlags.None,
    OutputDevice = Opt("--out") ?? "",
};
for (string? input; (input = Opt("--in")) is not null && config.InputCount < EngineAbi.MaxInputs; config.InputCount++)
{
    var at = input.LastIndexOf('@');
    config.Inputs[config.InputCount].Device = at < 0 ? input : input[..at];
    config.Inputs[config.InputCount].Channel = at < 0 ? 0 : int.Parse(input[(at + 1)..]);
}
// --keys: one more input, a generated one (nothing captured: ADR 0023). --notes [count]: plays notes into it through
// a note source and measures from each event's enqueueing to the start of the block it first sounds in (spike S8).
var keysInput = -1;
if (Flag("--keys") && config.InputCount < EngineAbi.MaxInputs)
{
    keysInput = config.InputCount++;
    config.Inputs[keysInput].Source = InputSource.Generated;
}
var measureNotes = a.Contains("--notes") ? int.Parse(Opt("--notes") ?? "50") : 0;
var seconds = int.Parse(Opt("--seconds") ?? "10");
var gainDb = float.Parse(Opt("--gain") ?? "0");
for (var k = 0; k < EngineAbi.MaxInputs; k++) engine.SetParam(ParamId.InputGainDb, k, gainDb);
engine.SetParam(ParamId.OutputVolumeDb, 0, float.Parse(Opt("--vol") ?? "0"));
engine.SetParam(ParamId.Mute, 0, Flag("--mute") ? 1 : 0);
if (Opt("--chain") is { } chainArg)
{
    // A ChainSpec as JSON, inline or in a file; "all" = every effect in the catalog (worst-case load).
    ChainSpec chain;
    try { chain = chainArg == "all" ? EveryEffect() : ChainSpec.FromJson(File.Exists(chainArg) ? File.ReadAllText(chainArg) : chainArg); }
    catch (System.Text.Json.JsonException e) { Console.Error.WriteLine($"chain: bad JSON: {e.Message}"); engine.Dispose(); return; }
    for (var k = 0; k < Math.Max(1, config.InputCount); k++)
        if (engine.SetChain(k, chain) is { } chainError) { Console.Error.WriteLine($"chain: {chainError}"); engine.Dispose(); return; }
    Console.WriteLine($"chain: {chain.ToJson()}");
}

var tune = command == "tune";
var error = engine.Start(config);
if (tune)
{
    // rrprobe [--native] tune --in <device> --seconds S: prints tuner readings from the engine's input tap.
    using var analyzer = new RiffRind.Analysis.TunerAnalyzer();
    using var tap = engine.OpenTap(TapSpec.Of(65536, TapSource.Input(0)));
    if (tap is null) { Console.Error.WriteLine("tune: no free tap"); engine.Dispose(); return; }
    analyzer.Start(tap.Ring, () => engine.GetStatus().SampleRate is > 0 and var r ? r : 48000);
    for (var i = 0; i < seconds * 4; i++)
    {
        Thread.Sleep(250);
        var t = analyzer.Latest;
        var midi = t.HasPitch ? RiffRind.Music.Notes.Midi(t.Frequency) : 0;
        var note = (int)Math.Round(midi);
        Console.WriteLine(t.HasPitch
            ? $"{t.Frequency,9:F3} Hz  {RiffRind.Music.Notes.Name(note),-4} {100 * (midi - note),+7:+0.00;-0.00} cents  clarity {t.Clarity:F3}  {(t.Refined ? "refined" : "coarse")}{(t.Held ? " held" : "")}"
            : $"   (no pitch, rms {t.Rms:F4})");
    }
    analyzer.Stop();
    tap.Dispose();
    engine.Stop();
    engine.Dispose();
    return;
}
if (error is not null) Console.WriteLine($"start: {error}");
static string Db(float x) => x <= 0 ? " -inf" : $"{20 * MathF.Log10(x),5:F1}";
// --record <folder>: a take (DI of every input + processed stereo) as WAV files, written off the audio thread.
RiffRind.Analysis.Recording.TakeRecorder? recorder = null;
EngineTap? recTap = null;
var recording = Opt("--record");
if (recording is not null && error is null)
{
    var status0 = engine.GetStatus();
    for (var wait = 0; status0.SampleRate <= 0 && wait < 200; wait++) { Thread.Sleep(10); status0 = engine.GetStatus(); } // the rate is known once the stream runs
    var plan = RiffRind.Analysis.Recording.TakePlan.Create(RiffRind.Analysis.Recording.RecordMode.Both, config.InputCount, status0.SampleRate);
    var files = RiffRind.Formats.Wav.WavWriter.InFolder(Path.GetFullPath(recording), $"{DateTime.Now:yyyy-MM-dd HH-mm-ss} ", status0.SampleRate);
    recTap = engine.OpenTap(plan.Tap);
    if (recTap is null) Console.Error.WriteLine("record: no free tap");
    else recorder = new RiffRind.Analysis.Recording.TakeRecorder(recTap.Ring, plan, files, status0.SampleRate);
}

if (measureNotes > 0 && keysInput >= 0 && error is null)
{
    using var notes = engine.OpenNotes(keysInput) ?? throw new InvalidOperationException("no note source");
    using var tap = engine.OpenTap(TapSpec.Of(1 << 16, TapSource.ChainOutput)) ?? throw new InvalidOperationException("no tap");
    var status = engine.GetStatus();
    for (var wait = 0; status.SampleRate <= 0 && wait < 200; wait++) { Thread.Sleep(10); status = engine.GetStatus(); }
    Thread.Sleep(700); // the graph settles
    var ring = tap.Ring;
    var buffer = new float[1 << 16];
    var delays = new List<double>();
    var random = new Random(1);
    for (var n = 0; n < measureNotes; n++)
    {
        // Silence first: the note before has died away.
        for (var quiet = 0; quiet < 40; quiet++)
        {
            Thread.Sleep(50);
            var got = ring.Read(buffer);
            if (got > 0 && buffer.AsSpan(0, got).IndexOfAnyExcept(0f) < 0 && quiet >= 2) break;
        }
        Thread.Sleep(random.Next(0, 20)); // anywhere in a block
        ring.Read(buffer);
        var sent = Monotonic.NowNs();
        notes.Send(60 + n % 12, 100, sent);
        var heard = 0L;
        for (var tries = 0; tries < 200 && heard == 0; tries++)
        {
            Thread.Sleep(2);
            var position = ring.ReadPosition;
            var time = ring.ReadTime();
            var got = ring.Read(buffer);
            var first = buffer.AsSpan(0, got).IndexOfAnyExcept(0f);
            if (first < 0) continue;
            // The block the sample is in: blocks are status.Frames long from the timed block's start.
            var index = position + first;
            var frames = Math.Max(1, engine.GetStatus().Frames);
            var block = Math.Floor((index - time.SampleIndex) / (double)frames);
            heard = time.CycleNs + (long)(block * frames * 1e9 / time.Rate);
        }
        notes.Send(60 + n % 12, 0, Monotonic.NowNs());
        if (heard != 0) delays.Add((heard - sent) / 1e6);
    }
    delays.Sort();
    status = engine.GetStatus();
    var blockMs = status.Frames * 1000.0 / Math.Max(1, status.SampleRate);
    if (delays.Count > 0)
    {
        Console.WriteLine($"notes: {delays.Count} of {measureNotes} heard; event to the start of its block: min {delays[0]:F2} median {delays[delays.Count / 2]:F2} " +
            $"p95 {delays[(int)(delays.Count * 0.95)]:F2} max {delays[^1]:F2} ms (a block is {blockMs:F2} ms at {status.Frames}@{status.SampleRate}); " +
            $"playback latency {status.PlaybackLatencyFrames} frames = {status.PlaybackLatencyFrames * 1000.0 / Math.Max(1, status.SampleRate):F2} ms; " +
            $"callback p99 {status.CallbackP99Us} us, late {status.LateCallbacks}, xruns {status.BackendXruns}, allocated {status.BytesAllocatedInCallback}");
    }
    else
    {
        Console.WriteLine("notes: nothing was heard");
    }

    seconds = 0;
}

// --swap: rebuild the chain 20×/s, alternating two chains (stress test for preset switching).
ChainSpec[] swapChains = [EveryEffect(), new() { Blocks = [new() { Id = "od", Type = "overdrive" }, new() { Id = "x", Type = "reverb" }] }];
var swaps = 0;
using var swapper = Flag("--swap") ? new Timer(_ => engine.SetChain(0, swapChains[swaps++ & 1]), null, 0, 50) : null;
for (var t = 1; t <= seconds; t++)
{
    Thread.Sleep(1000);
    var s = engine.GetStatus();
    var rate = s.SampleRate > 0 ? s.SampleRate : 48000;
    var rt = s.CaptureLatencyFrames >= 0 && s.PlaybackLatencyFrames >= 0 ? $"{(s.CaptureLatencyFrames + s.PlaybackLatencyFrames) * 1000 / rate:F2} ms" : "?";
    var ins = string.Join(" ", Enumerable.Range(0, s.InputCount).Select(k => $"in{k + 1}={s.Inputs[k].Connected}:{Db(s.Inputs[k].Peak).Trim()}dB"));
    Console.WriteLine($"[{t,3}s] {s.State} {s.Frames}@{s.SampleRate} {ins} out={s.OutputConnected} " +
        $"| out pk {Db(s.OutputPeak)} | cycles {s.Cycles} late {s.LateCallbacks} skipped {s.SkippedCycles} " +
        $"xrun {s.BackendXruns} | cb p99 {s.CallbackP99Us}us max {s.CallbackMaxUs}us end max {s.EndOffsetMaxUs}us | " +
        $"lat cap {s.CaptureLatencyFrames} play {s.PlaybackLatencyFrames} = {rt} | gc {s.EngineGcCount} alloc {s.BytesAllocatedInCallback}");
}
if (recorder is not null)
{
    var take = recorder.Stop();
    recTap?.Dispose();
    Console.WriteLine($"recorded {take.Seconds:F2} s ({take.Frames} frames), dropped {take.DroppedFrames}{(take.Error is null ? "" : ", error: " + take.Error)}");
    foreach (var f in take.Files) Console.WriteLine($"  {f}");
}
if (swapper is not null) Console.WriteLine($"chain rebuilds: {swaps}");
engine.Stop();
engine.Dispose();

static ChainSpec EveryEffect() => new() { Blocks = [.. RiffRind.Dsp.Effects.EffectCatalog.All.Select(i => new BlockSpec { Id = i.Type, Type = i.Type })] };
