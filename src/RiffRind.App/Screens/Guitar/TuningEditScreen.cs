using System.Numerics;
using RiffRind.AppCore;
using RiffRind.Audio.Engine;
using RiffRind.Music;
using RiffRind.Music.Guitar;
using RiffRind.Render;
using RiffRind.Songs;
using RiffRind.Ui;

namespace RiffRind.App.Screens.Guitar;

/// <summary>A custom tuning being made or changed: its name, the instrument, 4 to 8 strings and the note of each.</summary>
internal sealed class TuningEditScreen : IScreen
{
    private static readonly int Lowest = Notes.Parse("A0"), Highest = Notes.Parse("E5");
    private static readonly string[] NoteNames = [.. Enumerable.Range(Lowest, Highest - Lowest + 1).Select(m => Notes.Name(m, signs: true))];
    private readonly string[] _instruments;

    private readonly ShellContext _shell;
    private readonly string _gear;
    private readonly TextBuffer _name;
    private readonly string? _original;
    private readonly List<int> _strings;
    private readonly string[] _labels;
    private int _instrument;
    private string _nameSeen = "\0";
    private bool _valid, _clash;
    /// <summary>What the screen opened with (<see cref="Edited"/>): leaving with something else asks first.</summary>
    private readonly string _start;

    public TuningEditScreen(ShellContext shell, string gear, Tuning start, bool editing)
    {
        _gear = gear;
        _shell = shell;
        _name = new TextBuffer(editing ? start.Name : shell.T("tuner.custom.my", ("name", start.Name)), 64);
        _original = editing ? start.Name : null;
        _instrument = start.Instrument.Index;
        _strings = [.. start.Strings];
        _start = Edited();
        _labels = [.. Enumerable.Range(1, 8).Select(k => shell.T("tuner.string.label", ("n", k)))];
        _instruments = shell.InstrumentNames;
    }

    public void Draw(Gui ui, bool active)
    {
        var machine = _shell.App.Settings.Machine;
        if (!_name.Span.SequenceEqual(_nameSeen))
        {
            _nameSeen = _name.ToString();
            var name = _nameSeen.Trim();
            _clash = machine.TuningNameTaken(name, _original);
            _valid = name.Length > 0 && !_clash;
        }

        ui.PageHeader(_shell.T("tuner.custom.title"));
        ui.BeginPanel(ui.Column(760));
        ui.BeginScroll("tuning", ui.Remaining);
        ui.BeginGroup(_shell.T("tuner.tuning"));
        ui.FocusByDefault();
        ui.TextField(_shell.T("tuner.custom.name"), _name);
        ui.Choice(_shell.T("tuner.custom.instrument"), ref _instrument, _instruments);
        float count = _strings.Count;
        if (ui.Slider(_shell.T("tuner.custom.strings"), ref count, 4, 8, 1, "0"))
        {
            while (_strings.Count < count) _strings.Insert(0, Math.Max(Lowest, _strings[0] - 5)); // a new low string, a fourth down
            while (_strings.Count > count) _strings.RemoveAt(0);
        }
        ui.EndGroup();
        ui.BeginGroup(_shell.T("tuner.custom.order"));
        for (var i = 0; i < _strings.Count; i++)
        {
            ui.PushId(i);
            var note = Math.Clamp(_strings[i], Lowest, Highest) - Lowest;
            if (ui.Choice(_labels[_strings.Count - i - 1], ref note, NoteNames)) _strings[i] = Lowest + note;
            ui.PopId();
        }
        ui.EndGroup();
        if (_clash) ui.TextIn(ui.Reserve(ui.Theme.BodySize * 1.5f), _shell.T("tuner.custom.clash"), ui.Theme.Warn);
        ui.BeginActions(44);
        ui.BeginDisabled(!_valid);
        var save = ui.Button(_shell.T("tuner.custom.save"), primary: true);
        ui.EndDisabled();
        var cancel = ui.Button(_shell.T("tuner.custom.cancel"));
        ui.EndActions();
        ui.EndScroll();
        ui.EndPanel();
        ui.HintBar(NavHints.Form);

        if (save)
        {
            var saved = new CustomTuningData(_nameSeen.Trim(), Instrument.All[_instrument], string.Join(' ', _strings.Select(n => Notes.Name(n))));
            _shell.App.Settings.Set(machine.WithCustomTuning(saved, _original, forGear: _gear)); // the gear it was made for is in it from now on
        }
        var leave = !save && (cancel || (active && ui.Back()));
        if (save || (leave && Edited() == _start)) _shell.Screens.Pop();
        else if (leave) _shell.Confirm(_shell.T("tuner.custom.leave.ask"), _shell.T("tuner.custom.leave.lost"), _shell.T("tuner.custom.leave"), () => _shell.Screens.Pop());
    }

    /// <summary>Everything that can be changed here, as one value to compare.</summary>
    private string Edited() => $"{_name}|{_instrument}|{string.Join(' ', _strings)}";
}
