using System.Text.Json;
using System.Text.Json.Serialization;
using Fretbuzz.Analysis;
using Fretbuzz.Audio;

namespace Fretbuzz.App;

/// <summary>
/// User settings, persisted as JSON in the user config directory (~/.config/fretbuzz on Linux).
/// Treated as immutable (changed with <c>with</c>); the setters are public only because the JSON source
/// generator would otherwise assign defaults to init-only members missing from an older file.
/// </summary>
public sealed record Settings
{
    public int Version { get; set; } = 1;
    public BackendKind Backend { get; set; } = BackendKind.PipeWire;
    public string InputDevice { get; set; } = "";
    public int InputChannel { get; set; }
    public string OutputDevice { get; set; } = "";
    /// <summary>64 frames by default: ≈ 7 ms guitar → wired output on the reference machine (S6).</summary>
    public int Frames { get; set; } = 64;
    public float InputGainDb { get; set; }
    public float OutputVolumeDb { get; set; } = -12f;
    public bool Mute { get; set; }
    /// <summary>Start the engine on launch when devices are configured.</summary>
    public bool AutoStart { get; set; } = true;

    // Tuner (M2)
    public string TuningId { get; set; } = TuningPresets.Default.Id;
    public float ReferenceA { get; set; } = 440f;
    public bool Chromatic { get; set; }
    public bool TunerMutesOutput { get; set; } = true;
    public IReadOnlyList<CustomTuningData> CustomTunings { get; set; } = [];

    // Records compare lists by reference; settings compare by content.
    public bool Equals(Settings? other) =>
        other is not null && EqualityContract == other.EqualityContract &&
        Plain() == other.Plain() &&
        CustomTunings.SequenceEqual(other.CustomTunings);

    public override int GetHashCode() => HashCode.Combine(Plain(), CustomTunings.Count);

    private (int, BackendKind, string, int, string, int, float, float, bool, bool, string, float, bool, bool) Plain() =>
        (Version, Backend, InputDevice, InputChannel, OutputDevice, Frames, InputGainDb, OutputVolumeDb, Mute, AutoStart,
         TuningId, ReferenceA, Chromatic, TunerMutesOutput);

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "fretbuzz", "settings.json");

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
        File.WriteAllText(temp, JsonSerializer.Serialize(this, SettingsJson.Default.Settings));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>
    /// Repairs what a hand-edited file set to null or out of range, so the rest of the app can rely on sane values.
    /// </summary>
    private Settings Normalized()
    {
        var defaults = new Settings();
        return this with
        {
            InputDevice = InputDevice ?? "",
            OutputDevice = OutputDevice ?? "",
            TuningId = string.IsNullOrEmpty(TuningId) ? defaults.TuningId : TuningId,
            ReferenceA = ReferenceA is >= 400 and <= 480 ? ReferenceA : defaults.ReferenceA,
            Frames = Frames is >= 16 and <= 8192 ? Frames : defaults.Frames,
            CustomTunings = CustomTunings?.Where(c => c is not null && !string.IsNullOrWhiteSpace(c.Name)).ToList() ?? [],
        };
    }

    public EngineConfig ToEngineConfig() => new()
    {
        Backend = (int)Backend,
        Frames = Frames,
        InputChannel = InputChannel,
        InputDevice = InputDevice,
        OutputDevice = OutputDevice,
    };
}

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

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(Settings))]
internal sealed partial class SettingsJson : JsonSerializerContext;
