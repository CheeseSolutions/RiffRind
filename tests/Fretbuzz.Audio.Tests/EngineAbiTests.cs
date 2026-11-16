using System.Runtime.CompilerServices;
using Fretbuzz.Audio;

namespace Fretbuzz.Audio.Tests;

public class EngineAbiTests
{
    [Fact]
    public void Strings_round_trip_and_truncate_safely()
    {
        var c = new EngineConfig { InputDevice = "alsa_input.usb-ünïcode", OutputDevice = new string('x', 1000) };
        Assert.Equal("alsa_input.usb-ünïcode", c.InputDevice);
        Assert.Equal(EngineAbi.NameBytes - 1, c.OutputDevice.Length);
        c.InputDevice = "";
        Assert.Equal("", c.InputDevice);
    }

    [Fact]
    public void Layouts_are_pinned()
    {
        // The C ABI depends on these; changing one means bumping EngineAbi.Version.
        Assert.Equal(1, EngineAbi.Version);
        Assert.Equal(12 + 2 * EngineAbi.NameBytes, Unsafe.SizeOf<EngineConfig>());
        Assert.Equal(8 + 2 * EngineAbi.NameBytes + EngineAbi.ChannelBytes, Unsafe.SizeOf<DeviceInfo>());
        Assert.Equal(120, Unsafe.SizeOf<EngineStatus>());
    }
}
