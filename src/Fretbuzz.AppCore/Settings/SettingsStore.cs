using Fretbuzz.Play;
using System.Text.Json;
using Fretbuzz.Analysis.Detection;
using Fretbuzz.Audio.Engine;

namespace Fretbuzz.AppCore;

/// <summary>
/// The current <see cref="MachineSettings"/> (with the gears), the <see cref="Profile"/>s, the <see cref="Seats"/>
/// worked out from them and the devices that are plugged in, the <see cref="Guests"/> added by hand and so the
/// <see cref="Players"/> (docs/flows.md), and their files. Changes replace a
/// whole record, raise <see cref="Changed"/> and are saved shortly after (<see cref="SaveIfDue"/>). One thread (the UI's).
/// </summary>
public sealed class SettingsStore
{
    private const double SaveDelaySeconds = 0.5, RetryDelaySeconds = 10;
    private readonly AppPaths _paths;
    private readonly List<Profile> _profiles;
    private readonly HashSet<string> _dirtyProfiles = [], _deletedProfiles = [];
    private readonly PlayerSettings[] _players = new PlayerSettings[EngineAbi.MaxInputs];
    private List<(string Id, string Description)>? _inputs; // null: not listed yet, every gear counts as plugged in
    private List<string>? _noteDevices;                      // likewise, for gears that report their notes
    private IReadOnlyList<Seat> _seats = [];
    private List<string> _guestIds = []; // the session only: not saved
    private readonly List<string> _order = []; // the players in the order they joined (the session only)
    private IReadOnlyList<Profile> _guests = [], _playing = [];
    private bool _machineDirty, _frozen;
    private double _saveAt = double.PositiveInfinity;

    /// <summary>Loads the settings, or the defaults for what is missing or unreadable (see <see cref="LoadMessage"/>).</summary>
    public SettingsStore(AppPaths paths)
    {
        _paths = paths;
        Machine = (Read(_paths.MachineFile, AppCoreJson.Default.MachineSettings) ?? new MachineSettings()).Normalized();
        _profiles = LoadProfiles();
        Session = new SessionSettings(this);
        for (var k = 0; k < _players.Length; k++) _players[k] = new PlayerSettings(this, k);
        Reseat();
    }

    public AppPaths Paths => _paths;
    public MachineSettings Machine { get; private set; }
    /// <summary>Every profile, plugged in or not; at least one.</summary>
    public IReadOnlyList<Profile> Profiles => _profiles;
    /// <summary>The gears that are plugged in with the profiles playing them; seat k is engine input k. A new list whenever anything about them changes.</summary>
    public IReadOnlyList<Seat> Seats => _seats;
    /// <summary>
    /// The players without an instrument (they joined without one, or put theirs down): they get a part and a view,
    /// nothing is heard or judged. An instrument that appears goes to the first of them. Not saved. A new list
    /// whenever it changes.
    /// </summary>
    public IReadOnlyList<Profile> Guests => _guests;
    /// <summary>
    /// Everyone in the session: player k is seat k's profile, then the guests; at most
    /// <see cref="EngineAbi.MaxInputs"/>. Player k has engine input k only while k &lt; <see cref="Seats"/>.Count.
    /// A new list whenever it changes.
    /// </summary>
    public IReadOnlyList<Profile> Players => _playing;
    /// <summary>Whether another player can join (<see cref="AddPlayer"/>).</summary>
    public bool CanAddPlayer => _playing.Count < EngineAbi.MaxInputs && _profiles.Any(p => _playing.All(x => x.Id != p.Id));
    /// <summary>What playing a song reads every frame, for everyone.</summary>
    public ISessionSettings Session { get; }
    /// <summary>
    /// What playing a song reads every frame for player k (<see cref="Players"/>); a guest or a place nobody takes has
    /// no input and no detection.
    /// </summary>
    public IPlayerSettings Player(int player) => _players[Math.Clamp(player, 0, _players.Length - 1)];
    /// <summary>What listening to that player's instrument depends on (<see cref="AudioNoteJudge"/>).</summary>
    public IAudioJudgeSettings AudioJudge(int player) => _players[Math.Clamp(player, 0, _players.Length - 1)];
    /// <summary>The profile of player k (<see cref="Players"/>), or the first profile when nobody is there (someone watching).</summary>
    public Profile ProfileOf(int player) => (uint)player < (uint)_playing.Count ? _playing[player] : _profiles[0];
    /// <summary>
    /// The seat whose tone plays a sound for player k (an example, a figure, a question): theirs, else the last one
    /// (a guest hears through someone's tone). Judging stays with the player's own seat.
    /// </summary>
    public int ToneSeatOf(int player) => Math.Min(player, Math.Max(0, _seats.Count - 1));
    /// <summary>The neck of player k's gear, or the default neck for someone without one (a guest, someone watching).</summary>
    /// <summary>The gear player <paramref name="player"/> plays; null when nobody sits there.</summary>
    public Gear? GearOf(int player) => (uint)player < (uint)_seats.Count ? _seats[player].Gear : null;
    public NeckSettings NeckOf(int player) => (uint)player < (uint)_seats.Count ? _seats[player].Gear.Guitar.Neck : DefaultNeck;
    public static NeckSettings DefaultNeck { get; } = new();

    /// <summary>
    /// A profile joins the session (docs/flows.md, "Who plays"). It takes the first instrument that is there and
    /// that nobody plays; without one it watches along until it chooses one (<see cref="SetGear"/>).
    /// </summary>
    public void AddPlayer(string profileId)
    {
        if (_frozen || !CanAddPlayer || FindProfile(profileId) is null || _playing.Any(p => p.Id == profileId)) return;
        _guestIds = [.. _guestIds, profileId];
        var free = _seats.Count < EngineAbi.MaxInputs
            ? Machine.Gears.FirstOrDefault(g => g.Standby && Available(g) && _seats.All(s => !s.Gear.SharesInputWith(g)))
            : null;
        var joined = Reseat();
        if (free is not null) SetGear(profileId, free.Id);
        else if (joined) Touch(Machine);
    }

    /// <summary>A player leaves the session. Their instrument stays there for someone else.</summary>
    public void RemovePlayer(string profileId)
    {
        if (_frozen || _playing.All(p => p.Id != profileId)) return;
        _guestIds = [.. _guestIds.Where(id => id != profileId)];
        _order.Remove(profileId);
        if (_seats.FirstOrDefault(s => s.Profile.Id == profileId) is { } seat) Set(seat.Gear with { Standby = true });
        else if (Reseat()) Touch(Machine);
    }

    /// <summary>Two profiles trade their places in the session's order (one that isn't in it takes the other's).</summary>
    private void Trade(string a, string b)
    {
        int at = _order.IndexOf(a), bt = _order.IndexOf(b);
        if (at >= 0) _order[at] = b;
        if (bt >= 0) _order[bt] = a;
    }

    /// <summary>Whether a gear can be played now: it has a way into the computer and that is there.</summary>
    public bool Available(Gear gear) => gear.HasConnection && PluggedIn(gear);

    /// <summary>Counts up whenever the devices that are there change (what <see cref="Available"/> answers from).</summary>
    public int DevicesVersion { get; private set; }

    /// <summary>
    /// A player's instrument: <paramref name="gearId"/>, or none (null: they watch along). An instrument someone
    /// else plays is swapped for the player's own; other gears on the chosen one's input are put down.
    /// </summary>
    public void SetGear(string profileId, string? gearId)
    {
        if (_frozen || _playing.All(p => p.Id != profileId)) return;
        var mine = _seats.FirstOrDefault(s => s.Profile.Id == profileId)?.Gear;
        var guests = _guestIds.Where(id => id != profileId).ToList();
        if (gearId is null)
        {
            if (mine is null) return;
            _guestIds = [.. guests, profileId];
            Set(mine with { Standby = true });
            return;
        }
        if (Machine.FindGear(gearId) is not { } chosen || !Available(chosen) || chosen.Id == mine?.Id) return;
        // Whoever plays it takes the player's own, when that can be played beside the chosen one.
        var other = _seats.FirstOrDefault(s => s.Gear.Id == chosen.Id)?.Profile.Id;
        var swap = other is not null && mine is not null && !mine.SharesInputWith(chosen);
        if (other is not null && !swap) guests.Add(other);
        var gears = new List<Gear>(Machine.Gears.Count);
        foreach (var g in Machine.Gears)
        {
            if (g.Id == chosen.Id) gears.Add(g with { Standby = false, Profile = profileId });
            else if (g.Id == mine?.Id) gears.Add(swap ? g with { Standby = false, Profile = other! } : g with { Standby = true });
            else if (!g.Standby && g.SharesInputWith(chosen))
            {
                // One gear per input: its player goes on without an instrument.
                if (_seats.FirstOrDefault(x => x.Gear.Id == g.Id) is { } displaced) guests.Add(displaced.Profile.Id);
                gears.Add(g with { Standby = true });
            }
            else gears.Add(g);
        }
        if (mine is null && _seats.Count >= EngineAbi.MaxInputs && other is null) return;
        _guestIds = [.. guests.Distinct()];
        Set(Machine with { Gears = gears });
    }

    /// <summary>
    /// Who plays a gear: a profile (it joins the session if it isn't in it), or nobody (null: the gear is put down
    /// and its player goes on without an instrument).
    /// </summary>
    public void SetPlayer(Gear gear, string? profileId)
    {
        if (_frozen) return;
        if (profileId is null)
        {
            if (_seats.FirstOrDefault(s => s.Gear.Id == gear.Id) is { } seat) SetGear(seat.Profile.Id, null);
            else if (!gear.Standby) Set(gear with { Standby = true });
            return;
        }
        if (FindProfile(profileId) is null) return;
        if (_playing.All(p => p.Id != profileId))
        {
            if (_playing.Count >= EngineAbi.MaxInputs) return;
            _guestIds = [.. _guestIds, profileId];
            Reseat();
        }
        SetGear(profileId, gear.Id);
    }

    /// <summary>
    /// Puts another profile where a player without an instrument is: one that plays an instrument or is another
    /// such player swaps with it, one that isn't playing takes its place.
    /// </summary>
    public void SetGuest(string guestId, string profileId)
    {
        if (_frozen || guestId == profileId || !_guestIds.Contains(guestId) || FindProfile(profileId) is null) return;
        if (_seats.FirstOrDefault(s => s.Profile.Id == profileId) is { } seat) { Assign(seat.Index, guestId); return; }
        _guestIds = [.. _guestIds.Select(id => id == guestId ? profileId : id == profileId ? guestId : id)];
        Trade(guestId, profileId);
        if (Reseat()) Touch(Machine);
    }

    /// <summary>
    /// While set, plugging and unplugging doesn't change who sits where (a song is being played: the engine would
    /// restart under it).
    /// </summary>
    public bool SeatsFrozen
    {
        get => _frozen;
        set
        {
            if (_frozen == value) return;
            _frozen = value;
            if (!value && Reseat()) Touch(Machine);
        }
    }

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
        Reseat();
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
        Reseat();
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

    private Profile NewProfile(string? name)
    {
        var n = 1;
        while (_profiles.Any(p => p.Id == $"p{n}")) n++;
        var number = _profiles.Count + 1;
        while (name is null && _profiles.Any(p => p.Name == $"Player {number}")) number++;
        var profile = new Profile { Id = $"p{n}", Name = name ?? $"Player {number}" }.Normalized();
        _profiles.Add(profile);
        _dirtyProfiles.Add(profile.Id);
        _deletedProfiles.Remove(profile.Id);
        return profile;
    }

    /// <summary>Deletes a profile and its file. The last one stays.</summary>
    public bool RemoveProfile(string id)
    {
        if (_profiles.Count <= 1 || _profiles.FindIndex(p => p.Id == id) is not (>= 0 and var index)) return false;
        _profiles.RemoveAt(index);
        _dirtyProfiles.Remove(id);
        _deletedProfiles.Add(id);
        Reseat();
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
        gear = gear with { Standby = !Wanted(Machine.Gears) || _seats.Any(s => s.Gear.SharesInputWith(gear)) };
        Set(Machine with { Gears = [.. Machine.Gears, gear] });
        return Machine.FindGear(gear.Id)!;
    }

    /// <summary>Whether a gear that appears is played without being chosen: nobody plays an instrument yet, or a player has none.</summary>
    private bool Wanted(IReadOnlyList<Gear> gears) => _guestIds.Count > 0 || !gears.Any(g => !g.Standby && Available(g));

    private static Gear NewGear(IReadOnlyList<Gear> gears, string device, int channel, Music.Instrument instrument, string? name, bool auto)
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

    /// <summary>
    /// Puts a profile on a seat. A profile that sits on another seat, or is a guest, swaps with this seat's (profiles
    /// are exclusive).
    /// </summary>
    public void Assign(int seat, string profileId)
    {
        if ((uint)seat >= (uint)_seats.Count || FindProfile(profileId) is null) return;
        var mine = _seats[seat];
        if (mine.Profile.Id == profileId) return;
        // A guest takes the seat; whoever sat there waits as a guest in their place.
        if (_guestIds.Contains(profileId)) _guestIds = [.. _guestIds.Select(id => id == profileId ? mine.Profile.Id : id)];
        Trade(mine.Profile.Id, profileId);
        var gears = Machine.Gears.Select(g => g.Id == mine.Gear.Id ? g with { Profile = profileId } : g).ToList();
        foreach (var other in _seats)
            if (other.Index != seat && other.Profile.Id == profileId)
                gears = [.. gears.Select(g => g.Id == other.Gear.Id ? g with { Profile = mine.Profile.Id } : g)];
        Set(Machine with { Gears = gears });
    }

    /// <summary>
    /// The input devices that are there now (the engine session lists them every couple of seconds): gears appear for
    /// devices made for this, and the seats follow what is plugged in.
    /// </summary>
    public void SetInputs(IEnumerable<(string Id, string Description)> inputs)
    {
        var list = inputs.ToList();
        if (_inputs is not null && _inputs.SequenceEqual(list)) return;
        _inputs = list;
        DevicesVersion++;
        if (Reseat()) Touch(Machine);
    }

    /// <summary>The note devices that are there now (<see cref="NoteInputs"/>): the gears that are one of them sit.</summary>
    public void SetNoteDevices(IEnumerable<string> ids)
    {
        var list = ids.ToList();
        if (_noteDevices is not null && _noteDevices.SequenceEqual(list)) return;
        _noteDevices = list;
        DevicesVersion++;
        if (Reseat()) Touch(Machine);
    }

    /// <summary>Whether a gear's way into the computer is there now.</summary>
    private bool PluggedIn(Gear g) => g.ReportsNotes
        ? _noteDevices is null || _noteDevices.Contains(g.Keys.Device)
        : g.Audio.Device.Length > 0 && (_inputs is null || _inputs.Any(i => i.Id == g.Audio.Device));

    /// <summary>
    /// Works the seats out again. Returns whether anything changed (the caller raises <see cref="Changed"/>).
    /// </summary>
    private bool Reseat()
    {
        var machine = Machine;
        var gears = machine.Gears;
        if (!_frozen && _inputs is not null)
        {
            // A device made for this without a gear yet: here is its gear.
            foreach (var (id, description) in _inputs)
                if (Gear.IsKnownDevice(id, description) && gears.All(g => g.Audio.Device != id))
                    gears = [.. gears, NewGear(gears, id, 0, Music.Instrument.Guitar, null, auto: true) with { Standby = !Wanted(gears) }];
        }

        // Who sits: frozen, the same gears as before; else every gear that is plugged in and in use on its input.
        var sitting = new List<Gear>();
        if (_frozen)
        {
            foreach (var seat in _seats)
                if (gears.FirstOrDefault(g => g.Id == seat.Gear.Id) is { } g) sitting.Add(g);
        }
        else
        {
            foreach (var g in gears)
            {
                if (sitting.Count == EngineAbi.MaxInputs) break;
                if (g.Standby || !g.HasConnection || sitting.Any(s => s.SharesInputWith(g))) continue;
                if (PluggedIn(g)) sitting.Add(g);
            }
        }

        // In the order the players joined (a gear nobody of the session played yet comes last).
        if (!_frozen && sitting.Count > 1)
            sitting = [.. sitting.OrderBy(g => _order.IndexOf(g.Profile) is >= 0 and var at ? at : int.MaxValue)];

        // A profile each: the one the gear had, unless an earlier seat has it; else a guest waiting for an input; else
        // one nobody sits with; else a new one.
        var seats = new List<Seat>(sitting.Count);
        var created = false;
        var guestIds = _guestIds;
        foreach (var g in sitting)
        {
            var profile = FindProfile(g.Profile) is { } own && seats.All(s => s.Profile.Id != own.Id) ? own : null;
            if (profile is null && !_frozen)
                foreach (var id in guestIds)
                    if (FindProfile(id) is { } guest && seats.All(s => s.Profile.Id != id)) { profile = guest; break; }
            profile ??= _profiles.FirstOrDefault(p => seats.All(s => s.Profile.Id != p.Id) && sitting.All(o => o.Profile != p.Id));
            profile ??= _profiles.FirstOrDefault(p => seats.All(s => s.Profile.Id != p.Id));
            if (profile is null) { profile = NewProfile(null); created = true; }
            var gear = g.Profile == profile.Id ? g : g with { Profile = profile.Id };
            if (!ReferenceEquals(gear, g)) gears = [.. gears.Select(x => x.Id == gear.Id ? gear : x)];
            seats.Add(new Seat(seats.Count, seats.Count, gear, profile)); // seat k is on engine input k (a gear that reports its notes too: its sound is made there)
        }

        // The guests: those that exist and didn't get a seat.
        guestIds = [.. guestIds.Where(id => FindProfile(id) is not null && seats.All(s => s.Profile.Id != id))];
        var guests = guestIds.Take(Math.Max(0, EngineAbi.MaxInputs - seats.Count)).Select(id => FindProfile(id)!).ToList();
        var guestsChanged = !guestIds.SequenceEqual(_guestIds) || guests.Count != _guests.Count
            || guests.Where((p, i) => !ReferenceEquals(p, _guests[i])).Any();
        if (guestsChanged)
        {
            _guestIds = guestIds;
            _guests = guests;
        }

        var changed = created || !ReferenceEquals(gears, machine.Gears) || seats.Count != _seats.Count;
        for (var k = 0; !changed && k < seats.Count; k++)
            changed = !ReferenceEquals(seats[k].Gear, _seats[k].Gear) || !ReferenceEquals(seats[k].Profile, _seats[k].Profile);
        if (changed || guestsChanged) _playing = [.. seats.Select(s => s.Profile), .. guestsChanged ? guests : _guests];
        _order.RemoveAll(id => seats.All(x => x.Profile.Id != id) && !guestIds.Contains(id));
        foreach (var seat in seats) if (!_order.Contains(seat.Profile.Id)) _order.Add(seat.Profile.Id);
        foreach (var id in guestIds) if (!_order.Contains(id)) _order.Add(id);
        if (!changed) return guestsChanged;
        if (!ReferenceEquals(gears, machine.Gears))
        {
            Machine = machine with { Gears = gears };
            _machineDirty = true;
        }
        _seats = seats;
        return true;
    }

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
            foreach (var id in _dirtyProfiles.ToArray())
            {
                if (FindProfile(id) is { } profile) Write(_paths.ProfileFile(id), profile.ToJson());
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

    /// <summary>Every profile file; a first profile when there is none.</summary>
    private List<Profile> LoadProfiles()
    {
        var list = new List<Profile>();
        if (Directory.Exists(_paths.ProfilesDirectory))
            foreach (var file in Directory.EnumerateFiles(_paths.ProfilesDirectory, "*.json").Order(StringComparer.Ordinal))
                if (Read(file, AppCoreJson.Default.Profile) is { } profile)
                    list.Add((profile with { Id = Path.GetFileNameWithoutExtension(file) }).Normalized());
        if (list.Count == 0)
        {
            list.Add(new Profile { Id = "p1", Name = "Player 1" }.Normalized());
            _dirtyProfiles.Add("p1");
            _saveAt = 0;
        }
        return list;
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
        private Seat? Seat => seat < store._seats.Count ? store._seats[seat] : null;
        public int Input => Seat?.Input ?? -1;
        public bool Detection => Seat?.Profile.Detection ?? false;
        public Strictness Strictness => Seat?.Profile.Strictness ?? Strictness.Lenient;
        // The calibrated guitar: its noise floor (when measured on this input) and how far it sits from the tuning.
        public double NoiseRms => Seat?.Gear.Guitar.Calibration?.NoiseRms ?? 0;
        public double TuningOffsetCents => Seat?.Gear.Guitar.Calibration?.TuningOffsetCents ?? 0;
    }
}
