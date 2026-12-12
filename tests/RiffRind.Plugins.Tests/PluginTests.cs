using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using RiffRind.Audio.Engine;
using RiffRind.Audio.Engine.Core;
using RiffRind.Audio.Engine.InProcess;

namespace RiffRind.Plugins.Tests;

/// <summary>
/// End to end: plugin sources compiled here, loaded from a temporary plugin folder, run by the in-process engine's
/// audio callback (EngineCore is static: all tests are in this one class, which xunit runs sequentially).
/// </summary>
public sealed unsafe class PluginTests : IDisposable
{
    private const int N = 64;
    private readonly string _folder = Directory.CreateTempSubdirectory("riffrind-plugins").FullName;
    private readonly InProcessEngine _engine = new();
    private readonly float[] _in = new float[N], _l = new float[N], _r = new float[N];

    public PluginTests()
    {
        EngineCore.WarmupNs = 0;
        EngineCore.SetParam(ParamId.InputGainDb, 0, 0);
        EngineCore.SetParam(ParamId.OutputVolumeDb, 0, 0);
        EngineCore.SetParam(ParamId.Mute, 0, 0);
        EngineCore.OnStart(1);
        EngineCore.SetChain(0, new ChainSpec());
    }

    /// <summary>A plugin assembly "TestFx" with a gain effect (x · factor · param "gain") and helpers.</summary>
    private static string Source(float factor, string extra = "") => $$"""
        using System;
        using RiffRind.Sdk;
        public sealed class Gain : Effect
        {
            public override EffectInfo Info { get; } = new("gain", "Gain", "Test",
                [new ParamInfo("gain", "Gain", 0, 10, 1), ParamInfo.Toggle("explode", "Explode")]);
            public override void Process(Span<float> left, Span<float> right)
            {
                if (Param(1) == 1) throw new InvalidOperationException("boom");
                var g = {{factor}}f * Param(0);
                for (var i = 0; i < left.Length; i++) left[i] *= g;
                for (var i = 0; i < right.Length; i++) right[i] *= g;
            }
        }
        public sealed class Leaky : Effect
        {
            public override EffectInfo Info { get; } = new("leaky", "Leaky", "Test", []);
            public override void Process(Span<float> left, Span<float> right) { var junk = new float[16]; left[0] += junk[0]; }
        }
        {{extra}}
        """;

    private void Write(string source, string name = "TestFx", int secondsLater = 0)
    {
        var refs = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(p => MetadataReference.CreateFromFile(p))
            .Append(MetadataReference.CreateFromFile(typeof(RiffRind.Sdk.Effect).Assembly.Location));
        var compilation = CSharpCompilation.Create(name, [CSharpSyntaxTree.ParseText(source)], refs,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var path = Path.Combine(_folder, name + ".dll");
        using (var file = File.Create(path))
        {
            var result = compilation.Emit(file);
            Assert.True(result.Success, string.Join("\n", result.Diagnostics));
        }
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(secondsLater));
    }

    private float[] Cycle(float value)
    {
        Array.Fill(_in, value);
        fixed (float* i = _in, l = _l, r = _r)
        {
            var ptrs = stackalloc float*[] { i };
            EngineCore.Process(ptrs, 1, l, r, N, 48000, 0, 1_333_333, -1, false);
        }
        return (float[])_l.Clone();
    }

    /// <summary>Waits until the worker published the newest block of <paramref name="instance"/>.</summary>
    private static void Served(PluginInstance instance)
    {
        var deadline = Environment.TickCount64 + 2000;
        while (Environment.TickCount64 < deadline)
        {
            var latest = Volatile.Read(ref instance.Bridge.Header.Latest);
            if (latest >= 0 && Volatile.Read(ref instance.Bridge.Slot((int)(latest % PluginBridge.Slots)).OutSeq) == latest) return;
            Thread.Sleep(1);
        }
        Assert.Fail("the worker didn't serve the block");
    }

    private static ChainSpec Chain(string plugin, bool inline = false, float gain = 1, string id = "fx") => new()
    {
        Blocks = [new BlockSpec { Id = id, Type = "plugin", Plugin = plugin, Inline = inline ? true : null, Params = new() { ["gain"] = gain } }],
    };

    private string? Install(PluginHost host, ChainSpec chain)
    {
        var errors = new List<string>();
        var engineChain = host.Prepare(0, chain, errors);
        var error = _engine.SetChain(0, engineChain);
        host.Release();
        if (error is not null) errors.Add(error);
        return errors.Count == 0 ? null : string.Join("; ", errors);
    }

    [Fact]
    public void Library_finds_effects_and_reports_bad_ones()
    {
        Write(Source(1, """
            public sealed class Broken : Effect
            {
                public Broken() => throw new NotSupportedException("no way");
                public override EffectInfo Info => throw new NotImplementedException();
                public override void Process(Span<float> left, Span<float> right) { }
            }
            """));
        File.WriteAllText(Path.Combine(_folder, "notes.dll"), "not an assembly");
        using var library = new PluginLibrary(_folder, watch: false);
        Assert.Equal(["TestFx/gain", "TestFx/leaky"], library.Types.Select(t => t.Key).Order());
        Assert.Equal(2, library.Find("TestFx/gain")!.Info.Params.Count);
        var (file, error) = Assert.Single(library.Errors);
        Assert.EndsWith("TestFx.dll", file);
        Assert.Contains("Broken: no way", error);
    }

    [Fact]
    public void Isolated_plugin_runs_on_the_worker_one_block_late()
    {
        Write(Source(2));
        using var library = new PluginLibrary(_folder, watch: false);
        using var host = new PluginHost(_engine, library);
        Assert.Null(Install(host, Chain("TestFx/gain")));
        var instance = Assert.Single(host.Instances);
        Assert.Equal(BridgeMode.Isolated, instance.Mode);

        Assert.All(Cycle(0.1f), v => Assert.Equal(0, v)); // nothing yet
        Served(instance);
        for (var c = 1; c <= 20; c++)
        {
            var y = Cycle(0.01f * c);
            Assert.All(y, v => Assert.Equal(2 * 0.01f * (c - 1) + (c == 1 ? 0.2f : 0), v, 5)); // 2 × the previous block
            Served(instance);
        }
        Assert.Equal(0, instance.Misses);
        Assert.Equal(N, instance.LatencyFrames);
        Assert.Equal(0, instance.AllocatedBytes);
        Output($"realtime: {host.RealtimeNote ?? "yes"}, {instance.AverageMicros:F1} µs per block");
    }

    [Fact]
    public void Inline_plugin_runs_in_the_callback_with_parameters()
    {
        Write(Source(2));
        using var library = new PluginLibrary(_folder, watch: false);
        using var host = new PluginHost(_engine, library);
        Assert.Null(Install(host, Chain("TestFx/gain", inline: true, gain: 1.5f)));
        Assert.All(Cycle(0.1f), v => Assert.Equal(0.3f, v, 5));
        var instance = host.Find(0, "fx")!;
        instance.SetParam(0, 4);
        Assert.All(Cycle(0.1f), v => Assert.Equal(0.8f, v, 5));
        Assert.Equal(0, instance.LatencyFrames);
        Assert.Equal(2, instance.Blocks);
    }

    [Fact]
    public void A_throwing_plugin_is_stopped_and_passes_through_until_restarted()
    {
        Write(Source(2));
        using var library = new PluginLibrary(_folder, watch: false);
        using var host = new PluginHost(_engine, library);
        Install(host, Chain("TestFx/gain", inline: true));
        var instance = host.Find(0, "fx")!;
        instance.SetParam(1, 1);
        Cycle(0.1f);
        Assert.Contains("boom", instance.Fault);
        Assert.All(Cycle(0.1f), v => Assert.Equal(0.1f, v, 5)); // passes through
        instance.SetParam(1, 0);
        Assert.Null(host.Restart(instance));
        Assert.Null(instance.Fault);
        Assert.All(Cycle(0.1f), v => Assert.Equal(0.2f, v, 5));
    }

    [Fact]
    public void Allocations_while_processing_are_counted()
    {
        Write(Source(1));
        using var library = new PluginLibrary(_folder, watch: false);
        using var host = new PluginHost(_engine, library);
        Install(host, new ChainSpec { Blocks = [new BlockSpec { Id = "l", Type = "plugin", Plugin = "TestFx/leaky", Inline = true }] });
        Cycle(0.1f); // the effect's first block isn't counted (the runtime's one-time work)
        Cycle(0.1f);
        Cycle(0.1f);
        Assert.True(host.Find(0, "l")!.AllocatedBytes >= 2 * 16 * sizeof(float));
    }

    [Fact]
    public void Hot_reload_swaps_running_instances_and_unloads_the_old_code()
    {
        Write(Source(2));
        using var library = new PluginLibrary(_folder, watch: false);
        using var host = new PluginHost(_engine, library);
        Install(host, Chain("TestFx/gain", inline: true, gain: 1.5f));
        Assert.All(Cycle(0.1f), v => Assert.Equal(0.3f, v, 5));

        Write(Source(5), secondsLater: 2);
        Assert.Equal(["TestFx"], library.Rescan());
        Assert.All(Cycle(0.1f), v => Assert.Equal(0.75f, v, 5)); // new code, same parameter value
        host.Update(0);                                          // disposes the old object
        Assert.Equal(1, Unloaded(library));

        // Reloading without the effect: the block passes through and the old code still unloads.
        Write("using System; using RiffRind.Sdk; public sealed class Other : Effect { public override EffectInfo Info { get; } = new(\"other\", \"Other\", \"T\", []); public override void Process(Span<float> l, Span<float> r) { } }", secondsLater: 4);
        library.Rescan();
        Assert.Contains("TestFx/gain", Assert.Single(host.ReloadErrors));
        Assert.All(Cycle(0.1f), v => Assert.Equal(0.1f, v, 5));
        host.Update(0);
        Assert.Equal(1, Unloaded(library));
    }

    [Fact]
    public void The_watcher_picks_up_a_copied_then_renamed_build()
    {
        Write(Source(2));
        using var library = new PluginLibrary(_folder, watch: true);
        var reloads = 0;
        library.Reloaded += _ => reloads++;
        // What install-plugin.sh does: write a temporary file, rename it over the plugin.
        var path = Path.Combine(_folder, "TestFx.dll");
        File.Copy(path, path + ".tmp");
        File.SetLastWriteTimeUtc(path + ".tmp", DateTime.UtcNow.AddSeconds(5));
        File.Move(path + ".tmp", path, overwrite: true);
        var deadline = Environment.TickCount64 + 3000;
        while (reloads == 0 && Environment.TickCount64 < deadline)
        {
            Thread.Sleep(50);
            library.Update();
        }
        Assert.Equal(1, reloads);
    }

    /// <summary>Collects until the pending unloads finish; returns how many finished.</summary>
    private static int Unloaded(PluginLibrary library)
    {
        var before = library.PendingUnloads;
        for (var i = 0; i < 20 && library.PendingUnloads > 0; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.Equal(0, library.PendingUnloads);
        return before;
    }

    [Fact]
    public void Removing_the_block_frees_its_bridge_and_missing_plugins_are_reported()
    {
        Write(Source(2));
        using var library = new PluginLibrary(_folder, watch: false);
        using var host = new PluginHost(_engine, library);
        Install(host, Chain("TestFx/gain"));
        var id = Assert.Single(host.Instances).BridgeId;
        Assert.False(_engine.GetBridge(id).IsNull);
        Assert.Null(Install(host, new ChainSpec()));
        Assert.Empty(host.Instances);
        Assert.True(_engine.GetBridge(id).IsNull);
        Assert.Contains("isn't installed", Install(host, Chain("Nope/nothing")));
        Assert.IsType<MissingBlock>(Assert.Single(EngineCore.ChainOf(0).Blocks)); // its place is kept, silently
    }

    [Fact]
    public void Sample_plugins_modulate_and_pan_without_allocating()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "RiffRind.slnx"))) root = Path.GetDirectoryName(root)!;
        var build = Path.Combine(root, "samples", "RiffRind.SamplePlugins", "bin");
        var dll = Directory.EnumerateFiles(build, "RiffRind.SamplePlugins.dll", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).First();
        var target = Directory.CreateDirectory(Path.Combine(_folder, "RiffRind.SamplePlugins")).FullName;
        File.Copy(dll, Path.Combine(target, "RiffRind.SamplePlugins.dll"));

        using var library = new PluginLibrary(_folder, watch: false);
        Assert.Empty(library.Errors);
        using var host = new PluginHost(_engine, library);
        Assert.Null(Install(host, new ChainSpec
        {
            Blocks =
            [
                new BlockSpec { Id = "trem", Type = "plugin", Plugin = "RiffRind.SamplePlugins/tremolo", Inline = true, Params = new() { ["rate"] = 10, ["depth"] = 100 } },
                new BlockSpec { Id = "pan", Type = "plugin", Plugin = "RiffRind.SamplePlugins/autopan", Inline = true, Params = new() { ["rate"] = 2, ["width"] = 100 } },
            ],
        }));
        float minL = 1, maxL = 0, maxDiff = 0;
        for (var c = 0; c < 750; c++) // 1 s
        {
            var l = Cycle(0.5f);
            for (var i = 0; i < N; i++)
            {
                minL = Math.Min(minL, Math.Abs(l[i]));
                maxL = Math.Max(maxL, Math.Abs(l[i]));
                maxDiff = Math.Max(maxDiff, Math.Abs(l[i] - _r[i]));
            }
        }
        Assert.True(minL < 0.05f && maxL > 0.4f, $"left between {minL} and {maxL}"); // tremolo and pan both reach the extremes
        Assert.True(maxDiff > 0.3f, "auto-pan made left and right differ");
        Assert.All(host.Instances, i => Assert.Null(i.Fault));
        Assert.All(host.Instances, i => Assert.Equal(0, i.AllocatedBytes));
    }

    private static void Output(string line) => Console.WriteLine(line);

    public void Dispose()
    {
        EngineCore.SetChain(0, new ChainSpec());
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { }
    }
}
