using System.Numerics;
using RiffRind.Audio.Engine;
using RiffRind.Formats.Rocksmith;
using RiffRind.Render;
using RiffRind.Ui;

namespace RiffRind.App.Screens;

/// <summary>
/// What runs under the screens, for finding out why something crackles or is missing (Settings → Details): the
/// engine's timing figures, the files the song library and the plugin scan couldn't read and why, the plugins' own
/// log lines, and the settings files. The figures are technical readouts and stay in English. The lines are built
/// twice a second, not every frame.
/// </summary>
internal sealed class DetailsScreen(ShellContext shell) : IScreen
{
    private enum Tone { Text, Dim, Good, Warn }
    private const int MaxListed = 40;

    private readonly List<(string Text, Tone Tone)> _engine = [], _songs = [], _plugins = [], _files = [];
    private float _age = 1;
    private (string, Tone)? _keys;

    public void Draw(Gui ui, bool active)
    {
        var app = shell.App;
        if ((_age += shell.Dt) >= 0.5f)
        {
            _age = 0;
            Rebuild();
        }
        ui.PageHeader(shell.T("details.title"));
        ui.BeginPanel(ui.Column(900));
        ui.BeginScroll("details", ui.Remaining);

        ui.Label(shell.T("details.engine"), TextStyle.Heading);
        Lines(ui, _engine);
        ui.FocusByDefault();
        ui.BeginDisabled(!app.Engine.IsRunning);
        ui.BeginActions();
        if (ui.Button(shell.T("settings.glitches.reset"))) app.Engine.ResetStats();
        ui.EndActions();
        ui.EndDisabled();

        ui.Space(8);
        ui.Label(shell.T("details.songs"), TextStyle.Heading);
        Lines(ui, _songs);
        ui.BeginDisabled(app.Songs.Scanning);
        ui.BeginActions();
        if (ui.Button(shell.T("details.songs.full")))
        {
            _keys = null;
            app.Songs.Rescan(full: true);
        }
        ui.EndActions();
        ui.EndDisabled();

        ui.Space(8);
        ui.Label(shell.T("details.plugins"), TextStyle.Heading);
        Lines(ui, _plugins);
        ui.BeginDisabled(app.NativePlugins.Scanning);
        ui.BeginActions();
        if (ui.Button(shell.T("settings.plugins.rescan"))) app.NativePlugins.Rescan(full: true);
        ui.EndActions();
        ui.EndDisabled();

        ui.Space(8);
        ui.Label(shell.T("details.files"), TextStyle.Heading);
        Lines(ui, _files);
        ui.BeginActions();
        if (ui.Button(shell.T("details.files.open")) && FileManager.OpenFolder(app.Paths.ConfigDirectory) is { } error) ui.Toast(error, ToastKind.Error);
        ui.EndActions();

        ui.Space(8);
        ui.BeginGroup(shell.T("details.developer"));
        var tools = app.Settings.Machine.DeveloperTools;
        if (ui.Toggle(shell.T("details.developer.tools"), ref tools)) app.Settings.Set(app.Settings.Machine with { DeveloperTools = tools });
        ui.Note(shell.T("details.developer.about"));
        ui.EndGroup();
        ui.Space(8);
        ui.EndScroll();
        ui.EndPanel();
        ui.HintBar(NavHints.List);
        if (active && ui.Back()) shell.Screens.Pop();
    }

    private static void Lines(Gui ui, List<(string Text, Tone Tone)> lines)
    {
        var theme = ui.Theme;
        foreach (var (text, tone) in lines)
        {
            var color = tone switch { Tone.Dim => theme.TextDim, Tone.Good => theme.Good, Tone.Warn => theme.Warn, _ => theme.Text };
            ui.TextIn(ui.Reserve(theme.SmallSize * 1.5f), text, color, TextStyle.Small);
        }
    }

    private void Rebuild()
    {
        var app = shell.App;
        Engine(_engine);

        _songs.Clear();
        var library = app.Songs;
        var (done, total) = library.Progress;
        _songs.Add((library.Scanning ? shell.T("songs.scanning", ("done", done), ("total", total)) : shell.T("songs.count", ("n", shell.Songs.Count)), Tone.Text));
        _songs.Add(_keys ??= Keys());
        var errors = library.Errors;
        if (errors.Count > 0) _songs.Add((shell.T(Strings.Counted("details.songs.failed", errors.Count), ("n", errors.Count)), Tone.Warn));
        // A file that only waits for the keys is not broken.
        foreach (var e in errors.Take(MaxListed)) _songs.Add(($"{Path.GetFileName(e.Path)}: {e.Message}", e.Blocked ? Tone.Dim : Tone.Warn));
        if (errors.Count > MaxListed) _songs.Add(($"... {errors.Count - MaxListed} more", Tone.Dim));

        _plugins.Clear();
        var catalog = app.NativePlugins;
        var (scanned, toScan) = catalog.Progress;
        _plugins.Add((catalog.Scanning ? shell.T("settings.plugins.scanning", ("done", scanned), ("total", toScan)) : shell.T("settings.plugins.found", ("n", catalog.Plugins.Count)), Tone.Text));
        _plugins.Add(($"C# plugins: {app.Plugins.Folder}", Tone.Dim));
        if (!catalog.Scanning)
            foreach (var (path, error) in catalog.Errors.Take(MaxListed)) _plugins.Add(($"{Path.GetFileName(path)}: {error}", Tone.Warn));
        foreach (var line in app.Tones.NativeLog) _plugins.Add((line, Tone.Dim));

        _files.Clear();
        _files.Add((app.Paths.MachineFile, Tone.Dim));
        foreach (var profile in app.Settings.Profiles) _files.Add((app.Paths.ProfileFile(profile.Id), Tone.Dim));
        _files.Add((app.Paths.TonesDirectory, Tone.Dim));
        if (app.Settings.LoadProblem is { } load) _files.Add((shell.Say(load), Tone.Warn));
        if (app.Settings.SaveProblem is { } save) _files.Add((shell.Say(save), Tone.Warn));
        if (app.Progress.Problem is { } progress) _files.Add((shell.Say(progress), Tone.Warn));
    }

    /// <summary>Whether the Rocksmith keys are there: read when the screen opens and on a full rescan, not twice a second.</summary>
    private static (string, Tone) Keys()
    {
        var keys = RocksmithKeys.Load(RocksmithKeys.DefaultPath, out var keyError);
        return keys is not null
            ? ($"Rocksmith keys: {RocksmithKeys.DefaultPath}{(keys.SngMac is null ? " (no Mac key)" : "")}", Tone.Dim)
            : ($"Rocksmith keys missing: {keyError}", Tone.Warn);
    }

    private void Engine(List<(string Text, Tone Tone)> lines)
    {
        var app = shell.App;
        var session = app.Engine;
        var s = session.Status;
        lines.Clear();
        lines.Add(($"Engine: {session.Mode}{(session.Note is null ? " (isolated runtime)" : $" - {session.Note}")}", Tone.Dim));
        if (!session.IsRunning)
        {
            lines.Add(session.Error is { } error ? ($"{shell.T("toast.audio.failed")}: {error}", Tone.Warn) : (shell.T("settings.status.stopped"), Tone.Dim));
            return;
        }
        var rate = s.SampleRate > 0 ? s.SampleRate : 48000;
        double Ms(double frames) => frames * 1000.0 / rate;
        lines.Add(($"Buffer: {s.Frames} frames at {rate} Hz = {Ms(s.Frames):F2} ms per cycle ({s.Backend})", Tone.Text));
        if (s.CaptureLatencyFrames >= 0 && s.PlaybackLatencyFrames >= 0)
        {
            lines.Add(($"Software round trip: {Ms(s.CaptureLatencyFrames + s.PlaybackLatencyFrames):F2} ms (capture {Ms(s.CaptureLatencyFrames):F2} + playback {Ms(s.PlaybackLatencyFrames):F2})", Tone.Text));
            lines.Add(("Converters, USB and the output device add to this (about 3 ms on the reference machine).", Tone.Dim));
        }
        else
        {
            lines.Add(("Software round trip: waiting for the backend to report its latency...", Tone.Dim));
        }

        var av = app.Settings.Machine.CurrentAv;
        lines.Add(($"Song: output latency {app.Session.ReportedLatency * 1000:0.0} ms as reported, {av.AudioMs:+0;-0;0} ms measured on top; picture {av.VideoMs:0} ms ({av.MeasuredBy switch { AppCore.OffsetSource.Guitar => "guitar", AppCore.OffsetSource.KeyPress => "keyboard", AppCore.OffsetSource.ByHand => "manual", _ => "not measured" }})", Tone.Text));
        if (app.Session.Underruns > 0) lines.Add(($"{app.Session.Underruns} frames of song audio arrived late", Tone.Warn));

        lines.Add(($"Callback: p99 {s.CallbackP99Us} µs, max {s.CallbackMaxUs} µs; worst finish {s.EndOffsetMaxUs} µs into a {s.Frames * 1e6 / rate:F0} µs cycle", Tone.Text));
        var glitches = s.LateCallbacks + s.SkippedCycles + s.BackendXruns;
        lines.Add(($"Crackles: {glitches} (late callbacks {s.LateCallbacks}, skipped cycles {s.SkippedCycles}, backend xruns {s.BackendXruns})", glitches == 0 ? Tone.Good : Tone.Warn));
        lines.Add(($"Cycles {s.Cycles:N0} · engine GCs {s.EngineGcCount} · bytes allocated in the callback {s.BytesAllocatedInCallback}", s.BytesAllocatedInCallback > 0 ? Tone.Warn : Tone.Dim));
        for (var k = 0; k < s.InputCount; k++)
        {
            ref readonly var input = ref s.Inputs[k];
            lines.Add(($"Input {k + 1}: {(input.Connected != 0 ? "connected" : "not connected")}, {input.Clips} clips", input.Connected == 0 || input.Clips > 0 ? Tone.Warn : Tone.Dim));
        }
        if (s.OutputConnected == 0) lines.Add(("Output: not connected", Tone.Warn));
    }
}
