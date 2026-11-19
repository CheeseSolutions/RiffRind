using Fretbuzz.Engine;

namespace Fretbuzz.AppCore.Tests;

public sealed class EngineSessionTests : IDisposable
{
    private readonly AppPaths _paths = new(Path.Combine(Path.GetTempPath(), "fretbuzz-tests-" + Guid.NewGuid().ToString("N")));
    private readonly FakeEngine _engine = new();
    private readonly SettingsStore _settings;
    private readonly EngineSession _session;
    private readonly List<string?> _stopping = [];

    public EngineSessionTests()
    {
        _settings = new SettingsStore(_paths);
        _settings.Set(_settings.Machine with { Inputs = [new("cable")], OutputDevice = "out" });
        _session = new EngineSession(_engine, _settings);
        _session.Stopping += _stopping.Add;
    }

    [Fact]
    public void Starts_with_the_machines_devices_and_reports_a_failure()
    {
        _session.Start();
        _session.Update();
        Assert.True(_session.Started && _session.IsRunning);
        Assert.Equal(("out", 64), (_engine.Starts[0].OutputDevice, _engine.Starts[0].Frames));
        Assert.Equal(48000, _session.Status.SampleRate);

        _engine.StartError = "no such device";
        _session.Start();
        _session.Update();
        Assert.Equal("no such device", _session.Error);
        Assert.False(_session.Started || _session.IsRunning);
    }

    [Fact]
    public void Restarts_when_devices_or_the_buffer_change_but_not_for_levels()
    {
        _session.Start();
        _stopping.Clear();
        _settings.Set(_settings.Machine with { OutputVolumeDb = -20, Mute = true, SongFolders = ["/songs"] });
        _settings.Set(_settings.Machine.WithInput(0, new("cable", 0, 6)));
        Assert.Single(_engine.Starts);
        Assert.Empty(_stopping);
        Assert.Equal([(ParamId.OutputVolumeDb, 0, -20f), (ParamId.Mute, 0, 1f), (ParamId.InputGainDb, 0, 6f)], _engine.Params);

        _settings.Set(_settings.Machine with { Frames = 128 });
        Assert.Equal(128, _engine.Starts[^1].Frames);
        Assert.Single(_stopping); // whoever reads a tap was told first

        // A new input without a device: nothing to restart with yet.
        _settings.Set(_settings.Machine with { Inputs = [.. _settings.Machine.Inputs, new InputDevice()] });
        Assert.Equal(2, _engine.Starts.Count);
        _settings.Set(_settings.Machine.WithInput(1, new("mic")));
        Assert.Equal(2, _engine.Starts[^1].InputCount);
    }

    [Fact]
    public void A_player_setting_or_a_stopped_engine_restarts_nothing()
    {
        _settings.Set(_settings.Machine with { Frames = 256 });
        Assert.Empty(_engine.Starts);
        _session.Start();
        _settings.Set(_settings.Player with { ReferenceA = 442 });
        Assert.Single(_engine.Starts);
        Assert.Empty(_engine.Params);
    }

    [Fact]
    public void Another_backend_stops_the_engine_and_lists_its_devices()
    {
        _session.Start();
        _settings.Set(_settings.Machine with { Backend = BackendKind.Jack, Inputs = [new InputDevice()], OutputDevice = "" });
        Assert.False(_session.Started);
        Assert.Equal(1, _engine.Stops);
        Assert.Single(_engine.Starts);
        Assert.NotNull(_session.FindDevice("Jack-out", DeviceDirection.Output));
        Assert.Null(_session.FindDevice("Jack-out", DeviceDirection.Input));
    }

    [Fact]
    public void Apply_levels_sends_every_level()
    {
        _settings.Set(_settings.Machine with { Inputs = [new("cable", 0, 3), new("mic", 0, -3)], OutputVolumeDb = -6 });
        _engine.Params.Clear();
        _session.ApplyLevels();
        Assert.Equal([(ParamId.InputGainDb, 0, 3f), (ParamId.InputGainDb, 1, -3f), (ParamId.OutputVolumeDb, 0, -6f), (ParamId.Mute, 0, 0f)], _engine.Params);
    }

    public void Dispose()
    {
        if (Directory.Exists(_paths.ConfigDirectory)) Directory.Delete(_paths.ConfigDirectory, recursive: true);
    }
}
