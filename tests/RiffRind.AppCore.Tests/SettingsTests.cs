using RiffRind.Analysis.Detection;
using RiffRind.Analysis.Guitar;
using RiffRind.Audio.Engine;
using RiffRind.Music;
using RiffRind.Music.Guitar;
using RiffRind.Songs;

namespace RiffRind.AppCore.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly AppPaths _paths = new(Path.Combine(Path.GetTempPath(), "riffrind-tests-" + Guid.NewGuid().ToString("N"), "sub"));

    private SettingsStore Reloaded(SettingsStore store)
    {
        store.Flush();
        Assert.Null(store.SaveProblem);
        return new SettingsStore(_paths);
    }

    [Fact]
    public void Missing_files_give_defaults_one_profile_and_no_gear()
    {
        var store = new SettingsStore(_paths);
        Assert.Equal(new MachineSettings(), store.Machine);
        Assert.Equal(64, store.Machine.Frames);
        Assert.Equal("Player 1", Assert.Single(store.Profiles).Name);
        Assert.Empty(store.Roster.Seats);
        Assert.Null(store.LoadProblem);
        Assert.Equal(-1, store.AudioJudge(0).Input); // nobody sits: someone may watch, nothing is judged
        Assert.False(store.Player(0).Detection);
    }

    [Fact]
    public void A_part_is_played_with_a_pick_until_the_fingers_are_chosen_for_it()
    {
        var store = new SettingsStore(_paths);
        var support = Instruments.Of(Instrument.Bass);
        var profile = store.Profiles[0];
        Assert.True(support.PickOrFingers);
        Assert.Equal(Charts.Guitar.Hands.PluckChoice.Pick, support.PlayedBy(profile, store.Machine, null, "song|Bass").Guitar.Plucking);
        store.Set(store.Machine.WithFingerstyle("song|Lead", true).WithFingerstyle("song|Bass", true).WithFingerstyle("song|Bass", true));
        Assert.Equal(["song|Bass", "song|Lead"], store.Machine.SongParts.Keys.Order());
        var loaded = Reloaded(store);
        Assert.Equal(Charts.Guitar.Hands.PluckChoice.Fingers, support.PlayedBy(profile, loaded.Machine, null, "song|Bass").Guitar.Plucking);
        Assert.Equal(Charts.Guitar.Hands.PluckChoice.Pick, support.PlayedBy(profile, loaded.Machine, null, "song|Rhythm").Guitar.Plucking);
        // No song's part (a lesson, the Look screen's demo): a pick.
        Assert.Equal(Charts.Guitar.Hands.PluckChoice.Pick, support.PlayedBy(profile, loaded.Machine, null).Guitar.Plucking);
        loaded.Set(loaded.Machine.WithFingerstyle("song|Bass", false));
        Assert.Equal(["song|Lead"], loaded.Machine.SongParts.Keys); // a part that says nothing any more has no entry
    }

    [Fact]
    public void Machine_settings_and_gears_round_trip_through_json()
    {
        var store = new SettingsStore(_paths);
        store.Set(store.Machine with { Backend = BackendKind.Jack, OutputDevice = "speakers", Frames = 128, Mute = true, DefaultTone = "Crunch" });
        var gear = store.AddGear("cable", 1, Instrument.Bass, "P-Bass");
        store.Set((gear with { Tone = "Bass" }).WithGain(6.5f).WithCalibration(new GuitarProfile { Name = "x", NoiseRms = 0.001 }));
        var loaded = Reloaded(store);
        Assert.Equal(store.Machine, loaded.Machine);
        var read = Assert.Single(loaded.Machine.Gears);
        Assert.Equal(("P-Bass", "cable", 1, 6.5f, Instrument.Bass, "Bass"), (read.Name, read.Audio.Device, read.Audio.Channel, read.Audio.GainDb, read.Instrument, read.Tone));
        Assert.Equal(Instrument.Bass, loaded.Machine.TuningOf(read).Instrument);
        Assert.Equal(0.001, read.Guitar.Calibration!.NoiseRms);
        Assert.Contains("\"Jack\"", File.ReadAllText(_paths.MachineFile)); // enums as names: readable and stable
    }

    [Fact]
    public void A_profile_keeps_the_hand_its_fingerings_are_planned_for()
    {
        var store = new SettingsStore(_paths);
        var profile = store.Profiles[0];
        Assert.Null(profile.Hand);                                      // the classic rule unless chosen
        store.Set(profile with { Hand = Music.HandSize.Large });
        Assert.Equal(Music.HandSize.Large, Reloaded(store).Profiles[0].Hand);
    }

    [Fact]
    public void Players_join_by_hand_and_take_the_instruments_that_are_there()
    {
        var store = new SettingsStore(_paths);
        store.AddGear("cable", 0);
        store.AddGear("interface", 0);
        store.AddGear("interface", 1, Instrument.Bass);
        // The first instrument is played at once; the others are there to be chosen, and add nobody.
        Assert.Equal(["Guitar"], store.Roster.Seats.Select(s => s.Gear.Name));
        Assert.Single(store.Roster.Players);
        store.Roster.AddPlayer(store.AddProfile().Id);
        store.Roster.AddPlayer(store.AddProfile().Id);
        Assert.Equal(["Player 1", "Player 2", "Player 3"], store.Roster.Seats.Select(s => s.Profile.Name));
        Assert.Equal(["Guitar", "Guitar 2", "Bass"], store.Roster.Seats.Select(s => s.Gear.Name));
        Assert.Equal(2, store.AudioJudge(2).Input);

        // Only what is there sits; the others keep their gear and their profile for when they are back.
        store.Roster.SetInputs([("interface", "Interface")]);
        Assert.Equal(["Guitar 2", "Bass"], store.Roster.Seats.Select(s => s.Gear.Name));
        Assert.Equal(["Player 2", "Player 3"], store.Roster.Seats.Select(s => s.Profile.Name));
        Assert.Equal(-1, store.AudioJudge(2).Input);
        store.Roster.SetInputs([("interface", "Interface"), ("cable", "Cable")]);
        Assert.Equal(["Player 1", "Player 2", "Player 3"], store.Roster.Seats.Select(s => s.Profile.Name).Order());

        var loaded = Reloaded(store);
        Assert.Equal(["Player 1", "Player 2", "Player 3"], loaded.Roster.Seats.Select(s => s.Profile.Name));
    }

    [Fact]
    public void A_player_chooses_any_instrument_that_is_there_or_none_and_leaves_by_hand()
    {
        var store = new SettingsStore(_paths);
        store.Roster.SetInputs([("cable", "Cable")]);
        var guitar = store.AddGear("cable", 0);
        var keys = store.AddGear("", 0, Instrument.Keyboard);
        store.Roster.SetNoteDevices([keys.Keys.Device]);
        var first = store.Roster.Players[0].Id;
        Assert.Equal([guitar.Id], store.Roster.Seats.Select(s => s.Gear.Id)); // the keyboard added nobody
        Assert.True(store.Roster.Available(store.Machine.FindGear(keys.Id)!));

        // Player 1 changes to the keyboard: the guitar is put down, nobody else appears.
        store.Roster.SetGear(first, keys.Id);
        Assert.Equal([keys.Id], store.Roster.Seats.Select(s => s.Gear.Id));
        Assert.Equal([first], store.Roster.Players.Select(p => p.Id));

        // A second player takes what is free; choosing the other's instrument swaps the two.
        var second = store.AddProfile("Anna").Id;
        store.Roster.AddPlayer(second);
        Assert.Equal([(first, keys.Id), (second, guitar.Id)], store.Roster.Seats.Select(s => (s.Profile.Id, s.Gear.Id)));
        store.Roster.SetGear(second, keys.Id);
        Assert.Equal([(first, guitar.Id), (second, keys.Id)], store.Roster.Seats.Select(s => (s.Profile.Id, s.Gear.Id)));

        // No instrument: still in the session, watching along; then an instrument again.
        store.Roster.SetGear(first, null);
        Assert.Equal([second, first], store.Roster.Players.Select(p => p.Id));
        Assert.Equal([first], store.Roster.Guests.Select(p => p.Id));
        store.Roster.SetGear(first, guitar.Id);
        Assert.Equal(2, store.Roster.Seats.Count);

        // Leaving: the instrument stays there for whoever wants it, and comes back with nobody after a restart.
        store.Roster.RemovePlayer(second);
        Assert.Equal([first], store.Roster.Players.Select(p => p.Id));
        Assert.True(store.Roster.Available(store.Machine.FindGear(keys.Id)!));
        Assert.Equal([guitar.Id], Reloaded(store).Roster.Seats.Select(s => s.Gear.Id));

        // From the gear's side: who plays it.
        store.Roster.SetPlayer(store.Machine.FindGear(keys.Id)!, second);
        Assert.Equal([(first, guitar.Id), (second, keys.Id)], store.Roster.Seats.Select(s => (s.Profile.Id, s.Gear.Id)));
        store.Roster.SetPlayer(store.Machine.FindGear(keys.Id)!, null);
        Assert.Equal([guitar.Id], store.Roster.Seats.Select(s => s.Gear.Id));
        Assert.Equal([second], store.Roster.Guests.Select(p => p.Id));
    }

    [Fact]
    public void A_cable_made_for_this_gets_a_gear_by_itself_and_other_devices_do_not()
    {
        var store = new SettingsStore(_paths);
        var changes = 0;
        store.Changed += _ => changes++;
        store.Roster.SetInputs([("alsa_input.pci-0000.analog-stereo", "Built-in Audio"), ("alsa_input.usb-Hercules_Rocksmith_USB_Guitar_Adapter-00.mono-fallback", "Rocksmith Guitar Adapter Mono")]);
        var seat = Assert.Single(store.Roster.Seats);
        Assert.True(seat.Gear.Auto);
        Assert.Equal("Guitar", seat.Gear.Name);
        Assert.Equal(1, changes);
        store.Roster.SetInputs([("alsa_input.pci-0000.analog-stereo", "Built-in Audio"), ("alsa_input.usb-Hercules_Rocksmith_USB_Guitar_Adapter-00.mono-fallback", "Rocksmith Guitar Adapter Mono")]);
        Assert.Equal(1, changes); // the same list again: nothing happens
        store.RemoveGear(seat.Gear.Id);
        Assert.Single(store.Roster.Seats); // still plugged in: it is found again
    }

    [Fact]
    public void Gears_sharing_an_input_take_turns()
    {
        var store = new SettingsStore(_paths);
        var guitar = store.AddGear("cable", 0);
        var bass = store.AddGear("cable", 0, Instrument.Bass);
        Assert.Equal("Guitar", Assert.Single(store.Roster.Seats).Gear.Name); // the one being played stays
        var player = store.Roster.Seats[0].Profile.Id;
        store.Roster.SetGear(player, bass.Id);
        Assert.Equal("Bass", Assert.Single(store.Roster.Seats).Gear.Name);
        Assert.True(store.Machine.FindGear(guitar.Id)!.Standby);
        // A second player can't play the other gear of the same cable beside it: the first goes on without.
        var anna = store.AddProfile("Anna").Id;
        store.Roster.AddPlayer(anna);
        Assert.Single(store.Roster.Seats);
        store.Roster.SetGear(anna, bass.Id);
        Assert.Equal([(anna, bass.Id)], store.Roster.Seats.Select(s => (s.Profile.Id, s.Gear.Id)));
        Assert.Equal([player], store.Roster.Guests.Select(p => p.Id));
    }

    [Fact]
    public void Profiles_are_exclusive_and_swap()
    {
        var store = new SettingsStore(_paths);
        store.AddGear("a", 0);
        store.AddGear("b", 0);
        store.Roster.AddPlayer(store.AddProfile().Id);
        var (first, second) = (store.Roster.Seats[0].Profile.Id, store.Roster.Seats[1].Profile.Id);
        store.Roster.SetProfile(0, second);
        Assert.Equal([second, first], store.Roster.Seats.Select(s => s.Profile.Id));

        var third = store.AddProfile("Anna");
        store.Roster.SetProfile(1, third.Id);
        Assert.Equal([second, third.Id], store.Roster.Seats.Select(s => s.Profile.Id));
        var loaded = Reloaded(store);
        Assert.Equal(["Player 2", "Anna"], loaded.Roster.Seats.Select(s => s.Profile.Name));

        // A deleted profile's seat gets one that is free; the last profile can't be deleted.
        Assert.True(loaded.RemoveProfile(third.Id));
        Assert.Equal(first, loaded.Roster.Seats[1].Profile.Id);
        Assert.False(File.Exists(_paths.ProfileFile(third.Id)) && Reloaded(loaded).FindProfile(third.Id) is not null);
        var one = new SettingsStore(new AppPaths(Path.Combine(_paths.ConfigDirectory, "other")));
        Assert.False(one.RemoveProfile(one.Profiles[0].Id));
    }

    [Fact]
    public void Players_added_by_hand_join_without_an_input_and_get_the_next_one()
    {
        var store = new SettingsStore(_paths);
        store.Roster.SetInputs([("a", "A")]);
        store.AddGear("a", 0);
        var seated = store.Roster.Seats[0].Profile.Id;
        var anna = store.AddProfile("Anna");
        var ben = store.AddProfile("Ben");
        Assert.True(store.Roster.CanAddPlayer);

        store.Roster.AddPlayer(anna.Id);
        store.Roster.AddPlayer(seated); // already playing: nothing happens
        Assert.Equal([anna.Id], store.Roster.Guests.Select(p => p.Id));
        Assert.Equal([seated, anna.Id], store.Roster.Players.Select(p => p.Id));
        Assert.Equal(-1, store.AudioJudge(1).Input); // nothing heard, nothing judged
        Assert.Equal("Anna", store.Roster.ProfileOf(1).Name);

        // A guest swaps with a seat or takes the place of someone not playing.
        store.Roster.SetProfile(0, anna.Id);
        Assert.Equal([anna.Id, seated], store.Roster.Players.Select(p => p.Id));
        store.Roster.SetProfile(store.Roster.Players.ToList().FindIndex(p => p.Id == seated), ben.Id);
        Assert.Equal([anna.Id, ben.Id], store.Roster.Players.Select(p => p.Id));

        // An instrument plugged in goes to the guest waiting for one.
        store.AddGear("b", 0);
        store.Roster.SetInputs([("a", "A"), ("b", "B")]);
        Assert.Equal([anna.Id, ben.Id], store.Roster.Seats.Select(s => s.Profile.Id));
        Assert.Empty(store.Roster.Guests);

        store.Roster.AddPlayer(seated);
        store.Roster.RemovePlayer(seated);
        Assert.Equal(2, store.Roster.Players.Count);
        Assert.Empty(Reloaded(store).Roster.Guests); // the session only
    }

    [Fact]
    public void A_gear_keeps_its_neck_and_a_profile_its_look()
    {
        var store = new SettingsStore(_paths);
        var gear = store.AddGear("cable", 0);
        Assert.Equal(new NeckSettings(), store.Roster.NeckOf(0));
        Assert.Equal(new NeckSettings(), store.Roster.NeckOf(3)); // nobody there: the default neck
        // Out of range by hand: repaired. A radius of 0 is a flat board.
        store.Set(store.Machine.FindGear(gear.Id)!.WithNeck(
            new NeckSettings { Preset = NeckSettings.Custom, NutRadiusMm = 0, BridgeRadiusMm = 5000, ThicknessMm = 99, CurveScale = 0, Frets = 40 }));
        var profile = store.Roster.Seats[0].Profile;
        store.Set(profile with { View = profile.View.WithGuitar(g => g with { Facing = NeckFacing.Toward, StringPress = false, RingingStrings = false }) with { NoteSpeed = 900 } });
        var loaded = Reloaded(store);
        var neck = loaded.Roster.NeckOf(0);
        Assert.True(neck.IsCustom);
        Assert.Equal((0f, 0f, 28f, 1f, 27), (neck.NutRadiusMm, neck.BridgeRadiusMm, neck.ThicknessMm, neck.CurveScale, neck.Frets));
        var view = loaded.Roster.Seats[0].Profile.View;
        Assert.Equal((NeckFacing.Toward, false, false, true, 20f), (view.Guitar.Facing, view.Guitar.StringPress, view.Guitar.RingingStrings, view.Guitar.StringBends, view.NoteSpeed));
    }

    [Fact]
    public void A_profile_keeps_its_keyboard_view_and_a_hand_edited_one_is_repaired()
    {
        var store = new SettingsStore(_paths);
        store.AddGear("cable", 0);
        var profile = store.Roster.Seats[0].Profile;
        Assert.Equal(KeyboardViewMode.Lane, profile.View.Keyboard.Mode);
        store.Set(profile with { View = profile.View.WithKeyboard(k => k with { Mode = KeyboardViewMode.LaneAndStaff, StaffSpeed = 5000 }) });
        var view = Reloaded(store).Roster.Seats[0].Profile.View.Keyboard;
        Assert.Equal((KeyboardViewMode.LaneAndStaff, 600f), (view.Mode, view.StaffSpeed));
        profile = store.Roster.Seats[0].Profile;
        store.Set(profile with { View = profile.View.WithKeyboard(k => k with { Mode = (KeyboardViewMode)9 }) });
        Assert.Equal(KeyboardViewMode.Lane, Reloaded(store).Roster.Seats[0].Profile.View.Keyboard.Mode);
    }

    [Fact]
    public void A_neck_has_real_frets_and_is_as_long_as_its_instrument()
    {
        // The default: a real neck's spacing, a Les Paul's 24.75".
        Assert.Equal((0f, 24.75f * 25.4f), (new NeckSettings().FretWidening, new NeckSettings().ScaleLengthMm), new Cmp());
        var support = Instruments.Of(Instrument.Guitar);
        var guitar = support.NewGear(Instrument.Guitar).WithNeckPreset("strat", 648);
        Assert.Equal(("strat", 648f), (guitar.Guitar.Neck.Preset, guitar.Guitar.Neck.ScaleLengthMm));
        // A bass's neck of the same make is a bass's length: Fender's 25.5" is 34". A new bass has a bass's neck too.
        var bass = guitar.WithInstrument(Instrument.Bass);
        Assert.Equal(864f, bass.Guitar.Neck.ScaleLengthMm, 3);
        Assert.Equal(864f, bass.WithNeckPreset("strat", 648).Guitar.Neck.ScaleLengthMm, 3);
        Assert.Equal(648f, bass.WithInstrument(Instrument.Guitar).Guitar.Neck.ScaleLengthMm, 3);
        Assert.True(support.NewGear(Instrument.Bass).Guitar.Neck.ScaleLengthMm > 800);
        // The fingering is planned for the neck in the player's hands; without a gear, for the part's usual one.
        var profile = new Profile();
        Assert.Equal(864.0, support.PlayedBy(profile, new MachineSettings(), bass).Guitar.ScaleMm!.Value, 3);
        Assert.Null(support.PlayedBy(profile, new MachineSettings(), null).Guitar.ScaleMm);
    }

    private sealed class Cmp : IEqualityComparer<(float, float)>
    {
        public bool Equals((float, float) a, (float, float) b) => MathF.Abs(a.Item1 - b.Item1) < 1e-3f && MathF.Abs(a.Item2 - b.Item2) < 1e-3f;
        public int GetHashCode((float, float) x) => 0;
    }

    [Fact]
    public void Profiles_round_trip_and_feed_the_play_settings()
    {
        var store = new SettingsStore(_paths);
        var gear = store.AddGear("cable", 0);
        var profile = store.Roster.Seats[0].Profile;
        store.Set(profile with
        {
            Name = "Anna",
            Strictness = Strictness.Strict,
            Guitar = profile.Guitar with { ColorBlindStrings = true },
            View = profile.View.WithGuitar(g => g with { LeftHanded = true, Mode = ViewMode.Tab }),
            Parts = new() { ["song#0"] = "Bass" },
        });
        store.Set(store.Machine.FindGear(gear.Id)!.WithCalibration(new GuitarProfile { Name = "cal", NoiseRms = 0.002 }));
        var loaded = Reloaded(store);
        var read = loaded.Roster.Seats[0].Profile;
        Assert.Equal(("Anna", Strictness.Strict, true, true, ViewMode.Tab), (read.Name, read.Strictness, read.Guitar.ColorBlindStrings, read.View.Guitar.LeftHanded, read.View.Guitar.Mode));
        Assert.Equal("Bass", read.Parts["song#0"]);
        var judge = loaded.AudioJudge(0);
        Assert.True(loaded.Player(0).Detection);
        Assert.Equal((0, Strictness.Strict, 0.002, 0.0), (judge.Input, judge.Strictness, judge.NoiseRms, judge.TuningOffsetCents));
        Assert.Equal("cal", loaded.Roster.Seats[0].Gear.Guitar.Calibration?.Name);
    }

    [Fact]
    public void The_tuner_marks_what_a_gear_was_found_in()
    {
        var store = new SettingsStore(_paths);
        var gear = store.AddGear("cable", 0);
        var dropD = TuningPresets.All.First(t => t.Name.Contains("Drop D") && t.Instrument == Instrument.Guitar);
        store.MarkTuned(gear.Id, Instrument.Guitar, dropD.Strings, -12);
        var tuned = store.Machine.FindGear(gear.Id)!;
        Assert.Equal(dropD.Id, tuned.Guitar.TuningId);
        Assert.Equal(dropD.Strings, tuned.Guitar.Tuned);
        Assert.Equal(-12, tuned.Guitar.TunedCents);

        // A tuning no list has becomes one of the user's own.
        int[] odd = [38, 45, 50, 55, 59, 62];
        store.MarkTuned(gear.Id, Instrument.Guitar, odd, 0);
        Assert.Equal(odd, store.Machine.TuningOf(store.Machine.FindGear(gear.Id)!).Strings);
        Assert.Single(store.Machine.CustomTunings);
    }

    [Fact]
    public void A_gear_follows_one_rule_for_its_instrument_and_tuning()
    {
        var store = new SettingsStore(_paths);
        var gear = store.AddGear("cable", 0);
        gear = gear with { Guitar = gear.Guitar with { Tuned = [40, 45, 50, 55, 59, 64] } };
        var bassDrop = TuningPresets.All.First(t => t.Instrument == Instrument.Bass && t.Name == "Drop D");
        // A preset of the other instrument brings its instrument along.
        var bass = gear.WithTuning(bassDrop);
        Assert.Equal((Instrument.Bass, bassDrop.Id), (bass.Instrument, bass.Guitar.TuningId));
        // Another instrument starts in its standard tuning and forgets what the tuner found.
        var guitar = bass.WithInstrument(Instrument.Guitar);
        Assert.Equal((TuningPresets.Default.Id, (int[]?)null), (guitar.Guitar.TuningId, guitar.Guitar.Tuned));
        // A custom tuning keeps the gear's instrument.
        var custom = new CustomTuningData("Mine", Instrument.Bass, "C1 G1 C2 F2").ToTuning()!;
        Assert.Equal(Instrument.Guitar, guitar.WithTuning(custom).Instrument);
    }

    [Fact]
    public void Custom_tunings_are_saved_renamed_and_deleted()
    {
        var store = new SettingsStore(_paths);
        var gear = store.AddGear("cable", 0);
        var mine = new CustomTuningData("Mine", Instrument.Guitar, "C2 G2 C3 F3 A3 D4");
        store.Set(store.Machine.WithCustomTuning(mine, forGear: gear.Id));
        Assert.Equal("Mine", store.Machine.TuningOf(store.Machine.FindGear(gear.Id)!).Name);
        Assert.True(store.Machine.TuningNameTaken("Mine"));
        Assert.False(store.Machine.TuningNameTaken("Mine", original: "Mine"));
        store.Set(store.Machine.WithCustomTuning(mine with { Name = "Ours" }, original: "Mine"));
        Assert.Equal(["Ours"], store.Machine.CustomTunings.Select(c => c.Name));
        store.Set(store.Machine.WithoutCustomTuning("Ours"));
        Assert.Empty(store.Machine.CustomTunings);
        Assert.Equal(TuningPresets.Default.Id, store.Machine.TuningOf(store.Machine.FindGear(gear.Id)!).Id);
    }

    [Fact]
    public void Hand_edited_files_are_repaired_and_an_unreadable_one_is_reported()
    {
        Directory.CreateDirectory(_paths.ProfilesDirectory);
        File.WriteAllText(_paths.MachineFile, """{ "Frames": 3, "UiScale": 99, "Gears": [null, { "Device": "cable" }, { "Id": "gear1", "Name": "Two" }], "SongFolders": null, "DefaultTone": "" }""");
        File.WriteAllText(_paths.ProfileFile("p1"), "{ nonsense");
        var store = new SettingsStore(_paths);
        Assert.Equal((64, 1f, "Clean"), (store.Machine.Frames, store.Machine.UiScale, store.Machine.DefaultTone));
        Assert.Equal(2, store.Machine.Gears.Select(g => g.Id).Distinct().Count());
        Assert.Equal("Guitar", store.Machine.Gears[0].Name);
        Assert.NotNull(store.LoadProblem);
        Assert.Single(store.Profiles);
    }

    [Fact]
    public void Colours_follow_the_system_until_chosen_and_a_bad_value_is_repaired()
    {
        Assert.Equal(ColorScheme.System, new SettingsStore(_paths).Machine.ColorScheme);
        Directory.CreateDirectory(Path.GetDirectoryName(_paths.MachineFile)!);
        File.WriteAllText(_paths.MachineFile, """{ "ColorScheme": "HighContrast" }""");
        Assert.Equal(ColorScheme.HighContrast, new SettingsStore(_paths).Machine.ColorScheme);
        File.WriteAllText(_paths.MachineFile, """{ "ColorScheme": 9 }""");
        Assert.Equal(ColorScheme.System, new SettingsStore(_paths).Machine.ColorScheme);
    }

    [Fact]
    public void The_engine_configuration_follows_the_seats()
    {
        var store = new SettingsStore(_paths);
        store.Set(store.Machine with { OutputDevice = "out", Frames = 128 });
        Assert.True(store.Machine.IsConfigured);
        Assert.Equal(0, store.Machine.ToEngineConfig(store.Roster.Seats).InputCount); // the engine runs without a guitar too
        store.AddGear("interface", 1);
        var config = store.Machine.ToEngineConfig(store.Roster.Seats);
        Assert.Equal((1, "interface", 1, 128), (config.InputCount, config.Inputs[0].Device, config.Inputs[0].Channel, config.Frames));
    }

    [Fact]
    public void Offsets_are_kept_per_output()
    {
        var machine = new MachineSettings { OutputDevice = "wired" }.WithAv(new AvOffsets { AudioMs = 5, VideoMs = 30 });
        Assert.Equal(5, machine.CurrentAv.AudioMs);
        var other = machine with { OutputDevice = "bluetooth" };
        Assert.Equal(0, other.CurrentAv.AudioMs);
        Assert.Equal(30, (other with { OutputDevice = "wired" }).CurrentAv.VideoMs);
    }

    public void Dispose()
    {
        var root = Path.GetDirectoryName(_paths.ConfigDirectory)!;
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }
}

public class OlderSettingsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "riffrind-old-" + Guid.NewGuid().ToString("N"));
    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void An_older_file_keeps_its_devices_and_loses_its_gears()
    {
        Directory.CreateDirectory(_folder);
        var paths = new AppPaths(_folder);
        // Version 4: a gear had its device, tuning and calibration at the top.
        File.WriteAllText(paths.MachineFile, """
            {"Version": 4, "OutputDevice": "speakers", "Frames": 128, "SetupDone": true,
             "Gears": [{"Id": "gear1", "Name": "Strat", "Device": "cable", "Channel": 0, "GainDb": 3, "TuningId": "guitar6:Drop D"}]}
            """);
        var store = new SettingsStore(paths);
        Assert.Equal(("speakers", 128, true), (store.Machine.OutputDevice, store.Machine.Frames, store.Machine.SetupDone));
        Assert.Empty(store.Machine.Gears);
        Assert.Equal(new MachineSettings().Version, store.Machine.Version);
    }
}

public class InstrumentsTests
{
    [Fact]
    public void A_gear_starts_on_the_part_of_its_instrument()
    {
        var support = Instruments.Of(InstrumentKind.Guitar);
        Assert.Same(support, Instruments.Of(Instrument.Bass)); // a bass is of the guitar kind
        var (guitar, bass) = (support.NewGear(Instrument.Guitar), support.NewGear(Instrument.Bass));
        Assert.Equal(TuningPresets.StandardPitches(Instrument.Bass, 4), new MachineSettings().TuningOf(bass).Strings);
        var roles = Parts(PartRole.Bass, PartRole.Rhythm, PartRole.Lead);
        Assert.Equal(2, support.DefaultPart(guitar, roles));
        Assert.Equal(0, support.DefaultPart(bass, roles));
        Assert.Equal(1, support.DefaultPart(guitar, Parts(PartRole.Bass, PartRole.Rhythm))); // no lead: the first that isn't the bass's
        Assert.Equal(0, support.DefaultPart(guitar, Parts(PartRole.Bass)));
        Assert.Equal(-1, support.DefaultPart(guitar, []));
        // A main arrangement comes before an alternate one, which is taken only when there is no other.
        var alternate = Parts(PartRole.Lead, PartRole.Lead);
        alternate[0] = alternate[0] with { IsAlternate = true };
        Assert.Equal(1, support.DefaultPart(guitar, alternate));
        Assert.Equal(0, support.DefaultPart(guitar, [alternate[0]]));
    }

    private static Songs.Library.PartSummary[] Parts(params Songs.PartRole[] roles) =>
        [.. roles.Select(r => new Songs.Library.PartSummary(r.ToString(), r, Instrument.Guitar, [], 1, false))];

    [Fact]
    public void A_seat_tunes_up_only_for_another_tuning_than_it_was_last_found_in()
    {
        var support = Instruments.Of(InstrumentKind.Guitar);
        int[] dropD = [38, 45, 50, 55, 59, 64];
        var part = new RiffRind.Songs.Guitar.GuitarPart { Tuning = dropD, CentOffset = -10, Capo = 2 };
        var gear = support.NewGear(Instrument.Guitar) with { Id = "g" };
        var need = support.TuneUp(new Seat(1, gear, new Profile()), part);
        Assert.Equal((1, "g", dropD, -10.0, 2), (need!.Seat, need.Gear, need.Strings, need.Cents, need.Capo));
        var tuned = gear with { Guitar = gear.Guitar with { Tuned = dropD, TunedCents = -9 } };
        Assert.Null(support.TuneUp(new Seat(1, tuned, new Profile()), part));
        Assert.NotNull(support.TuneUp(new Seat(1, tuned with { Guitar = tuned.Guitar with { TunedCents = 5 } }, new Profile()), part));
    }
}
