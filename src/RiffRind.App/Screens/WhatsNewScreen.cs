using RiffRind.Render;
using RiffRind.Ui;

namespace RiffRind.App.Screens;

/// <summary>
/// What's new (CheeseHub updater.md): the release notes of the version just installed, once, over the main menu.
/// The notes are the changelog's Markdown, shown as plain lines (headings without their #, items with a bullet).
/// </summary>
internal sealed class WhatsNewScreen(ShellContext shell, string version, string notes) : IScreen
{
    private const float DialogWidth = 640, ButtonsHeight = 44;
    private readonly string[] _lines = Plain(notes);

    public bool DrawsOver => true;

    /// <summary>The Markdown as lines to show: "### Fixed" → "Fixed", "- a fix" → "• a fix", no blank lines.</summary>
    internal static string[] Plain(string markdown) =>
    [
        .. markdown.Split('\n')
            .Select(l => l.TrimEnd())
            .Where(l => l.Length > 0)
            .Select(l => l.StartsWith('#') ? l.TrimStart('#').Trim() : l.StartsWith("- ", StringComparison.Ordinal) || l.StartsWith("* ", StringComparison.Ordinal) ? "• " + l[2..] : l),
    ];

    public void Draw(Gui ui, bool active)
    {
        var theme = ui.Theme;
        ui.Draw.Rect(ui.Px(ui.Screen), theme.Scrim);
        var width = Math.Min(DialogWidth, ui.Width - 2 * theme.PageMargin);
        var height = Math.Min(ui.Height - 2 * theme.PageMargin, 520);
        ui.BeginPanel(new RectF((ui.Width - width) / 2, (ui.Height - height) / 2, width, height), frame: true);
        ui.Label(shell.T("update.whatsnew", ("version", version)), TextStyle.Heading);
        ui.BeginScroll("whatsnew", Math.Max(0, ui.Remaining - ButtonsHeight - theme.Gap));
        foreach (var line in _lines) ui.Paragraph(line, line.StartsWith('•') ? TextStyle.Body : TextStyle.Emphasis);
        ui.EndScroll();
        ui.Space(theme.Gap);
        ui.BeginRow([0], ButtonsHeight);
        ui.FocusByDefault();
        var close = ui.Button(shell.T("update.close"), primary: true);
        ui.EndRow();
        ui.EndPanel();
        ui.HintBar(NavHints.Form);
        if (active && (close || ui.Back())) shell.Screens.Pop();
    }
}
