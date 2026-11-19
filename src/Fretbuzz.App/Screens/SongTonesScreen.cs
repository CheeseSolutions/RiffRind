using Fretbuzz.AppCore;
using Fretbuzz.Render;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;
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
    private readonly string _title = "";
    private readonly List<(string Key, string Tone, string Label)> _tones = [];
    private readonly string[] _choices;
    private readonly int[] _choice;

    /// <summary>The tones of the parts being played.</summary>
    public SongTonesScreen(ShellContext shell) : this(shell, shell.App.Session.Entry, [.. shell.App.Session.Parts.Select(p => p.Track).Distinct()]) { }

    /// <summary>The tones of some parts of a song.</summary>
    public SongTonesScreen(ShellContext shell, LibraryEntry? entry, IReadOnlyList<Track> tracks)
    {
        _shell = shell;
        var app = shell.App;
        _choices = [shell.T("tones.own"), .. app.Tones.Library.All.Select(t => t.Name)];
        if (entry is not null)
        {
            _title = entry.Title;
            foreach (var track in tracks)
            {
                var key = SongTones.Key(entry, track);
                foreach (var tone in track.ToneNames) _tones.Add((key, tone, tracks.Count > 1 ? $"{track.Name}: {tone}" : tone));
            }
        }
        // What plays now for each tone: the user's choice, else the library tone of the same name, else the gear's own tone.
        _choice = [.. _tones.Select(t =>
        {
            var chosen = app.SongTones.ChoiceFor(t.Key, t.Tone) ?? t.Tone;
            return Math.Max(0, Array.FindIndex(_choices, 1, p => string.Equals(p, chosen, StringComparison.OrdinalIgnoreCase)));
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
            if (ui.Choice(_tones[i].Label, ref _choice[i], _choices))
                _shell.App.SongTones.Choose(_tones[i].Key, _tones[i].Tone, _choice[i] == 0 ? "" : _choices[_choice[i]]);
            ui.PopId();
        }
        ui.EndScroll();
        ui.EndPanel();
        ui.HintBar(Hints);
        if (active && ui.Back()) _shell.Screens.Pop();
    }
}
