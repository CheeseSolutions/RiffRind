using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fretbuzz.Audio.Engine;

// Control of native CLAP/VST3 plugins inside the engine (ADR 0008): everything that isn't per-frame goes through
// IEngine.NativeRequest. Over the C ABI a request and its answer travel as JSON (fb_native_request); these records
// are that JSON, so both sides share one definition. Settable properties: see Settings (source-generated JSON).

/// <summary>The operations of <see cref="NativePluginRequest"/>.</summary>
public static class NativeOp
{
    public const string Scan = "scan", Create = "create", Destroy = "destroy", Info = "info", Activate = "activate",
        GetState = "state.get", SetState = "state.set", OpenGui = "gui.open", CloseGui = "gui.close", Status = "status";
}

/// <summary>Plugin formats as requests and plugin keys spell them.</summary>
public static class NativeFormat
{
    public const string Clap = "clap", Vst3 = "vst3";
}

/// <summary>A control request for the engine's native plugins. Make one with the factory methods.</summary>
public sealed record NativePluginRequest
{
    /// <summary>One of <see cref="NativeOp"/>.</summary>
    public string Op { get; set; } = "";
    public string? Path { get; set; }
    public string? Format { get; set; }
    public string? Id { get; set; }
    public double? Rate { get; set; }
    public int? Instance { get; set; }
    public string? State { get; set; }

    /// <summary>The plugins in a .clap file or .vst3 bundle → <see cref="NativePluginResponse.Plugins"/>.</summary>
    public static NativePluginRequest Scan(string path) => new() { Op = NativeOp.Scan, Path = path };

    /// <summary>
    /// Loads plugin <paramref name="id"/> from <paramref name="path"/> and, with a <paramref name="rate"/> &gt; 0,
    /// activates it → <see cref="NativePluginResponse.Info"/> (with <see cref="NativePluginResponse.Error"/> too if only the
    /// activation failed).
    /// </summary>
    public static NativePluginRequest Create(string format, string path, string id, double rate) =>
        new() { Op = NativeOp.Create, Format = format, Path = path, Id = id, Rate = rate };

    public static NativePluginRequest Destroy(int instance) => new() { Op = NativeOp.Destroy, Instance = instance };
    public static NativePluginRequest Info(int instance) => new() { Op = NativeOp.Info, Instance = instance };
    /// <summary>(Re)activates the instance at <paramref name="rate"/>; 0 deactivates it.</summary>
    public static NativePluginRequest Activate(int instance, double rate) => new() { Op = NativeOp.Activate, Instance = instance, Rate = rate };
    /// <summary>The plugin's state → <see cref="NativePluginResponse.State"/>.</summary>
    public static NativePluginRequest GetState(int instance) => new() { Op = NativeOp.GetState, Instance = instance };
    public static NativePluginRequest SetState(int instance, string state) => new() { Op = NativeOp.SetState, Instance = instance, State = state };
    public static NativePluginRequest OpenGui(int instance) => new() { Op = NativeOp.OpenGui, Instance = instance };
    public static NativePluginRequest CloseGui(int instance) => new() { Op = NativeOp.CloseGui, Instance = instance };
    /// <summary>Every instance's status and the plugins' log lines → <see cref="NativePluginResponse.Instances"/>, <see cref="NativePluginResponse.Log"/>.</summary>
    public static NativePluginRequest Status() => new() { Op = NativeOp.Status };

    public byte[] ToUtf8() => JsonSerializer.SerializeToUtf8Bytes(this, NativeJson.Default.NativePluginRequest);

    /// <summary>Throws <see cref="JsonException"/> for anything that isn't a request object.</summary>
    public static NativePluginRequest FromJson(ReadOnlySpan<byte> utf8) =>
        JsonSerializer.Deserialize(utf8, NativeJson.Default.NativePluginRequest) ?? throw new JsonException("not an object");
}

/// <summary>The answer to a <see cref="NativePluginRequest"/>: <see cref="Error"/> when it failed, else what the operation returns.</summary>
public sealed record NativePluginResponse
{
    public string? Error { get; set; }
    /// <summary><see cref="NativeOp.Scan"/>.</summary>
    public List<NativePluginInfo>? Plugins { get; set; }
    /// <summary><see cref="NativeOp.Create"/>, <see cref="NativeOp.Info"/>.</summary>
    public NativeInstanceInfo? Info { get; set; }
    /// <summary><see cref="NativeOp.GetState"/>: the plugin's own state, base64.</summary>
    public string? State { get; set; }
    /// <summary><see cref="NativeOp.Status"/>.</summary>
    public List<NativeInstanceStatus>? Instances { get; set; }
    /// <summary><see cref="NativeOp.Status"/>: what plugins logged since the last status.</summary>
    public List<string>? Log { get; set; }

    public static NativePluginResponse Failed(string error) => new() { Error = error };

    public byte[] ToUtf8() => JsonSerializer.SerializeToUtf8Bytes(this, NativeJson.Default.NativePluginResponse);
    public string ToJson() => JsonSerializer.Serialize(this, NativeJson.Default.NativePluginResponse);

    /// <summary>An unreadable answer becomes a failed one.</summary>
    public static NativePluginResponse FromJson(ReadOnlySpan<byte> utf8)
    {
        try { return JsonSerializer.Deserialize(utf8, NativeJson.Default.NativePluginResponse) ?? Failed("bad answer"); }
        catch (JsonException e) { return Failed($"bad answer: {e.Message}"); }
    }

    public static NativePluginResponse FromJson(string json) => FromJson(System.Text.Encoding.UTF8.GetBytes(json));
}

/// <summary>A plugin a file offers (from a scan).</summary>
public sealed record NativePluginInfo
{
    /// <summary>One of <see cref="NativeFormat"/>.</summary>
    public string Format { get; set; } = "";
    public string Path { get; set; } = "";
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Vendor { get; set; } = "";
    public string Version { get; set; } = "";
    public string[] Features { get; set; } = [];
    /// <summary>An audio effect (not an instrument or analyzer).</summary>
    public bool Effect { get; set; } = true;
}

/// <summary>A parameter of a running native plugin. Values are plain (CLAP) or normalized 0..1 (VST3).</summary>
/// <remarks><see cref="Steps"/> &gt; 0: the value takes <c>Steps + 1</c> evenly spaced values from Min to Max (a list).</remarks>
public sealed record NativeParamInfo
{
    /// <summary>The parameter's position: what <see cref="IEngine.NativeParam"/> and its siblings take.</summary>
    public int Index { get; set; }
    /// <summary>The plugin's own id for it.</summary>
    public uint Id { get; set; }
    public string Name { get; set; } = "";
    public string Module { get; set; } = "";
    public double Min { get; set; }
    public double Max { get; set; } = 1;
    public double Default { get; set; }
    public bool Stepped { get; set; }
    public int Steps { get; set; }
    public string Unit { get; set; } = "";
    public bool Hidden { get; set; }
    public bool ReadOnly { get; set; }
    public bool Bypass { get; set; }
}

/// <summary>A native plugin instance in the engine.</summary>
public sealed record NativeInstanceInfo
{
    public int Instance { get; set; }
    public string Format { get; set; } = "";
    public string Path { get; set; } = "";
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Vendor { get; set; } = "";
    public int InChannels { get; set; }
    public int OutChannels { get; set; }
    /// <summary>Latency the plugin reports, in frames.</summary>
    public int Latency { get; set; }
    public bool Active { get; set; }
    public double Rate { get; set; }
    public bool HasGui { get; set; }
    public bool GuiOpen { get; set; }
    /// <summary>Why the plugin stopped, or null.</summary>
    public string? Fault { get; set; }
    /// <summary>Changes when the parameter list changed.</summary>
    public int ParamsGen { get; set; }
    /// <summary>Changes when the plugin's state changed: time to save it.</summary>
    public int StateGen { get; set; }
    public NativeParamInfo[] Params { get; set; } = [];
}

/// <summary>What changes while an instance runs (see <see cref="NativeInstanceInfo"/>).</summary>
public sealed record NativeInstanceStatus
{
    public int Instance { get; set; }
    public int Latency { get; set; }
    public bool Active { get; set; }
    public bool GuiOpen { get; set; }
    public string? Fault { get; set; }
    public int ParamsGen { get; set; }
    public int StateGen { get; set; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(NativePluginRequest))]
[JsonSerializable(typeof(NativePluginResponse))]
internal sealed partial class NativeJson : JsonSerializerContext;
