using System.Text.Json;
using System.Text.Json.Serialization;
using Fretbuzz.Analysis.Detection;
using Fretbuzz.Analysis.Recording;
using Fretbuzz.Engine;
using Fretbuzz.Game;
using Fretbuzz.Music;

namespace Fretbuzz.App;

/// <summary>
/// User settings, persisted as JSON in the user config directory (~/.config/fretbuzz on Linux).
/// Treated as immutable (changed with <c>with</c>); the setters are public only because the JSON source
/// generator would otherwise assign defaults to init-only members missing from an older file.
/// </summary>
public sealed record Settings : IPlaySettings
{
    /// <summary>2: several inputs (M3). Version 1 files had a single InputDevice/InputChannel/InputGainDb.</summary>
    public int Version { get; set; } = 2;
    public BackendKind Backend { get; set; } = BackendKind.PipeWire;
    /// <summary>One entry per input (player); at least one, at most <see cref="EngineAbi.MaxInputs"/>.</summary>
    public IReadOnlyList<InputSettings> Inputs { get; set; } = [new InputSettings()];
    public string OutputDevice { get; set; } = "";
    /// <summary>64 frames by default: ≈ 7 ms guitar → wired output on the reference machine (S6).</summary>
    public int Frames { get; set; } = 64;
    public float OutputVolumeDb { get; set; } = -12f;
    public bool Mute { get; set; }
    /// <summary>WASAPI: use shared mode (higher latency) when a device refuses exclusive mode.</summary>
    public bool AllowSharedMode { get; set; }
    /// <summary>Start the engine on launch when devices are configured.</summary>
    public bool AutoStart { get; set; } = true;

    // Tuner (M2)
    public string TuningId { get; set; } = TuningPresets.Default.Id;
    public float ReferenceA { get; set; } = 440f;
    public bool Chromatic { get; set; }
    public bool TunerMutesOutput { get; set; } = true;
    public IReadOnlyList<CustomTuningData> CustomTunings { get; set; } = [];
    /// <summary>Which input the tuner listens to.</summary>
    public int TunerInput { get; set; }

    // Recording (M5b)
    public RecordMode RecordMode { get; set; } = RecordMode.Both;
    /// <summary>Where takes go; empty means <see cref="DefaultRecordFolder"/>.</summary>
    public string RecordFolder { get; set; } = "";
    [JsonIgnore] public string RecordingFolder => string.IsNullOrWhiteSpace(RecordFolder) ? DefaultRecordFolder : RecordFolder;

    /// <summary>~/Music/Fretbuzz (the XDG music folder on Linux).</summary>
    public static string DefaultRecordFolder
    {
        get
        {
            var music = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
            if (string.IsNullOrEmpty(music)) music = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Music");
            return Path.Combine(music, "Fretbuzz");
        }
    }

    // Songs (M7)
    /// <summary>Extra song folders besides ~/Music/Fretbuzz/Songs and a Rocksmith 2014 install.</summary>
    public IReadOnlyList<string> SongFolders { get; set; } = [];
    /// <summary>Song backing audio level relative to the guitar (mixed in the engine before the master volume).</summary>
    public float SongVolumeDb { get; set; } = -6f;
    /// <summary>The library key of the song in the Play tab (restored at start).</summary>
    public string PlaySong { get; set; } = "";
    /// <summary>The track name chosen in the Play tab.</summary>
    public string PlayTrack { get; set; } = "";
    public Fretbuzz.Views.ViewSettings View { get; set; } = new();
    /// <summary>Verify what's played against the chart in the Play tab (M9).</summary>
    public bool Detection { get; set; } = true;
    public Strictness Strictness { get; set; } = Strictness.Lenient;
    /// <summary>Guitars calibrated for note detection (M9 stage 3); the Play tab uses <see cref="ActiveGuitar"/>.</summary>
    public List<GuitarProfile> Guitars { get; set; } = [];
    public string ActiveGuitar { get; set; } = "";
    [JsonIgnore] public GuitarProfile? Guitar => Guitars.FirstOrDefault(g => g.Name == ActiveGuitar) ?? Guitars.FirstOrDefault();

    /// <summary>Adds or replaces the profile with <paramref name="guitar"/>'s name and makes it active.</summary>
    public Settings WithGuitar(GuitarProfile guitar) =>
        this with { Guitars = [.. Guitars.Where(g => g.Name != guitar.Name), guitar], ActiveGuitar = guitar.Name };
    /// <summary>A/V latency offsets measured per output (<see cref="OutputKey"/>): a wireless speaker and a wired one differ.</summary>
    public Dictionary<string, AvOffsets> AvOffsets { get; set; } = new();
    /// <summary>Calibrate by strumming the guitar (exact timing) rather than pressing Space.</summary>
    public bool CalibrateWithGuitar { get; set; } = true;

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

    double IPlaySettings.AudioOffsetMs => CurrentAv.AudioMs;
    double IPlaySettings.VideoOffsetMs => CurrentAv.VideoMs;
    int IPlaySettings.DetectionInput => Inputs.Count == 0 ? -1 : Math.Clamp(TunerInput, 0, Inputs.Count - 1);

    public Settings WithAv(AvOffsets av) => this with { AvOffsets = new Dictionary<string, AvOffsets>(AvOffsets) { [OutputKey] = av } };

    // Version 1 fields, read for migration only (never written).
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? InputDevice { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int InputChannel { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public float InputGainDb { get; set; }

    // Records compare lists by reference; settings compare by content (the serialized form).
    public bool Equals(Settings? other) => other is not null && ToJson() == other.ToJson();
    public override int GetHashCode() => ToJson().GetHashCode(StringComparison.Ordinal);
    private string ToJson() => JsonSerializer.Serialize(this, SettingsJson.Default.Settings);

    /// <summary>The app's configuration folder (settings, caches, presets, model and IR libraries).</summary>
    public static string ConfigDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "fretbuzz");

    public static string DefaultPath => Path.Combine(ConfigDirectory, "settings.json");

    /// <summary>Loads settings; returns defaults if the file is missing or unreadable.</summary>
    public static Settings Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return new Settings();
            var loaded = JsonSerializer.Deserialize(File.ReadAllText(path), SettingsJson.Default.Settings);
            return loaded is null ? new Settings() : loaded.Normalized();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Ignoring unreadable settings {path}: {e.Message}");
            return new Settings();
        }
    }

    /// <summary>Writes atomically (temp file + rename) so a crash can't leave a half-written file.</summary>
    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, ToJson());
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>
    /// Repairs what a hand-edited file set to null or out of range, so the rest of the app can rely on sane values.
    /// </summary>
    private Settings Normalized()
    {
        var defaults = new Settings();
        var inputs = Inputs?.Where(i => i is not null).Take(EngineAbi.MaxInputs)
            .Select(i => i with { Device = i.Device ?? "", Channel = Math.Max(0, i.Channel), Chain = Sanitize(i.Chain) }).ToList() ?? [];
        if (Version < 2 && InputDevice is not null) inputs = [new InputSettings(InputDevice, Math.Max(0, InputChannel), InputGainDb)];
        if (inputs.Count == 0) inputs = [new InputSettings()];
        return this with
        {
            Version = defaults.Version,
            Inputs = inputs,
            InputDevice = null,
            InputChannel = 0,
            InputGainDb = 0,
            TunerInput = Math.Clamp(TunerInput, 0, inputs.Count - 1),
            OutputDevice = OutputDevice ?? "",
            RecordMode = Enum.IsDefined(RecordMode) ? RecordMode : RecordMode.Both,
            RecordFolder = RecordFolder ?? "",
            SongFolders = SongFolders?.Where(f => !string.IsNullOrWhiteSpace(f)).Distinct().ToList() ?? [],
            PlaySong = PlaySong ?? "",
            PlayTrack = PlayTrack ?? "",
            View = View ?? new(),
            AvOffsets = AvOffsets ?? new(),
            Strictness = Enum.IsDefined(Strictness) ? Strictness : Strictness.Lenient,
            Guitars = Guitars?.Where(g => g is not null && !string.IsNullOrWhiteSpace(g.Name))
                .Select(g => g with { Tuning = g.Tuning ?? [], Plucks = g.Plucks?.Where(p => p is not null).Select(p => p with { Partials = p.Partials ?? [] }).ToList() ?? [] })
                .ToList() ?? [],
            ActiveGuitar = ActiveGuitar ?? "",
            TuningId = string.IsNullOrEmpty(TuningId) ? defaults.TuningId : TuningId,
            ReferenceA = ReferenceA is >= 400 and <= 480 ? ReferenceA : defaults.ReferenceA,
            Frames = Frames is >= 16 and <= 8192 ? Frames : defaults.Frames,
            CustomTunings = CustomTunings?.Where(c => c is not null && !string.IsNullOrWhiteSpace(c.Name)).ToList() ?? [],
        };
    }

    private static ChainSpec? Sanitize(ChainSpec? chain) => chain is null ? null : new ChainSpec
    {
        Blocks = [.. (chain.Blocks ?? []).Where(b => b is not null && b.Type is not null)
            .Select(b => b with { Id = b.Id ?? "", Params = b.Params ?? [] })],
    };

    /// <summary>True when every input and the output have a device: enough to start on launch.</summary>
    public bool IsConfigured => OutputDevice.Length > 0 && Inputs.Count > 0 && Inputs.All(i => i.Device.Length > 0);

    public EngineConfig ToEngineConfig()
    {
        var config = new EngineConfig
        {
            Backend = (int)Backend,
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

    public Settings WithInput(int index, InputSettings input) =>
        this with { Inputs = [.. Inputs.Select((x, i) => i == index ? input : x)] };
}

/// <summary>One input (player): device, channel of that device, gain, effect chain.</summary>
public sealed record InputSettings(string Device = "", int Channel = 0, float GainDb = 0, ChainSpec? Chain = null)
{
    /// <summary>The chain (never null). Treat it as immutable: edits build a new one.</summary>
    [JsonIgnore] public ChainSpec Effects => Chain ?? new ChainSpec();
}

/// <summary>A named chain, stored as JSON in the presets directory (or built in).</summary>
public sealed record Preset(string Name, ChainSpec Chain);

/// <summary>A user-defined tuning as stored in settings: notes low to high, e.g. "D2 A2 D3 G3 B3 E4".</summary>
public sealed record CustomTuningData(string Name, Instrument Instrument, string Notes)
{
    /// <summary>Null if the stored notes don't parse (hand-edited file).</summary>
    public Tuning? ToTuning()
    {
        try { return Tuning.Parse(Name, Instrument, Notes, isCustom: true); }
        catch (FormatException) { return null; }
    }
}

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

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(Settings))]
[JsonSerializable(typeof(InputSettings))]
[JsonSerializable(typeof(Preset))]
internal sealed partial class SettingsJson : JsonSerializerContext;
