using RiffRind.App.Screens;
using RiffRind.AppCore;
using RiffRind.Ui;

namespace RiffRind.App.Panels;

/// <summary>
/// A folder as a setting, wherever one is chosen: its path in a field (typed or pasted; ~ and quotes are understood,
/// see <see cref="AppPaths.FromTyped"/>) and beside it the button that opens the folder browser
/// (<see cref="FolderScreen"/>). The path is taken when the typing ends; one that is no path is put back.
/// </summary>
/// <param name="reveal">Also a button that shows the folder in the desktop's file manager (where its files are what matters).</param>
internal sealed class FolderRow(ShellContext shell, string label, string browseTitle, bool reveal = false)
{
    private readonly TextBuffer _text = new(512);
    private string _shown = "\0";
    private string? _picked;

    /// <summary>
    /// Draws the row for the folder that is <paramref name="current"/> now. Returns the folder to change to (empty:
    /// none was given, the default one), or null while nothing changed.
    /// </summary>
    public string? Draw(Gui ui, string current)
    {
        var typing = ui.Typing(label);
        if (current != _shown && !typing)
        {
            _shown = current;
            _text.Set(current);
        }
        ui.BeginToolRow(reveal ? 2 : 1);
        ui.TextField(label, _text);
        if (ui.RowTool(Icon.Ellipsis, "browse", tip: shell.T("tip.browse"))) shell.Screens.Push(new FolderScreen(shell, browseTitle, current, folder => _picked = folder));
        if (reveal && ui.RowTool(Icon.FolderOpen, "reveal", tip: shell.T("tip.reveal")) && FileManager.OpenFolder(current) is { } failed) ui.Toast(failed, ToastKind.Error);
        ui.EndToolRow();
        if (_picked is { } picked)
        {
            _picked = null;
            return picked == current ? null : picked;
        }
        if (typing || ui.Typing(label) || _text.Span.SequenceEqual(current)) return null;
        var typed = AppPaths.FromTyped(_text.ToString());
        if (typed is null || typed == current)
        {
            _text.Set(current);
            return null;
        }
        return typed;
    }
}
