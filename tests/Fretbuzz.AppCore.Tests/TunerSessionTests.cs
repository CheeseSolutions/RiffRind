using Fretbuzz.Engine;
using Fretbuzz.Music;

namespace Fretbuzz.AppCore.Tests;

public sealed class TunerSessionTests : IDisposable
{
    private const int Rate = 48000;
    private readonly AppPaths _paths = new(Path.Combine(Path.GetTempPath(), "fretbuzz-tests-" + Guid.NewGuid().ToString("N")));
    private readonly FakeEngine _engine = new();
    private readonly SettingsStore _settings;
    private readonly EngineSession _session;
    private readonly TunerSession _tuner;

    public TunerSessionTests()
    {
        _settings = new SettingsStore(_paths);
        _settings.Set(_settings.Machine with { Inputs = [new("cable")], OutputDevice = "out" });
        _session = new EngineSession(_engine, _settings);
        _tuner = new TunerSession(_session, _settings);
        _session.Start();
        _session.Update();
    }

    private float Mute => _engine.Params.Last(p => p.Id == ParamId.Mute).Value;

    /// <summary>Feeds a steady note and waits for the analysis thread to report a pitch.</summary>
    private void Play(double frequency)
    {
        var block = new float[4096];
        long n = 0;
        for (var tries = 0; tries < 200; tries++)
        {
            for (var i = 0; i < block.Length; i++, n++)
            {
                var t = n / (double)Rate;
                block[i] = (float)(0.3 * Math.Sin(2 * Math.PI * frequency * t) + 0.1 * Math.Sin(4 * Math.PI * frequency * t));
            }
            _engine.Tap.TryWriteAll(block);
            Thread.Sleep(10);
            _tuner.Update();
            if (_tuner.Reading.HasPitch) return;
        }
        Assert.Fail("The tuner never reported a pitch.");
    }

    [Fact]
    public void Listening_mutes_the_output_if_the_player_wants_that_and_gives_it_back()
    {
        _tuner.Active = true;
        Assert.True(_tuner.Listening);
        Assert.Equal(1, Mute);
        _tuner.Active = false;
        Assert.False(_tuner.Listening);
        Assert.Equal(0, Mute);

        _settings.Set(_settings.Player with { TunerMutesOutput = false });
        _tuner.Active = true;
        Assert.Equal(0, Mute);
    }

    [Fact]
    public void Finds_the_nearest_string_or_the_locked_one_or_any_note()
    {
        _tuner.Active = true;
        _tuner.Update();
        Play(Notes.Frequency(45) * Math.Pow(2, 10 / 1200.0)); // the A string, 10 cents sharp
        Assert.Equal(1, _tuner.String);
        Assert.Equal(45, _tuner.TargetMidi);
        Assert.InRange(_tuner.Cents, 7, 13);

        _tuner.LockedString = 0; // tune that note to the low E instead
        _tuner.Update();
        Assert.Equal(0, _tuner.String);
        Assert.Equal(40, _tuner.TargetMidi);
        Assert.InRange(_tuner.Cents, 500, 520);

        _tuner.LockedString = null;
        _settings.Set(_settings.Player with { Chromatic = true });
        _tuner.Update();
        Assert.Null(_tuner.String);
        Assert.Equal(45, _tuner.TargetMidi);
    }

    [Fact]
    public void Listens_again_when_the_audio_comes_back()
    {
        _tuner.Active = true;
        _tuner.Update();
        _session.Stop();
        _session.Update();
        _tuner.Update();
        Assert.False(_tuner.Listening);
        _session.Start();
        _session.Update();
        _tuner.Update();
        Assert.True(_tuner.Listening);
        Assert.Equal(1, Mute);
    }

    public void Dispose()
    {
        _tuner.Dispose();
        if (Directory.Exists(_paths.ConfigDirectory)) Directory.Delete(_paths.ConfigDirectory, true);
    }
}
