using System.Text.Json;
using System.Text.Json.Nodes;
using Fretbuzz.Dsp;
using Fretbuzz.Engine;

namespace Fretbuzz.App;

/// <summary>A parameter of a running native plugin (values plain for CLAP, normalized for VST3).</summary>
public sealed record NativeParamInfo(int Index, string Name, string Module, double Min, double Max, double Default,
    bool Stepped, int Steps, bool Hidden, bool ReadOnly, string Unit);

/// <summary>A native plugin block's engine instance.</summary>
public sealed class NativeInstance
{
    public required int Id { get; init; }
    public required string Key { get; init; }
    public required int Input { get; init; }
    public required string BlockId { get; init; }
    public string Name { get; internal set; } = "";
    public string Vendor { get; internal set; } = "";
    public NativeParamInfo[] Params { get; internal set; } = [];
    public bool HasGui { get; internal set; }
    public bool GuiOpen { get; internal set; }
    public int Latency { get; internal set; }
    public string? Fault { get; internal set; }
    internal int ParamsGen, StateGen, SavedGen;
    internal long ChangedAt;
}

/// <summary>
/// The app side of native (CLAP/VST3) plugins, which run inside the engine (ADR 0008). Turns <c>"type": "native"</c>
/// blocks into engine instances (<see cref="Prepare"/>), keeps them activated at the device's rate, runs the plugins'
/// main-thread work every frame and stores their state in the chain when it changes. UI thread only.
/// </summary>
public sealed class NativeHost : IDisposable
{
    public const string TypeId = "native";

    private readonly IEngine _engine;
    private readonly NativePluginCatalog _catalog;
    private readonly Action<int, string, string> _saveState;
    private readonly Dictionary<(int Input, string Block), NativeInstance> _instances = [];
    private readonly HashSet<(int, string)>[] _used = [.. Enumerable.Range(0, Fretbuzz.Audio.EngineAbi.MaxInputs).Select(_ => new HashSet<(int, string)>())];
    private double _rate;
    private long _lastStatus;

    /// <param name="saveState">Stores a block's new state: (input, block id, base64 state).</param>
    public NativeHost(IEngine engine, NativePluginCatalog catalog, Action<int, string, string> saveState)
    {
        _engine = engine;
        _catalog = catalog;
        _saveState = saveState;
    }

    public NativePluginCatalog Catalog => _catalog;
    public IEnumerable<NativeInstance> Instances => _instances.Values;
    public List<string> Log { get; } = [];

    public NativeInstance? Find(int input, string? blockId) => _instances.GetValueOrDefault((input, blockId ?? ""));

    private JsonObject Request(JsonObject request)
    {
        var answer = _engine.NativeRequest(request.ToJsonString());
        try { return JsonNode.Parse(answer) as JsonObject ?? new JsonObject { ["error"] = "bad answer" }; }
        catch (JsonException e) { return new JsonObject { ["error"] = e.Message }; }
    }

    /// <summary>The engine's version of a chain: native blocks get their instance; ones that can't load are left out.</summary>
    public ChainSpec Prepare(int input, ChainSpec chain, List<string> errors)
    {
        var used = _used[input];
        used.Clear();
        var result = new ChainSpec();
        foreach (var block in chain.Blocks)
        {
            if (block.Type != TypeId) { result.Blocks.Add(block); continue; }
            var key = (input, block.Id ?? "");
            if (_instances.TryGetValue(key, out var existing) && existing.Key != block.Plugin)
            {
                Destroy(existing);
                _instances.Remove(key);
                existing = null;
            }
            var instance = existing ?? Create(input, block, errors);
            if (instance is null) continue;
            _instances[key] = instance;
            used.Add(key);
            result.Blocks.Add(block with { Instance = instance.Id, State = null });
        }
        return result;
    }

    /// <summary>After the engine installed the chains: destroys instances no chain uses anymore.</summary>
    public void Release()
    {
        foreach (var (key, instance) in _instances.ToList())
            if (!_used.Any(u => u.Contains(key)))
            {
                _instances.Remove(key);
                Destroy(instance);
            }
    }

    private NativeInstance? Create(int input, BlockSpec block, List<string> errors)
    {
        var plugin = block.Plugin ?? "";
        var entry = _catalog.Find(plugin);
        var path = entry?.Path ?? block.Resource;
        var colon = plugin.IndexOf(':');
        if (path is null || colon < 0)
        {
            errors.Add($"{block.Id}: plugin \"{plugin}\" isn't installed");
            return null;
        }
        var answer = Request(new JsonObject
        {
            ["op"] = "create", ["format"] = plugin[..colon], ["path"] = path, ["id"] = plugin[(colon + 1)..], ["rate"] = _rate,
        });
        if (answer["instance"] is null)
        {
            errors.Add($"{block.Id}: {(string?)answer["error"] ?? "couldn't load the plugin"}");
            return null;
        }
        var instance = new NativeInstance { Id = (int)answer["instance"]!, Key = plugin, Input = input, BlockId = block.Id ?? "" };
        if ((string?)answer["error"] is { } activateError) errors.Add($"{block.Id}: {activateError}");
        if (block.State is { Length: > 0 } state)
        {
            var loaded = Request(new JsonObject { ["op"] = "state.set", ["instance"] = instance.Id, ["state"] = state });
            if ((string?)loaded["error"] is { } stateError) errors.Add($"{block.Id}: {stateError}");
            answer = Request(new JsonObject { ["op"] = "info", ["instance"] = instance.Id });
        }
        Apply(instance, answer);
        instance.SavedGen = instance.StateGen; // the state it was just loaded from
        return instance;
    }

    private static void Apply(NativeInstance instance, JsonObject info)
    {
        instance.Name = (string?)info["name"] ?? instance.Key;
        instance.Vendor = (string?)info["vendor"] ?? "";
        instance.HasGui = (bool?)info["hasGui"] ?? false;
        instance.GuiOpen = (bool?)info["guiOpen"] ?? false;
        instance.Latency = (int?)info["latency"] ?? 0;
        instance.Fault = (string?)info["fault"];
        instance.ParamsGen = (int?)info["paramsGen"] ?? 0;
        instance.StateGen = (int?)info["stateGen"] ?? 0;
        if (info["params"] is JsonArray ps)
            instance.Params = [.. ps.Select((p, i) => new NativeParamInfo(i, (string?)p!["name"] ?? "", (string?)p["module"] ?? "",
                (double?)p["min"] ?? 0, (double?)p["max"] ?? 1, (double?)p["default"] ?? 0, (bool?)p["stepped"] ?? false,
                (int?)p["steps"] ?? 0, (bool?)p["hidden"] ?? false, (bool?)p["readOnly"] ?? false, (string?)p["unit"] ?? ""))];
    }

    private void Destroy(NativeInstance instance) => Request(new JsonObject { ["op"] = "destroy", ["instance"] = instance.Id });

    public double GetParam(NativeInstance instance, int index) => _engine.NativeParam(instance.Id, index);
    public void SetParam(NativeInstance instance, int index, double value) => _engine.SetNativeParam(instance.Id, index, value);
    public string ParamText(NativeInstance instance, int index, double value) => _engine.NativeParamText(instance.Id, index, value);

    public string? OpenEditor(NativeInstance instance)
    {
        var error = (string?)Request(new JsonObject { ["op"] = "gui.open", ["instance"] = instance.Id })["error"];
        instance.GuiOpen = error is null;
        return error;
    }

    public void CloseEditor(NativeInstance instance)
    {
        Request(new JsonObject { ["op"] = "gui.close", ["instance"] = instance.Id });
        instance.GuiOpen = false;
    }

    /// <summary>Every UI frame: plugin main-thread work, activation at the device rate, state saving.</summary>
    public void Update(int sampleRate)
    {
        _engine.NativeIdle();
        if (sampleRate > 0 && sampleRate != _rate)
        {
            _rate = sampleRate;
            foreach (var instance in _instances.Values)
                if ((string?)Request(new JsonObject { ["op"] = "activate", ["instance"] = instance.Id, ["rate"] = _rate })["error"] is { } e)
                    instance.Fault = e;
        }
        var now = Environment.TickCount64;
        if (now - _lastStatus < 250 || _instances.Count == 0) return;
        _lastStatus = now;
        var status = Request(new JsonObject { ["op"] = "status" });
        if (status["log"] is JsonArray log)
            foreach (var line in log) if ((string?)line is { } l) { Log.Add(l); if (Log.Count > 20) Log.RemoveAt(0); }
        if (status["instances"] is not JsonArray list) return;
        foreach (var instance in _instances.Values)
        {
            var s = list.FirstOrDefault(i => (int?)i!["instance"] == instance.Id);
            if (s is null) continue;
            instance.Latency = (int?)s["latency"] ?? 0;
            instance.GuiOpen = (bool?)s["guiOpen"] ?? false;
            instance.Fault = (string?)s["fault"];
            if ((int?)s["paramsGen"] is { } pg && pg != instance.ParamsGen)
                Apply(instance, Request(new JsonObject { ["op"] = "info", ["instance"] = instance.Id }));
            var gen = (int?)s["stateGen"] ?? 0;
            if (gen != instance.StateGen) { instance.StateGen = gen; instance.ChangedAt = now; }
            // Save once the plugin has been quiet for a second (a knob being turned changes it every frame).
            if (instance.StateGen != instance.SavedGen && now - instance.ChangedAt > 1000) SaveState(instance);
        }
    }

    private void SaveState(NativeInstance instance)
    {
        instance.SavedGen = instance.StateGen;
        var answer = Request(new JsonObject { ["op"] = "state.get", ["instance"] = instance.Id });
        if ((string?)answer["state"] is { } state) _saveState(instance.Input, instance.BlockId, state);
    }

    /// <summary>Saves every changed state now (before presets are saved, on exit).</summary>
    public void FlushStates()
    {
        foreach (var instance in _instances.Values)
            if (instance.StateGen != instance.SavedGen) SaveState(instance);
    }

    /// <summary>The current state of a block's plugin (for presets), or null.</summary>
    public string? CurrentState(int input, string blockId) =>
        Find(input, blockId) is { } i ? (string?)Request(new JsonObject { ["op"] = "state.get", ["instance"] = i.Id })["state"] : null;

    public void Dispose()
    {
        foreach (var instance in _instances.Values) Destroy(instance);
        _instances.Clear();
    }
}
