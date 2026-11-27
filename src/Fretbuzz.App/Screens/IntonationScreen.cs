using Fretbuzz.AppCore;
using Fretbuzz.Music;
using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>
/// The set-up check (docs/flows.md, Tuner): whether a guitar stays in tune up the neck. String by string, the open
/// string and then the same string at the 12th fret, which should be exactly an octave higher. Sharp at the 12th
/// fret: the string is too short, the saddle goes back; flat: forward. It measures by itself as the notes are played.
/// </summary>
internal sealed class IntonationScreen : IScreen
{
    private static readonly NavHint[] Hints = [new(NavAction.Up, "ui.hint.move"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back")];

    private readonly ShellContext _shell;
    private readonly IntonationCheck _check;
    private readonly Tuning _tuning;
    private readonly string _title;
    private readonly string[] _rows, _names;
    private string _prompt = "";

    public IntonationScreen(ShellContext shell, int seat)
    {
        _shell = shell;
        var settings = shell.App.Settings;
        _check = new IntonationCheck(shell.App.Engine, settings, seat);
        _tuning = _check.Tuning;
        _title = seat < settings.Seats.Count ? $"{shell.T("intonation.title")} · {settings.Seats[seat].Gear.Name}" : shell.T("intonation.title");
        _rows = new string[_tuning.StringCount];
        _names = [.. _tuning.Strings.Select(m => Notes.Name(m, _tuning.PrefersFlats, signs: true))];
        Describe();
    }

    private string T(string key) => _shell.T(key);
    private bool Done => _check.Done;
    private string StringName(int index) => $"{T("tuner.string")} {_tuning.StringCount - index} ({_names[index]})";

    public void Leave() => _check.Dispose();

    /// <summary>The rows and the prompt in words, after a measurement.</summary>
    private void Describe()
    {
        for (var i = 0; i < _rows.Length; i++)
        {
            var name = StringName(i);
            var verdict = _check.Verdict(i);
            _rows[i] = double.IsNaN(_check.Open(i)) ? $"{name}:  –"
                : verdict == Intonation.Unmeasured ? $"{name}:  {T("intonation.open")} {_check.Open(i):+0;-0;0} cents"
                : $"{name}:  {_check.Offset(i):+0.0;-0.0;0.0} cents  ·  {T(verdict switch { Intonation.Fine => "intonation.fine", Intonation.Sharp => "intonation.sharp", _ => "intonation.flat" })}";
        }
        _prompt = Done ? T("intonation.done") : $"{StringName(_check.String)}: {T(_check.AtTwelfth ? "intonation.play.12" : "intonation.play.open")}";
    }

    public void Draw(Ui.Ui ui, bool active)
    {
        if (active) _shell.GuitarBusy = true; // the strings are being measured, not pressing buttons
        if (_check.Update()) Describe();

        var theme = ui.Theme;
        var content = ui.Content.Inset(24, 20);
        var width = Math.Min(820, content.W);
        ui.BeginPanel(new RectF(content.X + (content.W - width) / 2, content.Y, width, content.H));
        ui.Label(_title, TextStyle.Title);
        ui.Label(T("intonation.help"), TextStyle.Small, dim: true);
        ui.Space(8);
        ui.TextIn(ui.Reserve(theme.HeadingSize * 1.6f), _prompt, Done ? theme.Good : theme.Text, TextStyle.Heading);
        ui.Meter(T("intonation.hearing"), Done ? 1 : (float)_check.Count / IntonationCheck.Readings, warn: 2, bad: 2);
        ui.Space(8);
        DrawGuitar(ui);
        ui.Space(8);
        for (var i = _tuning.StringCount - 1; i >= 0; i--)
        {
            var verdict = _check.Verdict(i);
            ui.TextIn(ui.Reserve(theme.BodySize * 1.6f), _rows[i], i == _check.String ? theme.Accent : verdict == Intonation.Unmeasured ? theme.TextDim : verdict == Intonation.Fine ? theme.Good : theme.Warn);
        }
        ui.Space(8);
        ui.FocusByDefault();
        ui.BeginRow([0, 0, 0]);
        ui.BeginDisabled(Done);
        if (ui.Button(T("intonation.skip")))
        {
            _check.Skip();
            Describe();
        }
        ui.EndDisabled();
        if (ui.Button(T("intonation.again")))
        {
            _check.Again();
            Describe();
        }
        var leave = ui.Button(T("intonation.leave"));
        ui.EndRow();
        ui.EndPanel();
        ui.HintBar(Hints);
        if (leave || (active && ui.Back())) _shell.Screens.Pop();
    }

    /// <summary>
    /// The neck up to the 12th fret: the string to play lit, with a ring off the nut (open) or a dot at the 12th
    /// fret; the strings measured carry a tick when fine and an arrow which way the saddle goes when not.
    /// </summary>
    private void DrawGuitar(Ui.Ui ui)
    {
        var theme = ui.Theme;
        var n = _tuning.StringCount;
        var view = _shell.App.Settings.ProfileOf(_check.Seat).View;
        var area = ui.Reserve(Ui.Ui.FretboardHeight(n));
        var neck = ui.Fretboard(area.Inset(4, 6), n, 12, view.LeftHanded, view.LowStringOnTop);
        var heard = _check.Level;
        for (var i = 0; i < n; i++)
        {
            var c = theme.Strings.Color(i, n);
            if (i == _check.String) ui.FretboardString(neck, i, c, 1, heard);
            else ui.FretboardString(neck, i, Done ? c : c with { W = 0.5f });
        }
        for (var i = 0; i < n; i++)
        {
            ReadOnlySpan<char> mark = default;
            var markColor = theme.Good;
            var verdict = _check.Verdict(i);
            if (verdict != Intonation.Unmeasured)
            {
                // Sharp at the 12th: the saddle goes back (away from the neck); flat: forward.
                mark = verdict == Intonation.Fine ? "✓" : verdict == Intonation.Sharp ? (view.LeftHanded ? "←" : "→") : (view.LeftHanded ? "→" : "←");
                if (verdict != Intonation.Fine) markColor = theme.Warn;
            }
            ui.FretboardPeg(neck, i, _names[i], theme.Strings.Color(i, n), i == _check.String, mark, markColor);
        }
        if (!Done) ui.FretboardDot(neck, _check.String, _check.AtTwelfth ? 12 : 0, theme.Strings.Color(_check.String, n), _check.AtTwelfth ? "12" : default);
    }
}
