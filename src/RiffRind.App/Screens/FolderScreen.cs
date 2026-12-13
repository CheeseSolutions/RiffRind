using RiffRind.Render;
using RiffRind.Ui;

namespace RiffRind.App.Screens;

/// <summary>
/// The folder browser: where it is (the path), the way up and the folders in it; Enter or a second click goes into
/// one, "Choose this folder" takes the one that is shown, and a new folder can be made in it. Back leaves nothing
/// changed. Opened by <see cref="Panels.FolderRow"/>. Given a file pattern it picks a file instead: the files that
/// match are listed after the folders, and choosing one takes it.
/// </summary>
internal sealed class FolderScreen : IScreen
{
    private readonly ShellContext _shell;
    private readonly string _title, _newLabel;
    private readonly Action<string> _chosen;
    private readonly TextBuffer _new = new(128);
    private string _path = "";
    private string? _parent, _problem;
    private string[] _names = [], _files = [];
    private readonly string? _pattern;
    private readonly Icon _fileIcon;
    private int _selected;
    private const float FolderIcon = 18, NewWidth = 150;

    /// <param name="files">A file pattern (<c>*.json</c>): pick one of those files rather than a folder.</param>
    /// <param name="fileIcon">What the files are shown with.</param>
    public FolderScreen(ShellContext shell, string title, string start, Action<string> chosen, string? files = null, Icon fileIcon = Icon.List)
    {
        (_shell, _title, _chosen, _pattern, _fileIcon) = (shell, title, chosen, files, fileIcon);
        _newLabel = shell.T("folder.new");
        // The nearest folder that exists: the one asked for may not have been made yet.
        var at = start;
        while (at.Length > 0 && !Directory.Exists(at)) at = Path.GetDirectoryName(at) ?? "";
        Go(at.Length > 0 ? at : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), choose: null);
    }

    /// <summary>Shows <paramref name="path"/>'s folders, with <paramref name="choose"/> (a folder's name) as the chosen row.</summary>
    private void Go(string path, string? choose)
    {
        try
        {
            string[] names = [.. Directory.EnumerateDirectories(path).Select(d => Path.GetFileName(d)!).Where(n => !n.StartsWith('.')).Order(StringComparer.OrdinalIgnoreCase)];
            string[] files = _pattern is null ? [] : [.. Directory.EnumerateFiles(path, _pattern).Select(f => Path.GetFileName(f)!).Where(n => !n.StartsWith('.')).Order(StringComparer.OrdinalIgnoreCase)];
            (_path, _names, _files, _problem) = (path, names, files, null);
            _parent = Path.GetDirectoryName(path.TrimEnd(Path.DirectorySeparatorChar));
            if (string.IsNullOrEmpty(_parent)) _parent = null;
            _selected = Math.Max(0, choose is null ? 0 : Array.IndexOf(names, choose) + Offset);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            _problem = _shell.T("folder.unreadable", ("folder", path));
        }
    }

    /// <summary>The rows before the folders: the way up, where there is one.</summary>
    private int Offset => _parent is null ? 0 : 1;

    public void Draw(Gui ui, bool active)
    {
        var theme = ui.Theme;
        ui.PageHeader(_title);
        ui.BeginPanel(ui.Column(820));
        ui.TextIn(ui.Reserve(theme.HeadingSize * 1.6f), _path, theme.Text, TextStyle.Emphasis); // (as it is written: a path's case matters)
        if (_problem is not null) ui.TextIn(ui.Reserve(theme.SmallSize * 1.5f), _problem, theme.Warn, TextStyle.Small);
        var activated = -1;
        var count = _names.Length + _files.Length + Offset;
        ui.FocusByDefault();
        var range = ui.BeginList("folders", count, ref _selected, Math.Max(theme.RowHeight * 3, ui.Remaining - 2 * (theme.RowHeight + theme.Gap) - 8));
        for (var i = range.First; i < range.End; i++)
        {
            if (ui.ListRow(i, out var row)) activated = i;
            var up = i < Offset;
            var file = i - Offset - _names.Length;
            ui.Icon(up ? Icon.ChevronUp : file >= 0 ? _fileIcon : Icon.Folder, new RectF(row.X, row.CenterY - FolderIcon / 2, FolderIcon, FolderIcon), theme.TextDim);
            ui.TextIn(row with { X = row.X + FolderIcon + 10, W = row.W - FolderIcon - 10 }, up ? _shell.T("folder.up") : file >= 0 ? _files[file] : _names[i - Offset], up ? theme.TextDim : theme.Text);
        }
        ui.EndList();
        // A folder that isn't there yet is made here, and gone into (when a folder is what is picked).
        var make = false;
        if (_pattern is null)
        {
            ui.BeginRow([0, NewWidth]);
            ui.TextField(_newLabel, _new);
            ui.BeginDisabled(_new.Length == 0);
            make = ui.Button(_shell.T("folder.new.make"));
            ui.EndDisabled();
            ui.EndRow();
        }
        else if (_files.Length == 0)
        {
            ui.TextIn(ui.Reserve(theme.RowHeight), _shell.T("folder.nofiles", ("files", _pattern)), theme.TextDim, TextStyle.Small);
        }
        ui.BeginActions(44);
        var choose = _pattern is null && ui.Button(_shell.T("folder.choose"), primary: true);
        var cancel = ui.Button(_shell.T("confirm.cancel"));
        ui.EndActions();
        ui.EndPanel();
        ui.HintBar(NavHints.List);

        if (activated >= 0)
        {
            if (activated < Offset)
            {
                Go(_parent!, Path.GetFileName(_path.TrimEnd(Path.DirectorySeparatorChar)));
            }
            else if (activated - Offset < _names.Length)
            {
                Go(Path.Combine(_path, _names[activated - Offset]), choose: null);
            }
            else
            {
                _shell.Screens.Pop();
                _chosen(Path.Combine(_path, _files[activated - Offset - _names.Length]));
                return;
            }
        }
        if (make) Make();
        if (choose)
        {
            _shell.Screens.Pop();
            _chosen(_path);
        }
        else if (cancel || (active && ui.Back()))
        {
            _shell.Screens.Pop();
        }
    }

    private void Make()
    {
        var name = _new.ToString().Trim();
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) { _problem = _shell.T("folder.new.badname"); return; }
        try
        {
            var made = Path.Combine(_path, name);
            Directory.CreateDirectory(made);
            _new.Set("");
            Go(made, choose: null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _problem = _shell.T("folder.new.failed", ("folder", name)); }
    }
}
