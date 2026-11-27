using Fretbuzz.Engine;
using Fretbuzz.Game;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;

namespace Fretbuzz.AppCore;

/// <summary>
/// Songs follow the chart's tones (ADR 0014): a chart names tones ("Clean", "Dist") and when they change; the user
/// says which tone of the library plays for each (<see cref="MachineSettings.SongTones"/>). While the song plays,
/// every player's input has the tone of their part at the current position; the engine switches chains without a
/// click. The gears' own tones are not changed and come back when the song is released or closed. One thread (the UI's).
/// </summary>
public sealed class SongTones
{
    /// <summary>How long before a change in the chart the switch is asked for (seconds): the dip is over by the change.</summary>
    public const double Lead = 0.03;

    private readonly SettingsStore _settings;
    private readonly ToneService _tones;
    private readonly SongSession _session;
    private readonly State[] _states = new State[EngineAbi.MaxInputs];
    private bool _released = true;

    private struct State
    {
        public Track? Track;
        public string Key, Current;
        public string? Playing;   // the tone on the input, null: the gear's own tone
        public bool Stale;        // look the tone up again
    }

    public SongTones(SettingsStore settings, ToneService tones, SongSession session)
    {
        _settings = settings;
        _tones = tones;
        _session = session;
        for (var k = 0; k < _states.Length; k++) _states[k] = new State { Key = "", Current = "" };
    }

    /// <summary>The chart's tone at the current position for a player ("" when it names none).</summary>
    public string Current(int player = 0) => (uint)player < (uint)_states.Length ? _states[player].Current : "";
    /// <summary>The library tone playing for it, or null while the gear's own tone plays.</summary>
    public string? Playing(int player = 0) => (uint)player < (uint)_states.Length ? _states[player].Playing : null;

    /// <summary>The key of a song's track in <see cref="MachineSettings.SongTones"/>.</summary>
    public static string Key(LibraryEntry entry, Track track) => $"{entry.Key}|{track.Name}";
    public static string Key(LibraryEntry entry, string track) => $"{entry.Key}|{track}";

    /// <summary>
    /// The tone that plays for <paramref name="tone"/> of the song's track: the user's choice, else a library tone of
    /// the same name, else null (the gear's own tone). An empty choice means "the gear's own tone" on purpose.
    /// </summary>
    public Tone? ToneFor(string key, string tone)
    {
        var name = ChoiceFor(key, tone) ?? tone;
        return name.Length == 0 ? null : _tones.Library.Find(name);
    }

    /// <summary>The user's choice for a tone: a library tone's name, "" for the gear's own tone, null when they made none.</summary>
    public string? ChoiceFor(string key, string tone) =>
        _settings.Machine.SongTones.TryGetValue(key, out var map) && map.TryGetValue(tone, out var chosen) ? chosen : null;

    /// <summary>How many of the tones a part names have neither a choice nor a library tone of their name.</summary>
    public int Unassigned(string key, IEnumerable<string> toneNames) =>
        toneNames.Count(tone => ChoiceFor(key, tone) is null && _tones.Library.Find(tone) is null);

    /// <summary>Sets the library tone for a tone of a song's track ("" for the gear's own tone).</summary>
    public void Choose(string key, string tone, string choice)
    {
        var machine = _settings.Machine;
        var all = new Dictionary<string, Dictionary<string, string>>(machine.SongTones);
        all[key] = new Dictionary<string, string>(all.TryGetValue(key, out var map) ? map : []) { [tone] = choice };
        _settings.Set(machine with { SongTones = all });
        for (var k = 0; k < _states.Length; k++) _states[k].Stale = true;
    }

    /// <summary>Every frame: puts the tone of the song's current position on every player's input.</summary>
    public void Update()
    {
        var entry = _session.Entry;
        if (_session.Song is null || entry is null || _session.Parts.Count == 0 || _session.Clock is not { } clock)
        {
            Release();
            return;
        }
        var parts = _session.Parts;
        for (var k = 0; k < _states.Length && k < parts.Count; k++)
        {
            ref var s = ref _states[k];
            if (ReferenceEquals(parts[k].Track, s.Track)) continue;
            s.Track = parts[k].Track;
            s.Key = Key(entry, parts[k].Track);
            s.Stale = true;
        }
        // A paused song keeps what it had; a released one (the players left the Play screen) waits to be played again.
        if (!clock.IsPlaying) return;
        _released = false;
        var time = _session.ChartTime + Lead;
        for (var k = 0; k < _states.Length && k < parts.Count; k++)
        {
            ref var s = ref _states[k];
            var tone = s.Track!.ToneAt(time);
            if (tone == s.Current && !s.Stale) continue;
            s.Current = tone;
            s.Stale = false;
            s.Playing = tone.Length > 0 ? ToneFor(s.Key, tone)?.Name : null;
            _tones.PlaySongTone(k, s.Playing);
        }
    }

    /// <summary>The song is no longer being played: the gears' own tones come back.</summary>
    public void Release()
    {
        if (_released) return;
        _released = true;
        for (var k = 0; k < _states.Length; k++)
        {
            _states[k] = new State { Key = "", Current = "" };
            _tones.PlaySongTone(k, null);
        }
    }
}

/// <summary>
/// Where a part uses one of its tones: the spans of the chart (chart time), a stretch to listen to it (from a moment
/// before the first note it plays to where it stops), how many of the part's notes it plays, in which sections.
/// </summary>
public sealed record ToneUse(IReadOnlyList<(double From, double To)> Spans, double ListenFrom, double ListenTo, int Notes, int Total, IReadOnlyList<string> Sections)
{
    /// <summary>How far before the first note the listening starts.</summary>
    private const double LeadIn = 1.5;

    public static ToneUse Of(Song? song, Track track, string tone)
    {
        var spans = SpansOf(track, tone, Math.Max(track.End, song?.Length ?? 0));
        (double From, double To)? listen = null;
        foreach (var span in spans)
        {
            foreach (var note in track.Notes)
                if (note.Time >= span.From && note.Time < span.To) { listen = (Math.Max(span.From, note.Time - LeadIn), span.To); break; }
            if (listen is not null) break;
        }
        listen ??= spans.Count > 0 ? spans[0] : (0, 0);
        var notes = 0;
        var sections = new List<string>();
        var partSections = song?.SectionsOf(track);
        foreach (var note in track.Notes)
        {
            if (!spans.Exists(s => note.Time >= s.From && note.Time < s.To)) continue;
            notes++;
            var section = partSections?.FindLast(s => s.Start <= note.Time + 0.01);
            if (section is not null && !sections.Contains(section.Name)) sections.Add(section.Name);
        }
        return new ToneUse(spans, listen.Value.From, listen.Value.To, notes, track.Notes.Count, sections);
    }

    /// <summary>The spans of the chart that use <paramref name="tone"/>, up to <paramref name="end"/>.</summary>
    private static List<(double From, double To)> SpansOf(Track track, string tone, double end)
    {
        var spans = new List<(double, double)>();
        var name = track.BaseTone;
        var start = 0.0;
        foreach (var change in track.Tones)
        {
            if (change.Name == name) continue;
            if (name == tone && change.Time > start) spans.Add((start, change.Time));
            (name, start) = (change.Name, change.Time);
        }
        if (name == tone && end > start) spans.Add((start, end));
        return spans;
    }
}
