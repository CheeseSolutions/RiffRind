using System.Text.Json;
using RiffRind.Audio.PluginFormats;

namespace RiffRind.Audio.Engine.Core;

/// <summary>
/// The engine's native plugin control operations (<see cref="NativePluginRequest"/> → <see cref="NativePluginResponse"/>): the
/// bridge between the engine's contract and <see cref="RiffRind.Audio.PluginFormats"/>. Main thread only.
/// </summary>
public static class NativeControl
{
    /// <summary>Runs a request given as UTF-8 JSON (the C ABI's form); the answer is JSON too. Never throws for bad input.</summary>
    public static byte[] Handle(ReadOnlySpan<byte> json)
    {
        NativePluginRequest request;
        try { request = NativePluginRequest.FromJson(json); }
        catch (JsonException e) { return NativePluginResponse.Failed(e.Message).ToUtf8(); }
        return Handle(request).ToUtf8();
    }

    /// <summary>Runs a request. Failures come back in <see cref="NativePluginResponse.Error"/>.</summary>
    public static NativePluginResponse Handle(NativePluginRequest request)
    {
        try
        {
            NativePlugins.BindMainThread();
            return request.Op switch
            {
                NativeOp.Scan => new NativePluginResponse { Plugins = [.. NativePlugins.Describe(request.Path ?? "").Select(Describe)] },
                NativeOp.Create => Create(request),
                NativeOp.Destroy => Done(() => NativePlugins.Destroy(request.Instance ?? -1)),
                NativeOp.Info => new NativePluginResponse { Info = Info(Instance(request, out var id), id) },
                NativeOp.Activate => Activate(request),
                NativeOp.GetState => GetState(request),
                NativeOp.SetState => Result(Instance(request, out _).LoadState(Convert.FromBase64String(request.State ?? ""))),
                NativeOp.OpenGui => Result(Instance(request, out _).OpenGui()),
                NativeOp.CloseGui => Done(() => Instance(request, out _).CloseGui()),
                NativeOp.Status => Status(),
                var op => throw new ArgumentException($"unknown op \"{op}\""),
            };
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or KeyNotFoundException
                                       or FormatException or IOException or DllNotFoundException or EntryPointNotFoundException
                                       or BadImageFormatException or UnauthorizedAccessException)
        {
            return NativePluginResponse.Failed(e.Message);
        }
    }

    private static NativePlugin Instance(NativePluginRequest request, out int id)
    {
        id = request.Instance ?? -1;
        return NativePlugins.Get(id) ?? throw new KeyNotFoundException($"no native plugin instance {id}");
    }

    private static NativePluginResponse Result(string? error) => new() { Error = error };

    private static NativePluginResponse Done(Action action)
    {
        action();
        return new NativePluginResponse();
    }

    private static string Name(PluginFormat format) => format == PluginFormat.Clap ? NativeFormat.Clap : NativeFormat.Vst3;

    private static NativePluginInfo Describe(NativePluginDescription d) => new()
    {
        Format = Name(d.Format),
        Path = d.Path,
        Id = d.Id,
        Name = d.Name,
        Vendor = d.Vendor,
        Version = d.Version,
        Features = d.Features,
        Effect = d.IsEffect,
    };

    private static NativePluginResponse Create(NativePluginRequest request)
    {
        var format = request.Format switch
        {
            NativeFormat.Clap => PluginFormat.Clap,
            NativeFormat.Vst3 => PluginFormat.Vst3,
            var f => throw new ArgumentException($"unknown format \"{f}\""),
        };
        var id = NativePlugins.Create(format, request.Path ?? "", request.Id ?? "", out var error);
        if (id < 0) return NativePluginResponse.Failed(error ?? "the plugin couldn't be created");
        var plugin = NativePlugins.Get(id)!;
        // An activation failure still returns the instance: it exists, and can be activated again later.
        var activateError = request.Rate is > 0 and var rate ? plugin.Activate(rate) : null;
        return new NativePluginResponse { Info = Info(plugin, id), Error = activateError };
    }

    private static NativeInstanceInfo Info(NativePlugin p, int id)
    {
        var source = p.Params;
        var ps = new NativeParamInfo[source.Length];
        for (var i = 0; i < ps.Length; i++)
        {
            var q = source[i];
            ps[i] = new NativeParamInfo
            {
                Index = i,
                Id = q.Id,
                Name = q.Name,
                Module = q.Module,
                Min = q.Min,
                Max = q.Max,
                Default = q.Default,
                Stepped = q.Stepped,
                Steps = q.Steps,
                Unit = q.Unit,
                Hidden = q.Hidden,
                ReadOnly = q.ReadOnly,
                Bypass = q.Bypass,
            };
        }
        return new NativeInstanceInfo
        {
            Instance = id,
            Format = Name(p.Format),
            Path = p.Path,
            Id = p.PluginId,
            Name = p.Name,
            Vendor = p.Vendor,
            InChannels = p.InChannels,
            OutChannels = p.OutChannels,
            Latency = p.Latency,
            Active = p.Active,
            Rate = p.SampleRate,
            HasGui = p.HasGui,
            GuiOpen = p.GuiOpen,
            Fault = p.Fault,
            ParamsGen = p.ParamsGen,
            StateGen = p.StateGen,
            Params = ps,
        };
    }

    private static NativePluginResponse Activate(NativePluginRequest request)
    {
        var p = Instance(request, out _);
        if (request.Rate is > 0 and var rate) return Result(p.Activate(rate));
        p.Deactivate();
        return new NativePluginResponse();
    }

    private static NativePluginResponse GetState(NativePluginRequest request)
    {
        var state = Instance(request, out _).SaveState(out var error);
        return state is null ? Result(error) : new NativePluginResponse { State = Convert.ToBase64String(state) };
    }

    private static NativePluginResponse Status()
    {
        var instances = new List<NativeInstanceStatus>();
        foreach (var (id, p) in NativePlugins.All())
        {
            instances.Add(new NativeInstanceStatus
            {
                Instance = id,
                Latency = p.Latency,
                Active = p.Active,
                GuiOpen = p.GuiOpen,
                Fault = p.Fault,
                ParamsGen = p.ParamsGen,
                StateGen = p.StateGen,
            });
        }

        return new NativePluginResponse { Instances = instances, Log = [.. NativeLog.Take()] };
    }
}
