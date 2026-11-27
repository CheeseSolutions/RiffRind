using Fretbuzz.AppCore;
using Fretbuzz.Render;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>
/// Play (docs/flows.md): the songs on the left, with search, sort and "in my tuning"; the focused song on the right:
/// what it is, a part per seat, Play and Practice, and what is still missing (music, tones). Resting on a song plays
/// a preview. Confirm on a song moves into the panel; Back from the panel returns to the list.
/// </summary>
internal sealed class SongsScreen : IScreen
{
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back"),
    ];
    /// <summary>How long the focus rests on a song before it is read (and its preview starts).</summary>
    private const double RestSeconds = 0.5;

    private readonly ShellContext _shell;
    private readonly SongPreview _preview;
    private readonly TextBuffer _filter = new(64);
    private readonly List<LibraryEntry> _shown = [];
    private readonly string[] _sorts, _filters;
    private int _songsVersion = -1, _selected, _sort, _tuningFilter;
    private (int Sort, int Filter) _orderSeen = (-1, -1);
    private IReadOnlyList<Seat>? _seatsSeen;
    private IReadOnlyList<Profile>? _playersSeen;
    private string _filterSeen = "\0";
    private uint _listId;

    // The focused song.
    private LibraryEntry? _details;
    private string[] _partNames = [];
    private readonly int[] _parts = new int[Engine.EngineAbi.MaxInputs];
    private readonly string?[] _partsChosen = new string?[Engine.EngineAbi.MaxInputs];
    private readonly int[] _progressOf = [-1, -1, -1, -1];
    private int _progressVersion;
    private readonly string[] _progress = ["", "", "", ""];
    private string _line1 = "", _line2 = "", _line3 = "", _count = "", _tonesLabel = "";
    private (int Done, int Total, bool Scanning, int Shown) _countOf = (-1, -1, false, -1);
    private double _rested;
    private Task<(Song? Song, string? Error)>? _loading;
    private Song? _song;
    private int _tonesOpen = -1;
    private (int, int, int, int, MachineSettings?) _tonesOf;

    public SongsScreen(ShellContext shell)
    {
        _shell = shell;
        _preview = new SongPreview(shell.App);
        _sorts = [shell.T("songs.sort.title"), shell.T("songs.sort.artist")];
        _filters = [shell.T("songs.filter.all"), shell.T("songs.filter.tuning")];
    }

    private AppHost App => _shell.App;
    private string T(string key) => _shell.T(key);

    public void Leave() => _preview.Stop();

    public void Draw(Ui.Ui ui, bool active)
    {
        Refresh();
        var seats = App.Settings.Seats;
        var content = ui.Content.Inset(24, 20);
        var listWidth = MathF.Round(content.W * 0.56f);
        var theme = ui.Theme;

        ui.BeginPanel(new RectF(content.X, content.Y, listWidth, content.H));
        ui.BeginRow([200, 0], 44);
        ui.TextIn(ui.Reserve(), T("songs.title"), theme.Text, TextStyle.Title);
        ui.TextField(T("songs.search"), _filter);
        ui.EndRow();
        ui.BeginRow([0, 0]);
        ui.Choice(T("songs.sort"), ref _sort, _sorts);
        ui.Choice(T("songs.filter"), ref _tuningFilter, _filters);
        ui.EndRow();
        ui.Space(4);
        var activated = -1;
        var below = theme.RowHeight + theme.Gap;
        _listId = ui.Id("songs");
        if (_shown.Count == 0)
        {
            DrawEmpty(ui);
            ui.Space(Math.Max(0, ui.Remaining - below));
        }
        else
        {
            ui.FocusByDefault();
            var range = ui.BeginList("songs", _shown.Count, ref _selected, Math.Max(theme.RowHeight * 2, ui.Remaining - below));
            Span<char> length = stackalloc char[12];
            for (var i = range.First; i < range.End; i++)
            {
                var song = _shown[i];
                if (ui.ListRow(i, out var row)) activated = i;
                var split = MathF.Round(row.W * 0.5f);
                ui.TextIn(new RectF(row.X, row.Y, split - 12, row.H), song.Title, theme.Text);
                ui.TextIn(new RectF(row.X + split, row.Y, row.W - split - 56, row.H), song.Artist, theme.TextDim);
                length.TryWrite($"{(int)song.Length / 60}:{(int)song.Length % 60:00}", out var n);
                ui.TextIn(new RectF(row.Right - 56, row.Y, 56, row.H), length[..n], theme.TextDim, TextStyle.Small, Align.Right);
            }
            ui.EndList();
        }
        ui.BeginRow([0, 200]);
        DrawCount(ui);
        if (_shown.Count == 0) ui.FocusByDefault();
        if (ui.Button(T("songs.import"))) _shell.Screens.Push(new SetupScreen(_shell, SetupScreen.Step.Songs));
        ui.EndRow();
        ui.EndPanel();
        if (activated >= 0) ui.FocusNext(); // into the song's panel

        var selected = _selected >= 0 && _selected < _shown.Count ? _shown[_selected] : null;
        if (!ReferenceEquals(selected, _details) || !ReferenceEquals(seats, _seatsSeen) || !ReferenceEquals(App.Settings.Players, _playersSeen)) Select(selected, seats);
        Load(selected, active);

        ui.BeginPanel(new RectF(content.X + listWidth + 24, content.Y, content.W - listWidth - 24, content.H), frame: true);
        ui.BeginFocusGroup();
        if (selected is not null) DrawSong(ui, selected, seats);
        var inPanel = ui.EndFocusGroup();
        ui.EndPanel();

        ui.HintBar(Hints);
        if (!active || !ui.Back()) return;
        if (inPanel && _shown.Count > 0) ui.Focus = _listId; // back from the song to the list
        else _shell.Screens.Pop();
    }

    private void DrawSong(Ui.Ui ui, LibraryEntry song, IReadOnlyList<Seat> seats)
    {
        var theme = ui.Theme;
        ui.Label(song.Title, TextStyle.Heading);
        ui.Label(song.Artist);
        ui.Label(_line1, TextStyle.Small, dim: true);
        ui.Label(_line2, TextStyle.Small, dim: true);
        if (_line3.Length > 0) ui.Label(_line3, TextStyle.Small, dim: true);
        for (var w = 0; w < Math.Min(2, song.Warnings.Count); w++)
            ui.TextIn(ui.Reserve(theme.SmallSize * 1.4f), song.Warnings[w], theme.Warn, TextStyle.Small);
        ui.Space(8);
        ui.BeginScroll("song", ui.Remaining);

        if (_progressVersion != App.Progress.Version)
        {
            _progressVersion = App.Progress.Version;
            Array.Fill(_progressOf, -1);
        }
        // A part per player (one to watch when nobody plays).
        var players = App.Settings.Players;
        if (_partNames.Length > 0)
            for (var k = 0; k < Math.Max(1, players.Count); k++)
            {
                ui.PushId(k);
                if (ui.Choice(k < players.Count ? players[k].Name : T("songs.part"), ref _parts[k], _partNames))
                {
                    _tonesOpen = -1;
                    _progressOf[k] = -1;
                }
                ui.PopId();
                // How this profile has done on that part before.
                if (k < players.Count && _parts[k] < song.Tracks.Count)
                {
                    if (_progressOf[k] != _parts[k])
                    {
                        _progressOf[k] = _parts[k];
                        var done = App.Progress.Of(players[k].Id, SongTones.Key(song, song.Tracks[_parts[k]].Name));
                        _progress[k] = done is not { Plays: > 0 } ? ""
                            : $"{T("songs.best")} {done.Best * 100:0} % · {T("songs.last")} {done.Last * 100:0} % · {T("songs.plays")} {done.Plays}×";
                    }
                    if (_progress[k].Length > 0) ui.Label(_progress[k], TextStyle.Small, dim: true);
                }
            }
        ui.BeginDisabled(_shell.Opening || _partNames.Length == 0);
        ui.BeginRow([0, 0]);
        if (ui.Button(_shell.Opening ? T("songs.loading") : T("songs.play"), primary: true)) Open(song, practice: false);
        if (ui.Button(T("songs.practice"))) Open(song, practice: true);
        ui.EndRow();
        ui.EndDisabled();

        // What the song still needs.
        if (!song.HasAudio)
        {
            ui.Space(4);
            ui.Label(T("songs.noaudio"), TextStyle.Small, dim: true);
        }
        if ((!song.HasAudio || song.AudioAdded) && ui.Button(T(song.AudioAdded ? "songs.music.edit" : "songs.music.add")))
        {
            _preview.Stop();
            _shell.Screens.Push(new SongSyncScreen(_shell, song, App.LoadChart(song)));
        }
        if (_song is { } loaded)
        {
            CountTones(song, loaded, seats);
            if (_tonesOpen >= 0)
            {
                if (_tonesOpen > 0) ui.TextIn(ui.Reserve(theme.SmallSize * 1.4f), _tonesLabel, theme.Warn, TextStyle.Small);
                if (ui.Button(T("songs.tones")))
                {
                    _preview.Stop(); // the tones are listened to on their own (a covered list doesn't update its preview)
                    _shell.Screens.Push(new SongTonesScreen(_shell, song, loaded, Tracks(loaded, seats)));
                }
            }
        }
        if (ui.Button(T("songs.details"))) _shell.Screens.Push(new SongDetailsScreen(_shell, song, App.LoadSong(song)));
        ui.EndScroll();
    }

    private void Open(LibraryEntry song, bool practice)
    {
        _preview.Stop();
        var seats = Math.Max(1, App.Settings.Players.Count);
        for (var k = 0; k < seats; k++) _partsChosen[k] = _parts[k] < song.Tracks.Count ? song.Tracks[_parts[k]].Name : null;
        _shell.Open(song, new ArraySegment<string?>(_partsChosen, 0, seats).ToArray(), practice, _song);
    }

    /// <summary>The tracks the seats would play, as chosen now.</summary>
    private List<Track> Tracks(Song song, IReadOnlyList<Seat> seats)
    {
        var tracks = new List<Track>();
        for (var k = 0; k < Math.Max(1, App.Settings.Players.Count); k++)
            if (_parts[k] < song.Tracks.Count && !tracks.Contains(song.Tracks[_parts[k]])) tracks.Add(song.Tracks[_parts[k]]);
        return tracks;
    }

    /// <summary>How many tones of the chosen parts have no tone of the library yet (−1: the parts name no tones).</summary>
    private void CountTones(LibraryEntry entry, Song song, IReadOnlyList<Seat> seats)
    {
        var now = (_parts[0], _parts[1], _parts[2], _parts[3], App.Settings.Machine);
        if (_tonesOpen >= 0 && now == _tonesOf && App.Tones.Library.Version == _libraryVersion) return;
        _tonesOf = now;
        _libraryVersion = App.Tones.Library.Version;
        var named = 0;
        _tonesOpen = 0;
        foreach (var track in Tracks(song, seats))
        {
            named += track.ToneNames.Count;
            _tonesOpen += App.SongTones.Unassigned(SongTones.Key(entry, track), track.ToneNames);
        }
        if (named == 0) _tonesOpen = -1;
        _tonesLabel = $"{_tonesOpen} {T("songs.tones.open")}";
    }
    private int _libraryVersion = -1;

    /// <summary>Reads the focused song once the focus has rested on it; its preview plays from then on.</summary>
    private void Load(LibraryEntry? selected, bool active)
    {
        if (selected is null || !active || _shell.Opening)
        {
            _preview.Update(null);
            return;
        }
        _rested += _shell.Dt;
        if (_song is null && _loading is null && _rested >= RestSeconds) _loading = App.LoadSong(selected);
        if (_loading is { IsCompleted: true } done)
        {
            _loading = null;
            _song = done.Result.Song;
            if (_song is { } song)
            {
                var bpm = song.Tempos.Count > 0 ? song.Tempos[song.Tempos.Count / 2].Bpm : 0;
                _line3 = (bpm > 0 ? $"{bpm:0} BPM · " : "") + $"{song.Sections.Count} {T("songs.sections")}";
            }
        }
        _preview.Update(_song);
    }

    private void Refresh()
    {
        var seats = App.Settings.Seats;
        if (_songsVersion == _shell.SongsVersion && _filter.Span.SequenceEqual(_filterSeen) && _orderSeen == (_sort, _tuningFilter)
            && (_tuningFilter == 0 || ReferenceEquals(seats, _seatsSeen))) return;
        var keep = _selected >= 0 && _selected < _shown.Count ? _shown[_selected].Key : App.Settings.Machine.LastSong;
        _songsVersion = _shell.SongsVersion;
        _filterSeen = _filter.ToString();
        _orderSeen = (_sort, _tuningFilter);
        _shown.Clear();
        var machine = App.Settings.Machine;
        foreach (var s in _shell.Songs)
        {
            if (_filterSeen.Length > 0 && !s.Title.Contains(_filterSeen, StringComparison.OrdinalIgnoreCase)
                && !s.Artist.Contains(_filterSeen, StringComparison.OrdinalIgnoreCase) && !s.Album.Contains(_filterSeen, StringComparison.OrdinalIgnoreCase)) continue;
            // A song is "in my tuning" when a seat's gear can play one of its parts as it is tuned now.
            if (_tuningFilter == 1 && seats.Count > 0 && !seats.Any(seat =>
                {
                    var tuning = machine.TuningOf(seat.Gear);
                    return s.Tracks.Any(t => t.Instrument == seat.Gear.Instrument && t.Tuning.AsSpan().SequenceEqual(tuning.Strings));
                })) continue;
            _shown.Add(s);
        }
        if (_sort == 1) _shown.Sort(static (a, b) =>
        {
            var c = string.Compare(a.Artist, b.Artist, StringComparison.OrdinalIgnoreCase);
            return c != 0 ? c : string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase);
        });
        else _shown.Sort(static (a, b) => string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase));
        _selected = Math.Max(0, _shown.FindIndex(s => s.Key == keep));
    }

    private void Select(LibraryEntry? entry, IReadOnlyList<Seat> seats)
    {
        var same = ReferenceEquals(entry, _details);
        _details = entry;
        _seatsSeen = seats;
        _playersSeen = App.Settings.Players;
        if (!same)
        {
            _rested = 0;
            _loading = null;
            _song = null;
            _line3 = "";
        }
        _tonesOpen = -1;
        Array.Fill(_progressOf, -1);
        if (entry is null) { _partNames = []; return; }
        _partNames = [.. entry.Tracks.Select(t => $"{t.Name} · {SongSources.TuningName(t.Instrument, t.Tuning)}")];
        var names = entry.Tracks.Select(t => t.Name).ToList();
        var roles = entry.Tracks.Select(t => t.Role).ToList();
        for (var k = 0; k < _parts.Length; k++) _parts[k] = Math.Max(0, App.DefaultPart(entry, names, roles, k));
        _line1 = entry.Album.Length == 0 ? "" : entry.Year > 0 ? $"{entry.Album} ({entry.Year})" : entry.Album;
        _line2 = $"{entry.Format} · {(int)entry.Length / 60}:{(int)entry.Length % 60:00} · {entry.Tracks.Count} {T("songs.parts")}";
    }

    private void DrawEmpty(Ui.Ui ui)
    {
        if (_shell.Songs.Count > 0) { ui.Label(T("songs.nomatch"), dim: true); return; }
        ui.Label(T("songs.none"), dim: true);
        ui.Label(AppPaths.DefaultSongsFolder);
    }

    private void DrawCount(Ui.Ui ui)
    {
        var library = App.Songs;
        var (done, total) = library.Progress;
        var now = (done, total, library.Scanning, _shown.Count);
        if (now != _countOf)
        {
            _countOf = now;
            _count = library.Scanning ? $"{T("songs.scanning")} {done} / {total}" : $"{_shown.Count} {T("songs.count")}";
        }
        ui.TextIn(ui.Reserve(), _count, ui.Theme.TextDim, TextStyle.Small);
    }
}
