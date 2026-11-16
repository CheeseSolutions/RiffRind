using System.Diagnostics;
using System.Numerics;
using ImGuiNET;
using S5.Rendering;
using Silk.NET.OpenGL;

// S5: Silk.NET (GLFW) vs SDL3 for the game window. Same scene and GL code on both; only the window/input layer differs.
//   S5.Rendering --backend silk|sdl [--pacing vsync|sleep|free] [--seconds N] [--notes N] [--strings N]
//                [--driver wayland|x11] (SDL only) [--resize-test] [--samples N]
string Arg(string name, string fallback) => Array.IndexOf(args, name) is var i and >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
var backend = Arg("--backend", "sdl");
var pacing = Arg("--pacing", "vsync");
var seconds = double.Parse(Arg("--seconds", "0"), System.Globalization.CultureInfo.InvariantCulture);
var noteCount = int.Parse(Arg("--notes", "4000"));
var strings = int.Parse(Arg("--strings", "6"));
var samples = int.Parse(Arg("--samples", "4"));
var driver = Array.IndexOf(args, "--driver") >= 0 ? Arg("--driver", "") : null;
var resizeTest = args.Contains("--resize-test");
var font = Arg("--font", "/usr/share/fonts/google-noto/NotoSans-Regular.ttf");
var screenshot = Array.IndexOf(args, "--screenshot") >= 0 ? Arg("--screenshot", "s5.ppm") : null;

var processStart = Process.GetCurrentProcess().StartTime;
using IHost host = backend == "silk" ? new SilkHost(1280, 720, pacing == "vsync", samples) : new SdlHost(1280, 720, pacing == "vsync", samples, driver);
var gl = GL.GetApi(host.GetProcAddress);
using var highway = new Highway(gl, strings, noteCount);
using var text = new Text(gl, font);
using var ui = new ImGuiLayer(gl);
Console.WriteLine($"{host.Description}; {gl.GetStringS(StringName.Renderer)}; GL {gl.GetStringS(StringName.Version)}");

var refresh = host.RefreshHz;
var period = 1000.0 / refresh;
var clock = Stopwatch.StartNew();
var buffer = new char[256];
var stats = new Stats(Math.Max(1, (int)((seconds > 0 ? seconds : 600) * Math.Max(refresh, 60) * 4)));
var recent = new float[240];
var recentIndex = 0;
double last = 0, songTime = 0, nextFrame = 0, firstFrameMs = -1;
var playing = true;
var frame = 0L;
const double Warmup = 2.0;
long allocStart = 0, allocAllStart = 0;
int gen0 = 0, gen1 = 0, gen2 = 0;
var vsyncPacing = pacing == "vsync";
var sleepPacing = pacing == "sleep";

while (host.Pump(ui))
{
    var t0 = clock.Elapsed.TotalMilliseconds;
    var dt = (float)((t0 - last) / 1000);
    var interval = t0 - last;
    last = t0;
    if (playing) songTime += dt;
    var fb = host.FramebufferSize;
    var win = host.WindowSize;
    if (fb.W <= 0 || fb.H <= 0) { Thread.Sleep(10); continue; }

    if (resizeTest && frame % 20 == 0 && frame > 0)
    {
        var big = frame / 20 % 2 == 0;
        host.SetSize(big ? 1280 : 960, big ? 720 : 560);
    }

    gl.Viewport(0, 0, (uint)fb.W, (uint)fb.H);
    gl.ClearColor(0.05f, 0.05f, 0.07f, 1);
    gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);

    highway.Update(songTime, (float)fb.W / fb.H, dt);
    highway.Draw();

    // Labels: fret numbers at the now line and on gems close to it, plus a HUD.
    var scale = (float)fb.H / 720;
    for (var f = 1; f <= Highway.Frets; f++)
        if (highway.Project(new Vector3(Highway.FretX(f), -0.05f, 0.6f), fb.W, fb.H, out var p) && p.X > -40 && p.X < fb.W + 40)
        {
            buffer.AsSpan().TryWrite($"{f}", out var n);
            text.Add(buffer.AsSpan(0, n), p.X - text.Width(buffer.AsSpan(0, n), 22 * scale) / 2, p.Y, 22 * scale, new Vector4(0.8f, 0.8f, 0.85f, 1));
        }
    for (var i = highway.FirstFrom((float)songTime); i < highway.Notes.Length && highway.Notes[i].Time < songTime + 1.2; i++)
    {
        ref readonly var note = ref highway.Notes[i];
        if (note.Time < songTime) continue;
        var z = -(float)(note.Time - songTime) * Highway.Speed;
        if (!highway.Project(new Vector3(Highway.FretX(note.Fret), highway.StringY(note.String) + 0.12f, z), fb.W, fb.H, out var p)) continue;
        buffer.AsSpan().TryWrite($"{note.Fret}", out var n);
        var px = 26 * scale * Math.Clamp(1 + z / 10, 0.4f, 1);
        text.Add(buffer.AsSpan(0, n), p.X - text.Width(buffer.AsSpan(0, n), px) / 2, p.Y - px, px, new Vector4(1, 1, 1, 1));
    }
    {
        buffer.AsSpan().TryWrite($"{(int)songTime / 60}:{(int)songTime % 60:00}   notes {highway.Visible}", out var n);
        text.Add(buffer.AsSpan(0, n), 24 * scale, 20 * scale, 34 * scale, new Vector4(1, 1, 1, 0.9f));
        text.Add("Fretbuzz S5 - text from stb_truetype at 14, 20 and 48 px", 24 * scale, fb.H - 110 * scale, 14 * scale, new Vector4(0.7f, 0.7f, 0.75f, 1));
        text.Add("The quick brown fox jumps over the lazy dog 0123456789", 24 * scale, fb.H - 90 * scale, 20 * scale, new Vector4(0.8f, 0.8f, 0.85f, 1));
        text.Add("Drop D  Eb  C#m7  E5", 24 * scale, fb.H - 66 * scale, 48 * scale, new Vector4(0.95f, 0.8f, 0.3f, 1));
    }
    var quads = text.Quads;
    text.Flush(fb.W, fb.H);

    ui.NewFrame(win, fb, dt);
    ImGui.SetNextWindowPos(new Vector2(win.W - 360, 10), ImGuiCond.FirstUseEver);
    ImGui.SetNextWindowSize(new Vector2(350, 0), ImGuiCond.FirstUseEver);
    ImGui.Begin("S5");
    ui.Text(host.Description);
    buffer.AsSpan().TryWrite($"window {win.W}x{win.H}, framebuffer {fb.W}x{fb.H}, {refresh:0.##} Hz", out var len);
    ui.Text(buffer.AsSpan(0, len));
    float max = 0, sum = 0;
    foreach (var r in recent) { max = Math.Max(max, r); sum += r; }
    buffer.AsSpan().TryWrite($"frame avg {sum / recent.Length:0.00} ms, max {max:0.0} ms (last {recent.Length})", out len);
    ui.Text(buffer.AsSpan(0, len));
    buffer.AsSpan().TryWrite($"instances {highway.Instances}, text quads {quads}, GCs {GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)}", out len);
    ui.Text(buffer.AsSpan(0, len));
    buffer.AsSpan().TryWrite($"allocated on this thread: {GC.GetAllocatedBytesForCurrentThread() / 1024} KiB", out len);
    ui.Text(buffer.AsSpan(0, len));
    ImGui.PlotLines("##frames", ref recent[0], recent.Length, recentIndex, "", 0, (float)(period * 3), new Vector2(0, 60));
    ImGui.Checkbox("playing", ref playing);
    if (ImGui.RadioButton("vsync", vsyncPacing)) { vsyncPacing = true; sleepPacing = false; host.SetVSync(true); }
    ImGui.SameLine();
    if (ImGui.RadioButton("sleep", sleepPacing)) { vsyncPacing = false; sleepPacing = true; host.SetVSync(false); }
    ImGui.SameLine();
    if (ImGui.RadioButton("free", !vsyncPacing && !sleepPacing)) { vsyncPacing = sleepPacing = false; host.SetVSync(false); }
    ImGui.TextDisabled("F11: fullscreen");
    if (ImGui.IsKeyPressed(ImGuiKey.F11, false)) host.ToggleFullscreen();
    ImGui.End();
    ui.Render(fb.W, fb.H);

    if (screenshot is not null && t0 > 3000)
    {
        // Binary PPM of the back buffer (bottom-up in GL), then quit.
        var pixels = new byte[fb.W * fb.H * 3];
        gl.PixelStore(PixelStoreParameter.PackAlignment, 1);
        unsafe { fixed (byte* px = pixels) gl.ReadPixels(0, 0, (uint)fb.W, (uint)fb.H, PixelFormat.Rgb, PixelType.UnsignedByte, px); }
        using var file = File.Create(screenshot);
        file.Write(System.Text.Encoding.ASCII.GetBytes($"P6 {fb.W} {fb.H} 255\n"));
        for (var y = fb.H - 1; y >= 0; y--) file.Write(pixels, y * fb.W * 3, fb.W * 3);
        break;
    }
    var t1 = clock.Elapsed.TotalMilliseconds;
    host.Swap();
    var t2 = clock.Elapsed.TotalMilliseconds;
    if (firstFrameMs < 0) firstFrameMs = (DateTime.Now - processStart).TotalMilliseconds;
    if (sleepPacing)
    {
        nextFrame = Math.Max(nextFrame + period, t2);
        if (nextFrame - t2 >= 1) Thread.Sleep(TimeSpan.FromMilliseconds(nextFrame - t2));
    }

    if (frame > 0)
    {
        recent[recentIndex] = (float)interval;
        recentIndex = (recentIndex + 1) % recent.Length;
    }
    if (t0 / 1000 >= Warmup)
    {
        if (allocStart == 0)
        {
            allocStart = GC.GetAllocatedBytesForCurrentThread();
            allocAllStart = GC.GetTotalAllocatedBytes(true);
            (gen0, gen1, gen2) = (GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));
        }
        else stats.Add(interval, t1 - t0, t2 - t1);
    }
    frame++;
    if (seconds > 0 && t0 / 1000 >= seconds + Warmup) break;
}

if (allocStart != 0)
{
    var mine = GC.GetAllocatedBytesForCurrentThread() - allocStart;
    var all = GC.GetTotalAllocatedBytes(true) - allocAllStart;
    Console.WriteLine($"pacing {pacing}, {refresh:0.##} Hz, first frame {firstFrameMs:0} ms after process start");
    stats.Print(period);
    Console.WriteLine($"allocated after warm-up: render thread {mine} B, all threads {all} B over {stats.Count} frames; " +
                      $"GCs {GC.CollectionCount(0) - gen0}/{GC.CollectionCount(1) - gen1}/{GC.CollectionCount(2) - gen2}");
    Console.WriteLine($"working set {Environment.WorkingSet / 1048576} MiB");
}

internal sealed class Stats(int capacity)
{
    private readonly double[] _interval = new double[capacity], _work = new double[capacity], _swap = new double[capacity];
    public int Count { get; private set; }

    public void Add(double interval, double work, double swap)
    {
        if (Count >= _interval.Length) return;
        _interval[Count] = interval; _work[Count] = work; _swap[Count] = swap;
        Count++;
    }

    public void Print(double period)
    {
        if (Count == 0) return;
        static string Line(string name, double[] all, int n)
        {
            var v = all.AsSpan(0, n).ToArray();
            Array.Sort(v);
            double P(double q) => v[Math.Min(n - 1, (int)(q * n))];
            return $"{name,-9} p50 {P(0.5),6:0.00}  p95 {P(0.95),6:0.00}  p99 {P(0.99),6:0.00}  max {v[^1],6:0.00} ms";
        }
        Console.WriteLine($"frames {Count}, late (> 1.5 periods) {_interval.Take(Count).Count(i => i > period * 1.5)}");
        Console.WriteLine(Line("interval", _interval, Count));
        Console.WriteLine(Line("cpu work", _work, Count));
        Console.WriteLine(Line("swap", _swap, Count));
    }
}
