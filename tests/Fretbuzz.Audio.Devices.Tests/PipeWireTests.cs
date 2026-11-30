using Fretbuzz.Audio.Devices.PipeWire;
using Fretbuzz.Audio.Engine;

namespace Fretbuzz.Audio.Devices.Tests;

public unsafe class PipeWireTests
{
    [Fact]
    public void Parses_latency_pod()
    {
        // Object(ParamLatency, id Latency) { direction: Id 0, minQuantum: Float 1, minRate: Int 48, minNs: Long 1000 }
        var words = new List<uint> { 0, 15, 262155, 15 };
        void Prop(uint key, uint type, params uint[] body)
        {
            words.AddRange([key, 0, (uint)(4 * body.Length), type]);
            words.AddRange(body);
            if (body.Length % 2 == 1) words.Add(0); // pad to 8 bytes
        }
        Prop(1, 3, 0);
        Prop(2, 6, BitConverter.SingleToUInt32Bits(1f));
        Prop(4, 4, 48);
        Prop(6, 5, 1000, 0);
        words[0] = (uint)((words.Count - 2) * 4);
        var pod = words.ToArray();
        fixed (uint* p = pod)
        {
            var latency = LatencyParam.Parse((byte*)p);
            Assert.Equal(new LatencyParam(0, 1f, 48, 1000), latency);
            Assert.Equal(112.048, latency!.Value.Frames(64, 48000), 3);
        }
    }

    [Fact]
    public void Rejects_non_latency_pod()
    {
        var pod = new uint[] { 8, 15, 12345, 4 };
        fixed (uint* p = pod) Assert.Null(LatencyParam.Parse((byte*)p));
        Assert.Null(LatencyParam.Parse(null));
    }

    private static PwGraph Graph()
    {
        var g = new PwGraph();
        g.AddNode(10, new Dictionary<string, string> { ["node.name"] = "cable", ["media.class"] = "Audio/Source", ["node.description"] = "Real Tone Cable" });
        g.AddPort(11, new Dictionary<string, string> { ["node.id"] = "10", ["port.direction"] = "out", ["port.id"] = "0", ["port.name"] = "capture_MONO", ["audio.channel"] = "MONO" });
        g.AddNode(20, new Dictionary<string, string> { ["node.name"] = "speakers", ["media.class"] = "Audio/Sink" });
        g.AddPort(23, new Dictionary<string, string> { ["node.id"] = "20", ["port.direction"] = "out", ["port.id"] = "0", ["port.name"] = "monitor_FL", ["port.monitor"] = "true" });
        g.AddPort(22, new Dictionary<string, string> { ["node.id"] = "20", ["port.direction"] = "in", ["port.id"] = "1", ["port.name"] = "playback_FR", ["audio.channel"] = "FR" });
        g.AddPort(21, new Dictionary<string, string> { ["node.id"] = "20", ["port.direction"] = "in", ["port.id"] = "0", ["port.name"] = "playback_FL", ["audio.channel"] = "FL" });
        g.AddNode(30, new Dictionary<string, string> { ["node.name"] = "fretbuzz", ["media.class"] = "Audio/Filter" });
        g.AddPort(31, new Dictionary<string, string> { ["node.id"] = "30", ["port.direction"] = "in", ["port.name"] = "in_1" });
        g.AddPort(32, new Dictionary<string, string> { ["node.id"] = "30", ["port.direction"] = "out", ["port.name"] = "out_l" });
        g.AddPort(33, new Dictionary<string, string> { ["node.id"] = "30", ["port.direction"] = "out", ["port.name"] = "out_r" });
        return g;
    }

    [Fact]
    public void Lists_devices_with_channels_skipping_monitors_and_ourselves()
    {
        var devices = Graph().Devices(excludeNodeId: 30);
        Assert.Collection(devices,
            d => { Assert.Equal("cable", d.Id); Assert.Equal(DeviceDirection.Input, d.Direction); Assert.Equal("MONO", d.Channels); Assert.Equal("Real Tone Cable", d.Description); },
            d => { Assert.Equal("speakers", d.Id); Assert.Equal(DeviceDirection.Output, d.Direction); Assert.Equal("FL,FR", d.Channels); });
    }

    [Fact]
    public void Plans_links_in_channel_order()
    {
        var links = Graph().DesiredLinks(30, [("cable", 0)], "speakers");
        Assert.Equal([(11u, 31u), (32u, 21u), (33u, 22u)], links);
    }

    [Fact]
    public void Drops_links_for_a_vanished_device_and_restores_them_when_it_returns()
    {
        var g = Graph();
        g.Remove(10);
        g.Remove(11);
        Assert.Equal([(32u, 21u), (33u, 22u)], g.DesiredLinks(30, [("cable", 0)], "speakers"));

        // USB re-enumeration: same node.name, new ids.
        g.AddNode(40, new Dictionary<string, string> { ["node.name"] = "cable", ["media.class"] = "Audio/Source" });
        g.AddPort(41, new Dictionary<string, string> { ["node.id"] = "40", ["port.direction"] = "out", ["port.name"] = "capture_MONO" });
        Assert.Contains((41u, 31u), g.DesiredLinks(30, [("cable", 0)], "speakers"));
    }

    [Fact]
    public void Plans_one_link_per_input_into_its_own_port()
    {
        var g = Graph();
        g.AddPort(34, new Dictionary<string, string> { ["node.id"] = "30", ["port.direction"] = "in", ["port.name"] = "in_2" });
        g.AddNode(60, new Dictionary<string, string> { ["node.name"] = "mic", ["media.class"] = "Audio/Source" });
        g.AddPort(61, new Dictionary<string, string> { ["node.id"] = "60", ["port.direction"] = "out", ["port.id"] = "0", ["port.name"] = "capture_FL" });
        g.AddPort(62, new Dictionary<string, string> { ["node.id"] = "60", ["port.direction"] = "out", ["port.id"] = "1", ["port.name"] = "capture_FR" });
        var links = g.DesiredLinks(30, [("cable", 0), ("mic", 1)], "speakers");
        Assert.Contains((11u, 31u), links);
        Assert.Contains((62u, 34u), links);
        // The same device may feed two inputs (two channels of one interface).
        Assert.Contains((61u, 34u), g.DesiredLinks(30, [("mic", 1), ("mic", 0)], "speakers"));
    }

    [Fact]
    public void Virtual_source_capture_ports_count_even_though_flagged_as_monitors()
    {
        var g = Graph();
        g.AddNode(50, new Dictionary<string, string> { ["node.name"] = "virt", ["media.class"] = "Audio/Source/Virtual" });
        g.AddPort(51, new Dictionary<string, string> { ["node.id"] = "50", ["port.direction"] = "in", ["port.name"] = "input_MONO" });
        g.AddPort(52, new Dictionary<string, string> { ["node.id"] = "50", ["port.direction"] = "out", ["port.name"] = "capture_MONO", ["port.monitor"] = "true" });
        Assert.Contains((52u, 31u), g.DesiredLinks(30, [("virt", 0)], "speakers"));
        Assert.Equal(1, g.Devices(30).Single(d => d.Id == "virt").ChannelCount);
    }

    [Fact]
    public void No_links_before_our_node_exists_or_for_an_out_of_range_channel()
    {
        Assert.Empty(Graph().DesiredLinks(Pw.IdInvalid, [("cable", 0)], "speakers"));
        Assert.DoesNotContain(Graph().DesiredLinks(30, [("cable", 1)], "speakers"), l => l.InputPort == 31);
    }
}
