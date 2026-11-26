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
    /// <summary>Steady readings a measurement takes, and how far from the expected note one may be to count.</summary>
    private const int Readings = 14;
    private const double ReachCents = 70, FineCents = 3;

    private readonly ShellContext _shell;
    private readonly TunerSession _tuner;
    private readonly Tuning _tuning;
    private readonly string _title;
    private readonly double[] _open, _fretted;
    private readonly string[] _rows, _names;
    private readonly double[] _collected = new double[Readings];
    private int _count, _string, _lastFrequencyHash;
    private bool _atTwelfth;
    private string _prompt = "";

    public IntonationScreen(ShellContext shell, int seat)
    {
        _shell = shell;
        var settings = shell.App.Settings;
        _tuner = new TunerSession(shell.App.Engine, settings, seat) { Chromatic = true };
        _tuning = _tuner.Tuning;
        _title = seat < settings.Seats.Count ? $"{shell.T("intonation.title")} · {settings.Seats[seat].Gear.Name}" : shell.T("intonation.title");
        _open = new double[_tuning.StringCount];
        _fretted = new double[_tuning.StringCount];
        Array.Fill(_open, double.NaN);
        Array.Fill(_fretted, double.NaN);
        _rows = new string[_tuning.StringCount];
        _names = [.. _tuning.Strings.Select(m => Notes.Name(m, _tuning.PrefersFlats, signs: true))];
        for (var i = 0; i < _rows.Length; i++) Describe(i);
        Prompt();
    }

    private string T(string key) => _shell.T(key);
    private bool Done => _string >= _tuning.StringCount;
    private string StringName(int index) => $"{T("tuner.string")} {_tuning.StringCount - index} ({Notes.Name(_tuning.Strings[index], _tuning.PrefersFlats, signs: true)})";

    public void Leave() => _tuner.Dispose();

    private void Prompt()
    {
        _count = 0;
        _prompt = Done ? T("intonation.done") : $"{StringName(_string)}: {T(_atTwelfth ? "intonation.play.12" : "intonation.play.open")}";
    }

    private void Describe(int index)
    {
        var name = StringName(index);
        if (double.IsNaN(_open[index])) { _rows[index] = $"{name}:  –"; return; }
        if (double.IsNaN(_fretted[index])) { _rows[index] = $"{name}:  {T("intonation.open")} {_open[index]:+0;-0;0} cents"; return; }
        var off = _fretted[index] - _open[index];
        var verdict = Math.Abs(off) <= FineCents ? T("intonation.fine") : T(off > 0 ? "intonation.sharp" : "intonation.flat");
        _rows[index] = $"{name}:  {off:+0.0;-0.0;0.0} cents  ·  {verdict}";
    }

    public void Draw(Ui.Ui ui, bool active)
    {
        if (active) _shell.GuitarBusy = true; // the strings are being measured, not pressing buttons
        _tuner.Active = true;
        _tuner.Update();
        if (!Done) Measure();

        var theme = ui.Theme;
        var content = ui.Content.Inset(24, 20);
        var width = Math.Min(820, content.W);
        ui.BeginPanel(new RectF(content.X + (content.W - width) / 2, content.Y, width, content.H));
        ui.Label(_title, TextStyle.Title);
        ui.Label(T("intonation.help"), TextStyle.Small, dim: true);
        ui.Space(8);
        ui.TextIn(ui.Reserve(theme.HeadingSize * 1.6f), _prompt, Done ? theme.Good : theme.Text, TextStyle.Heading);
        ui.Meter(T("intonation.hearing"), Done ? 1 : (float)_count / Readings, warn: 2, bad: 2);
        ui.Space(8);
        DrawGuitar(ui);
        ui.Space(8);
        for (var i = _tuning.StringCount - 1; i >= 0; i--)
        {
            var measured = !double.IsNaN(_fretted[i]);
            var fine = measured && Math.Abs(_fretted[i] - _open[i]) <= FineCents;
            ui.TextIn(ui.Reserve(theme.BodySize * 1.6f), _rows[i], i == _string ? theme.Accent : !measured ? theme.TextDim : fine ? theme.Good : theme.Warn);
        }
        ui.Space(8);
        ui.FocusByDefault();
        ui.BeginRow([0, 0, 0]);
        ui.BeginDisabled(Done);
        if (ui.Button(T("intonation.skip")))
        {
            _string++;
            _atTwelfth = false;
            Prompt();
        }
        ui.EndDisabled();
        if (ui.Button(T("intonation.again")))
        {
            Array.Fill(_open, double.NaN);
            Array.Fill(_fretted, double.NaN);
            for (var i = 0; i < _rows.Length; i++) Describe(i);
            _string = 0;
            _atTwelfth = false;
            Prompt();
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
        var view = _shell.App.Settings.ProfileOf(_tuner.Seat).View;
        var area = ui.Reserve(Ui.Ui.FretboardHeight(n));
        var neck = ui.Fretboard(area.Inset(4, 6), n, 12, view.LeftHanded, view.LowStringOnTop);
        var heard = _tuner.Live ? (float)Math.Clamp(_tuner.Reading.Rms / 0.08, 0, 1) : 0;
        for (var i = 0; i < n; i++)
        {
            var c = theme.Strings.Color(i, n);
            if (i == _string) ui.FretboardString(neck, i, c, 1, heard);
            else ui.FretboardString(neck, i, Done ? c : c with { W = 0.5f });
        }
        for (var i = 0; i < n; i++)
        {
            ReadOnlySpan<char> mark = default;
            var markColor = theme.Good;
            if (!double.IsNaN(_fretted[i]))
            {
                var off = _fretted[i] - _open[i];
                // Sharp at the 12th: the saddle goes back (away from the neck); flat: forward.
                mark = Math.Abs(off) <= FineCents ? "✓" : off > 0 ? (view.LeftHanded ? "←" : "→") : (view.LeftHanded ? "→" : "←");
                if (Math.Abs(off) > FineCents) markColor = theme.Warn;
            }
            ui.FretboardPeg(neck, i, _names[i], theme.Strings.Color(i, n), i == _string, mark, markColor);
        }
        if (!Done) ui.FretboardDot(neck, _string, _atTwelfth ? 12 : 0, theme.Strings.Color(_string, n), _atTwelfth ? "12" : default);
    }

    /// <summary>Collects steady readings near the note asked for; enough of them make the measurement (their median).</summary>
    private void Measure()
    {
        var reading = _tuner.Reading;
        if (!_tuner.Live || !reading.Refined) return;
        // A reading counts once, however many frames show it.
        var hash = reading.Frequency.GetHashCode();
        if (hash == _lastFrequencyHash) return;
        _lastFrequencyHash = hash;
        var expected = Notes.Frequency(_tuning.Strings[_string] + (_atTwelfth ? 12 : 0), _shell.App.Settings.Machine.ReferenceA);
        var cents = Notes.Cents(reading.Frequency, expected);
        if (Math.Abs(cents) > ReachCents) { _count = 0; return; } // another note: start over
        _collected[_count++] = cents;
        if (_count < Readings) return;
        Array.Sort(_collected);
        var median = _collected[Readings / 2];
        if (_atTwelfth)
        {
            _fretted[_string] = median;
            Describe(_string);
            _string++;
            _atTwelfth = false;
        }
        else
        {
            _open[_string] = median;
            Describe(_string);
            _atTwelfth = true;
        }
        Prompt();
    }
}
