using Fretbuzz.Songs.Guitar;
using Fretbuzz.Play;
using Fretbuzz.Audio.Engine;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;

namespace Fretbuzz.AppCore;

/// <summary>
/// Songs follow the chart's tones (ADR 0014): a chart names tones ("Clean", "Dist") and when they change; the user
/// says which tone of the library plays for each (<see cref="MachineSettings.SongTones"/>). A tone nobody chose
/// for plays the library tone of its name, else the tone the chart itself describes (<see cref="Part.ToneDefinitions"/>,
/// its gear translated into our effects), else the gear's own tone. While the song plays,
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
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<SongTone, ChainSpec> _chartChains = [];

    /// <summary>The choice "the tone the chart describes" in <see cref="MachineSettings.SongTones"/> (no library tone can have the name).</summary>
    public const string FromChart = "<chart>";

    /// <summary>What plays for a tone of a song: a library tone by name, or (<paramref name="Chart"/> given) the chart's own chain.</summary>
    public readonly record struct Played(string Name, ChainSpec? Chart);

    public enum ChoiceKind { Own, Chart, Library }

    /// <summary>What a song's tone can be set to play: the gear's own tone, the chart's, or a library tone by <paramref name="Name"/>.</summary>
    public readonly record struct Choice(ChoiceKind Kind, string Name = "");
    private bool _released = true;

    private struct State
    {
        public Part? Part;
        public string Key, Current;
        public string? Playing;   // the tone on the input, null: the gear's own tone
        public bool Chart;        // it is the chart's own tone, not one of the library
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
    /// <summary>The tone playing for it (a library tone's name or the chart's tone's), or null while the gear's own tone plays.</summary>
    public string? Playing(int player = 0) => (uint)player < (uint)_states.Length ? _states[player].Playing : null;
    /// <summary>Whether that is the chart's own tone, not one of the library.</summary>
    public bool PlayingChart(int player = 0) => (uint)player < (uint)_states.Length && _states[player].Chart;

    /// <summary>The key of a song's track in <see cref="MachineSettings.SongTones"/>.</summary>
    public static string Key(LibraryEntry entry, Part track) => $"{entry.Key}|{track.Name}";
    public static string Key(LibraryEntry entry, string track) => $"{entry.Key}|{track}";

    /// <summary>
    /// What plays for <paramref name="tone"/> of the song's track: the user's choice (a library tone, the chart's own,
    /// or "" for the gear's own tone on purpose); without one the library tone of the same name, else the chart's
    /// own. Null: the gear's own tone.
    /// </summary>
    public Played? PlayedFor(string key, Part track, string tone)
    {
        if (tone.Length == 0) return null;
        var choice = ChoiceFor(key, tone);
        if (choice is { Length: 0 }) return null;
        if (choice is not null && choice != FromChart) return _tones.Library.Find(choice) is { } chosen ? new Played(chosen.Name, null) : null;
        if (choice is null && _tones.Library.Find(tone) is { } named) return new Played(named.Name, null);
        if (ChartChain(track, tone) is { } chart) return new Played(tone, chart);
        return _tones.Library.Find(tone) is { } fallback ? new Played(fallback.Name, null) : null;
    }

    /// <summary>The chain of the tone the chart describes under that name, or null when it describes none (or nothing we have an effect for).</summary>
    public ChainSpec? ChartChain(Part track, string tone)
    {
        var definition = track.ToneDefinitions.Find(d => string.Equals(d.Name, tone, StringComparison.OrdinalIgnoreCase));
        if (definition is null || definition.Blocks.Count == 0) return null;
        // One chain per definition for as long as the song is loaded: the tone service tells chains apart by reference.
        return _chartChains.GetValue(definition, static d => new ChainSpec
        {
            Blocks = [.. d.Blocks.Select((b, i) => new BlockSpec { Id = $"chart{i + 1}-{b.Type}", Type = b.Type, Params = new Dictionary<string, float>(b.Params) })],
        });
    }

    /// <summary>The user's choice for a tone: a library tone's name, "" for the gear's own tone, null when they made none.</summary>
    public string? ChoiceFor(string key, string tone) =>
        _settings.Machine.SongTones.TryGetValue(key, out var map) && map.TryGetValue(tone, out var chosen) ? chosen : null;

    /// <summary>How many of the tones a part names have no choice, no library tone of their name and no description in the chart.</summary>
    public int Unassigned(string key, Part track) =>
        track.ToneNames.Count(tone => ChoiceFor(key, tone) is null && _tones.Library.Find(tone) is null && ChartChain(track, tone) is null);

    /// <summary>The same over the <paramref name="parts"/> of a song that are to be played.</summary>
    public int Unassigned(Songs.Library.LibraryEntry entry, IEnumerable<Part> parts)
    {
        var open = 0;
        foreach (var part in parts) open += Unassigned(Key(entry, part), part);
        return open;
    }

    /// <summary>The choices for <paramref name="tone"/> of a track: the gear's own, the chart's when it describes the tone, every library tone.</summary>
    public IReadOnlyList<Choice> Choices(Part track, string tone)
    {
        var list = new List<Choice> { new(ChoiceKind.Own) };
        if (ChartChain(track, tone) is not null) list.Add(new(ChoiceKind.Chart));
        list.AddRange(_tones.Library.All.Select(t => new Choice(ChoiceKind.Library, t.Name)));
        return list;
    }

    /// <summary>Which of <paramref name="choices"/> plays now (<see cref="PlayedFor"/>): the user's choice, else the library tone of the same name, else the chart's, else the gear's own.</summary>
    public int Chosen(IReadOnlyList<Choice> choices, string key, Part track, string tone)
    {
        var played = PlayedFor(key, track, tone);
        for (var i = 0; i < choices.Count; i++)
        {
            var c = choices[i];
            if (played is null ? c.Kind == ChoiceKind.Own
                : played.Value.Chart is not null ? c.Kind == ChoiceKind.Chart
                : c.Kind == ChoiceKind.Library && string.Equals(c.Name, played.Value.Name, StringComparison.OrdinalIgnoreCase)) return i;
        }
        return 0;
    }

    /// <summary>Sets what a tone of a song's track plays.</summary>
    public void Choose(string key, string tone, Choice choice) =>
        Choose(key, tone, choice.Kind switch { ChoiceKind.Own => "", ChoiceKind.Chart => FromChart, _ => choice.Name });

    /// <summary>Sets the library tone for a tone of a song's track ("" for the gear's own tone, <see cref="FromChart"/> the chart's).</summary>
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
            if (ReferenceEquals(parts[k].Part, s.Part)) continue;
            s.Part = parts[k].Part;
            s.Key = Key(entry, parts[k].Part);
            s.Stale = true;
        }
        // A paused song keeps what it had; a released one (the players left the Play screen) waits to be played again.
        if (!clock.IsPlaying) return;
        _released = false;
        var time = _session.ChartTime + Lead;
        for (var k = 0; k < _states.Length && k < parts.Count; k++)
        {
            ref var s = ref _states[k];
            var tone = s.Part!.ToneAt(time);
            if (tone == s.Current && !s.Stale) continue;
            s.Current = tone;
            s.Stale = false;
            var played = PlayedFor(s.Key, s.Part, tone);
            s.Playing = played?.Name;
            s.Chart = played?.Chart is not null;
            _tones.PlaySongTone(k, played?.Name, played?.Chart);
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

    public static ToneUse Of(Song? song, Part track, string tone)
    {
        var spans = SpansOf(track, tone, Math.Max(track.End, song?.Length ?? 0));
        (double From, double To)? listen = null;
        foreach (var span in spans)
        {
            foreach (var time in track.NoteTimes)
                if (time >= span.From && time < span.To) { listen = (Math.Max(span.From, time - LeadIn), span.To); break; }
            if (listen is not null) break;
        }
        listen ??= spans.Count > 0 ? spans[0] : (0, 0);
        var notes = 0;
        var sections = new List<string>();
        var partSections = song?.SectionsOf(track);
        foreach (var time in track.NoteTimes)
        {
            if (!spans.Exists(s => time >= s.From && time < s.To)) continue;
            notes++;
            var section = partSections?.FindLast(s => s.Start <= time + 0.01);
            if (section is not null && !sections.Contains(section.Name)) sections.Add(section.Name);
        }
        return new ToneUse(spans, listen.Value.From, listen.Value.To, notes, track.NoteCount, sections);
    }

    /// <summary>The spans of the chart that use <paramref name="tone"/>, up to <paramref name="end"/>.</summary>
    private static List<(double From, double To)> SpansOf(Part track, string tone, double end)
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
