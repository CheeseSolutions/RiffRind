namespace Fretbuzz.AppCore.Tests;

public sealed class GuitarCalibrationRunTests : IDisposable
{
    private const int Rate = 48000;
    private readonly AppPaths _paths = new(Path.Combine(Path.GetTempPath(), "fretbuzz-tests-" + Guid.NewGuid().ToString("N")));
    private readonly FakeEngine _engine = new();
    private readonly SettingsStore _settings;
    private readonly EngineSession _session;
    private readonly GuitarCalibrationRun _run;

    public GuitarCalibrationRunTests()
    {
        _settings = new SettingsStore(_paths);
        _settings.Set(_settings.Machine with { OutputDevice = "out" });
        _settings.AddGear("cable", 0);
        _session = new EngineSession(_engine, _settings);
        _run = new GuitarCalibrationRun(_session, _settings);
        _session.Start();
        _session.Update();
    }

    private void Feed(double seconds, float noise)
    {
        var random = new Random(1);
        var audio = new float[4800];
        for (var fed = 0; fed < seconds * Rate; fed += audio.Length)
        {
            for (var i = 0; i < audio.Length; i++) audio[i] = noise * (float)(random.NextDouble() * 2 - 1);
            Assert.True(_engine.Tap.TryWriteAll(audio));
            _run.Update();
        }
    }

    [Fact]
    public void Measures_the_noise_then_asks_for_every_string_open_and_fretted()
    {
        Assert.True(_run.Start("Test guitar"));
        Assert.Equal(GuitarCalibrationStep.Silence, _run.Step);
        Feed(3, 0.0005f);
        Assert.Equal(GuitarCalibrationStep.Plucks, _run.Step);
        Assert.Equal(GuitarFeedbackKind.NoiseOk, _run.Feedback.Kind);
        Assert.InRange(_run.Feedback.Db, -75, -65);
        Assert.Equal(12, _run.Targets.Count);
        Assert.Equal((0, 0), _run.Targets[0]);
        Assert.Equal((0, GuitarCalibrationRun.Fretted), _run.Targets[1]);

        for (var i = 0; i < 12; i++) _run.Skip();
        Assert.Equal(GuitarCalibrationStep.Done, _run.Step);
        Assert.True(_engine.Tap.IsNull); // the tap was given back
        _run.Save("  Test guitar ");
        Assert.Equal(GuitarCalibrationStep.Idle, _run.Step);
        Assert.Equal("Test guitar", _settings.Roster.Seats[0].Gear.Guitar.Calibration?.Name);
        Assert.InRange(_settings.Roster.Seats[0].Gear.Guitar.Calibration!.NoiseRms, 0.0002, 0.0004);
    }

    [Fact]
    public void A_noisy_input_is_reported_and_the_engine_stopping_cancels()
    {
        _run.Start("x");
        Feed(3, 0.05f);
        Assert.Equal(GuitarFeedbackKind.NoiseHigh, _run.Feedback.Kind);
        Assert.True(_run.Feedback.IsProblem);
        _session.Stop();
        Assert.Equal(GuitarCalibrationStep.Idle, _run.Step);
        Assert.False(_run.Active);
    }

    public void Dispose()
    {
        _run.Dispose();
        if (Directory.Exists(_paths.ConfigDirectory)) Directory.Delete(_paths.ConfigDirectory, true);
    }
}
