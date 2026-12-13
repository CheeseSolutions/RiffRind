using CheeseSolutions.Updater;
using RiffRind.Render;
using RiffRind.Ui;

namespace RiffRind.App.Screens;

/// <summary>
/// The update banner (CheeseHub updater.md) on the main menu, under its banner: "RiffRind 0.2.0 is available" with
/// Restart now / When I quit / Skip this version / Later on an installed copy; on a copy its package manager updates,
/// that a new version is out, its release page, Skip and Later. While it downloads: how far it is.
/// </summary>
internal static class UpdateStrip
{
    /// <summary>The strip's height when it shows (<see cref="Shows"/>), so the page under it moves down.</summary>
    public static float Height(Gui ui) => ui.Theme.RowHeight + 2 * ui.Theme.Padding;

    public static bool Shows(AppUpdates updates) => updates.Available is not null;

    public static void Draw(Gui ui, ShellContext shell, AppUpdates updates, RectF rect)
    {
        if (updates.Available is not { } update) return;
        var name = CheeseApp.Name;
        var text = updates.Downloading ? shell.T("update.downloading", ("name", name), ("version", update.Version), ("percent", updates.Progress))
            : updates.InApp ? shell.T("update.available", ("name", name), ("version", update.Version))
            : shell.T("update.notice", ("name", name), ("version", update.Version));
        string[] actions = updates.InApp
            ? [shell.T("update.restart"), shell.T("update.whenquit"), shell.T("update.skip"), shell.T("update.later")]
            : [shell.T("update.page"), shell.T("update.skip"), shell.T("update.later")];
        var widths = new float[actions.Length + 1];
        // (As Button sets them: the first, the primary one, in the heading's type.)
        for (var i = 0; i < actions.Length; i++)
            widths[i + 1] = MathF.Ceiling(ui.TextWidth(actions[i], i == 0 ? TextStyle.Heading : TextStyle.Body)) + 3 * ui.Theme.Padding;

        ui.BeginPanel(rect, frame: true);
        ui.PushId("update");
        ui.BeginRow(widths);
        ui.Label(text, TextStyle.Emphasis);
        ui.BeginDisabled(updates.Downloading);
        var chosen = -1;
        for (var i = 0; i < actions.Length; i++)
            if (ui.Button(actions[i], primary: i == 0)) chosen = i;
        ui.EndDisabled();
        ui.EndRow();
        ui.PopId();
        ui.EndPanel();

        if (updates.InApp)
        {
            switch (chosen)
            {
                case 0: updates.RestartNow(); break;
                case 1: updates.WhenIQuit(); break;
                case 2: updates.Skip(); break;
                case 3: updates.Dismiss(); break;
            }
        }
        else
        {
            switch (chosen)
            {
                case 0:
                    if (FileManager.OpenUrl(update.ReleaseUrl ?? AppUpdates.ReleasePage(update.Version)) is { } error) ui.Toast(error, ToastKind.Error);
                    break;
                case 1: updates.Skip(); break;
                case 2: updates.Dismiss(); break;
            }
        }
    }
}
