using Fretbuzz.Audio.Engine;

namespace Fretbuzz.AppCore.Tests;

public sealed class EngineSessionTests : IDisposable
{
    private readonly AppPaths _paths = new(Path.Combine(Path.GetTempPath(), "fretbuzz-tests-" + Guid.NewGuid().ToString("N")));
    private readonly FakeEngine _engine = new();
    private readonly SettingsStore _settings;
    private readonly EngineSession _session;
    private readonly List<bool> _stopping = [];

    public EngineSessionTests()
    {
        _settings = new SettingsStore(_paths);
        _settings.Set(_settings.Machine with { OutputDevice = "out" });
        _settings.AddGear("cable", 0);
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
        _engine.Params.Clear(); // a start sends every level
        _settings.Set(_settings.Machine with { OutputVolumeDb = -20, Mute = true, SongFolders = ["/songs"] });
        _settings.Set(_settings.Seats[0].Gear with { GainDb = 6 });
        Assert.Single(_engine.Starts);
        Assert.Empty(_stopping);
        Assert.Equal([(ParamId.OutputVolumeDb, 0, -20f), (ParamId.Mute, 0, 1f), (ParamId.InputGainDb, 0, 6f)], _engine.Params);

        _settings.Set(_settings.Machine with { Frames = 128 });
        Assert.Equal(128, _engine.Starts[^1].Frames);
        Assert.Single(_stopping); // whoever reads a tap was told first

        // A new gear without an input: nobody new sits, nothing restarts. With an input it gets a seat.
        var gear = _settings.AddGear("", 0);
        Assert.Equal(2, _engine.Starts.Count);
        _settings.Set(gear with { Device = "mic" });
        Assert.Equal(2, _engine.Starts[^1].InputCount);
        Assert.Equal(["Player 1", "Player 2"], _settings.Seats.Select(s => s.Profile.Name));
    }

    [Fact]
    public void A_profile_setting_or_a_stopped_engine_restarts_nothing()
    {
        _settings.Set(_settings.Machine with { Frames = 256 });
        Assert.Empty(_engine.Starts);
        _session.Start();
        _engine.Params.Clear();
        _settings.Set(_settings.Seats[0].Profile with { Detection = false });
        Assert.Single(_engine.Starts);
        Assert.Empty(_engine.Params);
    }

    [Fact]
    public void Another_backend_stops_the_engine_and_lists_its_devices()
    {
        _session.Start();
        _settings.Set(_settings.Machine with { Backend = BackendKind.Jack, OutputDevice = "" });
        Assert.False(_session.Started);
        Assert.Equal(1, _engine.Stops);
        Assert.Single(_engine.Starts);
        Assert.NotNull(_session.FindDevice("Jack-out", DeviceDirection.Output));
        Assert.Null(_session.FindDevice("Jack-out", DeviceDirection.Input));
    }

    [Fact]
    public void Apply_levels_sends_every_level()
    {
        _settings.Set(_settings.Seats[0].Gear with { GainDb = 3 });
        _settings.Set(_settings.AddGear("mic", 0) with { GainDb = -3 });
        _settings.Set(_settings.Machine with { OutputVolumeDb = -6 });
        _engine.Params.Clear();
        _session.ApplyLevels();
        Assert.Equal([(ParamId.InputGainDb, 0, 3f), (ParamId.InputGainDb, 1, -3f), (ParamId.OutputVolumeDb, 0, -6f), (ParamId.Mute, 0, 0f)], _engine.Params);
    }

    [Fact]
    public void Plugging_a_known_cable_in_seats_it_and_restarts_and_a_frozen_table_waits()
    {
        _session.Start();
        _settings.SeatsFrozen = true; // a song is being played
        _settings.SetInputs([("cable", "Cable"), ("usb-rocksmith", "Rocksmith Guitar Adapter")]);
        Assert.Single(_engine.Starts);
        Assert.Single(_settings.Seats);
        _settings.SeatsFrozen = false;
        Assert.Equal(2, _engine.Starts[^1].InputCount);
        Assert.True(_settings.Seats[1].Gear.Auto);

        // Pulled out again: its seat goes, its gear stays.
        _settings.SetInputs([("cable", "Cable")]);
        Assert.Equal(1, _engine.Starts[^1].InputCount);
        Assert.Equal(2, _settings.Machine.Gears.Count);
    }

    public void Dispose()
    {
        if (Directory.Exists(_paths.ConfigDirectory)) Directory.Delete(_paths.ConfigDirectory, recursive: true);
    }
}
