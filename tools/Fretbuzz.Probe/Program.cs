using Fretbuzz.Engine;
using Fretbuzz.Engine.InProcess;

// Backend: --jack, or --backend pipewire|jack|wasapi|asio|coreaudio (default: PipeWire on Linux, WASAPI on Windows).
// fbprobe [--native] [--jack] list
// fbprobe [--native] [--jack] run --in <device>[@channel] [--in <device2>[@channel] ...] --out <device> [--frames N] [--seconds S] [--gain dB] [--vol dB] [--mute]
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
else engine = new InProcessEngine();
Console.WriteLine($"engine: {engine.Mode}, backend {backend}, available={engine.IsBackendAvailable(backend)}");

var command = a.FirstOrDefault(x => x is "list" or "run" or "tune") ?? "list";
a.Remove(command);
if (command == "list")
{
    foreach (var d in engine.ListDevices(backend))
        Console.WriteLine($"{(DeviceDirection)d.Direction,-6} {d.Id,-80} [{d.Channels}] {d.Description}");
    engine.Dispose();
    return;
}

var config = new EngineConfig
{
    Backend = (int)backend,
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
var seconds = int.Parse(Opt("--seconds") ?? "10");
var gainDb = float.Parse(Opt("--gain") ?? "0");
for (var k = 0; k < EngineAbi.MaxInputs; k++) engine.SetParam(ParamId.InputGainDb, k, gainDb);
engine.SetParam(ParamId.OutputVolumeDb, 0, float.Parse(Opt("--vol") ?? "0"));
engine.SetParam(ParamId.Mute, 0, Flag("--mute") ? 1 : 0);
if (Opt("--chain") is { } chainArg)
{
    // A ChainSpec as JSON, inline or in a file; "all" = every effect in the catalog (worst-case load).
    var json = chainArg == "all"
        ? new Fretbuzz.Engine.ChainSpec { Blocks = [.. Fretbuzz.Dsp.Effects.EffectCatalog.All.Select(i => new Fretbuzz.Engine.BlockSpec { Id = i.Type, Type = i.Type })] }.ToJson()
        : File.Exists(chainArg) ? File.ReadAllText(chainArg) : chainArg;
    for (var k = 0; k < Math.Max(1, config.InputCount); k++)
        if (engine.SetChain(k, json) is { } chainError) { Console.Error.WriteLine($"chain: {chainError}"); engine.Dispose(); return; }
    Console.WriteLine($"chain: {json}");
}

var tune = command == "tune";
var error = engine.Start(config);
if (tune)
{
    // fbprobe [--native] tune --in <device> --seconds S: prints tuner readings from the engine's input tap.
    using var analyzer = new Fretbuzz.Analysis.TunerAnalyzer();
    var tap = engine.CreateTap(TapSpec.Of(65536, TapSource.Input(0)));
    analyzer.Start(tap, () => engine.GetStatus().SampleRate is > 0 and var r ? r : 48000);
    for (var i = 0; i < seconds * 4; i++)
    {
        Thread.Sleep(250);
        var t = analyzer.Latest;
        var midi = t.HasPitch ? Fretbuzz.Music.Notes.Midi(t.Frequency) : 0;
        var note = (int)Math.Round(midi);
        Console.WriteLine(t.HasPitch
            ? $"{t.Frequency,9:F3} Hz  {Fretbuzz.Music.Notes.Name(note),-4} {100 * (midi - note),+7:+0.00;-0.00} cents  clarity {t.Clarity:F3}  {(t.Refined ? "refined" : "coarse")}{(t.Held ? " held" : "")}"
            : $"   (no pitch, rms {t.Rms:F4})");
    }
    analyzer.Stop();
    engine.DestroyTap(tap);
    engine.Stop();
    engine.Dispose();
    return;
}
if (error is not null) Console.WriteLine($"start: {error}");
static string Db(float x) => x <= 0 ? " -inf" : $"{20 * MathF.Log10(x),5:F1}";
// --record <folder>: a take (DI of every input + processed stereo) as WAV files, written off the audio thread.
Fretbuzz.Analysis.Recording.TakeRecorder? recorder = null;
NativeFloatRing recTap = default;
var recording = Opt("--record");
if (recording is not null && error is null)
{
    var status0 = engine.GetStatus();
    for (var wait = 0; status0.SampleRate <= 0 && wait < 200; wait++) { Thread.Sleep(10); status0 = engine.GetStatus(); } // the rate is known once the stream runs
    var plan = Fretbuzz.Analysis.Recording.TakePlan.Create(Path.GetFullPath(recording), Fretbuzz.Analysis.Recording.RecordMode.Both,
        config.InputCount, status0.SampleRate, DateTime.Now);
    recTap = engine.CreateTap(plan.Tap);
    recorder = new Fretbuzz.Analysis.Recording.TakeRecorder(recTap, plan.TapChannels, plan.Files, status0.SampleRate);
}

// --swap: rebuild the chain 20×/s, alternating two chains (stress test for preset switching).
var swapJson = new[]
{
    new Fretbuzz.Engine.ChainSpec { Blocks = [.. Fretbuzz.Dsp.Effects.EffectCatalog.All.Select(i => new Fretbuzz.Engine.BlockSpec { Id = i.Type, Type = i.Type })] }.ToJson(),
    new Fretbuzz.Engine.ChainSpec { Blocks = [new() { Id = "od", Type = "overdrive" }, new() { Id = "x", Type = "reverb" }] }.ToJson(),
};
var swaps = 0;
using var swapper = Flag("--swap") ? new Timer(_ => engine.SetChain(0, swapJson[swaps++ & 1]), null, 0, 50) : null;
for (var t = 1; t <= seconds; t++)
{
    Thread.Sleep(1000);
    var s = engine.GetStatus();
    var rate = s.SampleRate > 0 ? s.SampleRate : 48000;
    var rt = s.CaptureLatencyFrames >= 0 && s.PlaybackLatencyFrames >= 0 ? $"{(s.CaptureLatencyFrames + s.PlaybackLatencyFrames) * 1000 / rate:F2} ms" : "?";
    var ins = string.Join(" ", Enumerable.Range(0, s.InputCount).Select(k => $"in{k + 1}={s.Inputs[k].Connected}:{Db(s.Inputs[k].Peak).Trim()}dB"));
    Console.WriteLine($"[{t,3}s] {(EngineState)s.State} {s.Frames}@{s.SampleRate} {ins} out={s.OutputConnected} " +
        $"| out pk {Db(s.OutputPeak)} | cycles {s.Cycles} late {s.LateCallbacks} skipped {s.SkippedCycles} " +
        $"xrun {s.BackendXruns} | cb p99 {s.CallbackP99Us}us max {s.CallbackMaxUs}us end max {s.EndOffsetMaxUs}us | " +
        $"lat cap {s.CaptureLatencyFrames} play {s.PlaybackLatencyFrames} = {rt} | gc {s.EngineGcCount} alloc {s.BytesAllocatedInCallback}");
}
if (recorder is not null)
{
    var take = recorder.Stop();
    engine.DestroyTap(recTap);
    Console.WriteLine($"recorded {take.Seconds:F2} s ({take.Frames} frames), dropped {take.DroppedFrames}{(take.Error is null ? "" : ", error: " + take.Error)}");
    foreach (var f in take.Files) Console.WriteLine($"  {f}");
}
if (swapper is not null) Console.WriteLine($"chain rebuilds: {swaps}");
engine.Stop();
engine.Dispose();
