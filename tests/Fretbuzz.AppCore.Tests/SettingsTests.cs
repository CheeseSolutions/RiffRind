using Fretbuzz.Analysis.Detection;
using Fretbuzz.Engine;
using Fretbuzz.Music;

namespace Fretbuzz.AppCore.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly AppPaths _paths = new(Path.Combine(Path.GetTempPath(), "fretbuzz-tests-" + Guid.NewGuid().ToString("N"), "sub"));

    private SettingsStore Reloaded(SettingsStore store)
    {
        store.Flush();
        Assert.Null(store.SaveError);
        return new SettingsStore(_paths);
    }

    private void WriteLegacy(string json)
    {
        Directory.CreateDirectory(_paths.ConfigDirectory);
        File.WriteAllText(_paths.LegacySettingsFile, json);
    }

    [Fact]
    public void Missing_files_give_defaults_with_64_frames_and_one_player()
    {
        var store = new SettingsStore(_paths);
        Assert.Equal(new MachineSettings(), store.Machine);
        Assert.Equal(64, store.Machine.Frames);
        Assert.Equal("Player 1", Assert.Single(store.Players).Name);
        Assert.Null(store.LoadMessage);
        Assert.False(Directory.Exists(_paths.ConfigDirectory)); // nothing is written until something changes
    }

    [Fact]
    public void Machine_settings_round_trip_through_json()
    {
        var store = new SettingsStore(_paths);
        var machine = new MachineSettings { Backend = BackendKind.Jack, Inputs = [new("cable", 1, 6.5f), new("mic", 0, -3f)], OutputDevice = "speakers", Frames = 128, Mute = true, ActivePlayer = 1 };
        store.Set(machine);
        var loaded = Reloaded(store);
        Assert.Equal(machine, loaded.Machine);
        Assert.Equal(1, loaded.ActivePlayer);
        Assert.Contains("\"Jack\"", File.ReadAllText(_paths.MachineFile)); // enums as names: readable and stable
    }

    [Fact]
    public void Every_input_has_a_player_with_their_own_file()
    {
        var store = new SettingsStore(_paths);
        var changes = 0;
        store.Changed += _ => changes++;
        var chain = new ChainSpec { Blocks = [new BlockSpec { Id = "od1", Type = "overdrive", Enabled = false, Params = { ["drive"] = 30 } }] };
        store.Set(store.Machine with { Inputs = [new("cable"), new("mic")] });
        Assert.Equal(["Player 1", "Player 2"], store.Players.Select(p => p.Name));
        store.SetPlayer(1, store.Players[1] with { Tone = chain });
        store.SetPlayer(1, store.Players[1] with { Tone = chain }); // no change: no event, no save
        Assert.Equal(2, changes);

        var loaded = Reloaded(store);
        Assert.Empty(loaded.Players[0].Tone.Blocks);
        Assert.Equal(30, loaded.Players[1].Tone.Blocks[0].Params["drive"]);
        Assert.False(loaded.Players[1].Tone.Blocks[0].Enabled);
        Assert.True(File.Exists(_paths.ProfileFile(1)));

        // The second player leaves and comes back: their profile is still there.
        loaded.Set(loaded.Machine with { Inputs = [new("cable")] });
        Assert.Single(loaded.Players);
        loaded.Set(loaded.Machine with { Inputs = [new("cable"), new("other mic")] });
        Assert.Equal(chain.ToJson(), loaded.Players[1].Tone.ToJson());
    }

    [Fact]
    public void Tuner_settings_and_custom_tunings_round_trip()
    {
        var store = new SettingsStore(_paths);
        var player = store.Player with
        {
            ReferenceA = 432f, Chromatic = true, TunerMutesOutput = false, TuningId = "custom6:Mine",
            CustomTunings = [new CustomTuningData("Mine", Instrument.Guitar, "C2 G2 D3 G3 B3 E4")],
        };
        store.Set(player);
        var loaded = Reloaded(store).Player;
        Assert.Equal(player, loaded);
        Assert.NotEqual(player, loaded with { CustomTunings = [] });
        Assert.Equal("C2 G2 D3 G3 B3 E4", loaded.Tuning.Describe());
        Assert.Equal("custom6:Mine", loaded.Tuning.Id);
        Assert.Contains(loaded.Tuning, loaded.Tunings);
        Assert.Null(new CustomTuningData("Bad", Instrument.Bass, "X9 nope").ToTuning());
        Assert.Equal(TuningPresets.Default, (loaded with { TuningId = "gone" }).Tuning);
    }

    [Fact]
    public void Guitar_profiles_and_detection_settings_round_trip()
    {
        var guitar = new GuitarProfile
        {
            Name = "Strat", Input = 0, Tuning = [40, 45, 50, 55, 59, 64], NoiseRms = 3e-4, Measured = new DateTime(2026, 11, 16, 20, 0, 0),
            Plucks = [new() { String = 0, Fret = 0, Midi = 40, Cents = -4.5, LevelDb = -28, PeakDb = -9, Partials = [0, -3, -120] }],
        };
        var store = new SettingsStore(_paths);
        store.Set((store.Player with { Strictness = Strictness.Normal, Detection = false }).WithGuitar(guitar));
        var reloaded = Reloaded(store);
        var loaded = reloaded.Player;
        Assert.Equal(Strictness.Normal, loaded.Strictness);
        Assert.False(loaded.Detection);
        Assert.Equal("Strat", loaded.ActiveGuitar);
        var g = Assert.Single(loaded.Guitars);
        Assert.Equal(3e-4, g.NoiseRms);
        Assert.Equal([40, 45, 50, 55, 59, 64], g.Tuning);
        Assert.Equal(-4.5, Assert.Single(g.Plucks).Cents);
        Assert.Equal([0, -3, -120], g.Plucks[0].Partials);
        Assert.Equal(-4.5, loaded.Guitar!.TuningOffsetCents);
        Assert.DoesNotContain("TuningOffsetCents", File.ReadAllText(_paths.ProfileFile(0)));
        // What playing a song reads comes from the active player and the machine.
        Assert.Equal((false, Strictness.Normal, "Strat"), (reloaded.Play.Detection, reloaded.Play.Strictness, reloaded.Play.Guitar!.Name));
    }

    [Fact]
    public void A_version_2_settings_file_is_split_and_left_in_place()
    {
        WriteLegacy("""
            { "Version": 2, "Backend": "Jack", "OutputDevice": "out", "Frames": 128, "TunerInput": 1, "ReferenceA": 442, "SongVolumeDb": -9,
              "Inputs": [ { "Device": "cable", "Channel": 1, "GainDb": 4.5, "Chain": { "Blocks": [ { "Id": "g", "Type": "gate" } ] } },
                          { "Device": "mic", "Chain": { "Blocks": [ null, { "Type": "delay", "Id": null, "Params": null }, { "Type": null } ] } } ],
              "AvOffsets": { "Jack/out": { "AudioMs": 12, "VideoMs": 30, "Input": "guitar" } }, "SongFolders": [ "/songs" ],
              "View": { "LeftHanded": true }, "PlaySong": "a.psarc#0" }
            """);
        var legacy = File.ReadAllText(_paths.LegacySettingsFile);
        var store = new SettingsStore(_paths);
        Assert.Equal((BackendKind.Jack, "out", 128, 1), (store.Machine.Backend, store.Machine.OutputDevice, store.Machine.Frames, store.Machine.ActivePlayer));
        Assert.Equal([new InputDevice("cable", 1, 4.5f), new InputDevice("mic")], store.Machine.Inputs);
        Assert.Equal(12, store.Machine.CurrentAv.AudioMs);
        Assert.Equal(["/songs"], store.Machine.SongFolders);
        // Each player keeps their input's chain (repaired); the tuner's player keeps what was shared before.
        Assert.Equal("gate", Assert.Single(store.Players[0].Tone.Blocks).Type);
        var delay = Assert.Single(store.Players[1].Tone.Blocks);
        Assert.Equal(("delay", "", 0), (delay.Type, delay.Id, delay.Params.Count));
        Assert.Equal((442f, -9f, true, "a.psarc#0"), (store.Player.ReferenceA, store.Player.SongVolumeDb, store.Player.View.LeftHanded, store.Player.PlaySong));
        Assert.Equal(440f, store.Players[0].ReferenceA);

        store.SaveIfDue(); // the new files are written right away
        Assert.True(File.Exists(_paths.MachineFile) && File.Exists(_paths.ProfileFile(0)) && File.Exists(_paths.ProfileFile(1)));
        Assert.Equal(legacy, File.ReadAllText(_paths.LegacySettingsFile));
        // From now on the new files count, not the old one.
        store.Set(store.Machine with { Frames = 256 });
        Assert.Equal(256, Reloaded(store).Machine.Frames);
    }

    [Fact]
    public void A_version_1_settings_file_with_a_single_input_is_migrated()
    {
        WriteLegacy("""{ "Version": 1, "Backend": "PipeWire", "InputDevice": "cable", "InputChannel": 1, "InputGainDb": 4.5, "OutputDevice": "out", "Frames": 64, "AutoStart": true }""");
        var store = new SettingsStore(_paths);
        Assert.Equal([new InputDevice("cable", 1, 4.5f)], store.Machine.Inputs);
        Assert.Equal(3, store.Machine.Version);
        var player = Assert.Single(store.Players);
        Assert.Empty(player.CustomTunings);
        Assert.Equal((new PlayerProfile().TuningId, 440f, true), (player.TuningId, player.ReferenceA, player.TunerMutesOutput));
    }

    [Fact]
    public void Nulls_and_out_of_range_values_are_repaired()
    {
        WriteLegacy("""{ "Version": 2, "Inputs": null, "CustomTunings": null, "TuningId": null, "ReferenceA": 0, "Frames": 1 }""");
        var store = new SettingsStore(_paths);
        Assert.Equal(new MachineSettings(), store.Machine);
        Assert.Equal(new PlayerProfile { Name = "Player 1" }, Assert.Single(store.Players));

        Directory.CreateDirectory(_paths.ProfilesDirectory);
        File.WriteAllText(_paths.MachineFile, """{ "Inputs": [ null ], "OutputDevice": null, "SongFolders": null, "AvOffsets": null, "Frames": 100000, "ActivePlayer": 7 }""");
        File.WriteAllText(_paths.ProfileFile(0), """{ "Tone": null, "View": null, "Guitars": [ null, { "Name": "G", "Tuning": null, "Plucks": null } ], "ActiveGuitar": null }""");
        store = new SettingsStore(_paths);
        Assert.Equal(new MachineSettings(), store.Machine);
        Assert.Empty(store.Player.Tone.Blocks);
        Assert.Empty(Assert.Single(store.Player.Guitars).Plucks);
    }

    [Fact]
    public void Corrupt_files_give_defaults_and_a_message()
    {
        Directory.CreateDirectory(_paths.ConfigDirectory);
        File.WriteAllText(_paths.MachineFile, "{ not json");
        var store = new SettingsStore(_paths);
        Assert.Equal(new MachineSettings(), store.Machine);
        Assert.Contains("machine.json", store.LoadMessage);
    }

    [Fact]
    public void Converts_to_engine_config()
    {
        var machine = new MachineSettings { Inputs = [new("cable", 0), new("mic", 1)], OutputDevice = "speakers", Frames = 128 };
        var c = machine.ToEngineConfig();
        Assert.Equal(("speakers", 128, BackendKind.PipeWire), (c.OutputDevice, c.Frames, c.Backend));
        Assert.Equal([("cable", 0), ("mic", 1)], c.InputList());
        Assert.Equal(EngineFlags.None, c.Flags);
        Assert.Equal(EngineFlags.AllowSharedMode, new MachineSettings { AllowSharedMode = true }.ToEngineConfig().Flags);
        Assert.False(new MachineSettings().IsConfigured);
        Assert.True(new MachineSettings { Inputs = [new("cable")], OutputDevice = "out" }.IsConfigured);
        // Levels and folders don't need another engine configuration; devices, channels and the buffer do.
        Assert.True(machine.SameEngineConfig(machine.WithInput(0, new("cable", 0, 12)) with { Mute = true, SongFolders = ["/x"] }));
        Assert.False(machine.SameEngineConfig(machine.WithInput(1, new("mic", 0))));
        Assert.False(machine.SameEngineConfig(machine with { Frames = 64 }));
    }

    [Fact]
    public void Av_offsets_follow_the_output_and_reading_them_every_frame_does_not_allocate()
    {
        var store = new SettingsStore(_paths);
        store.Set((store.Machine with { OutputDevice = "speakers" }).WithAv(new AvOffsets { AudioMs = 12, VideoMs = 30 }));
        var play = store.Play;
        Assert.Equal(12, play.AudioOffsetMs);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++) _ = play.AudioOffsetMs + play.VideoOffsetMs + play.SongVolumeDb + play.DetectionInput;
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        // Another output: its own offsets, here none.
        store.Set(store.Machine with { OutputDevice = "headphones" });
        Assert.Equal(0, play.AudioOffsetMs);
        store.Set(store.Machine with { OutputDevice = "speakers" });
        Assert.Equal(30, play.VideoOffsetMs);
    }

    public void Dispose()
    {
        var root = Path.GetDirectoryName(_paths.ConfigDirectory)!;
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }
}
