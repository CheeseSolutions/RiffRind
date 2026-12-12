using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using RiffRind.Audio.Engine;
using RiffRind.Audio.Engine.Core;

namespace RiffRind.Audio.PluginFormats.Tests;

/// <summary>
/// The CLAP host against tests/plugins/clap_test.c, through the engine's JSON API and its audio callback.
/// EngineCore and the plugin registry are static: tests in this project run one at a time.
/// </summary>
public sealed unsafe class ClapHostTests : IDisposable
{
    private const int N = 64;
    private static readonly string PluginPath = Path.Combine(AppContext.BaseDirectory, "plugins", "test-gain.clap");
    private readonly float[] _in = new float[N], _l = new float[N], _r = new float[N];
    private readonly List<int> _created = [];

    public ClapHostTests()
    {
        NativePlugins.RebindMainThreadForTests();
        EngineCore.WarmupNs = 0;
        EngineCore.SetParam(ParamId.InputGainDb, 0, 0);
        EngineCore.SetParam(ParamId.OutputVolumeDb, 0, 0);
        EngineCore.SetParam(ParamId.Mute, 0, 0);
        EngineCore.OnStart(1);
        EngineCore.SetChain(0, new ChainSpec());
    }

    private static JsonObject Request(object request)
    {
        var json = request is string s ? s : System.Text.Json.JsonSerializer.Serialize(request, request.GetType(), new System.Text.Json.JsonSerializerOptions());
        return (JsonObject)JsonNode.Parse(EngineApi.NativeRequest(System.Text.Encoding.UTF8.GetBytes(json)))!;
    }

    /// <summary>The instance's details (the "info" object of an info answer).</summary>
    private static JsonObject Info(int id) => Request(new { op = "info", instance = id })["info"]!.AsObject();

    private int Create(double rate = 48000)
    {
        var answer = Request($$"""{"op":"create","format":"clap","path":{{JsonValue.Create(PluginPath).ToJsonString()}},"id":"org.riffrind.test-gain","rate":{{rate}}}""");
        Assert.Null((string?)answer["error"]);
        var id = (int)answer["info"]!["instance"]!;
        _created.Add(id);
        return id;
    }

    private static void Install(params int[] instances) => Assert.Null(EngineCore.SetChain(0, new ChainSpec
    {
        Blocks = [.. instances.Select((id, k) => new BlockSpec { Id = $"n{k}", Type = "native", Wiring = new BlockWiring(Instance: id) })],
    }));

    private bool Cycle(float value)
    {
        Array.Fill(_in, value);
        fixed (float* i = _in, l = _l, r = _r)
        {
            var ptrs = stackalloc float*[] { i };
            EngineCore.Process(ptrs, 1, l, r, N, 48000, 0, 1_333_333, -1, false);
        }
        return true;
    }

    // The test plugin's own view (exports outside CLAP).
    private static int PluginInfo(int instance, int what)
    {
        var lib = NativeLibrary.Load(PluginPath);
        var info = (delegate* unmanaged<nint, int, int>)NativeLibrary.GetExport(lib, "test_info");
        return info(((ClapPlugin)NativePlugins.Get(instance)!).RawPlugin, what);
    }

    private static void Poke(int instance, int what)
    {
        var lib = NativeLibrary.Load(PluginPath);
        var poke = (delegate* unmanaged<nint, int, void>)NativeLibrary.GetExport(lib, "test_poke");
        poke(((ClapPlugin)NativePlugins.Get(instance)!).RawPlugin, what);
    }

    [TestPluginFact]
    public void Scan_lists_the_plugins_and_tells_effects_apart()
    {
        var answer = Request($$"""{"op":"scan","path":{{JsonValue.Create(PluginPath).ToJsonString()}}}""");
        var plugins = answer["plugins"]!.AsArray();
        Assert.Equal(2, plugins.Count);
        Assert.Equal("Test Gain", (string?)plugins[0]!["name"]);
        Assert.True((bool)plugins[0]!["effect"]!);
        Assert.Equal("org.riffrind.test-synth", (string?)plugins[1]!["id"]);
        Assert.False((bool)plugins[1]!["effect"]!);
    }

    [TestPluginFact]
    public void Create_reports_parameters_ports_and_latency()
    {
        var id = Create();
        var info = Info(id);
        Assert.Equal("Test Gain", (string?)info["name"]);
        Assert.Equal(2, (int)info["outChannels"]!);
        Assert.Equal(32, (int)info["latency"]!);
        Assert.True((bool)info["active"]!);
        var ps = info["params"]!.AsArray();
        Assert.Equal(["Gain", "Mode"], ps.Select(p => (string?)p!["name"]));
        Assert.Equal(4.0, (double)ps[0]!["max"]!);
        Assert.True((bool)ps[1]!["stepped"]!);
        Assert.Equal("1.00x", EngineApi.NativeParamText(id, 0, 1));
        Assert.Equal("Invert R", EngineApi.NativeParamText(id, 1, 1));
    }

    [TestPluginFact]
    public void Runs_in_the_chain_with_parameters_on_the_audio_thread()
    {
        var id = Create();
        Install(id);
        Cycle(0.25f);
        Assert.All(_l, v => Assert.Equal(0.25f, v, 5));
        Assert.All(_r, v => Assert.Equal(0.25f, v, 5)); // the stereo plugin made the signal stereo

        EngineApi.SetNativeParam(id, 0, 2);
        EngineApi.SetNativeParam(id, 1, 1);
        Cycle(0.25f);
        Assert.All(_l, v => Assert.Equal(0.5f, v, 5));
        Assert.All(_r, v => Assert.Equal(-0.5f, v, 5));
        Assert.Equal(2, EngineApi.NativeParam(id, 0));
        Assert.Equal(0, PluginInfo(id, 0)); // no call on the wrong thread
        Assert.Equal(1, PluginInfo(id, 4)); // processing
    }

    [TestPluginFact]
    public void Picks_up_parameter_changes_the_plugin_makes_itself()
    {
        var id = Create();
        Install(id);
        Cycle(0.1f);
        Poke(id, 1); // as if its editor moved the gain to 3
        var before = (int)Info(id)["stateGen"]!;
        Cycle(0.1f);
        Assert.Equal(3, EngineApi.NativeParam(id, 0));
        Assert.True((int)Info(id)["stateGen"]! > before);
        Assert.All(_l, v => Assert.Equal(0.3f, v, 5));
    }

    [TestPluginFact]
    public void Flushes_parameters_on_the_main_thread_while_audio_isnt_running()
    {
        var id = Create();
        EngineApi.SetNativeParam(id, 0, 0.5);
        Thread.Sleep(120);
        EngineApi.NativeIdle();
        var state = Request(new { op = "state.get", instance = id });
        Assert.StartsWith("0.5 0", System.Text.Encoding.UTF8.GetString(Convert.FromBase64String((string)state["state"]!)));
        Assert.Equal(0, PluginInfo(id, 0));
    }

    [TestPluginFact]
    public void State_round_trips_into_a_new_instance()
    {
        var a = Create();
        Install(a);
        EngineApi.SetNativeParam(a, 0, 2.5);
        EngineApi.SetNativeParam(a, 1, 1);
        Cycle(0.1f);
        var state = (string)Request(new { op = "state.get", instance = a })["state"]!;

        var b = Create();
        Assert.Null((string?)Request(new { op = "state.set", instance = b, state })["error"]);
        Assert.Equal(2.5, EngineApi.NativeParam(b, 0));
        Assert.Equal(1, EngineApi.NativeParam(b, 1));
        Install(b);
        Cycle(0.1f);
        Assert.All(_l, v => Assert.Equal(0.25f, v, 5));
        Assert.All(_r, v => Assert.Equal(-0.25f, v, 5));
    }

    [TestPluginFact]
    public void Main_loop_runs_timers_callbacks_and_latency_changes()
    {
        var id = Create();
        Poke(id, 0); // request_callback
        Poke(id, 2); // latency 32 → 64
        var deadline = Environment.TickCount64 + 1000;
        while (PluginInfo(id, 1) < 3 && Environment.TickCount64 < deadline)
        {
            EngineApi.NativeIdle();
            Thread.Sleep(5);
        }
        Assert.True(PluginInfo(id, 1) >= 3, "the 10 ms timer fired");
        Assert.Equal(1, PluginInfo(id, 2)); // on_main_thread, once
        Assert.Equal(64, (int)Info(id)["latency"]!);
        Assert.Equal(0, PluginInfo(id, 0));
    }

    [TestPluginFact]
    public void Rate_changes_reactivate_and_destroying_a_running_instance_is_safe()
    {
        var id = Create();
        Install(id);
        EngineApi.SetNativeParam(id, 0, 2);
        Cycle(0.1f);
        Assert.Null((string?)Request(new { op = "activate", instance = id, rate = 44100 })["error"]);
        Assert.Equal(44100, (double)Info(id)["rate"]!);
        Cycle(0.1f);
        Assert.All(_l, v => Assert.Equal(0.2f, v, 5));
        Assert.Equal(1, PluginInfo(id, 4));

        Request(new { op = "destroy", instance = id }); // still in the chain: it must pass through, not crash
        _created.Remove(id);
        Cycle(0.1f);
        Assert.All(_l, v => Assert.Equal(0.1f, v, 5));
    }

    [TestPluginFact]
    public void Bad_requests_answer_with_an_error()
    {
        Assert.Contains("no plugin", (string?)Request($$"""{"op":"create","format":"clap","path":{{JsonValue.Create(PluginPath).ToJsonString()}},"id":"nope"}""")["error"]);
        Assert.NotNull((string?)Request("""{"op":"create","format":"clap","path":"/nonexistent.clap","id":"x"}""")["error"]);
        Assert.Contains("no native plugin instance", (string?)Request(new { op = "info", instance = 31 })["error"]);
        Assert.Contains("unknown op", (string?)Request(new { op = "dance" })["error"]);
    }

    public void Dispose()
    {
        EngineCore.SetChain(0, new ChainSpec());
        foreach (var id in _created) NativePlugins.Destroy(id);
    }
}
