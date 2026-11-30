using System.Runtime.InteropServices;
using Fretbuzz.Audio.Engine.Core;

namespace Fretbuzz.Audio.Engine.Tests;

/// <summary>The engine half (HostBlock) and host half (ServeLatest) of the plugin bridge protocol.</summary>
public sealed unsafe class PluginBridgeTests
{
    private struct Gain(float gain) : IBridgeProcessor
    {
        public int Resets;
        public void Process(Span<float> left, Span<float> right)
        {
            for (var i = 0; i < left.Length; i++) { left[i] *= gain; if (!right.IsEmpty) right[i] *= gain; }
        }
        public void Reset() => Resets++;
    }

    private static HostBlock NewBlock(int id, bool stereo = false)
    {
        var block = new HostBlock(id, stereo);
        block.SnapParams();
        block.SetSampleRate(48000);
        return block;
    }

    private static float[] Run(HostBlock block, float[] input, int n)
    {
        var x = (float[])input.Clone();
        var dry = new float[n];
        var dry2 = new float[n];
        block.Run(x.AsSpan(0, n), default, dry, dry2);
        return x;
    }

    [Fact]
    public void Isolated_plays_the_workers_result_one_block_later_and_dry_when_late()
    {
        var id = PluginBridges.Create();
        Assert.True(id >= 0);
        try
        {
            var bridge = PluginBridges.Get(id);
            using var block = NewBlock(id);
            var worker = new Gain(2);
            long served = -1;
            const int n = 64;
            float[] Block(int c) => [.. Enumerable.Range(0, n).Select(i => (float)(c * 1000 + i))];

            // Cycle 0: nothing to play yet (silence); the worker then processes it.
            Assert.All(Run(block, Block(0), n), v => Assert.Equal(0, v));
            Assert.True(bridge.ServeLatest(ref served, ref worker));
            Assert.Equal(1, worker.Resets); // the block was enabled: the plugin starts clean

            // Cycles 1–9: the worker keeps up → 2 × the previous block.
            for (var c = 1; c < 10; c++)
            {
                var y = Run(block, Block(c), n);
                Assert.Equal(Block(c - 1).Select(v => 2 * v), y);
                Assert.True(bridge.ServeLatest(ref served, ref worker));
            }
            Assert.Equal(n, bridge.Header.LatencyFrames);

            // Cycle 10: the worker misses cycle 10 → cycle 11 plays cycle 10 dry, counted.
            Assert.Equal(Block(9).Select(v => 2 * v), Run(block, Block(10), n));
            Assert.Equal(Block(10), Run(block, Block(11), n));
            Assert.Equal(1, bridge.Header.Misses);
            // It then catches up with the newest block only (10 is too late, skipped).
            Assert.True(bridge.ServeLatest(ref served, ref worker));
            Assert.False(bridge.ServeLatest(ref served, ref worker));
            Assert.Equal(Block(11).Select(v => 2 * v), Run(block, Block(12), n));
            Assert.Equal(13, bridge.Header.Cycles);
        }
        finally { PluginBridges.Destroy(id); }
    }

    [Fact]
    public void A_slot_reused_while_the_worker_processes_it_is_not_published()
    {
        var id = PluginBridges.Create();
        try
        {
            var bridge = PluginBridges.Get(id);
            using var block = NewBlock(id);
            var reuse = new Reuser { Block = block };
            long served = -1;
            Run(block, new float[32], 32);
            Assert.False(bridge.ServeLatest(ref served, ref reuse)); // the engine ran Slots more cycles meanwhile
            Assert.Equal(-1, bridge.Slot(0).OutSeq);
        }
        finally { PluginBridges.Destroy(id); }
    }

    private struct Reuser : IBridgeProcessor
    {
        public HostBlock Block;
        public void Process(Span<float> left, Span<float> right)
        {
            for (var i = 0; i < PluginBridge.Slots; i++) Run(Block, new float[32], 32);
        }
        public void Reset() { }
    }

    [UnmanagedCallersOnly]
    private static int TripleInline(int bridge, float* left, float* right, int frames)
    {
        for (var i = 0; i < frames; i++) left[i] *= 3;
        return 0;
    }

    [Fact]
    public void Inline_calls_the_host_in_place_without_latency()
    {
        var id = PluginBridges.Create();
        try
        {
            PluginBridges.SetCallback((nint)(delegate* unmanaged<int, float*, float*, int, int>)&TripleInline);
            var bridge = PluginBridges.Get(id);
            bridge.Header.Mode = (int)BridgeMode.Inline;
            using var block = NewBlock(id);
            float[] x = [1, 2, 3, 4];
            Assert.Equal([3f, 6, 9, 12], Run(block, x, 4));
            Assert.Equal(0, bridge.Header.LatencyFrames);
            bridge.Header.Faulted = 1; // a failed plugin passes through
            Assert.Equal(x, Run(block, x, 4));
        }
        finally
        {
            PluginBridges.SetCallback(0);
            PluginBridges.Destroy(id);
        }
    }

    [Fact]
    public void Chains_build_plugin_blocks_and_keep_them_while_the_bridge_is_the_same()
    {
        var id = PluginBridges.Create();
        var other = PluginBridges.Create();
        try
        {
            static ChainSpec Spec(int bridge, bool stereo = false) => new()
            {
                Blocks = [new BlockSpec { Id = "p", Type = "plugin", Wiring = new BlockWiring(Bridge: bridge, Stereo: stereo), Plugin = "x/y" }],
            };
            var first = ChainBuilder.Build(Spec(id), null, 48000, out _, out var errors);
            Assert.Empty(errors);
            var host = Assert.IsType<HostBlock>(Assert.Single(first.Blocks));
            Assert.False(first.IsStereo);
            var same = ChainBuilder.Build(Spec(id), first, 48000, out var dropped, out _);
            Assert.Same(host, same.Blocks[0]);
            Assert.Empty(dropped);
            var moved = ChainBuilder.Build(Spec(other, stereo: true), same, 48000, out dropped, out _);
            Assert.NotSame(host, moved.Blocks[0]);
            Assert.True(moved.IsStereo);
            Assert.Same(host, Assert.Single(dropped));
            var missing = ChainBuilder.Build(Spec(31), null, 48000, out _, out errors); // no such bridge: the host said so; a stand-in keeps the place
            Assert.Empty(errors);
            Assert.IsType<MissingBlock>(Assert.Single(missing.Blocks)).Dispose();
            Assert.Contains("\"bridge\":" + id, Spec(id).ToJson());
            Assert.DoesNotContain("wiring", new ChainSpec { Blocks = [new BlockSpec { Id = "g", Type = "gate" }] }.ToJson());
            host.Dispose();
        }
        finally
        {
            PluginBridges.Destroy(id);
            PluginBridges.Destroy(other);
        }
    }

    [Fact]
    public void Futex_wakes_a_waiter_and_times_out()
    {
        var word = (int*)NativeMemory.AllocZeroed(sizeof(int));
        try
        {
            var start = Environment.TickCount64;
            Futex.Wait(word, 0, 50);
            Assert.InRange(Environment.TickCount64 - start, 30, 1000);
            var woke = 0L;
            var waiter = new Thread(() =>
            {
                var t = Environment.TickCount64;
                while (Volatile.Read(ref *word) == 0) Futex.Wait(word, 0, 5000);
                woke = Environment.TickCount64 - t;
            });
            waiter.Start();
            Thread.Sleep(50);
            Interlocked.Increment(ref *word);
            Futex.Wake(word);
            Assert.True(waiter.Join(2000));
            Assert.InRange(woke, 0, 1000);
        }
        finally { NativeMemory.Free(word); }
    }
}
