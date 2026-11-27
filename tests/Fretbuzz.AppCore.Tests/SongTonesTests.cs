using Fretbuzz.Formats.All;
using Fretbuzz.Engine;
using Fretbuzz.Game;
using Fretbuzz.Plugins;
using Fretbuzz.Plugins.Native;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;

namespace Fretbuzz.AppCore.Tests;

public sealed class SongTonesTests : IDisposable
{
    private readonly AppPaths _paths = new(Path.Combine(Path.GetTempPath(), "fretbuzz-tests-" + Guid.NewGuid().ToString("N")));
    private readonly FakeEngine _engine = new();
    private readonly SettingsStore _settings;
    private readonly PluginLibrary _plugins;
    private readonly ToneService _tones;
    private readonly SongSession _session;
    private readonly SongTones _songTones;
    private readonly LibraryEntry _entry = new() { Path = "/songs/test.xml", Title = "Test" };
    private readonly Song _song = new()
    {
        Info = new SongInfo { Title = "Test", Length = 60 },
        Tracks = [new Track { Name = "Lead", Tuning = [40, 45, 50, 55, 59, 64], BaseTone = "Rhythm tone", Tones = [new(10, "Solo tone"), new(20, "Rhythm tone")] }],
    };
    private static readonly ChainSpec Own = new() { Blocks = [new() { Id = "mine", Type = "overdrive" }] };
    private static readonly ChainSpec Rhythm = new() { Blocks = [new() { Id = "r", Type = "chorus" }] };
    private static readonly ChainSpec Solo = new() { Blocks = [new() { Id = "s", Type = "delay" }] };

    public SongTonesTests()
    {
        _settings = new SettingsStore(_paths);
        _settings.Set(_settings.Machine with { OutputDevice = "out" });
        _settings.AddGear("cable", 0);
        _plugins = new PluginLibrary(_paths.PluginsDirectory);
        _tones = new ToneService(_engine, _settings, _plugins, new NativePluginCatalog(_paths.NativePluginCache));
        _tones.Library.Set(new Tone("Mine", Own));
        _settings.Set(_settings.Seats[0].Gear with { Tone = "Mine" });
        _tones.Library.Set(new Tone("Rhythm tone", Rhythm)); // same name as the chart's tone: used without asking
        _tones.Library.Set(new Tone("Lead boost", Solo));
        var session = new EngineSession(_engine, _settings);
        _session = new SongSession(_engine, () => session.Status, _settings.Session, StandardFormats.Audio);
        _songTones = new SongTones(_settings, _tones, _session);
    }

    private string Playing => _engine.Chains[0].Blocks.Single().Id;

    private void At(double seconds)
    {
        _session.Clock!.Seek(seconds);
        _songTones.Update();
    }

    [Fact]
    public void The_chart_names_its_tones()
    {
        var track = _song.Tracks[0];
        Assert.Equal(["Rhythm tone", "Solo tone"], track.ToneNames);
        Assert.Equal("Rhythm tone", track.ToneAt(0));
        Assert.Equal("Solo tone", track.ToneAt(10));
        Assert.Equal("Rhythm tone", track.ToneAt(25));
        Assert.Equal("", new Track().ToneAt(5));
    }

    [Fact]
    public void A_song_plays_the_presets_chosen_for_its_tones_and_gives_the_players_tone_back()
    {
        _songTones.Update();
        Assert.Equal("mine", Playing);

        _session.Open(_entry, _song);
        _songTones.Update();
        Assert.Equal("mine", Playing); // not playing yet
        _session.Clock!.Play();
        At(1);
        Assert.Equal("r", Playing);    // the preset named like the tone
        Assert.Equal("Rhythm tone", _songTones.Current());

        At(12);
        Assert.Equal("mine", Playing); // "Solo tone" has no preset of that name and no choice: the player's own tone
        Assert.Null(_songTones.Playing());

        var key = SongTones.Key(_entry, _song.Tracks[0]);
        _songTones.Choose(key, "Solo tone", "Lead boost");
        _songTones.Update();
        Assert.Equal("s", Playing);
        Assert.Equal("Lead boost", _songTones.ChoiceFor(key, "Solo tone"));

        At(10 - SongTones.Lead / 2);   // just before the change: already switched
        Assert.Equal("s", Playing);
        At(21);
        Assert.Equal("r", Playing);

        _songTones.Choose(key, "Rhythm tone", ""); // "my own tone" on purpose, although a preset has the name
        _songTones.Update();
        Assert.Equal("mine", Playing);

        At(12);
        Assert.Equal("s", Playing);
        _songTones.Release();           // the player leaves the song
        Assert.Equal("mine", Playing);
        Assert.Equal("Mine", _settings.Seats[0].Gear.Tone); // its tone was never touched
        Assert.False(_tones.HasSongTone(0));
    }

    [Fact]
    public void A_paused_song_keeps_its_tone_and_closing_it_restores_the_players()
    {
        _session.Open(_entry, _song);
        _session.Clock!.Play();
        At(1);
        Assert.Equal("r", Playing);
        _session.Clock.Pause();
        At(12);
        Assert.Equal("r", Playing);
        _session.Close();
        _songTones.Update();
        Assert.Equal("mine", Playing);
    }

    [Fact]
    public void The_choices_are_stored_with_the_machine()
    {
        var key = SongTones.Key(_entry, _song.Tracks[0]);
        _songTones.Choose(key, "Solo tone", "Lead boost");
        _settings.Flush();
        var reloaded = new SettingsStore(_paths);
        Assert.Equal("Lead boost", reloaded.Machine.SongTones[key]["Solo tone"]);
    }

    public void Dispose()
    {
        _session.Dispose();
        _tones.Dispose();
        _plugins.Dispose();
        if (Directory.Exists(_paths.ConfigDirectory)) Directory.Delete(_paths.ConfigDirectory, true);
    }
}
