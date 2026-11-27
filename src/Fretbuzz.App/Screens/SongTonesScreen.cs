using Fretbuzz.AppCore;
using Fretbuzz.Game.Playback;
using Fretbuzz.Render;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>
/// Which tone of the library plays for each tone the song's parts name (ADR 0014). Each says which part uses it and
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
    private readonly Song? _song;
    private readonly string _title = "";
    private readonly List<Entry> _tones = [];
    private readonly string[] _choices;
    private readonly int[] _choice;
    // The tone being listened to (-1: none).
    private int _listening = -1;

    /// <param name="Seat">The seat whose input the part is heard on.</param>
    private sealed record Entry(string Key, string Tone, string Where, double From, double To, Track Track, int Seat);

    /// <summary>The tones of the parts being played.</summary>
    public SongTonesScreen(ShellContext shell)
        : this(shell, shell.App.Session.Entry, shell.App.Session.Song, [.. shell.App.Session.Parts.Select(p => p.Track)]) { }

    /// <summary>The tones of some parts of a song (one per seat, in seat order).</summary>
    public SongTonesScreen(ShellContext shell, LibraryEntry? entry, Song? song, IReadOnlyList<Track> tracks)
    {
        _shell = shell;
        _song = song;
        var app = shell.App;
        _choices = [shell.T("tones.own"), .. app.Tones.Library.All.Select(t => t.Name)];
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
                    var (from, to) = FirstUse(track, tone);
                    _tones.Add(new Entry(key, tone, Where(track, tone), from, to, track, seat));
                }
            }
        }
        // What plays now for each tone: the user's choice, else the library tone of the same name, else the gear's own tone.
        _choice = [.. _tones.Select(t =>
        {
            var chosen = app.SongTones.ChoiceFor(t.Key, t.Tone) ?? t.Tone;
            return Math.Max(0, Array.FindIndex(_choices, 1, p => string.Equals(p, chosen, StringComparison.OrdinalIgnoreCase)));
        })];
    }

    /// <summary>The spans of the chart that use <paramref name="tone"/>: (start, end) pairs in chart time.</summary>
    private IEnumerable<(double From, double To)> Spans(Track track, string tone)
    {
        var end = Math.Max(track.End, _song?.Length ?? 0);
        var name = track.BaseTone;
        var start = 0.0;
        foreach (var change in track.Tones)
        {
            if (change.Name == name) continue;
            if (name == tone && change.Time > start) yield return (start, change.Time);
            (name, start) = (change.Name, change.Time);
        }
        if (name == tone && end > start) yield return (start, end);
    }

    /// <summary>Where to listen to a tone: from a moment before the first note it plays, to where it stops.</summary>
    private (double From, double To) FirstUse(Track track, string tone)
    {
        (double From, double To)? first = null;
        foreach (var span in Spans(track, tone))
        {
            first ??= span;
            foreach (var note in track.Notes)
                if (note.Time >= span.From && note.Time < span.To) return (Math.Max(span.From, note.Time - 1.5), span.To);
        }
        return first ?? (0, 0);
    }

    /// <summary>"Lead · Intro, Verse, Chorus · 40 % of the notes": the part, its sections that use the tone, and how much.</summary>
    private string Where(Track track, string tone)
    {
        int notes = 0, total = track.Notes.Count;
        var sections = new List<string>();
        var spans = Spans(track, tone).ToList();
        foreach (var note in track.Notes)
        {
            if (!spans.Exists(s => note.Time >= s.From && note.Time < s.To)) continue;
            notes++;
            if (_song is null) continue;
            var section = _song.SectionsOf(track).FindLast(s => s.Start <= note.Time + 0.01);
            if (section is not null && !sections.Contains(section.Name)) sections.Add(section.Name);
        }
        var parts = new List<string> { track.Name };
        if (sections.Count > 0) parts.Add(sections.Count > 6 ? string.Join(", ", sections.Take(6)) + ", ..." : string.Join(", ", sections));
        if (total > 0) parts.Add(notes == 0 ? _shell.T("tones.nonotes") : $"{100.0 * notes / total:0} % {_shell.T("tones.ofnotes")}");
        return string.Join("  ·  ", parts);
    }

    public void Leave() => StopListening();

    public void Draw(Ui.Ui ui, bool active)
    {
        UpdateListening();
        var theme = ui.Theme;
        var content = ui.Content.Inset(24, 20);
        var width = Math.Min(820, content.W);
        ui.BeginPanel(new RectF(content.X + (content.W - width) / 2, content.Y, width, content.H));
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
            ui.BeginRow([0, 150]);
            if (ui.Dropdown(_shell.T("tones.plays"), ref _choice[i], _choices))
                _shell.App.SongTones.Choose(tone.Key, tone.Tone, _choice[i] == 0 ? "" : _choices[_choice[i]]);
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
        app.Tones.Audition(Chosen(i));
        if (!app.Audition.Play(tone.Track, tone.From, Math.Min(tone.To, tone.From + ListenSeconds), tone.Seat))
        {
            app.Tones.Audition(null);
            return;
        }
        _listening = i;
    }

    /// <summary>The library tone chosen for tone <paramref name="i"/>: "my own" is the seat's gear's tone.</summary>
    private string Chosen(int i)
    {
        if (_choice[i] > 0) return _choices[_choice[i]];
        var seats = _shell.App.Settings.Seats;
        var seat = _tones[i].Seat;
        return seat < seats.Count ? _shell.App.Tones.ToneOf(seats[seat].Gear) : _shell.App.Settings.Machine.DefaultTone;
    }

    private void UpdateListening()
    {
        if (_listening < 0) return;
        if (!_shell.App.Audition.Playing) { StopListening(); return; }
        _shell.App.Tones.Audition(Chosen(_listening)); // a new choice while listening is heard at once
    }

    private void StopListening()
    {
        if (_listening < 0) return;
        _listening = -1;
        _shell.App.Audition.Stop();
        _shell.App.Tones.Audition(null);
    }
}
