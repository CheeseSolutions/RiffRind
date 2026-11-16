using System.Text.Json;
using System.Text.Json.Serialization;
using Fretbuzz.Audio;

namespace Fretbuzz.App;

/// <summary>User settings, persisted as JSON in the user config directory (~/.config/fretbuzz on Linux).</summary>
public sealed record Settings
{
    public int Version { get; init; } = 1;
    public BackendKind Backend { get; init; } = BackendKind.PipeWire;
    public string InputDevice { get; init; } = "";
    public int InputChannel { get; init; }
    public string OutputDevice { get; init; } = "";
    /// <summary>64 frames by default: ≈ 7 ms guitar → wired output on the reference machine (S6).</summary>
    public int Frames { get; init; } = 64;
    public float InputGainDb { get; init; }
    public float OutputVolumeDb { get; init; } = -12f;
    public bool Mute { get; init; }
    /// <summary>Start the engine on launch when devices are configured.</summary>
    public bool AutoStart { get; init; } = true;

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "fretbuzz", "settings.json");

    /// <summary>Loads settings; returns defaults if the file is missing or unreadable.</summary>
    public static Settings Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return new Settings();
            return JsonSerializer.Deserialize(File.ReadAllText(path), SettingsJson.Default.Settings) ?? new Settings();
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

    public EngineConfig ToEngineConfig() => new()
    {
        Backend = (int)Backend,
        Frames = Frames,
        InputChannel = InputChannel,
        InputDevice = InputDevice,
        OutputDevice = OutputDevice,
    };
}

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(Settings))]
internal sealed partial class SettingsJson : JsonSerializerContext;
