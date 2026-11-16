using System.Text.Json;
using System.Text.Json.Nodes;

namespace Fretbuzz.Audio.Hosting;

/// <summary>
/// The JSON side of the native plugin API (fb_native_request): the control operations that aren't per-frame.
/// Each request is <c>{"op": ..., ...}</c>; each answer an object, with <c>"error"</c> when something failed.
/// Main thread only.
/// </summary>
public static class NativeRequests
{
    public static string Handle(string json)
    {
        JsonObject answer;
        try
        {
            var request = JsonNode.Parse(json) as JsonObject ?? throw new JsonException("not an object");
            NativePlugins.BindMainThread();
            answer = (string?)request["op"] switch
            {
                "scan" => Scan((string?)request["path"] ?? ""),
                "create" => Create(request),
                "destroy" => Destroy(request),
                "info" => Info(Instance(request, out var id), id),
                "activate" => Activate(request),
                "state.get" => GetState(request),
                "state.set" => SetState(request),
                "gui.open" => Error(Instance(request, out _).OpenGui()),
                "gui.close" => Do(() => Instance(request, out _).CloseGui()),
                "status" => Status(),
                var op => throw new JsonException($"unknown op \"{op}\""),
            };
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException or KeyNotFoundException
                                       or FormatException or IOException or DllNotFoundException or EntryPointNotFoundException
                                       or BadImageFormatException or UnauthorizedAccessException)
        {
            answer = new JsonObject { ["error"] = e.Message };
        }
        return answer.ToJsonString();
    }

    private static NativePlugin Instance(JsonObject request, out int id)
    {
        id = (int?)request["instance"] ?? -1;
        return NativePlugins.Get(id) ?? throw new KeyNotFoundException($"no native plugin instance {id}");
    }

    private static JsonObject Error(string? error) => error is null ? [] : new JsonObject { ["error"] = error };

    private static JsonObject Do(Action action)
    {
        action();
        return [];
    }

    /// <summary>The plugins in a .clap file or .vst3 bundle.</summary>
    public static List<NativePluginDescription> Describe(string path)
    {
        if (path.EndsWith(".clap", StringComparison.OrdinalIgnoreCase)) return ClapModule.Load(path).Describe(path);
        if (path.EndsWith(".vst3", StringComparison.OrdinalIgnoreCase)) return Vst3Hosting.Describe(path);
        throw new ArgumentException($"{Path.GetFileName(path)} is neither a .clap nor a .vst3");
    }

    private static JsonObject Scan(string path)
    {
        var list = new JsonArray();
        foreach (var d in Describe(path))
            list.Add((JsonNode)new JsonObject
            {
                ["format"] = d.Format == PluginFormat.Clap ? "clap" : "vst3",
                ["path"] = d.Path,
                ["id"] = d.Id,
                ["name"] = d.Name,
                ["vendor"] = d.Vendor,
                ["version"] = d.Version,
                ["features"] = new JsonArray([.. d.Features.Select(f => (JsonNode)f)]),
                ["effect"] = d.IsEffect,
            });
        return new JsonObject { ["plugins"] = list };
    }

    private static JsonObject Create(JsonObject request)
    {
        var format = (string?)request["format"] switch
        {
            "clap" => PluginFormat.Clap,
            "vst3" => PluginFormat.Vst3,
            var f => throw new ArgumentException($"unknown format \"{f}\""),
        };
        var id = NativePlugins.Create(format, (string?)request["path"] ?? "", (string?)request["id"] ?? "", out var error);
        if (id < 0) return Error(error ?? "the plugin couldn't be created");
        var plugin = NativePlugins.Get(id)!;
        if ((double?)request["rate"] is { } rate && rate > 0 && plugin.Activate(rate) is { } activateError)
            return Info(plugin, id).Also(o => o["error"] = activateError);
        return Info(plugin, id);
    }

    private static JsonObject Destroy(JsonObject request)
    {
        NativePlugins.Destroy((int?)request["instance"] ?? -1);
        return [];
    }

    private static JsonObject Info(NativePlugin p, int id)
    {
        var ps = new JsonArray();
        for (var i = 0; i < p.Params.Length; i++)
        {
            var q = p.Params[i];
            ps.Add((JsonNode)new JsonObject
            {
                ["id"] = q.Id, ["name"] = q.Name, ["module"] = q.Module, ["min"] = q.Min, ["max"] = q.Max, ["default"] = q.Default,
                ["stepped"] = q.Stepped, ["steps"] = q.Steps, ["unit"] = q.Unit, ["hidden"] = q.Hidden, ["readOnly"] = q.ReadOnly, ["bypass"] = q.Bypass,
            });
        }
        return new JsonObject
        {
            ["instance"] = id,
            ["format"] = p.Format == PluginFormat.Clap ? "clap" : "vst3",
            ["path"] = p.Path, ["id"] = p.PluginId, ["name"] = p.Name, ["vendor"] = p.Vendor,
            ["inChannels"] = p.InChannels, ["outChannels"] = p.OutChannels,
            ["latency"] = p.Latency, ["active"] = p.Active, ["rate"] = p.SampleRate,
            ["hasGui"] = p.HasGui, ["guiOpen"] = p.GuiOpen,
            ["fault"] = p.Fault, ["paramsGen"] = p.ParamsGen, ["stateGen"] = p.StateGen,
            ["params"] = ps,
        };
    }

    private static JsonObject Activate(JsonObject request)
    {
        var p = Instance(request, out _);
        var rate = (double?)request["rate"] ?? 0;
        if (rate <= 0) { p.Deactivate(); return []; }
        return Error(p.Activate(rate));
    }

    private static JsonObject GetState(JsonObject request)
    {
        var state = Instance(request, out _).SaveState(out var error);
        return state is null ? Error(error) : new JsonObject { ["state"] = Convert.ToBase64String(state) };
    }

    private static JsonObject SetState(JsonObject request) =>
        Error(Instance(request, out _).LoadState(Convert.FromBase64String((string?)request["state"] ?? "")));

    private static JsonObject Status()
    {
        var list = new JsonArray();
        foreach (var (id, p) in NativePlugins.All())
            list.Add((JsonNode)new JsonObject
            {
                ["instance"] = id, ["latency"] = p.Latency, ["active"] = p.Active, ["guiOpen"] = p.GuiOpen, ["fault"] = p.Fault,
                ["paramsGen"] = p.ParamsGen, ["stateGen"] = p.StateGen,
            });
        var log = new JsonArray([.. NativeLog.Take().Select(l => (JsonNode)l)]);
        return new JsonObject { ["instances"] = list, ["log"] = log };
    }

    private static JsonObject Also(this JsonObject o, Action<JsonObject> action)
    {
        action(o);
        return o;
    }
}
