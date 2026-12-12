using RiffRind.Dsp.Effects;

namespace RiffRind.AppCore.Tests;

public sealed class ToneLibraryTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "riffrind-tests-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Factory_presets_use_known_effects_params_and_in_range_values()
    {
        foreach (var preset in ToneLibrary.Factory)
        {
            foreach (var block in preset.Chain.Blocks)
            {
                var info = EffectCatalog.Find(block.Type);
                Assert.True(info is not null, $"{preset.Name}: {block.Type}");
                Assert.Equal(preset.Chain.Blocks.Count, preset.Chain.Blocks.Select(b => b.Id).Distinct().Count());
                foreach (var (id, value) in block.Params)
                {
                    var i = info.IndexOf(id);
                    Assert.True(i >= 0, $"{preset.Name}: {block.Type}.{id}");
                    Assert.InRange(value, info.Params[i].Min, info.Params[i].Max);
                }
            }
        }
    }

    [Fact]
    public void Own_tones_are_written_read_renamed_and_deleted()
    {
        var library = new ToneLibrary(_dir);
        Assert.Null(library.Refresh());
        library.Set(new Tone("My/Tone", ToneLibrary.Factory[1].Chain));
        library.Flush();
        Assert.Null(library.Problem);
        File.WriteAllText(Path.Combine(_dir, "broken.json"), "{");

        var reloaded = new ToneLibrary(_dir);
        Assert.NotNull(reloaded.Refresh());
        var tone = Assert.Single(reloaded.User);
        Assert.Equal("My/Tone", tone.Name); // the name is in the file, not only its file name
        Assert.Equal(ToneLibrary.Factory[1].Chain.ToJson(), tone.Chain.ToJson());

        Assert.False(reloaded.Rename("My/Tone", "Clean")); // taken by a built-in tone
        Assert.True(reloaded.Rename("My/Tone", "Mine"));
        reloaded.Flush();
        Assert.Equal("Mine", Assert.Single(reloaded.User).Name);
        Assert.Equal("Mine 2", reloaded.FreeName("mine"));
        Assert.True(reloaded.Delete("Mine"));
        Assert.Empty(reloaded.User);
        Assert.Single(Directory.GetFiles(_dir)); // only the broken file is left
    }

    [Fact]
    public void An_edited_built_in_tone_stands_in_for_it_until_it_is_deleted()
    {
        var library = new ToneLibrary(_dir);
        var count = library.All.Count;
        Assert.False(library.Delete("Clean")); // built in
        library.Set(new Tone("Clean", new RiffRind.Audio.Engine.ChainSpec()));
        Assert.Equal(count, library.All.Count);
        Assert.Empty(library.Find("clean")!.Chain.Blocks);
        Assert.True(library.Delete("Clean"));
        Assert.NotEmpty(library.Find("Clean")!.Chain.Blocks);
    }

    [Fact]
    public void A_cloned_chain_can_be_edited_without_touching_the_original()
    {
        var original = ToneLibrary.Factory[0].Chain;
        var before = original.ToJson();
        var copy = ToneService.Clone(original);
        copy.Blocks[0].Params["threshold"] = -1;
        copy.Blocks.RemoveAt(1);
        Assert.Equal(before, original.ToJson());
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }
}
