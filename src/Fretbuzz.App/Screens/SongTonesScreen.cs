using Fretbuzz.AppCore;
using Fretbuzz.Game.Playback;
using Fretbuzz.Render;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>
/// Which tone plays for each tone the song's parts name (ADR 0014): one of the library, the gear's own, or the one
/// the chart itself describes ("From the chart", listed with its effects). Each says which part uses it and
/// where, and Listen plays the part there on a synthesized guitar through the chosen tone, without the song
/// (<see cref="PartAudition"/>), to compare by ear. A choice counts at once; Done (or Back) closes. Opened from the
/// pause menu (the song being played) or the song list.
/// </summary>
internal sealed class SongTonesScreen : IScreen
{
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "tones.hint.done"),
    ];
    /// <summary>The longest a Listen plays (seconds).</summary>
    private const double ListenSeconds = 20;

    private readonly ShellContext _shell;
    private readonly string _title = "";
    private readonly List<Entry> _tones = [];
    private readonly string[] _library;
    private readonly int[] _choice;
    // The tone being listened to (-1: none).
    private int _listening = -1;

    /// <param name="Seat">The seat whose input the part is heard on.</param>
    /// <param name="Chart">The chain the chart describes for it, or null.</param>
    /// <param name="Choices">The dropdown: the gear's own tone, the chart's (with <paramref name="Chart"/>), then the library.</param>
    private sealed record Entry(string Key, string Tone, string Where, double From, double To, Track Track, int Seat,
        Fretbuzz.Engine.ChainSpec? Chart, string ChartEffects, string[] Choices)
    {
        /// <summary>Where the library's tones start in <see cref="Choices"/>.</summary>
        public int First => Chart is null ? 1 : 2;
    }

    /// <summary>The tones of the parts being played.</summary>
    public SongTonesScreen(ShellContext shell)
        : this(shell, shell.App.Session.Entry, shell.App.Session.Song, [.. shell.App.Session.Parts.Select(p => p.Track)]) { }

    /// <summary>The tones of some parts of a song (one per seat, in seat order).</summary>
    public SongTonesScreen(ShellContext shell, LibraryEntry? entry, Song? song, IReadOnlyList<Track> tracks)
    {
        _shell = shell;
        var app = shell.App;
        _library = [.. app.Tones.Library.All.Select(t => t.Name)];
        if (entry is not null)
        {
            _title = entry.Title;
            for (var seat = 0; seat < tracks.Count; seat++)
            {
                var track = tracks[seat];
                if (tracks.Take(seat).Contains(track)) continue; // two seats on one part: listed once
                var key = SongTones.Key(entry, track);
                foreach (var tone in track.ToneNames)
                {
                    var use = ToneUse.Of(song, track, tone);
                    var chart = app.SongTones.ChartChain(track, tone);
                    string[] choices = chart is null ? [shell.T("tones.own"), .. _library] : [shell.T("tones.own"), shell.T("tones.chart"), .. _library];
                    var effects = chart is null ? "" : string.Join(", ", chart.Blocks.Select(b => Fretbuzz.Dsp.Effects.EffectCatalog.Find(b.Type)?.Name ?? b.Type));
                    _tones.Add(new Entry(key, tone, Where(track, use), use.ListenFrom, use.ListenTo, track, seat, chart, effects, choices));
                }
            }
        }
        // What plays now for each tone (the user's choice, else the library tone of the same name, else the chart's, else the gear's own).
        _choice = [.. _tones.Select(t => app.SongTones.PlayedFor(t.Key, t.Track, t.Tone) switch
        {
            null => 0,
            { Chart: not null } => 1,
            { } played => Math.Max(0, Array.FindIndex(t.Choices, t.First, p => string.Equals(p, played.Name, StringComparison.OrdinalIgnoreCase))),
        })];
    }

    /// <summary>"Lead · Intro, Verse, Chorus · 40 % of the notes": the part, its sections that use the tone, and how much.</summary>
    private string Where(Track track, ToneUse use)
    {
        var parts = new List<string> { track.Name };
        var sections = use.Sections;
        if (sections.Count > 0) parts.Add(sections.Count > 6 ? string.Join(", ", sections.Take(6)) + ", ..." : string.Join(", ", sections));
        if (use.Total > 0) parts.Add(use.Notes == 0 ? _shell.T("tones.nonotes") : $"{100.0 * use.Notes / use.Total:0} % {_shell.T("tones.ofnotes")}");
        return string.Join("  ·  ", parts);
    }

    public void Leave() => StopListening();

    public void Draw(Gui ui, bool active)
    {
        UpdateListening();
        var theme = ui.Theme;
        ui.BeginPanel(ui.Column(820));
        ui.Label(_shell.T("tones.title"), TextStyle.Title);
        ui.Label(_title, TextStyle.Heading);
        ui.Label(_shell.T(_tones.Count > 0 ? "tones.help" : "tones.none"), TextStyle.Small, dim: true);
        ui.Space(4);
        ui.BeginScroll("tones", ui.Remaining - theme.RowHeight - theme.Gap);
        ui.FocusByDefault();
        var canListen = _shell.App.Engine.IsRunning;
        for (var i = 0; i < _tones.Count; i++)
        {
            var tone = _tones[i];
            ui.PushId(i);
            ui.Space(6);
            ui.Label(tone.Tone, TextStyle.Heading);
            ui.Label(tone.Where, TextStyle.Small, dim: true);
            if (tone.Chart is not null) ui.Label($"{_shell.T("tones.chart.has")} {tone.ChartEffects}", TextStyle.Small, dim: true);
            ui.BeginRow([0, 150]);
            if (ui.Dropdown(_shell.T("tones.plays"), ref _choice[i], tone.Choices))
                _shell.App.SongTones.Choose(tone.Key, tone.Tone, _choice[i] == 0 ? "" : _choice[i] < tone.First ? SongTones.FromChart : tone.Choices[_choice[i]]);
            ui.BeginDisabled(!canListen || tone.To <= tone.From);
            if (ui.Button(_shell.T(_listening == i ? "tones.stop" : "tones.listen")))
            {
                if (_listening == i) StopListening();
                else Listen(i);
            }
            ui.EndDisabled();
            ui.EndRow();
            ui.PopId();
        }
        ui.EndScroll();
        ui.Space(theme.Gap);
        var done = ui.Button(_shell.T("tones.done"), primary: true);
        ui.EndPanel();
        ui.HintBar(Hints);
        if (active && (done || ui.Back())) _shell.Screens.Pop();
    }

    /// <summary>
    /// Plays the part where tone <paramref name="i"/> is used, on a synthesized guitar into its seat's input, which
    /// plays what was chosen for the tone meanwhile. The song stays where it is (paused, from the pause menu).
    /// </summary>
    private void Listen(int i)
    {
        StopListening();
        var app = _shell.App;
        var tone = _tones[i];
        Audition(i);
        if (!app.Audition.Play(tone.Track, tone.From, Math.Min(tone.To, tone.From + ListenSeconds), tone.Seat))
        {
            app.Tones.Audition(null);
            return;
        }
        _listening = i;
    }

    /// <summary>Puts what is chosen for tone <paramref name="i"/> on the inputs: the chart's chain, a library tone, or ("my own") the seat's gear's tone.</summary>
    private void Audition(int i)
    {
        var tone = _tones[i];
        if (_choice[i] > 0 && _choice[i] < tone.First) _shell.App.Tones.Audition(tone.Tone, tone.Chart);
        else _shell.App.Tones.Audition(Chosen(i));
    }

    private string Chosen(int i)
    {
        if (_choice[i] > 0) return _tones[i].Choices[_choice[i]];
        var seats = _shell.App.Settings.Seats;
        var seat = _tones[i].Seat;
        return seat < seats.Count ? _shell.App.Tones.ToneOf(seats[seat].Gear) : _shell.App.Settings.Machine.DefaultTone;
    }

    private void UpdateListening()
    {
        if (_listening < 0) return;
        if (!_shell.App.Audition.Playing) { StopListening(); return; }
        Audition(_listening); // a new choice while listening is heard at once
    }

    private void StopListening()
    {
        if (_listening < 0) return;
        _listening = -1;
        _shell.App.Audition.Stop();
        _shell.App.Tones.Audition(null);
    }
}
