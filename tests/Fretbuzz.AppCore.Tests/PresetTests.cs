using Fretbuzz.Dsp.Effects;

namespace Fretbuzz.AppCore.Tests;

public sealed class PresetTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "fretbuzz-tests-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Factory_presets_use_known_effects_params_and_in_range_values()
    {
        foreach (var preset in PresetStore.Factory)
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

    [Fact]
    public void User_presets_save_load_and_delete()
    {
        var store = new PresetStore(_dir);
        Assert.Null(store.Refresh());
        store.Save(new Preset("My/Tone", PresetStore.Factory[1].Chain));
        var preset = Assert.Single(store.User);
        Assert.Equal("My_Tone", preset.Name);
        Assert.Equal(PresetStore.Factory[1].Chain.ToJson(), preset.Chain.ToJson());
        File.WriteAllText(Path.Combine(_dir, "broken.json"), "{");
        Assert.NotNull(store.Refresh());
        Assert.Single(store.User);
        store.Delete("My_Tone");
        Assert.Empty(store.User);
    }

    [Fact]
    public void A_cloned_chain_can_be_edited_without_touching_the_original()
    {
        var original = PresetStore.Factory[0].Chain;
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
