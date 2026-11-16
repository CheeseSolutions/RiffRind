using Fretbuzz.Audio;
using Fretbuzz.Engine;

// fbprobe [--native] [--jack] list
// fbprobe [--native] [--jack] run --in <device> [--ch N] --out <device> [--frames N] [--seconds S] [--gain dB] [--vol dB] [--mute]
var a = args.ToList();
bool Flag(string f) => a.Remove(f);
string? Opt(string o) { var i = a.IndexOf(o); if (i < 0 || i + 1 >= a.Count) return null; var v = a[i + 1]; a.RemoveRange(i, 2); return v; }

var native = Flag("--native");
var backend = Flag("--jack") ? BackendKind.Jack : BackendKind.PipeWire;
IEngine engine;
if (native)
{
    engine = NativeEngine.TryLoad(out var err) ?? throw new InvalidOperationException(err);
}
else engine = new InProcessEngine();
Console.WriteLine($"engine: {engine.Mode}, backend {backend}, available={engine.IsBackendAvailable(backend)}");

var command = a.Count > 0 ? a[^1] : "list";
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
    InputChannel = int.Parse(Opt("--ch") ?? "0"),
    InputDevice = Opt("--in") ?? "",
    OutputDevice = Opt("--out") ?? "",
};
var seconds = int.Parse(Opt("--seconds") ?? "10");
engine.SetParam(ParamId.InputGainDb, float.Parse(Opt("--gain") ?? "0"));
engine.SetParam(ParamId.OutputVolumeDb, float.Parse(Opt("--vol") ?? "0"));
engine.SetParam(ParamId.Mute, Flag("--mute") ? 1 : 0);

var tune = command == "tune";
var error = engine.Start(config);
if (tune)
{
    // fbprobe [--native] tune --in <device> --seconds S: prints tuner readings from the engine's input tap.
    using var analyzer = new Fretbuzz.Analysis.TunerAnalyzer();
    analyzer.Start(engine.InputTap, () => engine.GetStatus().SampleRate is > 0 and var r ? r : 48000);
    for (var i = 0; i < seconds * 4; i++)
    {
        Thread.Sleep(250);
        var t = analyzer.Latest;
        var midi = t.HasPitch ? Fretbuzz.Analysis.Notes.Midi(t.Frequency) : 0;
        var note = (int)Math.Round(midi);
        Console.WriteLine(t.HasPitch
            ? $"{t.Frequency,9:F3} Hz  {Fretbuzz.Analysis.Notes.Name(note),-4} {100 * (midi - note),+7:+0.00;-0.00} cents  clarity {t.Clarity:F3}  {(t.Refined ? "refined" : "coarse")}{(t.Held ? " held" : "")}"
            : $"   (no pitch, rms {t.Rms:F4})");
    }
    engine.Stop();
    engine.Dispose();
    return;
}
if (error is not null) Console.WriteLine($"start: {error}");
static string Db(float x) => x <= 0 ? " -inf" : $"{20 * MathF.Log10(x),5:F1}";
for (var t = 1; t <= seconds; t++)
{
    Thread.Sleep(1000);
    var s = engine.GetStatus();
    var rate = s.SampleRate > 0 ? s.SampleRate : 48000;
    var rt = s.CaptureLatencyFrames >= 0 && s.PlaybackLatencyFrames >= 0 ? $"{(s.CaptureLatencyFrames + s.PlaybackLatencyFrames) * 1000 / rate:F2} ms" : "?";
    Console.WriteLine($"[{t,3}s] {(EngineState)s.State} {s.Frames}@{s.SampleRate} in={s.InputConnected} out={s.OutputConnected} " +
        $"in pk {Db(s.InputPeak)} rms {Db(s.InputRms)} | out pk {Db(s.OutputPeak)} | cycles {s.Cycles} late {s.LateCallbacks} skipped {s.SkippedCycles} " +
        $"xrun {s.BackendXruns} clips {s.InputClips} | cb p99 {s.CallbackP99Us}us max {s.CallbackMaxUs}us end max {s.EndOffsetMaxUs}us | " +
        $"lat cap {s.CaptureLatencyFrames} play {s.PlaybackLatencyFrames} = {rt} | gc {s.EngineGcCount} alloc {s.BytesAllocatedInCallback}");
}
engine.Stop();
engine.Dispose();
