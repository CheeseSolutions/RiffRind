using RiffRind.Audio.Engine;

namespace RiffRind.AppCore;

/// <summary>
/// Who plays (docs/flows.md, "Who plays"): the <see cref="Seats"/> worked out from the gears, the profiles and the
/// devices that are plugged in, the <see cref="Guests"/> who joined without an instrument, and so the
/// <see cref="Players"/>. It changes the gears of the <see cref="SettingsStore"/> it belongs to (who plays a gear
/// and whether it is put down are kept with the gear) and nothing else of it. One thread (the UI's).
/// </summary>
public sealed class Roster
{
    private readonly SettingsStore _store;
    private List<(string Id, string Description)>? _inputs; // null: not listed yet, every gear counts as plugged in
    private List<string>? _noteDevices;                      // likewise, for gears that report their notes
    private IReadOnlyList<Seat> _seats = [];
    private List<string> _guestIds = []; // the session only: not saved
    private readonly List<string> _order = []; // the players in the order they joined (the session only)
    private IReadOnlyList<Profile> _guests = [], _playing = [];
    private bool _frozen;

    internal Roster(SettingsStore store) => _store = store;

    private MachineSettings Machine => _store.Machine;
    private IReadOnlyList<Profile> AllProfiles => _store.Profiles;
    private Profile? FindProfile(string id) => _store.FindProfile(id);
    private void Set(MachineSettings next) => _store.Set(next);
    private void Set(Gear gear) => _store.Set(gear);
    private void Touch(MachineSettings previous) => _store.Touch(previous);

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
    public bool CanAddPlayer => _playing.Count < EngineAbi.MaxInputs && AllProfiles.Any(p => _playing.All(x => x.Id != p.Id));
    /// <summary>The profile of player k (<see cref="Players"/>), or the first profile when nobody is there (someone watching).</summary>
    public Profile ProfileOf(int player) => (uint)player < (uint)_playing.Count ? _playing[player] : AllProfiles[0];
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
            if (g.Id == chosen.Id)
            {
                gears.Add(g with { Standby = false, Profile = profileId });
            }
            else if (g.Id == mine?.Id)
            {
                gears.Add(swap ? g with { Standby = false, Profile = other! } : g with { Standby = true });
            }
            else if (!g.Standby && g.SharesInputWith(chosen))
            {
                // One gear per input: its player goes on without an instrument.
                if (_seats.FirstOrDefault(x => x.Gear.Id == g.Id) is { } displaced) guests.Add(displaced.Profile.Id);
                gears.Add(g with { Standby = true });
            }
            else
            {
                gears.Add(g);
            }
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
    /// Another profile plays where player <paramref name="player"/> is (<see cref="Players"/>): the one way to say
    /// who a place in the session belongs to, with or without an instrument. Profiles are exclusive: one that is in
    /// the session already swaps places.
    /// </summary>
    public void SetProfile(int player, string profileId)
    {
        if ((uint)player >= (uint)_playing.Count) return;
        if (player < _seats.Count) Assign(player, profileId);
        else SetGuest(_playing[player].Id, profileId);
    }

    /// <summary>
    /// Puts another profile where a player without an instrument is: one that plays an instrument or is another
    /// such player swaps with it, one that isn't playing takes its place.
    /// </summary>
    private void SetGuest(string guestId, string profileId)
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

    /// <summary>
    /// Puts a profile on a seat. A profile that sits on another seat, or is a guest, swaps with this seat's (profiles
    /// are exclusive).
    /// </summary>
    private void Assign(int seat, string profileId)
    {
        if ((uint)seat >= (uint)_seats.Count || FindProfile(profileId) is null) return;
        var mine = _seats[seat];
        if (mine.Profile.Id == profileId) return;
        // A guest takes the seat; whoever sat there waits as a guest in their place.
        if (_guestIds.Contains(profileId)) _guestIds = [.. _guestIds.Select(id => id == profileId ? mine.Profile.Id : id)];
        Trade(mine.Profile.Id, profileId);
        var gears = Machine.Gears.Select(g => g.Id == mine.Gear.Id ? g with { Profile = profileId } : g).ToList();
        foreach (var other in _seats)
        {
            if (other.Index != seat && other.Profile.Id == profileId)
                gears = [.. gears.Select(g => g.Id == other.Gear.Id ? g with { Profile = mine.Profile.Id } : g)];
        }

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
    internal bool Reseat()
    {
        var machine = Machine;
        var gears = machine.Gears;
        if (!_frozen && _inputs is not null)
        {
            // A device made for this without a gear yet: here is its gear.
            foreach (var (id, description) in _inputs)
            {
                if (Gear.IsKnownDevice(id, description) && gears.All(g => g.Audio.Device != id))
                    gears = [.. gears, SettingsStore.NewGear(gears, id, 0, Music.Instrument.Guitar, null, auto: true) with { Standby = !Wanted(gears) }];
            }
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
            {
                foreach (var id in guestIds)
                    if (FindProfile(id) is { } guest && seats.All(s => s.Profile.Id != id)) { profile = guest; break; }
            }

            profile ??= AllProfiles.FirstOrDefault(p => seats.All(s => s.Profile.Id != p.Id) && sitting.All(o => o.Profile != p.Id));
            profile ??= AllProfiles.FirstOrDefault(p => seats.All(s => s.Profile.Id != p.Id));
            if (profile is null) { profile = _store.NewProfile(null); created = true; }
            var gear = g.Profile == profile.Id ? g : g with { Profile = profile.Id };
            if (!ReferenceEquals(gear, g)) gears = [.. gears.Select(x => x.Id == gear.Id ? gear : x)];
            seats.Add(new Seat(seats.Count, gear, profile));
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
            _store.Reseated(gears);
        }
        _seats = seats;
        return true;
    }

    /// <summary>Whether a gear that appears is played without being chosen: nobody plays an instrument yet, or a player has none.</summary>
    internal bool Wanted(IReadOnlyList<Gear> gears) => _guestIds.Count > 0 || !gears.Any(g => !g.Standby && Available(g));

}
