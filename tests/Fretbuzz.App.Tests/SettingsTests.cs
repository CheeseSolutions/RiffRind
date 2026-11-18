using Fretbuzz.Engine;

namespace Fretbuzz.App.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "fretbuzz-tests-" + Guid.NewGuid().ToString("N"));
    private string PathIn => Path.Combine(_dir, "sub", "settings.json");

    [Fact]
    public void Missing_file_gives_defaults_with_64_frames()
    {
        var s = Settings.Load(PathIn);
        Assert.Equal(new Settings(), s);
        Assert.Equal(64, s.Frames);
    }

    [Fact]
    public void Round_trips_through_json()
    {
        var s = new Settings { Backend = BackendKind.Jack, Inputs = [new("cable", 1, 6.5f), new("mic", 0, -3f)], OutputDevice = "speakers", Frames = 128, Mute = true, TunerInput = 1 };
        s.Save(PathIn);
        Assert.Equal(s, Settings.Load(PathIn));
        Assert.Contains("\"Jack\"", File.ReadAllText(PathIn)); // enums as names: readable and stable
    }

    [Fact]
    public void Tuner_settings_and_custom_tunings_round_trip()
    {
        var s = new Settings
        {
            ReferenceA = 432f, Chromatic = true, TunerMutesOutput = false, TuningId = "custom6:Mine",
            CustomTunings = [new CustomTuningData("Mine", Fretbuzz.Music.Instrument.Guitar, "C2 G2 D3 G3 B3 E4")],
        };
        s.Save(PathIn);
        var loaded = Settings.Load(PathIn);
        Assert.Equal(s, loaded);
        Assert.NotEqual(s, loaded with { CustomTunings = [] });
        Assert.Equal("C2 G2 D3 G3 B3 E4", loaded.CustomTunings[0].ToTuning()!.Describe());
        Assert.Equal("custom6:Mine", loaded.CustomTunings[0].ToTuning()!.Id);
        Assert.Null(new CustomTuningData("Bad", Fretbuzz.Music.Instrument.Bass, "X9 nope").ToTuning());
    }

    [Fact]
    public void Guitar_profiles_and_detection_settings_round_trip()
    {
        var guitar = new Fretbuzz.Analysis.Detection.GuitarProfile
        {
            Name = "Strat", Input = 0, Tuning = [40, 45, 50, 55, 59, 64], NoiseRms = 3e-4, Measured = new DateTime(2026, 11, 16, 20, 0, 0),
            Plucks = [new() { String = 0, Fret = 0, Midi = 40, Cents = -4.5, LevelDb = -28, PeakDb = -9, Partials = [0, -3, -120] }],
        };
        var s = new Settings { Strictness = Fretbuzz.Analysis.Detection.Strictness.Normal, Detection = false }.WithGuitar(guitar);
        s.Save(PathIn);
        var loaded = Settings.Load(PathIn);
        Assert.Equal(Fretbuzz.Analysis.Detection.Strictness.Normal, loaded.Strictness);
        Assert.False(loaded.Detection);
        Assert.Equal("Strat", loaded.ActiveGuitar);
        var g = Assert.Single(loaded.Guitars);
        Assert.Equal(3e-4, g.NoiseRms);
        Assert.Equal([40, 45, 50, 55, 59, 64], g.Tuning);
        Assert.Equal(-4.5, Assert.Single(g.Plucks).Cents);
        Assert.Equal([0, -3, -120], g.Plucks[0].Partials);
        Assert.Equal(-4.5, loaded.Guitar!.TuningOffsetCents);
        Assert.DoesNotContain("TuningOffsetCents", File.ReadAllText(PathIn));
    }

    [Fact]
    public void M1_era_file_without_tuner_fields_gets_tuner_defaults()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathIn)!);
        File.WriteAllText(PathIn, """{ "Version": 1, "Backend": "PipeWire", "InputDevice": "cable", "InputChannel": 1, "InputGainDb": 4.5, "OutputDevice": "out", "Frames": 64, "AutoStart": true }""");
        var s = Settings.Load(PathIn);
        Assert.Equal([new InputSettings("cable", 1, 4.5f)], s.Inputs);
        Assert.Null(s.InputDevice);
        Assert.Equal(2, s.Version);
        s.Save(PathIn);
        Assert.DoesNotContain("InputDevice", File.ReadAllText(PathIn)); // migrated for good
        Assert.NotNull(s.CustomTunings);
        Assert.Empty(s.CustomTunings);
        Assert.Equal(new Settings().TuningId, s.TuningId);
        Assert.Equal(440f, s.ReferenceA);
        Assert.True(s.TunerMutesOutput);
    }

    [Fact]
    public void Nulls_and_out_of_range_values_are_repaired()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathIn)!);
        File.WriteAllText(PathIn, """{ "Version": 2, "Inputs": null, "CustomTunings": null, "TuningId": null, "ReferenceA": 0, "Frames": 1 }""");
        var s = Settings.Load(PathIn);
        Assert.Equal(new Settings(), s);
    }

    [Fact]
    public void Corrupt_file_gives_defaults()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathIn)!);
        File.WriteAllText(PathIn, "{ not json");
        Assert.Equal(new Settings(), Settings.Load(PathIn));
    }

    [Fact]
    public void Converts_to_engine_config()
    {
        var c = new Settings { Inputs = [new("cable", 0), new("mic", 1)], OutputDevice = "speakers", Frames = 128 }.ToEngineConfig();
        Assert.Equal(("speakers", 128, (int)BackendKind.PipeWire), (c.OutputDevice, c.Frames, c.Backend));
        Assert.Equal([("cable", 0), ("mic", 1)], c.InputList());
        Assert.Equal(EngineFlags.None, c.Flags);
        Assert.Equal(EngineFlags.AllowSharedMode, new Settings { AllowSharedMode = true }.ToEngineConfig().Flags);
        Assert.False(new Settings().IsConfigured);
        Assert.True(new Settings { Inputs = [new("cable")], OutputDevice = "out" }.IsConfigured);
    }

    [Fact]
    public void Av_offsets_follow_the_output_and_reading_them_every_frame_does_not_allocate()
    {
        var s = new Settings { OutputDevice = "speakers" }.WithAv(new AvOffsets { AudioMs = 12, VideoMs = 30 });
        Game.IPlaySettings play = s;
        Assert.Equal(12, play.AudioOffsetMs);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++) _ = play.AudioOffsetMs + play.VideoOffsetMs;
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        // Another output (a `with` copy carries the cache along): its own offsets, here none.
        Game.IPlaySettings other = s with { OutputDevice = "headphones" };
        Assert.Equal(0, other.AudioOffsetMs);
        Assert.Equal(30, play.VideoOffsetMs);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }
}
