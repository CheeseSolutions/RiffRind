using RiffRind.Render;
using RiffRind.Ui;

namespace RiffRind.App.Screens;

/// <summary>
/// The question before something is deleted or lost, over the screen that asked: what happens, what is lost, the
/// deed in the accent's red and Cancel, which has the focus (Enter by habit loses nothing; Back cancels).
/// Open it with <see cref="ShellContext.Confirm"/>.
/// </summary>
internal sealed class ConfirmScreen(ShellContext shell, string title, string body, string deed, Action confirmed) : IScreen
{
    private const float DialogWidth = 480, ButtonsHeight = 44;

    public bool DrawsOver => true;

    public void Draw(Gui ui, bool active)
    {
        var theme = ui.Theme;
        ui.Draw.Rect(ui.Px(ui.Screen), theme.Scrim);
        var width = Math.Min(DialogWidth, ui.Width - 2 * theme.PageMargin);
        var inner = width - 2 * theme.Padding;
        var text = body.Length > 0 ? ui.ParagraphHeight(body, inner) + theme.Gap : 0;
        var height = 2 * theme.Padding + theme.HeadingSize * 1.6f + theme.Gap + text + theme.Gap + ButtonsHeight;
        ui.BeginPanel(new RectF((ui.Width - width) / 2, (ui.Height - height) / 2, width, height), frame: true);
        ui.Label(title, TextStyle.Heading);
        if (body.Length > 0) ui.Paragraph(body, dim: true);
        ui.Space(theme.Gap);
        ui.BeginRow([0, 0], ButtonsHeight);
        ui.FocusByDefault();
        var cancel = ui.Button(shell.T("confirm.cancel"));
        var done = ui.Button(deed, primary: true);
        ui.EndRow();
        ui.EndPanel();
        ui.HintBar(NavHints.Form);
        if (!active) return;
        if (done)
        {
            shell.Screens.Pop();
            confirmed();
        }
        else if (cancel || ui.Back())
        {
            shell.Screens.Pop();
        }
    }
}
