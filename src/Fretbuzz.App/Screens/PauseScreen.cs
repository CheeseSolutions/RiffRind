using System.Numerics;
using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>The pause menu over the Play screen: resume, restart, settings, leave. Also shown when the song ends.</summary>
internal sealed class PauseScreen(ShellContext shell, bool ended) : IScreen
{
    private static readonly NavHint[] Hints = [new(NavAction.Up, "ui.hint.move"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "pause.resume")];

    public bool DrawsOver => true;

    public void Draw(Ui.Ui ui, bool active)
    {
        var clock = shell.App.Session.Clock;
        ui.Draw.Rect(ui.Px(ui.Screen), new Vector4(0, 0, 0, 0.6f));
        const float width = 360;
        var session = shell.App.Session;
        var tones = session.Song is { } song && session.TrackIndex >= 0 && song.Tracks[session.TrackIndex].ToneNames.Count > 0;
        var rows = (ended ? 4 : 5) + (tones ? 1 : 0);
        var height = ui.Theme.HeadingSize * 1.4f + rows * (ui.Theme.RowHeight + ui.Theme.Gap) + ui.Theme.Gap + 2 * ui.Theme.Padding;
        ui.BeginPanel(new RectF((ui.Width - width) / 2, (ui.Height - height) / 2, width, height), frame: true);
        ui.Label(shell.T(ended ? "pause.ended" : "pause.title"), TextStyle.Heading, align: Align.Center);
        ui.Space(ui.Theme.Gap);
        ui.FocusByDefault();
        var resume = !ended && ui.Button(shell.T("pause.resume"));
        if (ui.Button(shell.T("pause.restart")))
        {
            clock?.Seek(0);
            resume = true;
        }
        if (tones && ui.Button(shell.T("pause.tones"))) shell.Screens.Push(new SongTonesScreen(shell));
        if (ui.Button(shell.T("menu.tuner"))) shell.Screens.Push(new TunerScreen(shell));
        if (ui.Button(shell.T("pause.settings"))) shell.Screens.Push(new SettingsScreen(shell));
        if (ui.Button(shell.T("pause.leave"))) shell.Screens.Pop(2); // this menu and the Play screen
        ui.EndPanel();
        if (!ended) ui.HintBar(Hints);
        if (active && !ended && ui.Back()) resume = true;
        if (!resume) return;
        clock?.Play();
        shell.Screens.Pop();
    }
}
