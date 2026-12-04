using Fretbuzz.Music.Guitar;
using Fretbuzz.Music;

namespace Fretbuzz.AppCore.Tests;

public sealed class GuitarNavigatorTests : IDisposable
{
    private const int Rate = 48000;
    private readonly AppPaths _paths = new(Path.Combine(Path.GetTempPath(), "fretbuzz-tests-" + Guid.NewGuid().ToString("N")));
    private readonly FakeEngine _engine = new();
    private readonly SettingsStore _settings;
    private readonly EngineSession _session;
    private readonly GuitarNavigator _navigator;
    private readonly List<int> _plucked = [];

    public GuitarNavigatorTests()
    {
        _settings = new SettingsStore(_paths);
        _settings.Set(_settings.Machine with { OutputDevice = "out" });
        _settings.AddGear("cable", 0);
        _session = new EngineSession(_engine, _settings);
        _navigator = new GuitarNavigator(_session, _settings);
        _session.Start();
        _session.Update();
    }

    /// <summary>A plucked string as the input would deliver it: a moment of the input's noise, then decaying partials.</summary>
    private void Pluck(int midi)
    {
        var audio = new float[Rate / 2];
        var f = Notes.Frequency(midi);
        var noise = new Random(midi);
        for (var i = 0; i < audio.Length; i++) audio[i] = (float)(0.002 * (noise.NextDouble() * 2 - 1));
        for (var i = Rate / 10; i < audio.Length; i++)
        {
            var t = (i - Rate / 10) / (double)Rate;
            for (var k = 1; k <= 10; k++) audio[i] += (float)(0.3 / k * Math.Exp(-t / 0.25) * Math.Sin(2 * Math.PI * k * f * t + k));
        }
        Assert.True(_engine.Tap.TryWriteAll(audio));
    }

    [Fact]
    public void Reports_the_open_string_plucked_on_the_players_input()
    {
        _navigator.Update(_plucked); // opens the tap
        Assert.True(_navigator.Listening);
        Assert.Equal([40, 45, 50, 55, 59, 64], _navigator.Strings);
        Pluck(45);
        _navigator.Update(_plucked);
        Pluck(64);
        _navigator.Update(_plucked);
        Pluck(47); // a fretted note
        _navigator.Update(_plucked);
        Assert.Equal([1, 5], _plucked);
    }

    [Fact]
    public void Listens_only_while_enabled_wanted_and_running()
    {
        _navigator.Update(_plucked);
        Assert.True(_navigator.Listening);
        _navigator.Enabled = false;
        _navigator.Update(_plucked);
        Assert.False(_navigator.Listening);
        Assert.True(_engine.Tap.IsNull); // the tap was given back

        _navigator.Enabled = true;
        _settings.Set(_settings.Roster.Seats[0].Profile with { Guitar = new GuitarPlaying { Navigation = false } });
        _navigator.Update(_plucked);
        Assert.False(_navigator.Listening);

        _settings.Set(_settings.Roster.Seats[0].Profile with { Guitar = new GuitarPlaying { Navigation = true } });
        _navigator.Update(_plucked);
        Assert.True(_navigator.Listening);
        _session.Stop(); // the stream goes: so does the tap
        Assert.False(_navigator.Listening);
    }

    [Fact]
    public void Follows_the_players_tuning()
    {
        _navigator.Update(_plucked);
        var dropD = TuningPresets.All.First(t => t.Name == "Drop D");
        _settings.Set(_settings.Roster.Seats[0].Gear.WithTuning(dropD));
        _navigator.Update(_plucked);
        Assert.Equal(38, _navigator.Strings[0]);
        Pluck(38);
        _navigator.Update(_plucked);
        Assert.Equal([0], _plucked);
    }

    public void Dispose()
    {
        _navigator.Dispose();
        if (Directory.Exists(_paths.ConfigDirectory)) Directory.Delete(_paths.ConfigDirectory, true);
    }
}
