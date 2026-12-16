using RiffRind.App.Screens.Guitar;
using RiffRind.AppCore;
using RiffRind.Render;
using RiffRind.Songs;
using RiffRind.Songs.Library;
using RiffRind.Ui;
using RiffRind.Ui.Guitar;

namespace RiffRind.App.Screens;

/// <summary>
/// What the screens share: the application (<see cref="AppHost"/>), the UI, the screen stack and the window, plus
/// the two things more than one screen does: reading the song list and opening a song.
/// </summary>
internal sealed class ShellContext
{
    private volatile bool _scanned = true;
    private double _sinceRefresh;
    private SongLoad? _loading;
    private IReadOnlyList<string?>? _loadingParts;
    private bool _loadingPractice;

    public ShellContext(AppHost app, Gui ui, ScreenStack screens, GameWindow window, Font font, KeyTimes keys, App.Keyboard.PcKeyboard pcKeys)
    {
        Keys = keys;
        PcKeys = pcKeys;
        App = app;
        Ui = ui;
        Screens = screens;
        Window = window;
        Font = font;
        app.Songs.Scanned += () => _scanned = true; // from the scan's thread
        // (Which built-in songs are offered follows the gears.)
        app.Settings.Changed += previous => { if (!ReferenceEquals(previous.Gears, app.Settings.Machine.Gears)) _scanned = true; };
    }

    public AppHost App { get; }
    public Gui Ui { get; }
    public ScreenStack Screens { get; }
    public GameWindow Window { get; }
    public Font Font { get; }
    /// <summary>The songs' covers.</summary>
    public required AlbumArt Art { get; init; }
    /// <summary>The updater: the main menu's update strip, What's new, the Updates settings.</summary>
    public required AppUpdates Updates { get; init; }
    /// <summary>The themes to choose from; the chosen one is <see cref="MachineSettings.Theme"/>.</summary>
    public required ThemeLibrary Themes { get; init; }
    /// <summary>Key presses with the time they happened (latency tests tap with a key).</summary>
    public KeyTimes Keys { get; }
    /// <summary>The computer's keyboard as a note device.</summary>
    public App.Keyboard.PcKeyboard PcKeys { get; }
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

    /// <summary>The text <paramref name="key"/> with its {placeholders} filled (numbers written invariantly).</summary>
    public string T(string key, params (string Name, object Value)[] args) => Strings.Fill(T(key), args);

    /// <summary>The sentences the views write into the picture, from the string table (every view's are these).</summary>
    public Views.ViewTexts ViewTexts => _viewTexts ??= new(T("view.next"), T("view.firstnote"), T("view.score"), T("view.miss"), T("view.early"), T("view.late"),
        T("view.downto"), T("view.upto"), T("view.between"), T("view.atfret"), T("view.atfrets"), T("view.arpeggio"));
    private Views.ViewTexts? _viewTexts;

    /// <summary>What a gear without a tone of its own plays, as a choice: "The default (Clean)".</summary>
    public string DefaultToneChoice => T("gear.tone.default", ("name", App.Settings.Machine.DefaultTone));

    /// <summary>An instrument's name on screen.</summary>
    public string Name(Music.Instrument instrument) => T("instrument." + instrument.Id);
    /// <summary>A part's role on screen ("Lead", "Rhythm"...).</summary>
    /// <summary>
    /// Asks before something is deleted or lost: <paramref name="title"/> says what happens ("Delete the profile
    /// Anna?"), <paramref name="body"/> what goes with it, <paramref name="deed"/> names the button that does it.
    /// </summary>
    public void Confirm(string title, string body, string deed, Action confirmed) => Screens.Push(new ConfirmScreen(this, title, body, deed, confirmed));

    /// <summary>What a song's file format is called ("Guitar Pro" for <see cref="Songs.SongInfo.Format"/> "guitarpro").</summary>
    public string FormatName(string format) => T("format." + format);
    public string Name(Songs.PartRole role) => T("role." + role.ToString().ToLowerInvariant());
    /// <summary>The instruments' names in the order of <see cref="Music.Instrument"/>, for a choice.</summary>
    public string[] InstrumentNames => [.. Music.Instrument.All.Select(Name)];

    /// <summary>A song as a title shows it: "Artist – Title", or the title alone.</summary>
    public static string TitleOf(LibraryEntry entry) => entry.Artist.Length > 0 ? $"{entry.Artist} – {entry.Title}" : entry.Title;

    /// <summary>A problem AppCore reported, in words (<see cref="Texts.Say"/>).</summary>
    public string Say(Problem problem) => Texts.Say(Ui.Strings, problem);

    /// <summary>The string colours <paramref name="profile"/> wants.</summary>
    public static StringPalette PaletteOf(Profile profile) => profile.Guitar.ColorBlindStrings ? StringPalette.ColorBlind : StringPalette.Standard;

    /// <summary>
    /// Reads <paramref name="entry"/> in the background, then plays it on the Play screen (after the tuner, when a
    /// gear isn't in the tuning its part needs). <paramref name="parts"/>: the track's name per seat (null: what
    /// each profile played last, else the song's default). <paramref name="practice"/>: practice mode.
    /// </summary>
    /// <param name="loaded">The song, when it was read already.</param>
    public void Open(LibraryEntry entry, IReadOnlyList<string?>? parts = null, bool practice = false, Song? loaded = null)
    {
        if (_loading is not null) return;
        _loadingParts = parts;
        _loadingPractice = practice;
        _loading = loaded is null ? App.LoadSong(entry) : SongLoad.Of(entry, loaded);
    }

    /// <summary>Opens <paramref name="song"/> for practice on one section of the first player's part.</summary>
    public void Practice(LibraryEntry entry, Song song, IReadOnlyList<string?> parts, int section)
    {
        if (Opening) return;
        NextPractice = new PracticeStart(section);
        Open(entry, parts, practice: true, song);
    }

    /// <summary>
    /// A song's parts as a choice shows them: a guitar's with its tuning, another instrument's with what it is. A
    /// part the file doesn't name is called by what it is played on, numbered where there are several.
    /// </summary>
    public string[] PartNames(IReadOnlyList<PartSummary> parts)
    {
        var unnamed = parts.Count(t => t.Name.Length == 0);
        return [.. parts.Select((t, index) =>
        {
            var kind = t.Tuning.Length > 0 ? Music.Guitar.TuningPresets.NameOf(t.Instrument, t.Tuning) : Name(t.Instrument);
            return t.Name.Length > 0 ? T("songs.part.named", ("name", t.Name), ("kind", kind))
                : unnamed > 1 ? T("songs.part.numbered", ("kind", kind), ("n", index + 1)) : kind;
        })];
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


    /// <summary>
    /// Set by a screen while the instruments are played, not used to press buttons (a song is being played): plucked
    /// strings press nothing, and the computer's key rows are a keyboard's keys (<see cref="Keyboard.PcKeyboard"/>).
    /// Asked for again every frame it holds.
    /// </summary>
    public bool InstrumentsBusy { get; set; }

    /// <summary>
    /// Where the next practice starts, when a lesson opened it (docs/learn.md §7): its section (an index into the part's
    /// sections), the speed and the views the lesson forces. Taken by the Play screen.
    /// </summary>
    public PracticeStart? NextPractice { get; set; }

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
            Songs = [.. App.BuiltInSongs(), .. App.Songs.Songs];
            SongsVersion++;
        }

        // (Not while a screen is on its way out: the one that played the last song closes it when it leaves.)
        if (_loading is null || Screens.Changing || !_loading.Finished(out var song, out var error)) return;
        var entry = _loading.Entry;
        _loading = null;
        if (song is null)
        {
            Ui.Toast($"{T("songs.failed")}: {error}", ToastKind.Error, 8);
            return;
        }
        App.OpenSong(entry, song, _loadingParts);
        // A song that is opened starts at its top, whatever was played before it (--seek: from there).
        if (Seek is { } asked) App.Session.Clock?.Seek(asked); else App.Session.ToStart();
        Seek = null;
        var practice = _loadingPractice;
        void Play() => Screens.Push(new PlayScreen(this, practice));
        if (App.TuneUpsNeeded() is { Count: > 0 } needs) Screens.Push(new TuneUpScreen(this, needs, Play));
        else Play();
    }
}
