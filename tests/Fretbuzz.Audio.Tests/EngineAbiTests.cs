using System.Runtime.CompilerServices;
using Fretbuzz.Audio;

namespace Fretbuzz.Audio.Tests;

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
        Assert.Equal(8, EngineAbi.Version);
        Assert.Equal(0x31534246, SongStream.Magic); // "FBS1": bump it (and the version) when the SongStream layout changes
        Assert.Equal(64, Unsafe.SizeOf<BridgeHeader>());   // PluginBridge's slot offset depends on it
        Assert.Equal(32, Unsafe.SizeOf<BridgeSlot>());
        Assert.Equal(8, Unsafe.SizeOf<BridgeSignal>());
        Assert.Equal(17, TapSource.ChainOutputRight);
        Assert.Equal(8 + EngineAbi.NameBytes, Unsafe.SizeOf<InputConfig>());
        Assert.Equal(16 + EngineAbi.MaxInputs * Unsafe.SizeOf<InputConfig>() + EngineAbi.NameBytes, Unsafe.SizeOf<EngineConfig>());
        Assert.Equal(24, Unsafe.SizeOf<InputStatus>());
        Assert.Equal(8 + 4 * EngineAbi.MaxTapChannels, Unsafe.SizeOf<TapSpec>());
        Assert.Equal(8 + 2 * EngineAbi.NameBytes + EngineAbi.ChannelBytes, Unsafe.SizeOf<DeviceInfo>());
        Assert.Equal(104 + EngineAbi.MaxInputs * 24, Unsafe.SizeOf<EngineStatus>());
    }
}
