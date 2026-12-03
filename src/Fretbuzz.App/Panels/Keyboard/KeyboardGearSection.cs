using System.Numerics;
using Fretbuzz.App.Keyboard;
using Fretbuzz.App.Screens;
using Fretbuzz.AppCore;
using Fretbuzz.Music.Keyboard;
using Fretbuzz.Render;
using Fretbuzz.Ui;
using Fretbuzz.Ui.Keyboard;

namespace Fretbuzz.App.Panels.Keyboard;

/// <summary>
/// A keyboard's own setup on the Gear screen: the note device it is, how many keys it has, and (on the computer's
/// keys) a picture of which key plays what, lit as they are pressed.
/// </summary>
internal sealed class KeyboardGearSection(ShellContext shell) : IGearSection
{
    private string[] _deviceIds = [], _deviceNames = [];
    private readonly string[] _sizes = [.. KeyLayout.Sizes.Select(s => shell.T("keys.size", ("keys", s.Keys)))];
    private readonly string?[] _letters = new string?[128];
    private Func<int, Vector4?>? _lit;
    private Func<int, string?>? _letterOf;
    private NoteInput? _input;
    private int _lettersBase = -1;

    private string T(string key) => shell.T(key);

    public void Describe(Gear gear)
    {
        List<string> ids = [""], names = [T("settings.notset")];
        foreach (var device in shell.App.Notes.Devices)
        {
            ids.Add(device.Id);
            names.Add(device.Label ?? T("keys.device." + device.Id));
        }
        if (gear.Keys.Device.Length > 0 && !ids.Contains(gear.Keys.Device))
        {
            ids.Add(gear.Keys.Device);
            names.Add($"{gear.Keys.Device} {T("settings.missing")}");
        }
        (_deviceIds, _deviceNames) = ([.. ids], [.. names]);
    }

    public void Draw(Gui ui, Gear gear, Seat? seat)
    {
        var settings = shell.App.Settings;
        var device = Math.Max(0, Array.IndexOf(_deviceIds, gear.Keys.Device));
        if (ui.Choice(T("keys.device"), ref device, _deviceNames)) settings.Set(gear.OnDevice(_deviceIds[device]));
        var size = Math.Max(0, Array.FindIndex(KeyLayout.Sizes, s => s.Keys == gear.Keyboard.Count));
        if (ui.Choice(T("keys.size.label"), ref size, _sizes))
            settings.Set(gear with { Keyboard = gear.Keyboard with { Count = KeyLayout.Sizes[size].Keys, Lowest = KeyLayout.Sizes[size].Lowest } });
        // How the keys look to whoever plays this keyboard: ghost hands, finger numbers.
        if (ui.Button(T("keys.look")))
            shell.Screens.Push(InstrumentUi.LookScreen(Music.InstrumentKind.Keyboard, shell, seat?.Profile.Id ?? (gear.Profile.Length > 0 ? gear.Profile : settings.Profiles[0].Id), gear.Id));
        if (gear.Keys.Device != NoteDevices.PcKeyboard) return;

        // The computer's rows: which key plays what (named as on a US layout; the keys count by their place).
        var pc = shell.PcKeys;
        ui.Space(8);
        ui.Label(T("keys.pc.title"), TextStyle.Heading);
        ui.Paragraph(T("keys.pc.help"), TextStyle.Small, dim: true);
        if (pc.Base != _lettersBase)
        {
            _lettersBase = pc.Base;
            pc.Letters(_letters);
        }
        _input = seat is null ? null : shell.App.Notes.Of(seat.Index);
        _lit ??= pitch => _input?.Keys.IsDown(pitch) == true ? KeyboardPalette.Standard.Pressed : null;
        _letterOf ??= pitch => (uint)pitch < (uint)_letters.Length ? _letters[pitch] : null;
        var layout = new KeyLayout(pc.Base, pc.Base + PcKeyboard.Reach);
        var area = ui.Reserve(KeysFigure.HeightFor(620, layout));
        KeysFigure.Draw(ui, new RectF(area.X, area.Y, Math.Min(area.W, 620), area.H), layout, _lit, _letterOf);
        // Pressing them here plays them: the rows are notes while this gear is looked at.
        if (seat is not null) shell.InstrumentsBusy = true;
    }
}
