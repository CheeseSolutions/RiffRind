using System.Text.Json;
using RiffRind.Analysis.Detection;
using RiffRind.Audio.Engine;
using RiffRind.Play;

namespace RiffRind.AppCore;

/// <summary>
/// The current <see cref="MachineSettings"/> (with the gears) and the <see cref="Profile"/>s, and their files; who
/// plays what is the <see cref="Roster"/>'s. Changes replace a
/// whole record, raise <see cref="Changed"/> and are saved shortly after (<see cref="SaveIfDue"/>). One thread (the UI's).
/// </summary>
public sealed class SettingsStore
{
    private readonly AppPaths _paths;
    private readonly List<Profile> _profiles;
    private readonly HashSet<string> _dirtyProfiles = [], _deletedProfiles = [];
    private readonly PlayerSettings[] _players = new PlayerSettings[EngineAbi.MaxInputs];
    private bool _machineDirty;
    private SaveTimer _save = new();

    /// <summary>Loads the settings, or the defaults for what is missing or unreadable (see <see cref="LoadMessage"/>).</summary>
    public SettingsStore(AppPaths paths)
    {
        _paths = paths;
        Machine = (Read(_paths.MachineFile, AppCoreJson.Default.MachineSettings) ?? new MachineSettings()).Normalized();
        _profiles = LoadProfiles();
        Session = new SessionSettings(this);
        for (var k = 0; k < _players.Length; k++) _players[k] = new PlayerSettings(this, k);
        Roster = new Roster(this);
        Roster.Reseat();
    }

    public AppPaths Paths => _paths;
    public MachineSettings Machine { get; private set; }
    /// <summary>Who plays which instrument now (<see cref="AppCore.Roster"/>).</summary>
    public Roster Roster { get; }
    /// <summary>Every profile, plugged in or not; at least one.</summary>
    public IReadOnlyList<Profile> Profiles => _profiles;
    /// <summary>What playing a song reads every frame, for everyone.</summary>
    public ISessionSettings Session { get; }
    /// <summary>
    /// What playing a song reads every frame for player k (<see cref="Players"/>); a guest or a place nobody takes has
    /// no input and no detection.
    /// </summary>
    public IPlayerSettings Player(int player) => _players[Math.Clamp(player, 0, _players.Length - 1)];
    /// <summary>What listening to that player's instrument depends on (<see cref="AudioNoteJudge"/>).</summary>
    public IAudioJudgeSettings AudioJudge(int player) => _players[Math.Clamp(player, 0, _players.Length - 1)];
    /// <summary>Something that went wrong while loading (a file that couldn't be read and was ignored), for the UI to show.</summary>
    public Problem? LoadProblem { get; private set; }
    /// <summary>Why the last save failed, or null. It is retried.</summary>
    public Problem? SaveProblem { get; private set; }

    /// <summary>After any change. <c>previous</c> is the machine settings before it (the same object if they didn't change).</summary>
    public event Action<MachineSettings>? Changed;

    public void Set(MachineSettings next)
    {
        next = next.Normalized();
        if (next == Machine) return;
        var previous = Machine;
        Machine = next;
        _machineDirty = true;
        Roster.Reseat();
        Touch(previous);
    }

    /// <summary>Changes a gear (by its id), or adds it.</summary>
    public void Set(Gear gear) => Set(Machine.WithGear(gear));

    /// <summary>Changes a profile (by its id).</summary>
    public void Set(Profile next)
    {
        var index = _profiles.FindIndex(p => p.Id == next.Id);
        if (index < 0) return;
        next = next.Normalized();
        if (next == _profiles[index]) return;
        _profiles[index] = next;
        _dirtyProfiles.Add(next.Id);
        Roster.Reseat();
        Touch(Machine);
    }

    public Profile? FindProfile(string id)
    {
        foreach (var p in _profiles) if (p.Id == id) return p;
        return null;
    }

    /// <summary>A new profile called <paramref name="name"/> (null: "Player N").</summary>
    public Profile AddProfile(string? name = null)
    {
        var profile = NewProfile(name);
        Touch(Machine);
        return profile;
    }

    internal Profile NewProfile(string? name)
    {
        var n = 1;
        while (_profiles.Any(p => p.Id == $"p{n}")) n++;
        // (The lowest number no profile is called by, as the ids go: a deleted Player 1 is the next one again.)
        var number = 1;
        while (name is null && _profiles.Any(p => p.Name == $"Player {number}")) number++;
        var profile = new Profile { Id = $"p{n}", Name = name ?? $"Player {number}" }.Normalized();
        _profiles.Add(profile);
        _dirtyProfiles.Add(profile.Id);
        _deletedProfiles.Remove(profile.Id);
        return profile;
    }

    /// <summary>
    /// Moves a profile to place <paramref name="to"/> among the profiles (the order every list of them shows, and
    /// the one new players are offered in). The order is kept (<see cref="MachineSettings.ProfileOrder"/>).
    /// </summary>
    public bool MoveProfile(string id, int to)
    {
        var from = _profiles.FindIndex(p => p.Id == id);
        to = Math.Clamp(to, 0, _profiles.Count - 1);
        if (from < 0 || from == to) return false;
        var profile = _profiles[from];
        _profiles.RemoveAt(from);
        _profiles.Insert(to, profile);
        Set(Machine with { ProfileOrder = [.. _profiles.Select(p => p.Id)] });
        return true;
    }

    /// <summary>
    /// The profiles in the user's order: the ids <paramref name="order"/> names first, as it names them, then the
    /// others by their number (p2 before p10).
    /// </summary>
    internal static List<Profile> Ordered(IEnumerable<Profile> profiles, IReadOnlyList<string> order)
    {
        static int Number(string id) => id.Length > 1 && int.TryParse(id.AsSpan(1), out var n) ? n : int.MaxValue;
        int Place(string id)
        {
            for (var i = 0; i < order.Count; i++) if (order[i] == id) return i;
            return order.Count;
        }
        return [.. profiles.OrderBy(p => Place(p.Id)).ThenBy(p => Number(p.Id)).ThenBy(p => p.Id, StringComparer.Ordinal)];
    }

    /// <summary>Deletes a profile and its file. The last one stays.</summary>
    public bool RemoveProfile(string id)
    {
        if (_profiles.Count <= 1 || _profiles.FindIndex(p => p.Id == id) is not (>= 0 and var index)) return false;
        _profiles.RemoveAt(index);
        _dirtyProfiles.Remove(id);
        _deletedProfiles.Add(id);
        Roster.Reseat();
        Touch(Machine);
        return true;
    }

    /// <summary>
    /// A new gear on an input. It is played at once when nobody plays yet or a player waits for an instrument;
    /// otherwise it is there for a player to choose (<see cref="SetGear"/>).
    /// </summary>
    public Gear AddGear(string device, int channel, Music.Instrument? instrument = null, string? name = null)
    {
        var gear = NewGear(Machine.Gears, device, channel, instrument ?? Music.Instrument.Guitar, name, auto: false);
        gear = gear with { Standby = !Roster.Wanted(Machine.Gears) || Roster.Seats.Any(s => s.Gear.SharesInputWith(gear)) };
        Set(Machine with { Gears = [.. Machine.Gears, gear] });
        return Machine.FindGear(gear.Id)!;
    }

    internal static Gear NewGear(IReadOnlyList<Gear> gears, string device, int channel, Music.Instrument instrument, string? name, bool auto)
    {
        var kind = Gear.DefaultName(instrument);
        var title = name ?? kind;
        for (var n = 2; name is null && gears.Any(g => g.Name == title); n++) title = $"{kind} {n}";
        var gear = Instruments.Of(instrument).NewGear(instrument) with { Id = Gear.NewId(gears), Name = title, Auto = auto };
        // (A gear that reports its notes comes with its device; the others go on the audio input asked for.)
        return gear.ReportsNotes ? gear : gear.OnInput(device, channel);
    }

    public void RemoveGear(string id) => Set(Machine with { Gears = [.. Machine.Gears.Where(g => g.Id != id)] });

    /// <summary>
    /// The tuner found a gear in a tuning (before a song): remembered, and the gear's tuning from now on. A tuning
    /// that isn't in the list yet is added as the user's own, named after its notes.
    /// </summary>
    public void MarkTuned(string gearId, Music.Instrument instrument, int[] strings, double cents)
    {
        var name = Music.Guitar.TuningPresets.NameOf(instrument, strings);
        var machine = Machine;
        if (machine.FindGear(gearId) is not { } gear) return;
        var tuning = machine.Tunings.FirstOrDefault(t => t.Instrument == instrument && t.Strings.AsSpan().SequenceEqual(strings));
        if (tuning is null)
        {
            var custom = new CustomTuningData(name, instrument, string.Join(' ', strings.Select(n => Music.Notes.Name(n))));
            if (custom.ToTuning() is { } made)
            {
                machine = machine with { CustomTunings = [.. machine.CustomTunings.Where(c => c.Name != name), custom] };
                tuning = made;
            }
        }
        Set(machine.WithGear(gear with { Guitar = gear.Guitar with { Tuned = [.. strings], TunedCents = cents, TuningId = tuning?.Id ?? gear.Guitar.TuningId } }));
    }

    /// <summary>The roster gave gears their players: kept with the machine, without working the seats out again.</summary>
    internal void Reseated(IReadOnlyList<Gear> gears)
    {
        Machine = Machine with { Gears = [.. gears] };
        _machineDirty = true;
    }

    /// <summary>The updater changed <see cref="MachineSettings.Updates"/> in place: saved like any other change.</summary>
    public void UpdatesChanged()
    {
        _machineDirty = true;
        _save.Changed();
    }

    internal void Touch(MachineSettings previous)
    {
        _save.Changed();
        Changed?.Invoke(previous);
    }

    /// <summary>Call regularly (every frame): writes changes once they have settled for half a second.</summary>
    public void SaveIfDue()
    {
        if (_save.Due) Flush();
    }

    /// <summary>Writes pending changes now (on exit). Failures are kept in <see cref="SaveError"/> and retried later.</summary>
    public void Flush()
    {
        _save.Done();
        try
        {
            if (_machineDirty) Songs.SafeFile.Write(_paths.MachineFile, Machine.ToJson());
            _machineDirty = false;
            foreach (var id in _dirtyProfiles.ToArray())
            {
                if (FindProfile(id) is { } profile) Songs.SafeFile.Write(_paths.ProfileFile(id), profile.ToJson());
                _dirtyProfiles.Remove(id);
            }
            foreach (var id in _deletedProfiles.ToArray())
            {
                File.Delete(_paths.ProfileFile(id));
                _deletedProfiles.Remove(id);
            }
            SaveProblem = null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            SaveProblem = new Problem(ProblemKind.SettingsNotSaved, e.Message);
            _save.Retry();
        }
    }

    /// <summary>Every profile file; a first profile when there is none.</summary>
    private List<Profile> LoadProfiles()
    {
        var list = new List<Profile>();
        if (Directory.Exists(_paths.ProfilesDirectory))
        {
            foreach (var file in Directory.EnumerateFiles(_paths.ProfilesDirectory, "*.json").Order(StringComparer.Ordinal))
            {
                if (Read(file, AppCoreJson.Default.Profile) is { } profile)
                    list.Add((profile with { Id = Path.GetFileNameWithoutExtension(file) }).Normalized());
            }
        }

        if (list.Count == 0)
        {
            list.Add(new Profile { Id = "p1", Name = "Player 1" }.Normalized());
            _dirtyProfiles.Add("p1");
            _save.AtOnce();
        }
        return Ordered(list, Machine.ProfileOrder);
    }

    private T? Read<T>(string path, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type) where T : class
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize(File.ReadAllText(path), type) : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            LoadProblem = new Problem(ProblemKind.SettingsUnreadable, e.Message, path);
            return null;
        }
    }

    private sealed class SessionSettings(SettingsStore store) : ISessionSettings
    {
        public float SongVolumeDb => store.Machine.SongVolumeDb;
        public double AudioOffsetMs => store.Machine.CurrentAv.AudioMs;
        public double VideoOffsetMs => store.Machine.CurrentAv.VideoMs;
    }

    /// <summary>The play settings of one seat. Allocation-free: read every frame.</summary>
    private sealed class PlayerSettings(SettingsStore store, int seat) : IPlayerSettings, IAudioJudgeSettings
    {
        private Seat? Seat => seat < store.Roster.Seats.Count ? store.Roster.Seats[seat] : null;
        public int Input => Seat?.Index ?? -1;
        public bool Detection => Seat?.Profile.Detection ?? false;
        public Strictness Strictness => Seat?.Profile.Strictness ?? Strictness.Lenient;
        // The calibrated guitar: its noise floor (when measured on this input) and how far it sits from the tuning.
        public double NoiseRms => Seat?.Gear.Guitar.Calibration?.NoiseRms ?? 0;
        public double TuningOffsetCents => Seat?.Gear.Guitar.Calibration?.TuningOffsetCents ?? 0;
    }
}
