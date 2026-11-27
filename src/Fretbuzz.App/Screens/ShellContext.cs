using Fretbuzz.AppCore;
using Fretbuzz.Render;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>
/// What the screens share: the application (<see cref="AppHost"/>), the UI, the screen stack and the window, plus
/// the two things more than one screen does: reading the song list and opening a song.
/// </summary>
internal sealed class ShellContext
{
    private volatile bool _scanned = true;
    private double _sinceRefresh;
    private Task<(Song? Song, string? Error)>? _loading;
    private LibraryEntry? _loadingEntry;
    private IReadOnlyList<string?>? _loadingParts;
    private bool _loadingPractice;

    public ShellContext(AppHost app, Ui.Ui ui, ScreenStack screens, GameWindow window, Font font, KeyTimes keys)
    {
        Keys = keys;
        App = app;
        Ui = ui;
        Screens = screens;
        Window = window;
        Font = font;
        app.Songs.Scanned += () => _scanned = true; // from the scan's thread
    }

    public AppHost App { get; }
    public Ui.Ui Ui { get; }
    public ScreenStack Screens { get; }
    public GameWindow Window { get; }
    public Font Font { get; }
    /// <summary>Key presses with the time they happened (latency tests tap with a key).</summary>
    public KeyTimes Keys { get; }
    /// <summary>Set by a screen to close the app.</summary>
    public bool Quit { get; set; }
    /// <summary>--seek: where the next opened song starts (seconds).</summary>
    public double? Seek { get; set; }

    /// <summary>The library's songs, sorted. A new list (and a new <see cref="SongsVersion"/>) when a scan found something.</summary>
    public IReadOnlyList<LibraryEntry> Songs { get; private set; } = [];
    public int SongsVersion { get; private set; }
    /// <summary>A song is being read.</summary>
    public bool Opening => _loading is not null;

    public string T(string key) => Ui.Strings[key];

    /// <summary>The string colours <paramref name="profile"/> wants.</summary>
    public static StringPalette PaletteOf(Profile profile) => profile.ColorBlindStrings ? StringPalette.ColorBlind : StringPalette.Standard;

    /// <summary>
    /// Reads <paramref name="entry"/> in the background, then plays it on the Play screen (after the tuner, when a
    /// gear isn't in the tuning its part needs). <paramref name="parts"/>: the track's name per seat (null: what
    /// each profile played last, else the song's default). <paramref name="practice"/>: practice mode.
    /// </summary>
    /// <param name="loaded">The song, when it was read already.</param>
    public void Open(LibraryEntry entry, IReadOnlyList<string?>? parts = null, bool practice = false, Song? loaded = null)
    {
        if (_loading is not null) return;
        _loadingEntry = entry;
        _loadingParts = parts;
        _loadingPractice = practice;
        _loading = loaded is null ? App.LoadSong(entry) : Task.FromResult<(Song?, string?)>((loaded, null));
    }

    /// <summary>The song played last, if the library still has it.</summary>
    public LibraryEntry? LastSong
    {
        get
        {
            var key = App.Settings.Machine.LastSong;
            if (key.Length == 0) return null;
            foreach (var s in Songs) if (s.Key == key) return s;
            return null;
        }
    }

    /// <summary>Tunings a gear's player chose not to tune to before a song (gear id + tuning): not asked again until the app restarts.</summary>
    public HashSet<string> SkippedTunings { get; } = [];

    /// <summary>
    /// Set by a screen while plucked strings must not press buttons (a song is being played); asked for again every
    /// frame it holds.
    /// </summary>
    public bool GuitarBusy { get; set; }

    /// <summary>Seconds since the last frame.</summary>
    public float Dt { get; private set; }

    /// <summary>Every frame.</summary>
    public void Update(double dt)
    {
        Dt = (float)dt;
        // Asking the library for its songs sorts them: only after a scan, and now and then during one.
        _sinceRefresh += dt;
        if (_scanned || (App.Songs.Scanning && _sinceRefresh > 1))
        {
            _scanned = false;
            _sinceRefresh = 0;
            Songs = App.Songs.Songs;
            SongsVersion++;
        }

        if (_loading is not { IsCompleted: true } done) return;
        var (song, error) = done.Result;
        _loading = null;
        if (song is null)
        {
            Ui.Toast($"{T("songs.failed")}: {error}", ToastKind.Error, 8);
            return;
        }
        App.OpenSong(_loadingEntry!, song, _loadingParts);
        // A song that is opened starts at its top, whatever was played before it (--seek: from there).
        App.Session.Clock?.Seek(Seek ?? 0);
        Seek = null;
        var practice = _loadingPractice;
        void Play() => Screens.Push(new PlayScreen(this, practice));
        if (TuneUpScreen.Needed(this) is { Count: > 0 } needs) Screens.Push(new TuneUpScreen(this, needs, Play));
        else Play();
    }
}
