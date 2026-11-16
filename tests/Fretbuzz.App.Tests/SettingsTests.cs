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
