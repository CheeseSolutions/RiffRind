using System.Numerics;
using Fretbuzz.App.Screens;
using Fretbuzz.AppCore;
using Fretbuzz.Engine;
using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.App;

/// <summary>
/// The app's window: the screens (main menu → songs → play, settings) drawn with <see cref="Fretbuzz.Ui"/>, and the
/// developer tools over them with F1 (ADR 0012). F11 switches fullscreen.
/// </summary>
internal static class ShellApp
{
    /// <summary>Sends the window's events to the screens, or to the developer tools while they show.</summary>
    private sealed class Events(NavInput screens, ImGuiBackend overlay) : IWindowEvents
    {
        public bool Overlay;
        public bool ToggleFullscreen;

        public void Handle(in InputEvent e)
        {
            if (e is { Kind: InputKind.KeyDown, Repeat: false, Key: Key.F1 }) { Overlay = !Overlay; return; }
            if (e is { Kind: InputKind.KeyDown, Repeat: false, Key: Key.F11 }) { ToggleFullscreen = true; return; }
            if (Overlay) overlay.Handle(e); else screens.Handle(e);
        }
    }

    /// <param name="devTab">--tab: start in the developer tools on this tab, in their own window size.</param>
    /// <param name="startScreen">--screen: songs, settings, tone, tuner, record, setup, latency, guitar, folders or play (the last song) instead of the main menu.</param>
    public static void Run(AppHost app, string? devTab, string? startScreen, double? seek)
    {
        var vsync = Environment.GetEnvironmentVariable("FRETBUZZ_VSYNC") != "0";
        using var window = devTab is null ? new GameWindow("Fretbuzz", 1280, 720, vsync) : new GameWindow("Fretbuzz", 760, 720, vsync);
        using var font = new Font();
        using var imgui = new ImGuiBackend(window.Renderer);
        using var renderer = new DrawListRenderer(window.Renderer, font);
        var ui = new Ui.Ui(font);
        ui.Strings.Add(Texts.English);
        ui.Clipboard = static () => GameWindow.ClipboardText;
        var screens = new ScreenStack();
        var events = new Events(ui.Input, imgui) { Overlay = devTab is not null };
        var keys = new KeyTimes(events, Monotonic.NowNs);
        var shell = new ShellContext(app, ui, screens, window, font, keys) { Seek = devTab is null ? seek : null };
        using var overlay = new DebugOverlay(app, devTab);
        overlay.Initialize(window.Renderer, font, keys, devTab is null ? null : seek);

        screens.Push(new MainMenuScreen(shell));
        if (startScreen == "songs") screens.Push(new SongListScreen(shell));
        if (startScreen == "settings") screens.Push(new SettingsScreen(shell));
        if (startScreen == "tone") screens.Push(new ToneScreen(shell));
        if (startScreen == "tuner") screens.Push(new TunerScreen(shell));
        if (startScreen == "record") screens.Push(new RecordScreen(shell));
        if (startScreen is "latency" or "guitar" or "folders")
            screens.Push(new SetupScreen(shell, startScreen switch { "latency" => SetupScreen.Step.Latency, "guitar" => SetupScreen.Step.Guitar, _ => SetupScreen.Step.Songs }));
        // The first start (nothing chosen yet), or asked for.
        var machineAtStart = app.Settings.Machine;
        if (startScreen == "setup" || (startScreen is null && devTab is null && !machineAtStart.SetupDone && !machineAtStart.IsConfigured))
            screens.Push(new SetupScreen(shell));
        var openLast = startScreen == "play";

        app.Start();
        var notices = new Notices(app, ui);
        using var guitar = new GuitarNavigator(app.Engine, app.Settings);
        var plucked = new List<int>(8);
        var fullscreen = false;
        var overlayShown = events.Overlay;
        var background = ui.Theme.Background;
        AppLoop.Run(window, keys, new Vector3(background.X, background.Y, background.Z), app.Update, dt =>
        {
            app.Update();
            shell.Update(dt);
            notices.Update();
            var machine = app.Settings.Machine;
            if (events.ToggleFullscreen)
            {
                events.ToggleFullscreen = false;
                app.Settings.Set(machine = machine with { Fullscreen = !machine.Fullscreen });
            }
            if (machine.Fullscreen != fullscreen) window.Fullscreen = fullscreen = machine.Fullscreen;
            if (openLast && shell.Songs.FirstOrDefault(s => s.Key == app.Settings.Player.PlaySong) is { } last)
            {
                openLast = false;
                shell.Open(last, app.Settings.Player.PlayTrack);
            }

            // The guitar presses buttons, except while it plays a song, text is typed or the developer tools show.
            guitar.Enabled = !events.Overlay && !shell.GuitarBusy && !ui.WantsText;
            shell.GuitarBusy = false;
            plucked.Clear();
            guitar.Update(plucked);
            foreach (var s in plucked)
                if (GuitarButtons.Action(s, guitar.Strings.Count) is { } action) ui.Input.Push(action);
            ui.GuitarStrings = guitar.Listening ? guitar.Strings : null;

            var (w, h) = window.FramebufferSize;
            if (events.Overlay)
            {
                if (!overlayShown) screens.Hide();
                overlayShown = true;
                imgui.NewFrame(window.Size, (w, h), (float)dt);
                overlay.Draw(new Vector2(window.Size.W, window.Size.H));
                imgui.Render((w, h));
                return;
            }
            if (overlayShown)
            {
                overlayShown = false;
                overlay.Hidden();
            }
            ui.Scale = machine.UiScale;
            var palette = app.Settings.Player.ColorBlindStrings ? StringPalette.ColorBlind : StringPalette.Standard;
            if (!ReferenceEquals(ui.Theme.Strings, palette)) ui.Theme = ui.Theme with { Strings = palette };
            ui.Begin(w, h, (float)dt, pointerScale: (float)w / Math.Max(1, window.Size.W));
            screens.Draw(ui);
            ui.End();
            renderer.Draw(ui.Draw, w, h);
        }, () => shell.Quit);

        // Before the window (and its graphics context) goes away.
        screens.Clear(ui);
        overlay.ReleaseGraphics();
    }

    /// <summary>Turns what goes wrong in the background into toasts: the audio failing to start, a device unplugged.</summary>
    private sealed class Notices(AppHost app, Ui.Ui ui)
    {
        private string? _engineError, _saveError, _songError;
        private bool _input = true, _output = true;

        public void Update()
        {
            var engine = app.Engine;
            if (Changed(ref _engineError, engine.Error) is { } error) ui.Toast($"{ui.Strings["toast.audio.failed"]}: {error}", ToastKind.Error, 8);
            if (Changed(ref _saveError, app.Settings.SaveError) is { } save) ui.Toast($"{ui.Strings["toast.settings.save"]}: {save}", ToastKind.Error, 8);
            if (Changed(ref _songError, app.Session.Error) is { } song) ui.Toast($"{ui.Strings["toast.song.audio"]}: {song}", ToastKind.Error, 8);

            // Unplugged and plugged back while the audio runs (the engine reconnects by itself).
            ref readonly var status = ref engine.Status;
            var player = app.Settings.ActivePlayer;
            var input = !engine.IsRunning || player >= status.InputCount || status.Inputs[player].Connected != 0;
            var output = !engine.IsRunning || status.OutputConnected != 0;
            if (input != _input) ui.Toast(ui.Strings[input ? "toast.input.back" : "toast.input.lost"], input ? ToastKind.Good : ToastKind.Warning);
            if (output != _output) ui.Toast(ui.Strings[output ? "toast.output.back" : "toast.output.lost"], output ? ToastKind.Good : ToastKind.Warning);
            _input = input;
            _output = output;
        }

        /// <summary>The new message when it differs from the last one seen, else null.</summary>
        private static string? Changed(ref string? seen, string? now)
        {
            if (now == seen) return null;
            seen = now;
            return now;
        }
    }
}
