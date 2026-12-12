using System.Runtime.CompilerServices;

namespace RiffRind.Audio.Engine.Tests;

public class EngineAbiTests
{
    [Fact]
    public void Strings_round_trip_and_truncate_safely()
    {
        var c = EngineConfig.Single(BackendKind.PipeWire, 64, "alsa_input.usb-ünïcode", 1, new string('x', 1000));
        Assert.Equal("alsa_input.usb-ünïcode", c.Inputs[0].Device);
        Assert.Equal(EngineAbi.NameBytes - 1, c.OutputDevice.Length);
        Assert.Equal([("alsa_input.usb-ünïcode", 1)], c.InputList());
        c.Inputs[0].Device = "";
        Assert.Equal("", c.Inputs[0].Device);
    }

    [Fact]
    public void Layouts_are_pinned()
    {
        // The C ABI depends on these; changing one means bumping EngineAbi.Version.
        Assert.Equal(12, EngineAbi.Version);
        Assert.Equal(0x31534246, SongStream.Magic); // "FBS1": bump it (and the version) when the SongStream layout changes
        Assert.Equal(64, Unsafe.SizeOf<BridgeHeader>());   // PluginBridge's slot offset depends on it
        Assert.Equal(32, Unsafe.SizeOf<BridgeSlot>());
        Assert.Equal(8, Unsafe.SizeOf<BridgeSignal>());
        Assert.Equal(17, TapSource.ChainOutputRight);
        Assert.Equal(8 + EngineAbi.NameBytes, Unsafe.SizeOf<InputConfig>());
        Assert.Equal(16, Unsafe.SizeOf<NativeNote>());
        Assert.Equal(16 + EngineAbi.MaxInputs * Unsafe.SizeOf<InputConfig>() + EngineAbi.NameBytes, Unsafe.SizeOf<EngineConfig>());
        Assert.Equal(24, Unsafe.SizeOf<InputStatus>());
        Assert.Equal(8 + 4 * EngineAbi.MaxTapChannels, Unsafe.SizeOf<TapSpec>());
        Assert.Equal(8 + 2 * EngineAbi.NameBytes + EngineAbi.ChannelBytes, Unsafe.SizeOf<DeviceInfo>());
        Assert.Equal(104 + EngineAbi.MaxInputs * 24, Unsafe.SizeOf<EngineStatus>());
    }

    [Fact]
    public void Native_plugin_requests_keep_their_json_form()
    {
        // rr_native_request carries these as JSON: names are camelCase, absent values are left out.
        var request = System.Text.Encoding.UTF8.GetString(NativePluginRequest.Create(NativeFormat.Clap, "/p.clap", "org.x", 48000).ToUtf8());
        Assert.Equal("""{"op":"create","path":"/p.clap","format":"clap","id":"org.x","rate":48000}""", request);
        Assert.Equal(new NativePluginRequest { Op = NativeOp.SetState, Instance = 3, State = "AA==" },
            NativePluginRequest.FromJson("""{"op":"state.set","instance":3,"state":"AA==","unknown":1}"""u8));

        var answer = new NativePluginResponse { Info = new NativeInstanceInfo { Instance = 2, Name = "Gain", Params = [new NativeParamInfo { Index = 0, Name = "Level" }] } };
        var read = NativePluginResponse.FromJson(answer.ToJson());
        Assert.Null(read.Error);
        Assert.Equal((2, "Gain", "Level"), (read.Info!.Instance, read.Info.Name, read.Info.Params[0].Name));
        Assert.DoesNotContain("error", answer.ToJson());
        Assert.StartsWith("bad answer", NativePluginResponse.FromJson("not json").Error);
        Assert.Throws<System.Text.Json.JsonException>(() => NativePluginRequest.FromJson("[]"u8));
    }

    [Fact]
    public void A_tap_is_destroyed_once()
    {
        var engine = new TapCounter();
        var tap = engine.OpenTap(TapSpec.Of(64, TapSource.Input(0)))!;
        Assert.False(tap.Ring.IsNull);
        tap.Dispose();
        tap.Dispose();
        Assert.True(tap.Ring.IsNull);
        Assert.Equal(1, engine.Destroyed);
        engine.Full = true;
        Assert.Null(engine.OpenTap(TapSpec.Of(64, TapSource.Input(0))));
    }

    /// <summary>Only the tap calls do something.</summary>
    private sealed class TapCounter : IEngine
    {
        public bool Full;
        public int Destroyed;

        public NativeFloatRing CreateTap(in TapSpec spec) => Full ? default : NativeFloatRing.Allocate(spec.CapacityFrames);
        public void DestroyTap(NativeFloatRing tap) { Destroyed++; tap.Free(); }

        public string Mode => "test";
        public bool IsBackendAvailable(BackendKind kind) => false;
        public IReadOnlyList<DeviceInfo> ListDevices(BackendKind kind) => [];
        public string? Start(in EngineConfig config) => null;
        public void Stop() { }
        public void SetParam(ParamId id, int index, float value) { }
        public void ResetStats() { }
        public EngineStatus GetStatus() => default;
        public SongStream CreateSongStream(int frames) => default;
        public void DestroySongStream(SongStream stream) { }
        public NativeFloatRing CreateFeed(int input, int frames) => default;
        public void DestroyFeed(NativeFloatRing feed) { }
        public NativeNoteRing OpenNoteRing(int input, NoteVoice voice) => default;
        public void CloseNoteRing(NativeNoteRing notes) { }
        public string? SetChain(int input, ChainSpec chain) => null;
        public void SetBlockParam(int input, int block, int param, float value) { }
        public void SetBlockEnabled(int input, int block, bool enabled) { }
        public int CreateBridge() => -1;
        public PluginBridge GetBridge(int id) => default;
        public void DestroyBridge(int id) { }
        public nint BridgeSignal => 0;
        public void SetPluginCallback(nint callback) { }
        public NativePluginResponse NativeRequest(NativePluginRequest request) => new();
        public void NativeIdle() { }
        public double NativeParam(int instance, int index) => 0;
        public void SetNativeParam(int instance, int index, double value) { }
        public string NativeParamText(int instance, int index, double value) => "";
        public void Dispose() { }
    }

    [Fact]
    public void The_chain_wire_is_camel_case_with_its_wiring()
    {
        var json = new ChainSpec { Blocks = [new BlockSpec { Id = "p", Type = BlockTypes.Plugin, Wiring = new BlockWiring(Bridge: 2, Stereo: true) }] }.ToJson();
        Assert.Contains("\"blocks\":[{\"id\":\"p\",\"type\":\"plugin\"", json);
        Assert.Contains("\"wiring\":{\"bridge\":2", json);
        Assert.Equal(new BlockWiring(Bridge: 2, Stereo: true), ChainSpec.FromJson(json).Blocks[0].Wiring);
    }
}
