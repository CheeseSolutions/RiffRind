using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>A row of a <see cref="PickerScreen"/>: its text, and what kind of thing it is (shown dimmed on the right).</summary>
internal readonly record struct PickItem(string Text, string Detail = "");

/// <summary>
/// Pick one of many: a list with a search field, for anything too long for a left/right choice (effects, presets,
/// amp models, tunings). Picking closes the screen and calls back with the item's index; Back closes it only.
/// </summary>
/// <param name="typed">
/// Makes an extra first row from the search text (e.g. "use this file" for a path that exists), or null for none;
/// picking that row calls back with -1 and the text.
/// </param>
internal sealed class PickerScreen(ShellContext shell, string title, IReadOnlyList<PickItem> items, Action<int, string> pick,
    Func<string, PickItem?>? typed = null, int selected = 0) : IScreen
{
    private static readonly NavHint[] Hints = [new(NavAction.Up, "ui.hint.move"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back")];

    private readonly TextBuffer _filter = new(512);
    private readonly List<int> _shown = [];
    private string _filterSeen = "\0";
    private PickItem? _typed;
    private int _selected;

    public void Draw(Ui.Ui ui, bool active)
    {
        Refresh();
        var content = ui.Content.Inset(24, 20);
        var width = Math.Min(760, content.W);
        ui.BeginPanel(new RectF(content.X + (content.W - width) / 2, content.Y, width, content.H));
        ui.Label(title, TextStyle.Title);
        ui.TextField(shell.T("songs.search"), _filter);
        var picked = -2;
        var offset = _typed is null ? 0 : 1;
        var count = _shown.Count + offset;
        if (count == 0) ui.Label(shell.T("picker.none"), dim: true);
        else
        {
            ui.FocusByDefault();
            var range = ui.BeginList("items", count, ref _selected, ui.Remaining);
            for (var i = range.First; i < range.End; i++)
            {
                var item = i < offset ? _typed!.Value : items[_shown[i - offset]];
                if (ui.ListRow(i, out var row)) picked = i < offset ? -1 : _shown[i - offset];
                var detail = item.Detail.Length == 0 ? 0 : Math.Min(row.W * 0.4f, ui.TextWidth(item.Detail, TextStyle.Small) + 12);
                ui.TextIn(new RectF(row.X, row.Y, row.W - detail, row.H), item.Text, ui.Theme.Text);
                if (detail > 0) ui.TextIn(new RectF(row.Right - detail, row.Y, detail, row.H), item.Detail, ui.Theme.TextDim, TextStyle.Small, Align.Right);
            }
            ui.EndList();
        }
        ui.EndPanel();
        ui.HintBar(Hints);
        if (picked > -2)
        {
            shell.Screens.Pop();
            pick(picked, _filterSeen);
        }
        else if (active && ui.Back()) shell.Screens.Pop();
    }

    /// <summary>A path as typed or pasted: quotes off, ~ as the home folder.</summary>
    public static string TypedPath(string typed)
    {
        var path = typed.Trim().Trim('"');
        return path.StartsWith('~') ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + path[1..] : path;
    }

    private void Refresh()
    {
        if (_filter.Span.SequenceEqual(_filterSeen)) return;
        var first = _filterSeen == "\0";
        _filterSeen = _filter.ToString();
        _shown.Clear();
        for (var i = 0; i < items.Count; i++)
            if (_filterSeen.Length == 0 || items[i].Text.Contains(_filterSeen, StringComparison.OrdinalIgnoreCase)
                || items[i].Detail.Contains(_filterSeen, StringComparison.OrdinalIgnoreCase))
                _shown.Add(i);
        _typed = _filterSeen.Length > 0 ? typed?.Invoke(_filterSeen) : null;
        _selected = first ? Math.Max(0, _shown.IndexOf(selected)) : 0;
    }
}
