using Fretbuzz.Dsp.Effects;
using Fretbuzz.Engine;
using Fretbuzz.Plugins;
using Fretbuzz.Plugins.Native;

namespace Fretbuzz.AppCore.Tests;

public sealed class ToneEditorTests : IDisposable
{
    private readonly AppPaths _paths = new(Path.Combine(Path.GetTempPath(), "fretbuzz-tests-" + Guid.NewGuid().ToString("N")));
    private readonly FakeEngine _engine = new();
    private readonly SettingsStore _settings;
    private readonly PluginLibrary _plugins;
    private readonly ToneService _tones;
    private readonly ToneEditor _edit;

    public ToneEditorTests()
    {
        _settings = new SettingsStore(_paths);
        _settings.Set(_settings.Machine with { Inputs = [new("cable")], OutputDevice = "out" });
        _plugins = new PluginLibrary(_paths.PluginsDirectory);
        _tones = new ToneService(_engine, _settings, _plugins, new NativePluginCatalog(_paths.NativePluginCache));
        _tones.SetTone(0, new ChainSpec(), rebuild: true);
        _edit = new ToneEditor(_settings, _tones, _engine, _paths);
    }

    private static EffectInfo Effect(string type) => EffectCatalog.Find(type)!;
    private string[] Types => [.. _edit.Chain.Blocks.Select(b => b.Type)];

    [Fact]
    public void Blocks_are_added_moved_and_removed_and_the_engine_follows()
    {
        Assert.Equal(0, _edit.Add(Effect("overdrive")));
        Assert.Equal(1, _edit.Add(Effect("delay")));
        Assert.Equal(2, _edit.Add(Effect("overdrive")));
        Assert.Equal(["overdrive", "delay", "overdrive"], Types);
        Assert.Equal(3, _edit.Chain.Blocks.Select(b => b.Id).Distinct().Count()); // ids stay apart
        Assert.Equal(["overdrive", "delay", "overdrive"], _engine.Chains[0].Blocks.Select(b => b.Type));

        var moved = _edit.Chain.Blocks[1].Id;
        Assert.Equal(0, _edit.Move(1, 0));
        Assert.Equal(moved, _edit.Chain.Blocks[0].Id);
        Assert.Equal(0, _edit.Move(0, -1)); // already first
        Assert.Equal(2, _edit.Move(2, 3));  // already last

        _edit.Remove(0);
        Assert.Equal(["overdrive", "overdrive"], Types);
        Assert.Equal(2, _engine.Chains[0].Blocks.Count);
    }

    [Fact]
    public void Values_and_bypass_are_stored_without_rebuilding_the_chain()
    {
        _edit.Add(Effect("overdrive"));
        var built = _engine.Chains[0];
        var info = Effect("overdrive");
        var drive = info.IndexOf("drive");
        _edit.SetParam(0, drive, 33);
        _edit.SetEnabled(0, false);

        var block = _edit.Chain.Blocks[0];
        Assert.Equal(33, ToneEditor.Value(block, info.Params[drive]));
        Assert.False(block.Enabled);
        Assert.Same(built, _engine.Chains[0]); // the running chain got the changes directly

        _edit.ResetParams(0);
        Assert.Equal(info.Params[drive].Default, ToneEditor.Value(_edit.Chain.Blocks[0], info.Params[drive]));
    }

    [Fact]
    public void A_blocks_file_is_set_and_cleared()
    {
        _edit.Add(Effect("amp"));
        var file = Path.Combine(_paths.ModelsDirectory, "clean.nam");
        _edit.SetResource(0, file);
        Assert.Equal(file, _edit.Chain.Blocks[0].Resource);
        _edit.SetResource(0, null);
        Assert.Null(_edit.Chain.Blocks[0].Resource);
    }

    [Fact]
    public void The_library_folder_lists_its_files()
    {
        Directory.CreateDirectory(Path.Combine(_paths.ModelsDirectory, "fender"));
        File.WriteAllText(Path.Combine(_paths.ModelsDirectory, "fender", "twin.nam"), "{}");
        File.WriteAllText(Path.Combine(_paths.ModelsDirectory, "notes.txt"), "");
        Assert.Equal(["twin.nam"], _edit.Files(ResourceKind.NamModel).Select(Path.GetFileName));
        Assert.Empty(_edit.Files(ResourceKind.ImpulseResponse));
    }

    [Fact]
    public void Presets_are_saved_loaded_and_deleted()
    {
        _edit.Add(Effect("chorus"));
        Assert.False(_edit.HasUserPreset("Shimmer"));
        _edit.Save(" Shimmer ");
        Assert.True(_edit.HasUserPreset("shimmer"));

        _edit.Remove(0);
        Assert.Empty(_edit.Chain.Blocks);
        _edit.Load(_tones.Presets.User.Single());
        Assert.Equal(["chorus"], Types);
        Assert.Equal(["chorus"], _engine.Chains[0].Blocks.Select(b => b.Type));

        _edit.Delete("Shimmer");
        Assert.False(_edit.HasUserPreset("Shimmer"));
        Assert.False(_edit.HasUserPreset(PresetStore.Factory[0].Name)); // factory presets aren't the player's
    }

    public void Dispose()
    {
        _tones.Dispose();
        _plugins.Dispose();
        if (Directory.Exists(_paths.ConfigDirectory)) Directory.Delete(_paths.ConfigDirectory, true);
    }
}
