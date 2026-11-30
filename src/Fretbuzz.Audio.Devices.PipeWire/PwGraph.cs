using Fretbuzz.Audio.Engine;

namespace Fretbuzz.Audio.Devices.PipeWire;

/// <summary>
/// The parts of the PipeWire registry we care about (audio nodes and their ports), plus the decision
/// which links our filter needs. Pure data, no native calls, so it is unit-testable. Owned by the
/// PipeWire loop thread; the control thread only touches it while holding the loop lock.
/// </summary>
internal sealed class PwGraph
{
    public sealed record Node(uint Id, string Name, string Description, string MediaClass);
    public sealed record Port(uint Id, uint NodeId, bool IsOutput, int Index, string Name, string Channel, bool IsMonitor);

    private readonly Dictionary<uint, Node> _nodes = new();
    private readonly Dictionary<uint, Port> _ports = new();

    public IReadOnlyDictionary<uint, Node> Nodes => _nodes;
    public IReadOnlyDictionary<uint, Port> Ports => _ports;

    public void AddNode(uint id, IReadOnlyDictionary<string, string> props)
    {
        var mediaClass = props.GetValueOrDefault("media.class", "");
        var name = props.GetValueOrDefault("node.name", $"node-{id}");
        var description = props.GetValueOrDefault("node.description") ?? props.GetValueOrDefault("node.nick") ?? name;
        _nodes[id] = new Node(id, name, description, mediaClass);
    }

    public void AddPort(uint id, IReadOnlyDictionary<string, string> props)
    {
        if (!uint.TryParse(props.GetValueOrDefault("node.id"), out var nodeId)) return;
        _ = int.TryParse(props.GetValueOrDefault("port.id"), out var index);
        _ports[id] = new Port(id, nodeId,
            IsOutput: props.GetValueOrDefault("port.direction") == "out",
            Index: index,
            Name: props.GetValueOrDefault("port.name", ""),
            Channel: props.GetValueOrDefault("audio.channel", ""),
            IsMonitor: props.GetValueOrDefault("port.monitor") == "true");
    }

    /// <summary>Removes a node or port. Returns true if it was one of ours to track.</summary>
    public bool Remove(uint id) => _nodes.Remove(id) | _ports.Remove(id);

    private static bool IsSource(Node n) => n.MediaClass.StartsWith("Audio/Source", StringComparison.Ordinal) || n.MediaClass == "Audio/Duplex";
    private static bool IsSink(Node n) => n.MediaClass.StartsWith("Audio/Sink", StringComparison.Ordinal) || n.MediaClass == "Audio/Duplex";

    /// <summary>
    /// Audio ports of a node in channel order. Monitor ports are skipped, except on pure sources: a sink's
    /// monitors echo its playback, but a virtual source (null-audio-sink as Audio/Source/Virtual,
    /// pw-loopback) flags its real capture ports as monitors.
    /// </summary>
    public List<Port> PortsOf(uint nodeId, bool output)
    {
        var keepMonitors = output && _nodes.TryGetValue(nodeId, out var node) && IsSource(node) && !IsSink(node);
        return _ports.Values.Where(p => p.NodeId == nodeId && p.IsOutput == output && (keepMonitors || !p.IsMonitor))
            .OrderBy(p => p.Index).ThenBy(p => p.Id).ToList();
    }

    public Node? FindNode(string name) => _nodes.Values.FirstOrDefault(n => n.Name == name);

    public List<DeviceInfo> Devices(uint excludeNodeId)
    {
        var result = new List<DeviceInfo>();
        foreach (var node in _nodes.Values.OrderBy(n => n.Id))
        {
            if (node.Id == excludeNodeId) continue;
            if (IsSource(node)) result.Add(Device(node, DeviceDirection.Input, PortsOf(node.Id, output: true)));
            if (IsSink(node)) result.Add(Device(node, DeviceDirection.Output, PortsOf(node.Id, output: false)));
        }
        return result;
    }

    private static DeviceInfo Device(Node node, DeviceDirection direction, List<Port> ports) => new()
    {
        Direction = direction,
        ChannelCount = ports.Count,
        Id = node.Name,
        Description = node.Description,
        Channels = string.Join(',', ports.Select(p => p.Channel.Length > 0 ? p.Channel : p.Name)),
    };

    public static string InputPortName(int index) => $"in_{index + 1}";

    /// <summary>
    /// The links our filter should have: input k's chosen channel into our "in_{k+1}" port, our "out_l"/"out_r"
    /// into the first two playback channels (only "out_l" for a mono sink).
    /// </summary>
    public List<(uint OutputPort, uint InputPort)> DesiredLinks(uint ourNodeId, IReadOnlyList<(string Device, int Channel)> inputs, string outputDevice)
    {
        var links = new List<(uint, uint)>();
        if (ourNodeId == Pw.IdInvalid) return links;
        var ours = _ports.Values.Where(p => p.NodeId == ourNodeId).ToList();
        for (var k = 0; k < inputs.Count; k++)
        {
            var ourIn = ours.FirstOrDefault(p => !p.IsOutput && p.Name == InputPortName(k));
            if (ourIn is null || FindNode(inputs[k].Device) is not { } source) continue;
            var sourcePorts = PortsOf(source.Id, output: true);
            var channel = inputs[k].Channel;
            if (channel >= 0 && channel < sourcePorts.Count) links.Add((sourcePorts[channel].Id, ourIn.Id));
        }

        var ourOutL = ours.FirstOrDefault(p => p.IsOutput && p.Name == "out_l");
        var ourOutR = ours.FirstOrDefault(p => p.IsOutput && p.Name == "out_r");
        if (FindNode(outputDevice) is { } sink)
        {
            var sinkPorts = PortsOf(sink.Id, output: false);
            if (ourOutL is not null && sinkPorts.Count >= 1) links.Add((ourOutL.Id, sinkPorts[0].Id));
            if (ourOutR is not null && sinkPorts.Count >= 2) links.Add((ourOutR.Id, sinkPorts[1].Id));
        }
        return links;
    }
}
