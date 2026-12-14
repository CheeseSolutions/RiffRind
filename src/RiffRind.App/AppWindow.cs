using System.Numerics;
using CheeseSolutions.Theme;
using RiffRind.App.Screens;
using RiffRind.App.Screens.Guitar;
using RiffRind.AppCore;
using RiffRind.Audio.Engine;
using RiffRind.Music;
using RiffRind.Render;
using RiffRind.Ui;
using RiffRind.Ui.Guitar;

namespace RiffRind.App;

/// <summary>
/// The app's window: the screens (main menu → songs → play, settings) drawn with <see cref="RiffRind.Ui"/>
/// (ADR 0012). F11 switches fullscreen.
/// </summary>
internal static class AppWindow
{
    /// <summary>Sends the window's events to the screens, except the keys that are the window's own.</summary>
    private sealed class Events(NavInput screens, Keyboard.PcKeyboard notes) : IWindowEvents
    {
        public bool ToggleFullscreen;
        /// <summary>The files and folders dropped on the window since they were last taken.</summary>
        public readonly List<string> Dropped = [];
        /// <summary>When an event happened (<see cref="KeyTimes.TimeOf"/>).</summary>
        public KeyTimes? Times;
        /// <summary>The mouse is nobody's: while pictures are taken for comparison (RIFFRIND_STILLS,
        /// RIFFRIND_SCREENSHOT), a pointer that happens to rest over the window must not light a button up.</summary>
        public bool IgnorePointer;

        public void Handle(in InputEvent e)
        {
            if (e is { Kind: InputKind.KeyDown, Repeat: false, Key: Key.F11 }) { ToggleFullscreen = true; return; }
            if (e is { Kind: InputKind.Drop, Text: { } dropped }) { Dropped.Add(dropped); return; }
            // While notes are played on the computer's keys, the rows' keys are notes and nobody else's.
            // (Nor does another window taking the focus pause the song a picture is taken of.)
            if (IgnorePointer && e.Kind is InputKind.PointerMove or InputKind.PointerDown or InputKind.PointerUp or InputKind.PointerLeave or InputKind.FocusLost) return;
            if (Times is not null && notes.Handle(e, Times.TimeOf(e))) return;
            screens.Handle(e);
        }
    }

    /// <summary>The names <see cref="StartOptions.Screen"/> takes (learn:&lt;lesson&gt;[:&lt;step&gt;] opens a lesson,
    /// reference:&lt;page&gt; a page). songdetails, songtones, sync, play, practice and pause are of the last song played;
    /// tunings, tuningedit and intonation are of the first seat.</summary>
    public static readonly string[] StartScreens =
    [
        "songs", "learn", "reference", "settings", "details", "studio", "tuner", "tunings", "tuningedit", "intonation", "profiles", "gear",
        "look", "keyslook", "setup", "latency", "guitar", "folders", "songdetails", "songtones", "sync", "play", "practice", "pause", "folder",
    ];

    private static string DropWords(DropKind kind) => kind switch
    {
        DropKind.SongFolder => "drop.folder",
        DropKind.Song => "drop.song",
        DropKind.Known => "drop.known",
        DropKind.AmpModel => "drop.amp",
        DropKind.Unknown => "drop.unknown",
        _ => "drop.failed",
    };

    /// <summary>The smallest the window goes: below it the screens' text is too small to read (they scale with its height).</summary>
    private const int MinWidth = 800, MinHeight = 450;

    /// <summary>The window with the screens, starting on <see cref="StartOptions.Screen"/> (one of <see cref="StartScreens"/>) instead of the main menu.</summary>
    public static void Run(AppHost app, StartOptions options)
    {
        var startScreen = options.Screen;
        if (startScreen is not null && !StartScreens.Contains(startScreen.Split(':')[0]))
            throw new ArgumentException($"--screen {startScreen}: no such screen (one of: {string.Join(", ", StartScreens)})");
        // The size it was closed at; pictures are taken at the designed size.
        var kept = app.Settings.Machine;
        var remembers = !options.TakesPictures;
        var size = remembers && kept is { WindowWidth: >= MinWidth, WindowHeight: >= MinHeight } ? (W: kept.WindowWidth, H: kept.WindowHeight) : (W: 1280, H: 720);
        using var window = new GameWindow(CheeseApp.Name, size.W, size.H, options.Vsync, app: (CheeseApp.Name, CheeseApp.Version, CheeseApp.Id), framed: true)
        {
            MinimumSize = (MinWidth, MinHeight),
        };
        if (remembers && kept.WindowMaximized) window.ToggleMaximize();
        using var font = new Font();
        using var renderer = new DrawListRenderer(window.Renderer, font);
        var ui = new Gui(font) { Frame = new WindowFrame(window, stills: options.Stills is not null) };
        ui.Strings.Add(Texts.English);
        // Lesson texts as their lessons write them (taking Curriculum.English would build every lesson first: ~15 s).
        ui.Strings.Fallback = Learn.Curriculum.Words;
        UiAssets.Load(window.Renderer, ui);
        if (UiAssets.Logo() is { } logo) window.Icon = logo;
        ui.Clipboard = new WindowClipboard();
        ui.Animate = !options.TakesPictures;
        var screens = new ScreenStack();
        var pcKeys = new Keyboard.PcKeyboard();
        var events = new Events(ui.Input, pcKeys)
        {
            IgnorePointer = options.TakesPictures,
        };
        var keys = events.Times = new KeyTimes(events, Monotonic.NowNs);
        var art = new AlbumArt(app.Songs, app.Settings.Paths.ArtDirectory, window.Renderer) { Immediate = options.TakesPictures };
        var themes = new ThemeLibrary(app.Settings.Paths.ThemesDirectory);
        // The colours: the start option (screenshots), else the setting; System follows the desktop as it changes.
        PaletteVariant Variant() => options.Variant ?? app.Settings.Machine.ColorScheme switch
        {
            ColorScheme.Dark => PaletteVariant.Dark,
            ColorScheme.Light => PaletteVariant.Light,
            ColorScheme.HighContrast => PaletteVariant.HighContrast,
            _ => Theme.SystemVariant(GameWindow.SystemPrefersDark),
        };
        themes.Basis = Theme.For(Variant());
        themes.Update(app.Settings.Machine.Theme, 0);
        ui.Theme = themes.Current;
        var updates = new AppUpdates(app.Settings, options.CannedUpdate is { } canned ? AppUpdates.Canned(canned) : null);
        var shell = new ShellContext(app, ui, screens, window, font, keys, pcKeys) { Seek = options.Seek, Themes = themes, Art = art, Updates = updates };
        app.Notes.Add(pcKeys);

        screens.Push(new MainMenuScreen(shell));
        // The first start of a new version says what's new, once; then a quiet check (none for screenshots).
        if (!options.TakesPictures || options.CannedUpdate is not null)
        {
            if (updates.TakeWhatsNew() is var (version, notes)) screens.Push(new WhatsNewScreen(shell, version, notes));
            updates.CheckOnStartup();
        }
        if (startScreen == "songs") screens.Push(new SongsScreen(shell));
        if (startScreen is not null && startScreen.StartsWith("learn", StringComparison.Ordinal))
        {
            screens.Push(new LearnScreen(shell));
            // --screen learn:<lesson id>[:<step>] opens a lesson (at a step: screenshots).
            var parts = startScreen.Split(':');
            if (parts.Length > 1 && Learn.Curriculum.Find(parts[1]) is { Ready: true } lesson)
                screens.Push(new LessonScreen(shell, lesson, 0, parts.Length > 2 && int.TryParse(parts[2], out var step) ? step - 1 : -1));
        }
        if (startScreen is not null && startScreen.StartsWith("reference", StringComparison.Ordinal))
        {
            // --screen reference[:chords|scales|intervals|keys]
            var page = startScreen.Split(':') is [_, var name] && Enum.TryParse<ReferenceScreen.Page>(name, true, out var p) ? p : ReferenceScreen.Page.Chords;
            screens.Push(new LearnScreen(shell));
            screens.Push(new ReferenceScreen(shell, page));
        }
        if (startScreen is "settings" or "details") screens.Push(new SettingsScreen(shell));
        if (startScreen == "details") screens.Push(new DetailsScreen(shell));
        if (startScreen == "studio") screens.Push(new StudioScreen(shell));
        if (startScreen == "folder") // (the folder browser, for its still)
            screens.Push(new FolderScreen(shell, shell.T("record.folder.browse"), shell.App.Settings.Machine.RecordingFolder, _ => { }));
        if (startScreen is "tuner" or "tunings" or "tuningedit" or "intonation") screens.Push(new TunerScreen(shell));
        if (startScreen is "tunings" or "tuningedit" or "intonation" && app.Settings.Roster.Seats is [var first, ..])
        {
            if (startScreen == "tunings") Panels.Pickers.Tuning(shell, first.Gear.Id, sameInstrument: false);
            if (startScreen == "tuningedit") screens.Push(new TuningEditScreen(shell, first.Gear.Id, app.Settings.Machine.TuningOf(first.Gear), editing: false));
            if (startScreen == "intonation") screens.Push(new IntonationScreen(shell, 0));
        }
        if (startScreen == "profiles") screens.Push(new ProfilesScreen(shell));
        if (startScreen == "gear") screens.Push(new GearScreen(shell));
        if (startScreen == "look")
        {
            screens.Push(new ProfilesScreen(shell));
            var seated = app.Settings.Roster.Seats.Count > 0 ? app.Settings.Roster.Seats[0] : null;
            var lookGear = seated?.Gear ?? (app.Settings.Machine.Gears is [var firstGear, ..] ? firstGear : null);
            screens.Push(Panels.InstrumentUi.LookScreen(lookGear?.Instrument.Kind ?? Music.InstrumentKind.Guitar, shell, (seated?.Profile ?? app.Settings.Profiles[0]).Id, lookGear?.Id));
        }
        if (startScreen == "keyslook")
        {
            screens.Push(new ProfilesScreen(shell));
            screens.Push(Panels.InstrumentUi.LookScreen(Music.InstrumentKind.Keyboard, shell, app.Settings.Profiles[0].Id, null));
        }
        if (startScreen is "latency" or "guitar" or "folders")
            screens.Push(new SetupScreen(shell, startScreen switch { "latency" => SetupScreen.Step.Latency, "guitar" => SetupScreen.Step.Instrument, _ => SetupScreen.Step.Songs }));
        // The first start (no output chosen yet), or asked for.
        var machineAtStart = app.Settings.Machine;
        if (startScreen == "setup" || (startScreen is null && !machineAtStart.SetupDone && !machineAtStart.IsConfigured))
            screens.Push(new SetupScreen(shell));
        // (A practice run opens paused: that is the pause screen.)
        var openLast = startScreen is "play" or "practice" or "pause";
        var tonesOfLast = startScreen == "songtones";
        SongLoad? tonesLoad = null;
        var detailsOfLast = startScreen == "songdetails";
        var syncOfLast = startScreen == "sync";

        app.Start();
        var notices = new Notices(app, ui);
        // RIFFRIND_STILLS=<folder>[;<lesson id prefix>]: every lesson step with a figure, one still each, then quit
        // (tools/RiffRind.Shots --only learn).
        var stills = options.Stills is { } stillsOf ? new LessonStills(shell, stillsOf) : null;
        // Every seat's guitar presses buttons.
        var guitars = new GuitarNavigator[EngineAbi.MaxInputs];
        for (var k = 0; k < guitars.Length; k++) guitars[k] = new GuitarNavigator(app.Engine, app.Settings, k);
        var plucked = new List<int>(8);
        var wake = new GuitarWake();
        var fullscreen = false;
        IReadOnlyList<int>? namedStrings = null; // the open strings the hint bar's names are for
        string[]? stringNames = null;
        AppLoop.Run(options, window, keys, () => new Vector3(ui.Theme.Background.X, ui.Theme.Background.Y, ui.Theme.Background.Z), app.Update, dt =>
        {
            app.Update();
            art.Update();
            shell.Update(dt);
            notices.Update();
            var machine = app.Settings.Machine;
            // What was dropped on the window: taken where it belongs, and said.
            foreach (var dropped in events.Dropped)
            {
                var drop = Drops.Take(app.Settings, app.Songs, app.Paths, dropped, AppPaths.DefaultSongsFolder);
                ui.Toast(shell.T(DropWords(drop.Kind), ("name", drop.Name)), drop.Kind is DropKind.Unknown or DropKind.Failed ? ToastKind.Warning : ToastKind.Good, 5);
            }
            events.Dropped.Clear();
            if (events.ToggleFullscreen)
            {
                events.ToggleFullscreen = false;
                app.Settings.Set(machine = machine with { Fullscreen = !machine.Fullscreen });
            }
            if (machine.Fullscreen != fullscreen) window.Fullscreen = fullscreen = machine.Fullscreen;
            // (The size to come back to: the one it has while it is neither maximized nor the whole screen.)
            if (!fullscreen && !window.Maximized) size = window.Size;
            if (openLast && shell.LastSong is { } last)
            {
                openLast = false;
                shell.Open(last, practice: startScreen is "practice" or "pause");
            }

            if (detailsOfLast && shell.LastSong is { } shown)
            {
                detailsOfLast = false;
                screens.Push(new SongDetailsScreen(shell, shown, app.LoadSong(shown)));
            }

            if (tonesOfLast && shell.LastSong is { } toned)
            {
                tonesLoad ??= app.LoadSong(toned);
                if (tonesLoad.Finished(out var song, out _))
                {
                    tonesOfLast = false;
                    screens.Push(new SongsScreen(shell));
                    screens.Push(new SongTonesScreen(shell, toned, song, song is { Parts: [var part, ..] } ? [part] : []));
                }
            }

            if (syncOfLast && shell.LastSong is { } synced)
            {
                syncOfLast = false;
                screens.Push(new SongSyncScreen(shell, synced, app.LoadChart(synced)));
            }

            // The guitars press buttons, except while they play a song or text is typed, and while their controls
            // are asleep (GuitarWake): then they only listen for the wake-up. G switches by hand.
            var listen = !shell.InstrumentsBusy && !ui.WantsText;
            // (Asked for during the last frame: the rows are notes from the next key on.)
            pcKeys.Capture = shell.InstrumentsBusy && !ui.WantsText;
            shell.InstrumentsBusy = false;
            var seconds = Environment.TickCount64 / 1000.0;
            if (!listen)
            {
                wake.Rest(seconds);
            }
            else if (ui.Input.KeyPressed(Key.G, KeyMods.None) && !ui.AcceptsText)
            {
                wake.Toggle(seconds);
                ui.Toast(ui.Strings[wake.Awake ? "toast.guitar.awake" : "toast.guitar.asleep"], ToastKind.Info, wake.Awake ? 3 : 6);
            }
            wake.Update(seconds);
            IReadOnlyList<int>? strings = null;
            var wasAwake = wake.Awake;
            for (var k = 0; k < guitars.Length; k++)
            {
                var guitar = guitars[k];
                // (Only an instrument that is listened to has strings to pluck.)
                guitar.Enabled = listen && k < app.Settings.Roster.Seats.Count && Instruments.Of(app.Settings.Roster.Seats[k].Gear).ListenedTo;
                plucked.Clear();
                guitar.Update(plucked);
                foreach (var s in plucked)
                    if (wake.Pluck(k, s, guitar.Strings.Count, seconds) && GuitarButtons.Action(s, guitar.Strings.Count) is { } action) ui.Input.Push(action);
                if (guitar.Listening) strings ??= guitar.Strings;
            }
            if (wake.Awake && !wasAwake) ui.Toast(ui.Strings["toast.guitar.awake"], ToastKind.Good, 3);
            var asleep = strings is not null && !wake.Awake;
            if (!ReferenceEquals(strings, namedStrings))
            {
                namedStrings = strings;
                stringNames = strings is null ? null : [.. strings.Select(m => Notes.PitchClass(m, signs: true))];
            }
            ui.GuitarStrings = wake.Awake ? stringNames : null;

            var (w, h) = window.FramebufferSize;
            ui.Scale = machine.UiScale;
            // The menus are shared: the colour-blind palette as soon as anyone playing needs it.
            var palette = app.Settings.Roster.Seats.Count == 0 ? ShellContext.PaletteOf(app.Settings.Profiles[0]) : StringPalette.Standard;
            foreach (var seat in app.Settings.Roster.Seats)
                if (seat.Profile.Guitar.ColorBlindStrings) palette = StringPalette.ColorBlind;
            // The theme is live: another one chosen, or its file saved, shows in this frame.
            themes.Basis = Theme.For(Variant());
            if (themes.Update(app.Settings.Machine.Theme, dt) || !ReferenceEquals(ui.Theme.Strings, palette)) ui.Theme = themes.Current with { Strings = palette };
            updates.Tick();
            if (updates.NoteIsNew && updates.LastNote is { } note)
            {
                updates.NoteIsNew = false;
                ui.Toast(note, ToastKind.Info, 6);
            }
            ui.Begin(w, h, (float)dt, pointerScale: (float)w / Math.Max(1, window.Size.W));
            screens.Draw(ui);
            if (asleep)
            {
                // In the hint bar, where the string chips would be.
                var bar = new RectF(ui.Width - 560, ui.Height - ui.Theme.HintBarHeight, 548, ui.Theme.HintBarHeight);
                ui.TextIn(bar, ui.Strings["guitar.asleep"], ui.Theme.TextDim, TextStyle.Small, Align.Right);
            }
            ui.End();
            window.TextCursor = ui.OverText;
            window.TextInput = ui.AcceptsText; // characters only at a text field
            if (ui.WantsText)
            {
                var px = (float)Math.Max(1, window.Size.W) / w;
                window.SetTextArea(ui.TextArea.X * px, ui.TextArea.Y * px, ui.TextArea.W * px, ui.TextArea.H * px);
            }
            renderer.Draw(ui.Draw, w, h);
        }, () => shell.Quit || stills is { Done: true }, stills is null ? null : stills.Next);

        if (remembers)
            app.Settings.Set(app.Settings.Machine with { WindowWidth = size.W, WindowHeight = size.H, WindowMaximized = !fullscreen && window.Maximized });
        // Before the window (and its graphics context) goes away.
        screens.Clear(ui);
        UiAssets.Release(window.Renderer, ui);
        art.Release();
        foreach (var guitar in guitars) guitar.Dispose();
    }

    private sealed class WindowClipboard : IClipboard
    {
        public string Text { get => GameWindow.ClipboardText; set => GameWindow.ClipboardText = value; }
    }

    /// <summary>Turns what goes wrong in the background into toasts: the audio failing to start, a device unplugged.</summary>
    private sealed class Notices(AppHost app, Gui ui)
    {
        private string? _engineError, _songError;
        private Problem? _saveProblem, _loadProblem;
        private bool _output = true;
        private IReadOnlyList<Seat>? _seats;

        public void Update()
        {
            var engine = app.Engine;
            if (Changed(ref _loadProblem, app.Settings.LoadProblem) is { } load) ui.Toast(Texts.Say(ui.Strings, load), ToastKind.Warning, 10);
            if (Changed(ref _engineError, engine.Error) is { } error) ui.Toast($"{ui.Strings["toast.audio.failed"]}: {error}", ToastKind.Error, 8);
            if (Changed(ref _saveProblem, app.Settings.SaveProblem) is { } save) ui.Toast(Texts.Say(ui.Strings, save), ToastKind.Error, 8);
            if (Changed(ref _songError, app.Session.Error) is { } song) ui.Toast($"{ui.Strings["toast.song.audio"]}: {song}", ToastKind.Error, 8);

            // A gear plugged in or pulled out; the output unplugged and back (the engine reconnects by itself).
            var seats = app.Settings.Roster.Seats;
            if (_seats is not null)
            {
                foreach (var seat in seats)
                    if (_seats.All(o => o.Gear.Id != seat.Gear.Id)) ui.Toast($"{seat.Gear.Name}: {ui.Strings["toast.gear.in"]} ({seat.Profile.Name})", ToastKind.Good);
                foreach (var seat in _seats)
                    if (seats.All(o => o.Gear.Id != seat.Gear.Id)) ui.Toast($"{seat.Gear.Name}: {ui.Strings["toast.gear.out"]}", ToastKind.Warning);
            }
            _seats = seats;
            ref readonly var status = ref engine.Status;
            var output = !engine.IsRunning || status.OutputConnected != 0;
            if (output != _output) ui.Toast(ui.Strings[output ? "toast.output.back" : "toast.output.lost"], output ? ToastKind.Good : ToastKind.Warning);
            _output = output;
        }

        /// <summary>The new message when it differs from the last one seen, else null.</summary>
        private static T? Changed<T>(ref T? seen, T? now) where T : class
        {
            if (Equals(now, seen)) return null;
            seen = now;
            return now;
        }
    }
}
