using Fretbuzz.Game;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;

namespace Fretbuzz.AppCore;

/// <summary>
/// Songs follow the chart's tones (ADR 0014): a chart names tones ("Clean", "Dist") and when they change; the player
/// says which preset plays for each (<see cref="PlayerProfile.SongTones"/>). While the song plays, the tone at the
/// current position is on the active player's input; the engine switches chains without a click. The player's own
/// tone is not changed and comes back when the song is released or closed. One thread (the UI's).
/// </summary>
public sealed class SongTones
{
    /// <summary>How long before a change in the chart the switch is asked for (seconds): the dip is over by the change.</summary>
    public const double Lead = 0.03;

    private readonly SettingsStore _settings;
    private readonly ToneService _tones;
    private readonly SongSession _session;
    private Track? _track;
    private string _key = "";
    private string? _playing;   // the preset on the input, null: the player's own tone
    private bool _released = true;

    public SongTones(SettingsStore settings, ToneService tones, SongSession session)
    {
        _settings = settings;
        _tones = tones;
        _session = session;
    }

    /// <summary>The chart's tone at the current position ("" when it names none).</summary>
    public string Current { get; private set; } = "";
    /// <summary>The preset playing for it, or null while the player's own tone plays.</summary>
    public string? Preset => _playing;

    /// <summary>The key of a song's track in <see cref="PlayerProfile.SongTones"/>.</summary>
    public static string Key(LibraryEntry entry, Track track) => $"{entry.Key}|{track.Name}";

    /// <summary>
    /// The preset that plays for <paramref name="tone"/> of the song's track: the player's choice, else a preset of
    /// the same name, else null (the player's own tone). An empty choice means "my own tone" on purpose.
    /// </summary>
    public Preset? PresetFor(string key, string tone)
    {
        var name = _settings.Player.SongTones.TryGetValue(key, out var map) && map.TryGetValue(tone, out var chosen) ? chosen : tone;
        return name.Length == 0 ? null : Find(name);
    }

    /// <summary>The player's choice for a tone: a preset name, "" for their own tone, null when they made none.</summary>
    public string? ChoiceFor(string key, string tone) =>
        _settings.Player.SongTones.TryGetValue(key, out var map) && map.TryGetValue(tone, out var chosen) ? chosen : null;

    /// <summary>Sets the preset for a tone of a song's track ("" for the player's own tone).</summary>
    public void Choose(string key, string tone, string preset)
    {
        var player = _settings.Player;
        var all = new Dictionary<string, Dictionary<string, string>>(player.SongTones);
        all[key] = new Dictionary<string, string>(all.TryGetValue(key, out var map) ? map : []) { [tone] = preset };
        _settings.Set(player with { SongTones = all });
        _playing = "\0"; // look again on the next update
    }

    private Preset? Find(string name)
    {
        foreach (var p in _tones.Presets.User) if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return p;
        foreach (var p in PresetStore.Factory) if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return p;
        return null;
    }

    /// <summary>Every frame: puts the tone of the song's current position on the player's input.</summary>
    public void Update()
    {
        var song = _session.Song;
        var entry = _session.Entry;
        if (song is null || entry is null || _session.TrackIndex < 0 || _session.Clock is not { } clock)
        {
            Release();
            return;
        }
        var track = song.Tracks[_session.TrackIndex];
        if (!ReferenceEquals(track, _track))
        {
            _track = track;
            _key = Key(entry, track);
            _playing = "\0";
        }
        // A paused song keeps what it had; a released one (the player left the Play screen) waits to be played again.
        if (!clock.IsPlaying) return;
        _released = false;
        var tone = track.ToneAt(_session.ChartTime + Lead);
        if (tone == Current && _playing != "\0") return;
        Current = tone;
        var preset = tone.Length > 0 ? PresetFor(_key, tone) : null;
        if (preset?.Name == _playing) return;
        _playing = preset?.Name;
        _tones.PlaySongTone(_settings.ActivePlayer, preset?.Chain);
    }

    /// <summary>The song is no longer being played: the player's own tone comes back.</summary>
    public void Release()
    {
        if (_released) return;
        _released = true;
        _track = null;
        _playing = null;
        Current = "";
        _tones.PlaySongTone(_settings.ActivePlayer, null);
    }
}
