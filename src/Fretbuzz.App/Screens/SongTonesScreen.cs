using Fretbuzz.AppCore;
using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>
/// Which preset plays for each tone the current song's part names (ADR 0014). Opened from the pause menu, so a
/// choice can be heard right away after resuming.
/// </summary>
internal sealed class SongTonesScreen : IScreen
{
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Back, "ui.hint.back"),
    ];

    private readonly ShellContext _shell;
    private readonly string _key = "", _title = "";
    private readonly IReadOnlyList<string> _tones = [];
    private readonly string[] _presets;
    private readonly int[] _choice;

    public SongTonesScreen(ShellContext shell)
    {
        _shell = shell;
        var app = shell.App;
        var session = app.Session;
        _presets = [shell.T("tones.own"), .. app.Tones.Presets.User.Select(p => p.Name), .. PresetStore.Factory.Select(p => p.Name).Where(n => app.Tones.Presets.User.All(u => u.Name != n))];
        if (session.Song is { } song && session.Entry is { } entry && session.TrackIndex >= 0)
        {
            var track = song.Tracks[session.TrackIndex];
            _key = SongTones.Key(entry, track);
            _tones = track.ToneNames;
            _title = $"{entry.Title} · {track.Name}";
        }
        // What plays now for each tone: the player's choice, else the preset of the same name, else their own tone.
        _choice = [.. _tones.Select(tone =>
        {
            var chosen = app.SongTones.ChoiceFor(_key, tone) ?? tone;
            return Math.Max(0, Array.FindIndex(_presets, 1, p => string.Equals(p, chosen, StringComparison.OrdinalIgnoreCase)));
        })];
    }

    public void Draw(Ui.Ui ui, bool active)
    {
        var content = ui.Content.Inset(24, 20);
        var width = Math.Min(760, content.W);
        ui.BeginPanel(new RectF(content.X + (content.W - width) / 2, content.Y, width, content.H));
        ui.Label(_shell.T("tones.title"), TextStyle.Title);
        ui.Label(_title, TextStyle.Heading);
        ui.Label(_shell.T(_tones.Count > 0 ? "tones.help" : "tones.none"), TextStyle.Small, dim: true);
        ui.Space(4);
        ui.BeginScroll("tones", ui.Remaining);
        ui.FocusByDefault();
        for (var i = 0; i < _tones.Count; i++)
        {
            ui.PushId(i);
            if (ui.Choice(_tones[i], ref _choice[i], _presets))
                _shell.App.SongTones.Choose(_key, _tones[i], _choice[i] == 0 ? "" : _presets[_choice[i]]);
            ui.PopId();
        }
        ui.EndScroll();
        ui.EndPanel();
        ui.HintBar(Hints);
        if (active && ui.Back()) _shell.Screens.Pop();
    }
}
