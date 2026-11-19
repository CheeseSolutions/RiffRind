using System.Text.Json;
using Fretbuzz.Analysis.Detection;
using Fretbuzz.Game;

namespace Fretbuzz.AppCore;

/// <summary>
/// The current <see cref="MachineSettings"/> and <see cref="PlayerProfile"/>s (one per input), and their files.
/// Changes replace a whole record (<see cref="Set(MachineSettings)"/>, <see cref="SetPlayer"/>), raise
/// <see cref="Changed"/> and are saved shortly after (<see cref="SaveIfDue"/>). One thread (the UI's).
/// </summary>
public sealed class SettingsStore
{
    private const double SaveDelaySeconds = 0.5, RetryDelaySeconds = 10;
    private readonly AppPaths _paths;
    private List<PlayerProfile> _players;
    private bool _machineDirty;
    private readonly bool[] _playerDirty = new bool[Engine.EngineAbi.MaxInputs];
    private double _saveAt = double.PositiveInfinity;

    /// <summary>Loads the settings, or the defaults for what is missing or unreadable (see <see cref="LoadMessage"/>).</summary>
    public SettingsStore(AppPaths paths)
    {
        _paths = paths;
        (Machine, _players) = Load();
        Play = new PlaySettings(this);
    }

    public AppPaths Paths => _paths;
    public MachineSettings Machine { get; private set; }
    /// <summary>One profile per input, in input order.</summary>
    public IReadOnlyList<PlayerProfile> Players => _players;
    /// <summary>The index of the player the single-player parts work with (tuner, detection, calibration).</summary>
    public int ActivePlayer => Math.Clamp(Machine.ActivePlayer, 0, _players.Count - 1);
    public PlayerProfile Player => _players[ActivePlayer];
    /// <summary>What playing a song reads every frame (the active player and the machine).</summary>
    public IPlaySettings Play { get; }

    /// <summary>Something that went wrong while loading (a file that couldn't be read), for the UI to show.</summary>
    public string? LoadMessage { get; private set; }
    /// <summary>Why the last save failed, or null. It is retried.</summary>
    public string? SaveError { get; private set; }

    /// <summary>After any change. <c>previous</c> is the machine settings before it (the same object if they didn't change).</summary>
    public event Action<MachineSettings>? Changed;

    public void Set(MachineSettings next)
    {
        next = next.Normalized();
        if (next == Machine) return;
        var previous = Machine;
        Machine = next;
        _machineDirty = true;
        // A player per input: new inputs get a fresh profile (or the one saved for that seat), removed ones keep their file.
        while (_players.Count < next.Inputs.Count)
        {
            _players.Add(LoadPlayer(_players.Count) ?? new PlayerProfile().Normalized(_players.Count));
            _playerDirty[_players.Count - 1] = true;
        }
        if (_players.Count > next.Inputs.Count) _players.RemoveRange(next.Inputs.Count, _players.Count - next.Inputs.Count);
        Touch(previous);
    }

    public void SetPlayer(int index, PlayerProfile next)
    {
        if ((uint)index >= (uint)_players.Count) return;
        next = next.Normalized(index);
        if (next == _players[index]) return;
        _players[index] = next;
        _playerDirty[index] = true;
        Touch(Machine);
    }

    /// <summary>Changes the active player's profile.</summary>
    public void Set(PlayerProfile next) => SetPlayer(ActivePlayer, next);

    private void Touch(MachineSettings previous)
    {
        _saveAt = Now + SaveDelaySeconds;
        Changed?.Invoke(previous);
    }

    private static double Now => Environment.TickCount64 / 1000.0;

    /// <summary>Call regularly (every frame): writes changes once they have settled for half a second.</summary>
    public void SaveIfDue()
    {
        if (Now >= _saveAt) Flush();
    }

    /// <summary>Writes pending changes now (on exit). Failures are kept in <see cref="SaveError"/> and retried later.</summary>
    public void Flush()
    {
        _saveAt = double.PositiveInfinity;
        try
        {
            if (_machineDirty) Write(_paths.MachineFile, Machine.ToJson());
            _machineDirty = false;
            for (var k = 0; k < _players.Count; k++)
            {
                if (!_playerDirty[k]) continue;
                Write(_paths.ProfileFile(k), _players[k].ToJson());
                _playerDirty[k] = false;
            }
            SaveError = null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            SaveError = $"Could not save settings: {e.Message}";
            _saveAt = Now + RetryDelaySeconds;
        }
    }

    /// <summary>Writes atomically (temp file + rename) so a crash can't leave a half-written file.</summary>
    private static void Write(string path, string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, path, overwrite: true);
    }

    private (MachineSettings, List<PlayerProfile>) Load()
    {
        if (!File.Exists(_paths.MachineFile) && File.Exists(_paths.LegacySettingsFile) && Migrate() is { } migrated) return migrated;
        var machine = (Read(_paths.MachineFile, AppCoreJson.Default.MachineSettings) ?? new MachineSettings()).Normalized();
        var players = new List<PlayerProfile>();
        for (var k = 0; k < machine.Inputs.Count; k++) players.Add(LoadPlayer(k) ?? new PlayerProfile().Normalized(k));
        return (machine, players);
    }

    private PlayerProfile? LoadPlayer(int player) => Read(_paths.ProfileFile(player), AppCoreJson.Default.PlayerProfile)?.Normalized(player);

    /// <summary>
    /// Versions 1 and 2 kept everything in settings.json: split it and write the new files. The old file stays where
    /// it is, untouched (a backup, and what an older build still reads).
    /// </summary>
    private (MachineSettings, List<PlayerProfile>)? Migrate()
    {
        if (Read(_paths.LegacySettingsFile, AppCoreJson.Default.LegacySettings) is not { } legacy) return null;
        var (machine, players) = legacy.Convert();
        _machineDirty = true;
        for (var k = 0; k < players.Count; k++) _playerDirty[k] = true;
        _saveAt = 0;
        return (machine, players);
    }

    private T? Read<T>(string path, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type) where T : class
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize(File.ReadAllText(path), type) : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            LoadMessage = $"Ignoring unreadable {Path.GetFileName(path)}: {e.Message}";
            return null;
        }
    }

    /// <summary>The play settings of the active player on this machine. Allocation-free: read every frame.</summary>
    private sealed class PlaySettings(SettingsStore store) : IPlaySettings
    {
        public float SongVolumeDb => store.Player.SongVolumeDb;
        public double AudioOffsetMs => store.Machine.CurrentAv.AudioMs;
        public double VideoOffsetMs => store.Machine.CurrentAv.VideoMs;
        public bool Detection => store.Player.Detection;
        public int DetectionInput => store.ActivePlayer;
        public Strictness Strictness => store.Player.Strictness;
        public GuitarProfile? Guitar => store.Player.Guitar;
        public string RecordingFolder => store.Machine.RecordingFolder;
    }
}
