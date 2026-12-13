using RiffRind.Audio.Engine;
using RiffRind.Audio.Engine.Core;
using RiffRind.Audio.Engine.InProcess;
using RiffRind.Plugins.Native;

namespace RiffRind.Audio.PluginFormats.Tests;

/// <summary>The app side: the plugin catalog (scan, cache) and NativeHost (instances, state saving).</summary>
public sealed class AppNativeTests : IDisposable
{
    private static readonly string Built = Path.Combine(AppContext.BaseDirectory, "plugins");
    private readonly string _dir = Directory.CreateTempSubdirectory("riffrind-native").FullName;
    private readonly string _plugins, _cache;
    private int _scans;

    public AppNativeTests()
    {
        NativePlugins.RebindMainThreadForTests();
        _plugins = Directory.CreateDirectory(Path.Combine(_dir, "plugins", "sub")).FullName;
        _cache = Path.Combine(_dir, "native-plugins.json");
        File.Copy(Path.Combine(Built, "test-gain.clap"), Path.Combine(_plugins, "test-gain.clap"));
        CopyDir(Path.Combine(Built, "test-gain.vst3"), Path.Combine(_dir, "plugins", "test-gain.vst3"));
        EngineCore.WarmupNs = 0;
        EngineCore.OnStart(1);
        EngineCore.SetChain(0, new ChainSpec());
    }

    private static void CopyDir(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.EnumerateFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
        foreach (var d in Directory.EnumerateDirectories(from)) CopyDir(d, Path.Combine(to, Path.GetFileName(d)));
    }

    /// <summary>Scans in this process (the real app uses a child process).</summary>
    private string ScanHere(string path)
    {
        _scans++;
        return System.Text.Encoding.UTF8.GetString(EngineApi.NativeRequest(NativePluginRequest.Scan(path).ToUtf8()));
    }

    private NativePluginCatalog Catalog(Func<string, string>? scan = null)
    {
        var c = new NativePluginCatalog(_cache, scan ?? ScanHere, () => [Path.Combine(_dir, "plugins")]);
        c.Rescan();
        c.Wait();
        return c;
    }

    [TestPluginFact]
    public void Catalog_finds_both_formats_and_reuses_its_cache()
    {
        var catalog = Catalog();
        Assert.Equal(["Test Gain", "Test Gain 3", "Test Synth", "Test Synth 3"], catalog.Plugins.Select(p => p.Name));
        Assert.Equal(2, catalog.Plugins.Count(p => p.IsEffect));
        Assert.Equal("clap:org.riffrind.test-gain", catalog.Plugins[0].Key);
        Assert.Equal(2, _scans);
        Assert.True(File.Exists(_cache));

        var again = Catalog();
        Assert.Equal(2, _scans); // unchanged files come from the cache
        Assert.Equal(4, again.Plugins.Count);
    }

    [TestPluginFact]
    public void A_plugin_that_fails_to_scan_is_reported_not_fatal()
    {
        var catalog = Catalog(path => path.EndsWith(".vst3") ? throw new InvalidOperationException("the plugin crashed while loading (exit code 139)") : ScanHere(path));
        Assert.Equal(2, catalog.Plugins.Count);
        var (file, error) = Assert.Single(catalog.Errors);
        Assert.EndsWith("test-gain.vst3", file);
        Assert.Contains("crashed", error);
    }

    [TestPluginFact]
    public void Host_saves_state_after_edits_and_restores_it_into_new_instances()
    {
        var catalog = Catalog();
        var saved = new List<(int, string, string)>();
        using var host = new NativeHost(new InProcessEngine(), catalog, (i, b, s) => saved.Add((i, b, s)));
        host.Update(48000);
        var chain = new ChainSpec { Blocks = [new BlockSpec { Id = "n1", Type = "native", Plugin = "clap:org.riffrind.test-gain" }] };
        var errors = new List<string>();
        var engineChain = host.Prepare(0, chain, errors);
        Assert.Empty(errors);
        Assert.Null(EngineCore.SetChain(0, engineChain));
        host.Release();
        var instance = host.Find(0, "n1")!;
        Assert.Equal("Test Gain", instance.Name);
        Assert.Equal(["Gain", "Mode"], instance.Params.Select(p => p.Name));

        host.SetParam(instance, 0, 2);
        var deadline = Environment.TickCount64 + 4000;
        while (saved.Count == 0 && Environment.TickCount64 < deadline)
        {
            host.Update(48000);
            Thread.Sleep(50);
        }
        var (input, block, state) = Assert.Single(saved);
        Assert.Equal((0, "n1"), (input, block));

        // A preset with that state: a fresh instance starts from it.
        EngineCore.SetChain(0, new ChainSpec());
        var withState = new ChainSpec { Blocks = [chain.Blocks[0] with { Id = "n2", State = state }] };
        engineChain = host.Prepare(0, withState, errors);
        EngineCore.SetChain(0, engineChain);
        host.Release();
        Assert.Null(host.Find(0, "n1"));
        Assert.Equal(2, host.GetParam(host.Find(0, "n2")!, 0));
        Assert.Empty(errors);
    }

    [TestPluginFact]
    public void Missing_plugins_are_sent_without_an_instance_and_reported()
    {
        using var host = new NativeHost(new InProcessEngine(), Catalog(), (_, _, _) => { });
        var errors = new List<string>();
        var engineChain = host.Prepare(0, new ChainSpec { Blocks = [new BlockSpec { Id = "x", Type = "native", Plugin = "clap:com.example.nothing" }] }, errors);
        Assert.Null(Assert.Single(engineChain.Blocks).Wiring); // the engine keeps its place with a stand-in
        Assert.Contains("isn't installed", Assert.Single(errors));
    }

    public void Dispose()
    {
        EngineCore.SetChain(0, new ChainSpec());
        foreach (var (id, _) in NativePlugins.All().ToList()) NativePlugins.Destroy(id);
        // Best effort: loaded plugin modules stay loaded for the process, and Windows refuses to delete a loaded DLL.
        try { Directory.Delete(_dir, recursive: true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
