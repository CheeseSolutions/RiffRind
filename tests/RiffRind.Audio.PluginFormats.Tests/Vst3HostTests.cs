using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using RiffRind.Audio.Engine;
using RiffRind.Audio.Engine.Core;

namespace RiffRind.Audio.PluginFormats.Tests;

/// <summary>The VST3 host against tests/plugins/vst3_test.c (component, processor and controller in one object).</summary>
public sealed unsafe class Vst3HostTests : IDisposable
{
    private const int N = 64;
    private const string GainCid = "4652455442555A5A544553544741494E";
    private static readonly string Bundle = Path.Combine(AppContext.BaseDirectory, "plugins", "test-gain.vst3");
    private static readonly string Binary = OperatingSystem.IsWindows()
        ? Path.Combine(Bundle, "Contents", "x86_64-win", "test-gain.vst3")
        : Path.Combine(Bundle, "Contents", "x86_64-linux", "test-gain.so");
    private readonly float[] _in = new float[N], _l = new float[N], _r = new float[N];
    private readonly List<int> _created = [];

    public Vst3HostTests()
    {
        NativePlugins.RebindMainThreadForTests();
        EngineCore.WarmupNs = 0;
        EngineCore.SetParam(ParamId.InputGainDb, 0, 0);
        EngineCore.SetParam(ParamId.OutputVolumeDb, 0, 0);
        EngineCore.SetParam(ParamId.Mute, 0, 0);
        EngineCore.OnStart(1);
        EngineCore.SetChain(0, new ChainSpec());
    }

    private static JsonObject Request(string json) => (JsonObject)JsonNode.Parse(EngineApi.NativeRequest(System.Text.Encoding.UTF8.GetBytes(json)))!;
    private static string Str(string s) => JsonValue.Create(s).ToJsonString();

    private int Create(double rate = 48000)
    {
        var answer = Request($$"""{"op":"create","format":"vst3","path":{{Str(Bundle)}},"id":"{{GainCid}}","rate":{{rate}}}""");
        Assert.Null((string?)answer["error"]);
        var id = (int)answer["info"]!["instance"]!;
        _created.Add(id);
        return id;
    }

    private static JsonObject Info(int id) => Request($$"""{"op":"info","instance":{{id}}}""")["info"]!.AsObject();

    private static void Install(int id) => Assert.Null(EngineCore.SetChain(0, new ChainSpec
    {
        Blocks = [new BlockSpec { Id = "v", Type = "native", Wiring = new BlockWiring(Instance: id) }],
    }));

    private void Cycle(float value)
    {
        Array.Fill(_in, value);
        fixed (float* i = _in, l = _l, r = _r)
        {
            var ptrs = stackalloc float*[] { i };
            EngineCore.Process(ptrs, 1, l, r, N, 48000, 0, 1_333_333, -1, false);
        }
    }

    private static double PluginInfo(int id, int what)
    {
        var f = (delegate* unmanaged<nint, int, double>)NativeLibrary.GetExport(NativeLibrary.Load(Binary), "vst3_test_info");
        return f(((Vst3Plugin)NativePlugins.Get(id)!).RawComponent, what);
    }

    private static void Poke(int id, int what)
    {
        var f = (delegate* unmanaged<nint, int, void>)NativeLibrary.GetExport(NativeLibrary.Load(Binary), "vst3_test_poke");
        f(((Vst3Plugin)NativePlugins.Get(id)!).RawComponent, what);
    }

    [TestPluginFact]
    public void Scan_lists_audio_module_classes_with_stable_ids()
    {
        var plugins = Request($$"""{"op":"scan","path":{{Str(Bundle)}}}""")["plugins"]!.AsArray();
        Assert.Equal(2, plugins.Count);
        Assert.Equal("Test Gain 3", (string?)plugins[0]!["name"]);
        Assert.Equal(GainCid, (string?)plugins[0]!["id"]);
        Assert.Equal("vst3", (string?)plugins[0]!["format"]);
        Assert.True((bool)plugins[0]!["effect"]!);
        Assert.False((bool)plugins[1]!["effect"]!);
        Assert.Equal("RiffRind", (string?)plugins[0]!["vendor"]);
    }

    [TestPluginFact]
    public void Create_sets_up_processing_and_reports_parameters()
    {
        var id = Create();
        var info = Info(id);
        Assert.Equal("Test Gain 3", (string?)info["name"]);
        Assert.Equal(16, (int)info["latency"]!);
        Assert.Equal(2, (int)info["outChannels"]!);
        var ps = info["params"]!.AsArray();
        Assert.Equal(["Gain", "Mode"], ps.Select(p => (string?)p!["name"]));
        Assert.Equal("x", (string?)ps[0]!["unit"]);
        Assert.Equal(1, (int)ps[1]!["steps"]!);
        Assert.Equal(0.25, EngineApi.NativeParam(id, 0));
        Assert.Equal("1.00x", EngineApi.NativeParamText(id, 0, 0.25));
        Assert.Equal("Invert R", EngineApi.NativeParamText(id, 1, 1));
        Assert.Equal(1, PluginInfo(id, 0));        // active
        Assert.Equal(48000, PluginInfo(id, 4));    // setupProcessing rate
        Assert.Equal(NativePlugin.MaxFrames, PluginInfo(id, 5));
        Assert.Equal(1, PluginInfo(id, 7));        // has our component handler
    }

    [TestPluginFact]
    public void Runs_in_the_chain_with_parameter_changes()
    {
        var id = Create();
        Install(id);
        Cycle(0.25f);
        Assert.All(_l, v => Assert.Equal(0.25f, v, 5));
        EngineApi.SetNativeParam(id, 0, 0.5);  // 2x
        EngineApi.SetNativeParam(id, 1, 0.8);  // a list parameter: snaps to 1
        Assert.Equal(1, EngineApi.NativeParam(id, 1));
        Cycle(0.25f);
        Assert.All(_l, v => Assert.Equal(0.5f, v, 5));
        Assert.All(_r, v => Assert.Equal(-0.5f, v, 5));
        Assert.Equal(1, PluginInfo(id, 1)); // processing
    }

    [TestPluginFact]
    public void Editor_edits_and_output_changes_reach_the_host()
    {
        var id = Create();
        Install(id);
        Cycle(0.1f);
        Poke(id, 0); // the editor sets the gain to 0.75 (3x) through performEdit
        Assert.Equal(0.75, EngineApi.NativeParam(id, 0));
        Cycle(0.1f);
        Assert.All(_l, v => Assert.Equal(0.3f, v, 5));

        Poke(id, 2); // the processor reports 0.5 as an output parameter change
        Cycle(0.1f);
        Assert.Equal(0.5, EngineApi.NativeParam(id, 0));
    }

    [TestPluginFact]
    public void Restart_for_latency_reactivates_and_flushes_use_zero_sample_blocks()
    {
        var id = Create();
        Poke(id, 1); // latency 16 → 48 via restartComponent
        EngineApi.NativeIdle();
        Assert.Equal(48, (int)Info(id)["latency"]!);
        Assert.True((bool)Info(id)["active"]!);

        EngineApi.SetNativeParam(id, 0, 0.125); // no audio running: handed over with a zero-sample process call
        Thread.Sleep(120);
        EngineApi.NativeIdle();
        Assert.True(PluginInfo(id, 3) >= 1);
        Assert.Equal(0.125, PluginInfo(id, 6));
    }

    [TestPluginFact]
    public void State_round_trips_component_and_controller()
    {
        var a = Create();
        Install(a);
        EngineApi.SetNativeParam(a, 0, 0.625);
        EngineApi.SetNativeParam(a, 1, 1);
        Cycle(0.1f);
        var state = (string)Request($$"""{"op":"state.get","instance":{{a}}}""")["state"]!;
        Assert.StartsWith("FBV3", System.Text.Encoding.ASCII.GetString(Convert.FromBase64String(state), 0, 4));

        var b = Create();
        Assert.Null((string?)Request($$"""{"op":"state.set","instance":{{b}},"state":{{Str(state)}}}""")["error"]);
        Assert.Equal(0.625, EngineApi.NativeParam(b, 0)); // the controller got the component state
        Install(b);
        Cycle(0.1f);
        Assert.All(_l, v => Assert.Equal(0.25f, v, 5));
        Assert.All(_r, v => Assert.Equal(-0.25f, v, 5));
    }

    [TestPluginFact]
    public void Unknown_class_ids_and_destroyed_instances_are_handled()
    {
        Assert.Contains("has no plugin", (string?)Request($$"""{"op":"create","format":"vst3","path":{{Str(Bundle)}},"id":"00000000000000000000000000000000"}""")["error"]);
        Assert.NotNull((string?)Request($$"""{"op":"create","format":"vst3","path":{{Str(Bundle)}},"id":"nope"}""")["error"]);
        var id = Create();
        Install(id);
        Request($$"""{"op":"destroy","instance":{{id}}}""");
        _created.Remove(id);
        Cycle(0.1f);
        Assert.All(_l, v => Assert.Equal(0.1f, v, 5));
    }

    public void Dispose()
    {
        EngineCore.SetChain(0, new ChainSpec());
        foreach (var id in _created) NativePlugins.Destroy(id);
    }
}
