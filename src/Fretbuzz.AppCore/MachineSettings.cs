using System.Text.Json;
using System.Text.Json.Serialization;
using Fretbuzz.Analysis.Recording;
using Fretbuzz.Engine;

namespace Fretbuzz.AppCore;

/// <summary>One audio input: device, channel of that device, gain. Input k is player k's (see <see cref="PlayerProfile"/>).</summary>
public sealed record InputDevice(string Device = "", int Channel = 0, float GainDb = 0);

/// <summary>
/// Measured A/V offsets for one output. <see cref="AudioMs"/>: how much later the song is heard than the backend
/// reports (added to its output latency). <see cref="VideoMs"/>: how much later a frame is seen than drawn (views
/// draw that far ahead). Settable properties: the source generator would zero missing init-only ones.
/// </summary>
public sealed record AvOffsets
{
    public float AudioMs { get; set; }
    public float VideoMs { get; set; }
    /// <summary>How they were measured ("guitar", "keyboard", "manual").</summary>
    public string Input { get; set; } = "";
}

/// <summary>
/// What belongs to this computer rather than to a player: audio devices, buffer size, output level, latency offsets,
/// folders. Persisted as JSON (<see cref="AppPaths.MachineFile"/>). Treated as immutable (changed with <c>with</c>
/// through <see cref="SettingsStore"/>); the setters are public only because the JSON source generator would otherwise
/// assign defaults to init-only members missing from an older file.
/// </summary>
public sealed record MachineSettings
{
    /// <summary>3: machine settings and player profiles are separate files. 1 and 2 were one settings.json.</summary>
    public int Version { get; set; } = 3;
    public BackendKind Backend { get; set; } = BackendKind.PipeWire;
    /// <summary>One entry per input (player); at least one, at most <see cref="EngineAbi.MaxInputs"/>.</summary>
    public IReadOnlyList<InputDevice> Inputs { get; set; } = [new InputDevice()];
    public string OutputDevice { get; set; } = "";
    /// <summary>64 frames by default: ≈ 7 ms guitar → wired output on the reference machine (S6).</summary>
    public int Frames { get; set; } = 64;
    public float OutputVolumeDb { get; set; } = -12f;
    public bool Mute { get; set; }
    /// <summary>WASAPI: use shared mode (higher latency) when a device refuses exclusive mode.</summary>
    public bool AllowSharedMode { get; set; }
    /// <summary>Start the engine on launch when devices are configured.</summary>
    public bool AutoStart { get; set; } = true;
    /// <summary>The player (and so the input) the single-player parts work with: tuner, detection, calibration.</summary>
    public int ActivePlayer { get; set; }

    /// <summary>The UI scale of the app's screens: 1 is the designed size.</summary>
    public float UiScale { get; set; } = 1f;
    public bool Fullscreen { get; set; }
    /// <summary>The first-run setup was shown (it also shows itself only while no devices are chosen).</summary>
    public bool SetupDone { get; set; }

    public RecordMode RecordMode { get; set; } = RecordMode.Both;
    /// <summary>Where takes go; empty means <see cref="AppPaths.MusicFolder"/>.</summary>
    public string RecordFolder { get; set; } = "";
    [JsonIgnore] public string RecordingFolder => string.IsNullOrWhiteSpace(RecordFolder) ? AppPaths.MusicFolder : RecordFolder;

    /// <summary>Extra song folders besides <see cref="AppPaths.DefaultSongsFolder"/> and what the app finds itself.</summary>
    public IReadOnlyList<string> SongFolders { get; set; } = [];

    /// <summary>A/V latency offsets measured per output (<see cref="OutputKey"/>): a wireless speaker and a wired one differ.</summary>
    public Dictionary<string, AvOffsets> AvOffsets { get; set; } = new();

    [JsonIgnore] public string OutputKey => $"{Backend}/{OutputDevice}";

    /// <summary>The offsets of the current output (none measured: zeros). Read every frame, so it doesn't allocate once looked up.</summary>
    [JsonIgnore]
    public AvOffsets CurrentAv
    {
        get
        {
            // Settings change through `with` (which copies this cache), so the lookup's inputs are checked by reference.
            if (_av is { } c && c.Backend == Backend && ReferenceEquals(c.Output, OutputDevice) && ReferenceEquals(c.Map, AvOffsets)) return c.Av;
            var av = AvOffsets.TryGetValue(OutputKey, out var found) ? found : NoAv;
            _av = (Backend, OutputDevice, AvOffsets, av);
            return av;
        }
    }

    private (BackendKind Backend, string Output, Dictionary<string, AvOffsets> Map, AvOffsets Av)? _av;
    private static readonly AvOffsets NoAv = new();

    public MachineSettings WithAv(AvOffsets av) => this with { AvOffsets = new Dictionary<string, AvOffsets>(AvOffsets) { [OutputKey] = av } };

    public MachineSettings WithInput(int index, InputDevice input) =>
        this with { Inputs = [.. Inputs.Select((x, i) => i == index ? input : x)] };

    /// <summary>True when every input and the output have a device: enough to start the engine.</summary>
    [JsonIgnore] public bool IsConfigured => OutputDevice.Length > 0 && Inputs.Count > 0 && Inputs.All(i => i.Device.Length > 0);

    public EngineConfig ToEngineConfig()
    {
        var config = new EngineConfig
        {
            Backend = Backend,
            Frames = Frames,
            InputCount = Math.Min(Inputs.Count, EngineAbi.MaxInputs),
            Flags = AllowSharedMode ? EngineFlags.AllowSharedMode : EngineFlags.None,
            OutputDevice = OutputDevice,
        };
        for (var k = 0; k < config.InputCount; k++)
        {
            config.Inputs[k].Device = Inputs[k].Device;
            config.Inputs[k].Channel = Inputs[k].Channel;
        }
        return config;
    }

    /// <summary>Whether <paramref name="other"/> needs a different engine configuration (devices, channels, buffer, mode).</summary>
    public bool SameEngineConfig(MachineSettings other) =>
        Backend == other.Backend && Frames == other.Frames && AllowSharedMode == other.AllowSharedMode && OutputDevice == other.OutputDevice
        && Inputs.Count == other.Inputs.Count && Inputs.Zip(other.Inputs).All(p => p.First.Device == p.Second.Device && p.First.Channel == p.Second.Channel);

    // Records compare lists by reference; settings compare by content (the serialized form).
    public bool Equals(MachineSettings? other) => other is not null && ToJson() == other.ToJson();
    public override int GetHashCode() => ToJson().GetHashCode(StringComparison.Ordinal);
    internal string ToJson() => JsonSerializer.Serialize(this, AppCoreJson.Default.MachineSettings);

    /// <summary>
    /// Repairs what a hand-edited file set to null or out of range, so the rest of the app can rely on sane values.
    /// </summary>
    internal MachineSettings Normalized()
    {
        var defaults = new MachineSettings();
        var inputs = Inputs?.Where(i => i is not null).Take(EngineAbi.MaxInputs)
            .Select(i => i with { Device = i.Device ?? "", Channel = Math.Max(0, i.Channel) }).ToList() ?? [];
        if (inputs.Count == 0) inputs = [new InputDevice()];
        return this with
        {
            Version = defaults.Version,
            Inputs = inputs,
            ActivePlayer = Math.Clamp(ActivePlayer, 0, inputs.Count - 1),
            OutputDevice = OutputDevice ?? "",
            RecordMode = Enum.IsDefined(RecordMode) ? RecordMode : RecordMode.Both,
            RecordFolder = RecordFolder ?? "",
            SongFolders = SongFolders?.Where(f => !string.IsNullOrWhiteSpace(f)).Distinct().ToList() ?? [],
            AvOffsets = AvOffsets ?? new(),
            Frames = Frames is >= 16 and <= 8192 ? Frames : defaults.Frames,
            UiScale = UiScale is >= 0.5f and <= 3f ? UiScale : defaults.UiScale,
        };
    }
}
