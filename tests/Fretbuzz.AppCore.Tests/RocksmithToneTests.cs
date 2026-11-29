using Fretbuzz.Dsp.Effects;
using Fretbuzz.Formats.Rocksmith;

namespace Fretbuzz.AppCore.Tests;

/// <summary>The tones a Rocksmith chart describes come out as chains the effect catalog can build.</summary>
public class RocksmithToneTests
{
    private static (string, string, Dictionary<string, float>) Gear(string slot, string key, params (string Knob, float Value)[] knobs) =>
        (slot, key, knobs.ToDictionary(k => k.Knob, k => k.Value));

    [Fact]
    public void The_translation_knows_the_order_of_the_amp_voices_and_cabinets()
    {
        // RocksmithTones (which doesn't see the effects) picks voices and cabinets by their place in these lists.
        Assert.Equal(["Clean", "Tweed", "Chime", "Crunch", "Lead", "High gain", "Bass"], EffectCatalog.Find("ampsim")!.Params.Single(p => p.Id == "voice").Choices!);
        Assert.Equal(["1x12 open", "2x12 open", "4x12 vintage", "4x12 modern", "1x15 bass", "8x10 bass"], EffectCatalog.Find("cabsim")!.Params.Single(p => p.Id == "type").Choices!);
        Assert.Equal(["Clean", "Treble", "Mid"], EffectCatalog.Find("boost")!.Params.Single(p => p.Id == "voice").Choices!);
    }

    [Fact]
    public void Black_hole_suns_rotary_tone_translates_in_signal_order()
    {
        // The song's "SoundBlack_rotomod" as its manifest lists it.
        var tone = RocksmithTones.Map("rotomod",
        [
            Gear("Amp", "Amp_CA85", ("Gain", 30), ("Bass", 50), ("Mid", 50), ("Treble", 60)),
            Gear("PrePedal1", "Pedal_EQ5", ("63", 0), ("250", 2), ("750", 0), ("2200", 3), ("5700", 0)),
            Gear("PostPedal1", "Pedal_BakedRotatoe", ("Rate", 100), ("Depth", 62), ("Mix", 48), ("Balance", 70)),
            Gear("Cabinet", "Cab_CA412C_Ribbon_Cone"),
            Gear("Rack1", "Rack_StudioPlate", ("Time", 40), ("Mix", 20), ("Tone", 50), ("Depth", 50)),
        ]);
        Assert.Equal(["graphiceq", "ampsim", "rotary", "cabsim", "reverb"], tone.Blocks.Select(b => b.Type));
        Assert.Equal(0f, tone.Blocks[1].Params["voice"]); // a clean amp
        AssertBuildable(tone.Blocks);
    }

    [Theory]
    [InlineData("PrePedal1", "Pedal_Compression", "compressor")]
    [InlineData("PrePedal1", "Pedal_USWah", "wah")]
    [InlineData("PrePedal1", "Pedal_GermaniumDrive", "overdrive")]
    [InlineData("PrePedal1", "Pedal_OctaveUp", "pitch")]
    [InlineData("PrePedal1", "Pedal_AcousticEmulator", "acoustic")]
    [InlineData("PrePedal1", "Pedal_LoFiFilter", "lofi")]
    [InlineData("PostPedal1", "Pedal_SpringReverb", "spring")]
    [InlineData("Rack1", "Rack_TapeEcho", "tape")]
    [InlineData("Rack1", "Rack_StudioDelay", "delay")]
    [InlineData("Rack1", "Rack_StudioChorus", "chorus")]
    [InlineData("Amp", "Amp_MarshallJCM800", "ampsim")]
    [InlineData("Amp", "Bass_Amp_HT300B", "ampsim")]
    [InlineData("Cabinet", "Cab_Marshall1960a_57_Edge", "cabsim")]
    public void Common_gear_maps_to_an_effect_of_its_kind(string slot, string key, string type)
    {
        // Knobs at both ends of what the songs use: every parameter stays inside the effect's range.
        foreach (var value in new[] { 0f, 50f, 100f })
        {
            var knobs = new[] { "Gain", "Mix", "Rate", "Depth", "Time", "Tone", "Bass", "Mid", "Treble", "Feedback", "Comp", "Pedal" }
                .Select(k => (k, value)).ToArray();
            var tone = RocksmithTones.Map("t", [Gear(slot, key, knobs)]);
            var block = Assert.Single(tone.Blocks);
            Assert.Equal(type, block.Type);
            Assert.Equal(key, block.Source);
            AssertBuildable(tone.Blocks);
        }
    }

    [Fact]
    public void Unknown_gear_is_left_out()
    {
        Assert.Empty(RocksmithTones.Map("t", [Gear("PrePedal1", "Pedal_NotMadeYet", ("Mix", 50))]).Blocks);
    }

    private static void AssertBuildable(IEnumerable<Fretbuzz.Songs.SongToneBlock> blocks)
    {
        foreach (var block in blocks)
        {
            var info = EffectCatalog.Find(block.Type);
            Assert.True(info is not null, $"no effect \"{block.Type}\" (from {block.Source})");
            foreach (var (id, value) in block.Params)
            {
                var index = info!.IndexOf(id);
                Assert.True(index >= 0, $"{block.Type} has no parameter \"{id}\" (from {block.Source})");
                var p = info.Params[index];
                Assert.True(value >= p.Min && value <= p.Max, $"{block.Type}.{id} = {value} outside {p.Min}..{p.Max} (from {block.Source})");
            }
        }
    }
}
