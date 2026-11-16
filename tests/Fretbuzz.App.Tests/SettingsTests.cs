using Fretbuzz.App;
using Fretbuzz.Audio;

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
        var s = new Settings { Backend = BackendKind.Jack, InputDevice = "cable", InputChannel = 1, OutputDevice = "speakers", Frames = 128, InputGainDb = 6.5f, Mute = true };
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
            CustomTunings = [new CustomTuningData("Mine", Fretbuzz.Analysis.Instrument.Guitar, "C2 G2 D3 G3 B3 E4")],
        };
        s.Save(PathIn);
        var loaded = Settings.Load(PathIn);
        Assert.Equal(s, loaded);
        Assert.NotEqual(s, loaded with { CustomTunings = [] });
        Assert.Equal("C2 G2 D3 G3 B3 E4", loaded.CustomTunings[0].ToTuning()!.Describe());
        Assert.Equal("custom6:Mine", loaded.CustomTunings[0].ToTuning()!.Id);
        Assert.Null(new CustomTuningData("Bad", Fretbuzz.Analysis.Instrument.Bass, "X9 nope").ToTuning());
    }

    [Fact]
    public void M1_era_file_without_tuner_fields_gets_tuner_defaults()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathIn)!);
        File.WriteAllText(PathIn, """{ "Version": 1, "Backend": "PipeWire", "InputDevice": "cable", "OutputDevice": "out", "Frames": 64, "AutoStart": true }""");
        var s = Settings.Load(PathIn);
        Assert.Equal("cable", s.InputDevice);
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
        File.WriteAllText(PathIn, """{ "InputDevice": null, "CustomTunings": null, "TuningId": null, "ReferenceA": 0, "Frames": 1 }""");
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
        var c = new Settings { InputDevice = "cable", OutputDevice = "speakers", Frames = 128, InputChannel = 1 }.ToEngineConfig();
        Assert.Equal(("cable", "speakers", 128, 1, (int)BackendKind.PipeWire), (c.InputDevice, c.OutputDevice, c.Frames, c.InputChannel, c.Backend));
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }
}
