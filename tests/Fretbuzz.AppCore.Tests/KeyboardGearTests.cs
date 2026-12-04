using Fretbuzz.Music;
using Fretbuzz.Play.Keyboard;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Keyboard;
using Fretbuzz.Songs.Library;

namespace Fretbuzz.AppCore.Tests;

/// <summary>A keyboard among the gears: it sits by its note device, without an audio input, and its notes arrive at its seat.</summary>
public sealed class KeyboardGearTests
{
    private readonly AppPaths _paths = new(Path.Combine(Path.GetTempPath(), "fretbuzz-tests-" + Guid.NewGuid().ToString("N"), "sub"));

    private sealed class Device(string id) : INoteDevice
    {
        public INoteSink? Sink;
        public string Id => id;
        public string? Label => null;
        public void Start(INoteSink sink) => Sink = sink;
        public void Stop() => Sink = null;
    }

    private sealed class Heard : INoteSink
    {
        public readonly List<NoteEvent> Events = [];
        public void Send(in NoteEvent e) => Events.Add(e);
    }

    private static Gear Keyboard(SettingsStore store, string device)
    {
        var gear = Instruments.Of(Instrument.Keyboard).NewGear(Instrument.Keyboard).OnDevice(device) with { Id = "keys", Name = "Keyboard" };
        store.Set(store.Machine with { Gears = [.. store.Machine.Gears, gear] });
        return gear;
    }

    [Fact]
    public void A_keyboard_that_cannot_be_unplugged_is_put_down_and_taken_up_again()
    {
        var store = new SettingsStore(_paths);
        var notes = new NoteInputs(store);
        var device = new Device(NoteDevices.PcKeyboard);
        notes.Add(device);
        Keyboard(store, NoteDevices.PcKeyboard);
        notes.Update();
        var player = Assert.Single(store.Roster.Seats).Profile.Id;
        store.Roster.SetGear(player, null);
        notes.Update();
        Assert.Empty(store.Roster.Seats);
        Assert.Null(device.Sink); // its keys are nobody's notes
        store.Roster.SetGear(player, "keys");
        notes.Update();
        Assert.Single(store.Roster.Seats);
        Assert.NotNull(device.Sink);
    }

    [Fact]
    public void A_keyboard_sits_while_its_note_device_is_there()
    {
        var store = new SettingsStore(_paths);
        var notes = new NoteInputs(store);
        Keyboard(store, "port");
        Assert.Empty(store.Roster.Seats); // the device isn't there
        var device = new Device("port");
        notes.Add(device);
        var seat = Assert.Single(store.Roster.Seats);
        Assert.Equal(InstrumentKind.Keyboard, seat.Gear.Instrument.Kind);
        Assert.True(seat.Gear.ReportsNotes);
        Assert.False(Instruments.Of(seat.Gear).ListenedTo);
        notes.Update();
        Assert.NotNull(device.Sink);
        Assert.True(notes.Of(0).Connected);
        Assert.Equal(0, notes.SeatOf("port"));
        notes.Remove("port");
        Assert.Empty(store.Roster.Seats);
        notes.Update();
        Assert.Null(device.Sink);
        Assert.False(notes.Of(0).Connected);
    }

    [Fact]
    public void Its_notes_reach_the_sound_at_once_and_the_listeners_at_the_next_frame()
    {
        var store = new SettingsStore(_paths);
        var notes = new NoteInputs(store);
        Keyboard(store, "port");
        var device = new Device("port");
        notes.Add(device);
        notes.Update();
        var (sound, judge) = (new Heard(), new Heard());
        var input = notes.Of(0);
        input.Sound = sound;
        input.Add(judge);

        device.Sink!.Send(NoteEvent.Down(60, 100, 1_000));
        device.Sink!.Send(NoteEvent.Down(64, 40, 2_000));
        Assert.Equal(2, sound.Events.Count); // from the device's thread, without waiting for a frame
        Assert.Empty(judge.Events);
        Assert.False(input.Keys.IsDown(60));
        notes.Update();
        Assert.Equal([60, 64], judge.Events.Select(e => e.Pitch));
        Assert.True(input.Keys.IsDown(60));
        Assert.Equal(40, input.Keys.Velocity(64));
        Assert.Equal(2, input.Keys.Down);

        device.Sink!.Send(NoteEvent.Up(60, 3_000));
        notes.Update();
        Assert.False(input.Keys.IsDown(60));
        Assert.Equal(1, input.Keys.Down);

        // The device goes while a key is held: the key is let go for everyone, nothing hangs.
        notes.Remove("port");
        notes.Update();
        Assert.Equal(0, input.Keys.Down);
        Assert.Contains(sound.Events, e => e is { Pitch: 64, On: false });
        Assert.Contains(judge.Events, e => e is { Pitch: 64, On: false });
    }

    [Fact]
    public void A_gear_becomes_a_keyboard_and_a_guitar_again_keeping_who_plays_it()
    {
        var store = new SettingsStore(_paths);
        var guitar = store.AddGear("cable", 0, Instrument.Guitar, "Mine") with { Tone = "Crunch" };
        var keys = guitar.WithInstrument(Instrument.Keyboard);
        Assert.Equal((guitar.Id, "Mine", "Crunch", guitar.Profile), (keys.Id, keys.Name, keys.Tone, keys.Profile));
        Assert.True(keys.ReportsNotes);
        Assert.Equal(NoteDevices.PcKeyboard, keys.Keys.Device);
        Assert.Equal(61, keys.Keyboard.Count);
        var back = keys.WithInstrument(Instrument.Bass);
        Assert.False(back.ReportsNotes);
        Assert.Equal(Instrument.Bass, back.Instrument);
        Assert.StartsWith("bass", back.Guitar.TuningId);
    }

    [Fact]
    public void A_gear_named_after_its_instrument_is_renamed_with_it()
    {
        var gear = Instruments.Of(Instrument.Guitar).NewGear(Instrument.Guitar) with { Name = Gear.DefaultName(Instrument.Guitar) };
        Assert.Equal("Keyboard", gear.WithInstrument(Instrument.Keyboard).Name);
    }

    [Fact]
    public void A_keyboard_without_a_device_yet_is_still_a_keyboard()
    {
        var keys = Instruments.Of(Instrument.Keyboard).NewGear(Instrument.Keyboard) with { Id = "k", Keys = new() };
        var guitar = Instruments.Of(Instrument.Guitar).NewGear(Instrument.Guitar) with { Id = "g" };
        Assert.True(keys.ReportsNotes);      // by what it is, not by whether a device was chosen
        Assert.False(keys.HasConnection);
        Assert.False(guitar.ReportsNotes);
        Assert.False(keys.SharesInputWith(guitar)); // (both had "" for a device: they counted as on one input)
        Assert.True(keys.OnDevice("pc").HasConnection);
    }

    [Fact]
    public void A_keyboard_starts_on_the_keys_part()
    {
        var support = Instruments.Of(Instrument.Keyboard);
        var gear = support.NewGear(Instrument.Keyboard);
        Assert.Equal(2, support.DefaultPart(gear, Parts(PartRole.Lead, PartRole.Bass, PartRole.Keys)));
        Assert.Equal(0, support.DefaultPart(gear, Parts(PartRole.Lead, PartRole.Bass)));
        // (The song list's "playable as set up" filter: the songs written for keys.)
        Assert.True(support.PlaysAsSetUp(new MachineSettings(), gear, new PartSummary("Keys", PartRole.Keys, Instrument.Keyboard, [], 10, false)));
        Assert.False(support.PlaysAsSetUp(new MachineSettings(), gear, new PartSummary("Lead", PartRole.Lead, Instrument.Guitar, [40, 45, 50, 55, 59, 64], 10, false)));
        Assert.False(support.PickOrFingers);
    }

    [Fact]
    public void The_keyboard_demo_is_a_song_of_the_library_made_in_code()
    {
        var library = new SongLibrary(_paths.SongLibraryCache, () => [], []);
        Instruments.Of(Instrument.Keyboard).AddSongs(library);
        var entry = Assert.Single(library.BuiltIn);
        Assert.True(entry.BuiltIn);
        Assert.Empty(library.Songs); // listed apart: the app offers it when somebody has a keyboard
        Assert.Equal((PartRole.Keys, Instrument.Keyboard), (entry.Parts[0].Role, entry.Parts[0].Instrument));
        var song = library.Open(entry);
        Assert.IsType<KeyboardPart>(song.Parts[0]);
        Assert.Equal(entry.Parts[0].Notes, song.Parts[0].NoteCount);
    }

    [Fact]
    public void A_settings_file_keeps_a_keyboard()
    {
        var store = new SettingsStore(_paths);
        var gear = Keyboard(store, NoteDevices.PcKeyboard);
        store.Set(store.Machine with { Gears = [gear with { Keyboard = gear.Keyboard with { Lowest = 21, Count = 88 } }] });
        store.Flush();
        var loaded = Assert.Single(new SettingsStore(_paths).Machine.Gears);
        Assert.Equal((Instrument.Keyboard, NoteDevices.PcKeyboard, 21, 88, 108), (loaded.Instrument, loaded.Keys.Device, loaded.Keyboard.Lowest, loaded.Keyboard.Count, loaded.Keyboard.Highest));
    }

    [Fact]
    public void A_seated_keyboard_plays_through_a_note_source_on_a_generated_input()
    {
        var store = new SettingsStore(_paths);
        var engine = new FakeEngine();
        using var notes = new NoteInputs(store, engine);
        store.AddGear("cable", 0);
        Keyboard(store, "port");
        var device = new Device("port");
        notes.Add(device);
        notes.Update();
        var seat = store.Roster.Seats.Single(s => s.Gear.ReportsNotes);

        var config = store.Machine.ToEngineConfig(store.Roster.Seats);
        Assert.Equal(2, config.InputCount);
        Assert.Equal(Audio.Engine.InputSource.Generated, config.Inputs[seat.Index].Source);
        Assert.Equal(Audio.Engine.InputSource.Device, config.Inputs[1 - seat.Index].Source);

        var ring = engine.Notes[seat.Index];
        device.Sink!.Send(NoteEvent.Down(60, 100, 5));
        device.Sink!.Send(NoteEvent.Up(60, 9));
        Assert.True(ring.Read(out var down));
        Assert.True(ring.Read(out var up));
        Assert.Equal((60, 100, 5L), (down.Pitch, down.Velocity, down.TimeNs));
        Assert.Equal((60, 0), (up.Pitch, up.Velocity));

        // The device goes with a key down: the engine is told to let it go, and the source is given back.
        device.Sink!.Send(NoteEvent.Down(64, 100, 12));
        notes.Update();
        Assert.True(ring.Read(out _));
        notes.Remove("port");
        notes.Update();
        Assert.Empty(engine.Notes);
    }

    private static Songs.Library.PartSummary[] Parts(params PartRole[] roles) =>
        [.. roles.Select(r => new Songs.Library.PartSummary(r.ToString(), r, Instrument.Guitar, [], 1, false))];
}
