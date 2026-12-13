using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text;
using RiffRind.Audio.Engine.Core;

[assembly: SuppressMessage("Naming", "CA1707", Justification = "riffrind_engine is the native library's file name, which the loaders on every platform look for.")]

namespace RiffRind.Audio.Engine.Native;

/// <summary>
/// The engine's C ABI. Every export catches everything: no exception may cross the boundary.
/// Keep in sync with <see cref="NativeEngine"/>; bump <see cref="EngineAbi.Version"/> on any change.
/// </summary>
public static unsafe class Exports
{
    [UnmanagedCallersOnly(EntryPoint = "rr_api_version")]
    public static int ApiVersion() => EngineApi.ApiVersion();

    [UnmanagedCallersOnly(EntryPoint = "rr_is_backend_available")]
    public static int IsBackendAvailable(int backend)
    {
        try { return EngineApi.IsBackendAvailable((BackendKind)backend) ? 1 : 0; }
        catch { return 0; }
    }

    [UnmanagedCallersOnly(EntryPoint = "rr_list_devices")]
    public static int ListDevices(int backend, DeviceInfo* buffer, int capacity)
    {
        try { return EngineApi.ListDevices((BackendKind)backend, new Span<DeviceInfo>(buffer, capacity)); }
        catch { return 0; }
    }

    [UnmanagedCallersOnly(EntryPoint = "rr_start")]
    public static int Start(EngineConfig* config)
    {
        try { return EngineApi.Start(*config); }
        catch (Exception e) { return EngineApi.Fail(e.Message); }
    }

    [UnmanagedCallersOnly(EntryPoint = "rr_stop")]
    public static void Stop()
    {
        try { EngineApi.Stop(); } catch { /* nothing may cross the boundary */ }
    }

    [UnmanagedCallersOnly(EntryPoint = "rr_set_param")]
    public static void SetParam(int id, int index, float value) => EngineApi.SetParam((ParamId)id, index, value);

    [UnmanagedCallersOnly(EntryPoint = "rr_reset_stats")]
    public static void ResetStats() => EngineApi.ResetStats();

    [UnmanagedCallersOnly(EntryPoint = "rr_get_status")]
    public static void GetStatus(EngineStatus* status)
    {
        try { EngineApi.GetStatus(out *status); }
        catch { *status = default; }
    }

    /// <summary>Writes the last error as UTF-8 (not terminated); returns the byte count.</summary>
    [UnmanagedCallersOnly(EntryPoint = "rr_last_error")]
    public static int LastError(byte* buffer, int capacity)
    {
        var bytes = Encoding.UTF8.GetBytes(EngineApi.LastError);
        var n = Math.Min(bytes.Length, capacity);
        bytes.AsSpan(0, n).CopyTo(new Span<byte>(buffer, capacity));
        return n;
    }

    [UnmanagedCallersOnly(EntryPoint = "rr_tap_create")]
    public static nint CreateTap(TapSpec* spec)
    {
        try { return EngineApi.CreateTap(*spec); }
        catch { return 0; }
    }

    [UnmanagedCallersOnly(EntryPoint = "rr_tap_destroy")]
    public static void DestroyTap(nint ring)
    {
        try { EngineApi.DestroyTap(ring); } catch { /* nothing may cross the boundary */ }
    }

    [UnmanagedCallersOnly(EntryPoint = "rr_song_create")]
    public static nint CreateSongStream(int frames)
    {
        try { return EngineApi.CreateSongStream(frames); }
        catch { return 0; }
    }

    [UnmanagedCallersOnly(EntryPoint = "rr_song_destroy")]
    public static void DestroySongStream(nint stream)
    {
        try { EngineApi.DestroySongStream(stream); } catch { /* nothing may cross the boundary */ }
    }

    [UnmanagedCallersOnly(EntryPoint = "rr_feed_create")]
    public static nint CreateFeed(int input, int frames)
    {
        try { return EngineApi.CreateFeed(input, frames); }
        catch { return 0; }
    }

    [UnmanagedCallersOnly(EntryPoint = "rr_feed_destroy")]
    public static void DestroyFeed(nint feed)
    {
        try { EngineApi.DestroyFeed(feed); } catch { /* nothing may cross the boundary */ }
    }

    [UnmanagedCallersOnly(EntryPoint = "rr_notes_open")]
    public static nint OpenNotes(int input, int voice)
    {
        try { return EngineApi.OpenNotes(input, (NoteVoice)voice); }
        catch { return 0; }
    }

    [UnmanagedCallersOnly(EntryPoint = "rr_notes_close")]
    public static void CloseNotes(nint notes)
    {
        try { EngineApi.CloseNotes(notes); } catch { /* nothing may cross the boundary */ }
    }

    /// <summary>Returns 0 on success; otherwise the reason is in rr_last_error (a block that can't be built keeps its place as a silent stand-in).</summary>
    [UnmanagedCallersOnly(EntryPoint = "rr_chain_set")]
    public static int SetChain(int input, byte* json, int length)
    {
        try
        {
            return EngineApi.SetChain(input, new ReadOnlySpan<byte>(json, length)) is null ? 0 : -1;
        }
        catch (Exception e) { return EngineApi.Fail(e.Message); }
    }

    [UnmanagedCallersOnly(EntryPoint = "rr_block_param")]
    public static void SetBlockParam(int input, int block, int param, float value)
    {
        try { EngineApi.SetBlockParam(input, block, param, value); } catch { /* nothing may cross the boundary */ }
    }

    [UnmanagedCallersOnly(EntryPoint = "rr_block_enable")]
    public static void SetBlockEnabled(int input, int block, int enabled)
    {
        try { EngineApi.SetBlockEnabled(input, block, enabled != 0); } catch { /* nothing may cross the boundary */ }
    }

    [UnmanagedCallersOnly(EntryPoint = "rr_bridge_create")]
    public static int CreateBridge()
    {
        try { return EngineApi.CreateBridge(); } catch { return -1; }
    }

    [UnmanagedCallersOnly(EntryPoint = "rr_bridge_get")]
    public static nint GetBridge(int id)
    {
        try { return EngineApi.GetBridge(id); } catch { return 0; }
    }

    [UnmanagedCallersOnly(EntryPoint = "rr_bridge_destroy")]
    public static void DestroyBridge(int id)
    {
        try { EngineApi.DestroyBridge(id); } catch { /* nothing may cross the boundary */ }
    }

    [UnmanagedCallersOnly(EntryPoint = "rr_bridge_signal")]
    public static nint BridgeSignal()
    {
        try { return EngineApi.BridgeSignal(); } catch { return 0; }
    }

    [UnmanagedCallersOnly(EntryPoint = "rr_plugin_callback")]
    public static void SetPluginCallback(nint callback)
    {
        try { EngineApi.SetPluginCallback(callback); } catch { /* nothing may cross the boundary */ }
    }

    private static byte[] _nativeResponse = [];

    /// <summary>Runs a native plugin request (UTF-8 JSON); returns the answer's length, fetched with rr_native_response.</summary>
    [UnmanagedCallersOnly(EntryPoint = "rr_native_request")]
    public static int NativeRequest(byte* json, int length)
    {
        try { _nativeResponse = EngineApi.NativeRequest(new ReadOnlySpan<byte>(json, length)); }
        catch (Exception e) { _nativeResponse = NativePluginResponse.Failed(e.Message).ToUtf8(); }
        return _nativeResponse.Length;
    }

    /// <summary>Copies the last answer; returns the byte count.</summary>
    [UnmanagedCallersOnly(EntryPoint = "rr_native_response")]
    public static int NativeResponse(byte* buffer, int capacity)
    {
        var n = Math.Min(_nativeResponse.Length, capacity);
        _nativeResponse.AsSpan(0, n).CopyTo(new Span<byte>(buffer, capacity));
        return n;
    }

    [UnmanagedCallersOnly(EntryPoint = "rr_native_idle")]
    public static void NativeIdle()
    {
        try { EngineApi.NativeIdle(); } catch { /* nothing may cross the boundary */ }
    }

    [UnmanagedCallersOnly(EntryPoint = "rr_native_param_get")]
    public static double NativeParam(int instance, int index)
    {
        try { return EngineApi.NativeParam(instance, index); } catch { return double.NaN; }
    }

    [UnmanagedCallersOnly(EntryPoint = "rr_native_param_set")]
    public static void SetNativeParam(int instance, int index, double value)
    {
        try { EngineApi.SetNativeParam(instance, index, value); } catch { /* nothing may cross the boundary */ }
    }

    /// <summary>The plugin's text for a value (UTF-8, not terminated); returns the byte count.</summary>
    [UnmanagedCallersOnly(EntryPoint = "rr_native_param_text")]
    public static int NativeParamText(int instance, int index, double value, byte* buffer, int capacity)
    {
        try
        {
            var bytes = Encoding.UTF8.GetBytes(EngineApi.NativeParamText(instance, index, value));
            var n = Math.Min(bytes.Length, capacity);
            bytes.AsSpan(0, n).CopyTo(new Span<byte>(buffer, capacity));
            return n;
        }
        catch { return 0; }
    }

    [UnmanagedCallersOnly(EntryPoint = "rr_shutdown")]
    public static void Shutdown()
    {
        try { EngineApi.Shutdown(); } catch { /* nothing may cross the boundary */ }
    }
}
