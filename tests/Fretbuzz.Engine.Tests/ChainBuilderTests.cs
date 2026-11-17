using Fretbuzz.Dsp.Effects;
using Fretbuzz.Engine.Core;

namespace Fretbuzz.Engine.Tests;

public sealed class ChainBuilderTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("fretbuzz-chain").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static Chain Build(BlockSpec block, Chain? current, out List<Effect> dropped, out List<string> errors) =>
        ChainBuilder.Build(new ChainSpec { Blocks = [block] }, current, 48000, out dropped, out errors);

    [Fact]
    public void Bad_files_report_errors_and_keep_the_block_usable()
    {
        var chain = Build(new BlockSpec { Id = "a", Type = "amp", Resource = Path.Combine(_dir, "missing.nam") }, null, out _, out var errors);
        Assert.Contains("missing.nam", Assert.Single(errors));
        var amp = Assert.IsType<Amp>(Assert.Single(chain.Blocks));
        Assert.Null(amp.ResourceKey);

        var lstm = Path.Combine(_dir, "lstm.nam");
        File.WriteAllText(lstm, """{"version":"0.5.4","architecture":"LSTM","config":{},"weights":[]}""");
        var again = Build(new BlockSpec { Id = "a", Type = "amp", Resource = lstm }, chain, out var dropped, out errors);
        Assert.Contains("LSTM", Assert.Single(errors));
        Assert.Same(amp, Assert.Single(again.Blocks)); // the instance stays
        Assert.Empty(dropped);

        var notWav = Path.Combine(_dir, "x.wav");
        File.WriteAllText(notWav, "hello");
        var cab = Build(new BlockSpec { Id = "c", Type = "cab", Resource = notWav }, null, out _, out errors);
        Assert.Contains("not a WAV", Assert.Single(errors));
        foreach (var b in chain.Blocks.Concat(cab.Blocks)) b.Dispose();
    }

    [Fact]
    public void Blocks_are_reused_by_id_and_type_and_unknown_types_are_reported()
    {
        var first = ChainBuilder.Build(new ChainSpec { Blocks = [new BlockSpec { Id = "g", Type = "gate" }, new BlockSpec { Id = "x", Type = "nope" }] },
            null, 48000, out _, out var errors);
        Assert.Contains("unknown effect type \"nope\"", Assert.Single(errors));
        var gate = Assert.Single(first.Blocks);
        Assert.Equal("g", first.IdOf(0));
        var same = Build(new BlockSpec { Id = "g", Type = "gate", Enabled = false }, first, out var dropped, out _);
        Assert.Same(gate, Assert.Single(same.Blocks));
        Assert.False(gate.Enabled);
        Assert.Empty(dropped);
        var other = Build(new BlockSpec { Id = "g", Type = "compressor" }, same, out dropped, out _);
        Assert.NotSame(gate, Assert.Single(other.Blocks));
        Assert.Same(gate, Assert.Single(dropped));
        gate.Dispose();
        other.Blocks[0].Dispose();
    }
}
