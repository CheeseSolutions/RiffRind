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
    private string? _loadingTrack;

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

    /// <summary>Reads <paramref name="entry"/> in the background, then plays it on the Play screen.</summary>
    public void Open(LibraryEntry entry, string? track)
    {
        if (_loading is not null) return;
        _loadingEntry = entry;
        _loadingTrack = track;
        _loading = App.LoadSong(entry);
    }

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
        App.OpenSong(_loadingEntry!, song, _loadingTrack);
        if (Seek is { } seek) App.Session.Clock?.Seek(seek);
        Seek = null;
        Screens.Push(new PlayScreen(this));
    }
}
