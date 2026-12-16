using RiffRind.Audio.Engine;
using RiffRind.Dsp.Effects;
using RiffRind.Plugins;
using RiffRind.Plugins.Native;

namespace RiffRind.AppCore.Tests;

public sealed class ToneEditorTests : IDisposable
{
    private readonly AppPaths _paths = new(Path.Combine(Path.GetTempPath(), "riffrind-tests-" + Guid.NewGuid().ToString("N")));
    private readonly FakeEngine _engine = new();
    private readonly SettingsStore _settings;
    private readonly PluginLibrary _plugins;
    private readonly ToneService _tones;
    private readonly ToneEditor _edit;

    public ToneEditorTests()
    {
        _settings = new SettingsStore(_paths);
        _settings.Set(_settings.Machine with { OutputDevice = "out" });
        _settings.AddGear("cable", 0);
        _plugins = new PluginLibrary(_paths.PluginsDirectory);
        _tones = new ToneService(_engine, _settings, _plugins, new NativePluginCatalog(_paths.NativePluginCache));
        _tones.Library.Set(new Tone("Mine", new ChainSpec()));
        _settings.Set(_settings.Roster.Seats[0].Gear with { Tone = "Mine" });
        _edit = new ToneEditor(_tones, _engine, _paths) { Name = "Mine" };
    }

    private static EffectInfo Effect(string type) => EffectCatalog.Find(type)!;
    private string[] Types => [.. _edit.Chain.Blocks.Select(b => b.Type)];

    [Fact]
    public void A_value_reaches_its_block_behind_a_plugin_that_is_missing()
    {
        _tones.Library.Set(new Tone("Mine", new ChainSpec { Blocks = [new BlockSpec { Id = "n", Type = BlockTypes.Native, Plugin = "clap:missing" }] }));
        _tones.Refresh();
        var drive = Effect("overdrive");
        Assert.Equal(1, _edit.Add(drive));
        // The engine keeps the missing plugin's place, so the overdrive is block 1 there too.
        Assert.Equal(2, _engine.Chains[0].Blocks.Count);
        _edit.SetParam(1, 0, 0.5f);
        Assert.Equal((0, 1, 0), (_engine.BlockParams[^1].Input, _engine.BlockParams[^1].Block, _engine.BlockParams[^1].Param));
    }

    [Fact]
    public void A_change_is_taken_back_and_done_again()
    {
        _edit.Add(Effect("overdrive"));
        _edit.Add(Effect("reverb"));
        // A knob's turn is many values and one step back.
        _edit.SetParam(0, 0, 10);
        _edit.SetParam(0, 0, 20);
        _edit.SetParam(0, 0, 30);
        _edit.Remove(1);
        Assert.Equal(["overdrive"], Types);

        Assert.True(_edit.Undo());
        Assert.Equal(["overdrive", "reverb"], Types);
        Assert.True(_edit.Undo());
        Assert.Empty(_edit.Chain.Blocks[0].Params); // the whole turn
        Assert.True(_edit.Redo());
        Assert.Equal(30, _edit.Chain.Blocks[0].Params.Values.Single());
        Assert.True(_edit.Undo());
        Assert.True(_edit.Undo());
        Assert.Equal(["overdrive"], Types);
        Assert.True(_edit.Undo());
        Assert.Empty(Types);
        Assert.False(_edit.Undo());

        // A new change ends what could be done again.
        _edit.Add(Effect("delay"));
        Assert.False(_edit.CanRedo);
        Assert.Equal(["delay"], Types);
    }

    [Fact]
    public void An_effect_goes_in_where_it_is_put()
    {
        Assert.Equal(0, _edit.Add(Effect("overdrive")));
        Assert.Equal(1, _edit.Add(Effect("reverb")));
        Assert.Equal(1, _edit.Add(Effect("compressor"), 1)); // between the two
        Assert.Equal(0, _edit.Add(Effect("eq"), 0)); // before the first
        Assert.Equal(4, _edit.Add(Effect("delay"), 99)); // past the end: at the end
        Assert.Equal(["eq", "overdrive", "compressor", "reverb", "delay"], Types);
        Assert.Equal(5, _edit.Chain.Blocks.Select(b => b.Id).Distinct().Count());
    }

    [Fact]
    public void A_stored_tone_never_keeps_a_hosts_wiring()
    {
        var wired = new BlockSpec { Id = "p", Type = BlockTypes.Plugin, Plugin = "a/b", Wiring = new BlockWiring(Bridge: 3) };
        _tones.Library.Set(new Tone("Wired", new ChainSpec { Blocks = [wired] }));
        Assert.Null(_tones.Library.Find("Wired")!.Chain.Blocks[0].Wiring);
        Assert.DoesNotContain("Wiring", new ChainSpec { Blocks = [wired] }.Stored().ToJson());
    }

    [Fact]
    public void A_renamed_tone_keeps_its_users()
    {
        _settings.Set(_settings.Machine with
        {
            DefaultTone = "Mine",
            SongParts = new() { ["song|Lead"] = new() { Tones = new() { ["clean"] = new(ToneChoiceKind.Library, "Mine"), ["dist"] = new(ToneChoiceKind.Library, "Other") } } },
        });
        Assert.True(_tones.Rename("Mine", "  Ours "));
        var machine = _settings.Machine;
        Assert.Equal("Ours", machine.DefaultTone);
        Assert.Equal("Ours", _settings.Roster.Seats[0].Gear.Tone);
        Assert.Equal("Ours", machine.SongPart("song|Lead").Tones["clean"].Name);
        Assert.Equal("Other", machine.SongPart("song|Lead").Tones["dist"].Name);
        Assert.Equal("Ours", _tones.Playing(0));
        Assert.False(_tones.Rename("Ours", ""));
    }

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
    public void Edits_are_stored_in_the_library_and_written()
    {
        _edit.Add(Effect("chorus"));
        Assert.Equal(["chorus"], _tones.Library.Find("mine")!.Chain.Blocks.Select(b => b.Type));
        _tones.Library.Flush();
        var reloaded = new ToneLibrary(_paths.TonesDirectory);
        Assert.Null(reloaded.Refresh());
        Assert.Equal(["chorus"], reloaded.Find("Mine")!.Chain.Blocks.Select(b => b.Type));
    }

    [Fact]
    public void A_tone_nobody_plays_is_edited_without_touching_the_engine()
    {
        _tones.Library.Set(new Tone("Other", new ChainSpec()));
        var before = _engine.Chains[0];
        var other = new ToneEditor(_tones, _engine, _paths) { Name = "Other" };
        other.Add(Effect("delay"));
        Assert.Same(before, _engine.Chains[0]);
        Assert.Single(other.Chain.Blocks);

        _tones.Audition("Other"); // tried in the Studio: every seat plays it
        Assert.Equal(["delay"], _engine.Chains[0].Blocks.Select(b => b.Type));
        _tones.Audition(null);
        Assert.Empty(_engine.Chains[0].Blocks);
    }

    public void Dispose()
    {
        _tones.Dispose();
        _plugins.Dispose();
        if (Directory.Exists(_paths.ConfigDirectory)) Directory.Delete(_paths.ConfigDirectory, true);
    }
}
