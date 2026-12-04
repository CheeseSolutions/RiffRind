using System.Numerics;
using Fretbuzz.App.Screens;
using Fretbuzz.AppCore;
using Fretbuzz.Music.Keyboard;
using Fretbuzz.Render;
using Fretbuzz.Ui;
using Fretbuzz.Ui.Keyboard;

namespace Fretbuzz.App.Panels.Keyboard;

/// <summary>
/// The setup's keyboard step: nothing is measured (the keys report themselves); the player presses a few and sees
/// them light, which shows that the device is the right one.
/// </summary>
internal sealed class KeyboardSetupStep(ShellContext shell, int seat) : ISetupStep
{
    private readonly Func<int, Vector4?> _lit = pitch => shell.App.Notes.Of(seat).Keys.IsDown(pitch) ? KeyboardPalette.Standard.Pressed : null;
    private bool _heard;

    public string Title => "setup.keys";
    public bool Busy => true; // its keys are notes here, not shortcuts
    public void Cancel() { }
    public void Update() { }
    public void Dispose() { }

    public void Draw(Gui ui)
    {
        var settings = shell.App.Settings;
        var gear = settings.Roster.GearOf(seat);
        ui.Label(shell.T("setup.keys.1"), TextStyle.Small, dim: true);
        if (gear is null) { ui.Label(shell.T("seats.none.how"), dim: true); return; }
        var input = shell.App.Notes.Of(seat);
        _heard |= input.Keys.Down > 0;
        // (The keys there are to press: the computer's rows where they are now. A MIDI keyboard will say its own size.)
        var layout = new KeyLayout(shell.PcKeys.Base, shell.PcKeys.Base + App.Keyboard.PcKeyboard.Reach);
        var width = Math.Min(900, ui.Page.W - 48);
        var area = ui.Reserve(KeysFigure.HeightFor(width, layout));
        KeysFigure.Draw(ui, new RectF(area.X, area.Y, Math.Min(area.W, width), area.H), layout, _lit);
        ui.Space(4);
        ui.Label(shell.T(!input.Connected ? "setup.keys.nodevice" : _heard ? "setup.keys.heard" : "setup.keys.press"), TextStyle.Body, dim: !_heard);
    }
}
