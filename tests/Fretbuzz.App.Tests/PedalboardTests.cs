using Fretbuzz.Dsp.Effects;
using Fretbuzz.Engine;

namespace Fretbuzz.App.Tests;

public sealed class PedalboardTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "fretbuzz-tests-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Chains_round_trip_in_settings_per_input()
    {
        var chain = new ChainSpec { Blocks = [new BlockSpec { Id = "od1", Type = "overdrive", Enabled = false, Params = { ["drive"] = 30 } }] };
        var s = new Settings { Inputs = [new("cable", 0, 0, chain), new("mic")] };
        var path = Path.Combine(_dir, "settings.json");
        s.Save(path);
        var loaded = Settings.Load(path);
        Assert.Equal(s, loaded);
        Assert.Equal(30, loaded.Inputs[0].Effects.Blocks[0].Params["drive"]);
        Assert.False(loaded.Inputs[0].Effects.Blocks[0].Enabled);
        Assert.Empty(loaded.Inputs[1].Effects.Blocks);
    }

    [Fact]
    public void Hand_edited_nulls_in_a_chain_are_repaired()
    {
        var path = Path.Combine(_dir, "settings.json");
        Directory.CreateDirectory(_dir);
        File.WriteAllText(path, """{"Inputs":[{"Device":"x","Chain":{"Blocks":[null,{"Type":"delay","Id":null,"Params":null},{"Type":null}]}}]}""");
        var block = Assert.Single(Settings.Load(path).Inputs[0].Effects.Blocks);
        Assert.Equal("delay", block.Type);
        Assert.Equal("", block.Id);
        Assert.Empty(block.Params);
    }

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

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }
}
