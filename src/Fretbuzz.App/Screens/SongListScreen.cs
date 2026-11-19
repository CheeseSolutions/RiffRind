using Fretbuzz.Render;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>The song list: search, pick a song and a part, play.</summary>
internal sealed class SongListScreen(ShellContext shell) : IScreen
{
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back"),
    ];

    private readonly TextBuffer _filter = new(64);
    private readonly List<LibraryEntry> _shown = [];
    private int _songsVersion = -1, _selected, _part;
    private string _filterSeen = "\0";
    private LibraryEntry? _details;
    private string[] _parts = [];
    private string _line1 = "", _line2 = "", _count = "";
    private (int Done, int Total, bool Scanning, int Shown) _countOf = (-1, -1, false, -1);

    public void Draw(Ui.Ui ui, bool active)
    {
        Refresh();
        var content = ui.Content.Inset(24, 20);
        var listWidth = MathF.Round(content.W * 0.62f);

        ui.BeginPanel(new RectF(content.X, content.Y, listWidth, content.H));
        ui.BeginRow([200, 0], 44);
        ui.TextIn(ui.Reserve(), shell.T("songs.title"), ui.Theme.Text, TextStyle.Title);
        ui.TextField(shell.T("songs.search"), _filter);
        ui.EndRow();
        ui.Space(4);
        var activated = -1;
        if (_shown.Count == 0) DrawEmpty(ui);
        else
        {
            ui.FocusByDefault();
            var range = ui.BeginList("songs", _shown.Count, ref _selected, ui.Remaining);
            Span<char> length = stackalloc char[12];
            for (var i = range.First; i < range.End; i++)
            {
                var song = _shown[i];
                if (ui.ListRow(i, out var row)) activated = i;
                var split = MathF.Round(row.W * 0.5f);
                ui.TextIn(new RectF(row.X, row.Y, split - 12, row.H), song.Title, ui.Theme.Text);
                ui.TextIn(new RectF(row.X + split, row.Y, row.W - split - 56, row.H), song.Artist, ui.Theme.TextDim);
                length.TryWrite($"{(int)song.Length / 60}:{(int)song.Length % 60:00}", out var n);
                ui.TextIn(new RectF(row.Right - 56, row.Y, 56, row.H), length[..n], ui.Theme.TextDim, TextStyle.Small, Align.Right);
            }
            ui.EndList();
        }
        ui.EndPanel();

        var selected = _selected >= 0 && _selected < _shown.Count ? _shown[_selected] : null;
        if (!ReferenceEquals(selected, _details)) Select(selected);
        ui.BeginPanel(new RectF(content.X + listWidth + 24, content.Y, content.W - listWidth - 24, content.H), frame: true);
        if (selected is not null)
        {
            ui.Label(selected.Title, TextStyle.Heading);
            ui.Label(selected.Artist);
            ui.Label(_line1, TextStyle.Small, dim: true);
            ui.Label(_line2, TextStyle.Small, dim: true);
            if (!selected.HasAudio) ui.Label(shell.T("songs.noaudio"), TextStyle.Small, dim: true);
            for (var w = 0; w < Math.Min(2, selected.Warnings.Count); w++)
                ui.TextIn(ui.Reserve(ui.Theme.SmallSize * 1.4f), selected.Warnings[w], ui.Theme.Warn, TextStyle.Small);
            ui.Space(8);
            if (_parts.Length > 0) ui.Choice(shell.T("songs.part"), ref _part, _parts);
            ui.BeginDisabled(shell.Opening || _parts.Length == 0);
            if (ui.Button(shell.Opening ? shell.T("songs.loading") : shell.T("songs.play"))) activated = _selected;
            ui.EndDisabled();
            if (ui.Button(shell.T("songs.details"))) shell.Screens.Push(new SongDetailsScreen(shell, selected, shell.App.LoadSong(selected)));
            // A chart that came without audio can get the player's own music.
            if ((!selected.HasAudio || selected.AudioAdded) && ui.Button(shell.T(selected.AudioAdded ? "songs.music.edit" : "songs.music.add")))
                shell.Screens.Push(new SongSyncScreen(shell, selected, shell.App.LoadChart(selected)));
        }
        ui.Space(Math.Max(0, ui.Remaining - 2 * ui.Theme.RowHeight));
        DrawCount(ui);
        ui.BeginDisabled(shell.App.Songs.Scanning);
        if (ui.Button(shell.T("songs.rescan"))) shell.App.Songs.Rescan();
        ui.EndDisabled();
        ui.EndPanel();

        if (activated >= 0 && activated < _shown.Count && !shell.Opening)
        {
            var entry = _shown[activated];
            shell.Open(entry, ReferenceEquals(entry, _details) && _part < entry.Tracks.Count ? entry.Tracks[_part].Name : null);
        }
        ui.HintBar(Hints);
        if (active && ui.Back()) shell.Screens.Pop();
    }

    /// <summary>Rebuilds the shown list when the library or the search text changed.</summary>
    private void Refresh()
    {
        if (_songsVersion == shell.SongsVersion && _filter.Span.SequenceEqual(_filterSeen)) return;
        var keep = _selected >= 0 && _selected < _shown.Count ? _shown[_selected].Key : shell.App.Settings.Player.PlaySong;
        _songsVersion = shell.SongsVersion;
        _filterSeen = _filter.ToString();
        _shown.Clear();
        foreach (var s in shell.Songs)
            if (_filterSeen.Length == 0 || s.Title.Contains(_filterSeen, StringComparison.OrdinalIgnoreCase)
                || s.Artist.Contains(_filterSeen, StringComparison.OrdinalIgnoreCase) || s.Album.Contains(_filterSeen, StringComparison.OrdinalIgnoreCase))
                _shown.Add(s);
        _selected = Math.Max(0, _shown.FindIndex(s => s.Key == keep));
    }

    private void Select(LibraryEntry? entry)
    {
        _details = entry;
        if (entry is null) { _parts = []; return; }
        _parts = [.. entry.Tracks.Select(t => $"{t.Name} · {SongSources.TuningName(t.Instrument, t.Tuning)}")];
        // The part played last time for the song played last time; else the first lead part.
        var player = shell.App.Settings.Player;
        var last = entry.Key == player.PlaySong ? entry.Tracks.FindIndex(t => t.Name == player.PlayTrack) : -1;
        var lead = entry.Tracks.FindIndex(t => t.Role == TrackRole.Lead && !t.IsAlternate);
        _part = last >= 0 ? last : Math.Max(0, lead);
        _line1 = entry.Album.Length == 0 ? "" : entry.Year > 0 ? $"{entry.Album} ({entry.Year})" : entry.Album;
        _line2 = $"{entry.Format} · {(int)entry.Length / 60}:{(int)entry.Length % 60:00}";
    }

    private void DrawEmpty(Ui.Ui ui)
    {
        if (shell.Songs.Count > 0) { ui.Label(shell.T("songs.nomatch"), dim: true); return; }
        ui.Label(shell.T("songs.none"), dim: true);
        ui.Label(Fretbuzz.AppCore.AppPaths.DefaultSongsFolder);
    }

    private void DrawCount(Ui.Ui ui)
    {
        var library = shell.App.Songs;
        var (done, total) = library.Progress;
        var now = (done, total, library.Scanning, _shown.Count);
        if (now != _countOf)
        {
            _countOf = now;
            _count = library.Scanning ? $"{shell.T("songs.scanning")} {done} / {total}" : $"{_shown.Count} {shell.T("songs.count")}";
        }
        ui.Label(_count, TextStyle.Small, dim: true);
    }
}
