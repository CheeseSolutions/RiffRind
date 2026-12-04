using Fretbuzz.App.Panels.Guitar;
using Fretbuzz.Music.Guitar;
using System.Numerics;
using Fretbuzz.AppCore;
using Fretbuzz.Audio.Engine;
using Fretbuzz.Music;
using Fretbuzz.Render;
using Fretbuzz.Songs;
using Fretbuzz.Ui;
using Fretbuzz.App.Panels;

namespace Fretbuzz.App.Screens.Guitar;

/// <summary>
/// The tuner before a song (docs/flows.md): for every seat whose gear last passed another tuning than its part
/// needs. A seat passes when every string was heard in tune; when all have, the song starts. Skipping stays quiet
/// for that tuning until the app is restarted.
/// </summary>
internal sealed class TuneUpScreen : IScreen
{
    private static readonly NavHint[] Hints = [new(NavAction.Confirm, "tuneup.skip"), new(NavAction.Back, "ui.hint.back")];

    private readonly ShellContext _shell;
    private readonly IReadOnlyList<TuneUp> _needs;
    private readonly Action _then;
    private readonly TunerPanel[] _panels;
    private readonly string[] _titles, _targets;
    private float _passedFor;
    private bool _go;

    public TuneUpScreen(ShellContext shell, IReadOnlyList<TuneUp> needs, Action then)
    {
        _shell = shell;
        _needs = needs;
        _then = then;
        var settings = shell.App.Settings;
        _panels = [.. needs.Select(n => new TunerPanel(shell, n.Seat) { Checking = true })];
        _titles = new string[needs.Count];
        _targets = new string[needs.Count];
        for (var i = 0; i < needs.Count; i++)
        {
            var n = needs[i];
            var name = n.TuningName;
            var tuning = new Tuning(name, n.Instrument, n.Strings);
            _panels[i].Tuner.Target = tuning;
            _panels[i].Tuner.CentOffset = n.Cents;
            var seat = settings.Roster.Seats[n.Seat];
            _titles[i] = $"{seat.Gear.Name} · {seat.Profile.Name}";
            _targets[i] = $"{name} ({tuning.Describe(tuning.PrefersFlats, signs: true)})"
                + (Math.Abs(n.Cents) >= 1 ? $" · {n.Cents:+0;-0} cents" : "") + (n.Capo > 0 ? " · " + shell.T("tuneup.capo", ("fret", n.Capo)) : "");
        }
    }

    public void Leave()
    {
        foreach (var p in _panels) p.Dispose();
        // Back out of it without playing: the song that was opened for it is closed again.
        if (!_go) _shell.App.Session.Close();
    }

    public void Draw(Gui ui, bool active)
    {
        if (active) _shell.InstrumentsBusy = true;
        var theme = ui.Theme;
        var content = ui.Page;
        var count = _needs.Count;
        var column = Math.Min(820, (content.W - 24 * (count - 1)) / count);
        var total = column * count + 24 * (count - 1);
        var left = content.X + (content.W - total) / 2;
        var footer = theme.RowHeight + theme.Gap;
        var head = theme.TitleSize * 1.5f + theme.SmallSize * 1.6f;

        ui.BeginPanel(new RectF(left, content.Y, total, head));
        ui.Label(_shell.T("tuneup.title"), TextStyle.Title);
        ui.Label(_shell.T("tuneup.help"), TextStyle.Small, dim: true);
        ui.EndPanel();
        var all = true;
        for (var i = 0; i < count; i++)
        {
            ui.PushId(i);
            ui.BeginPanel(new RectF(left + i * (column + 24), content.Y + head + theme.Gap, column, content.H - head - theme.Gap - footer));
            ui.Label(_titles[i], TextStyle.Heading);
            ui.TextIn(ui.Reserve(theme.BodySize * 1.5f), _targets[i], _panels[i].Passed ? theme.Good : theme.Text);
            _panels[i].Draw(ui);
            if (_panels[i].Passed) ui.TextIn(ui.Reserve(theme.BodySize * 1.5f), _shell.T("tuneup.passed"), theme.Good);
            ui.EndPanel();
            ui.PopId();
            all &= _panels[i].Passed;
        }
        ui.BeginPanel(new RectF(left, content.Bottom - footer, total, footer));
        ui.BeginRow([0, 240]);
        ui.Reserve();
        ui.FocusByDefault();
        var skip = ui.Button(_shell.T("tuneup.skip"));
        ui.EndRow();
        ui.EndPanel();
        ui.HintBar(Hints);

        // Everyone in tune: a moment to see it, then the song.
        _passedFor = all ? _passedFor + _shell.Dt : 0;
        if (skip || _passedFor > 0.6f)
        {
            for (var i = 0; i < count; i++)
            {
                var n = _needs[i];
                _shell.App.TunedUp(n, _panels[i].Passed);
            }
            _go = true;
            _shell.Screens.Pop();
            _then();
        }
        else if (active && ui.Back()) _shell.Screens.Pop();
    }
}
