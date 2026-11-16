using System.Text.Json;
using Fretbuzz.Dsp;

namespace Fretbuzz.App;

/// <summary>Factory presets plus the user's, stored one per file in ~/.config/fretbuzz/presets.</summary>
internal sealed class PresetStore(string directory)
{
    public static string DefaultDirectory => Path.Combine(Path.GetDirectoryName(Settings.DefaultPath)!, "presets");

    public IReadOnlyList<Preset> User { get; private set; } = [];

    public static readonly IReadOnlyList<Preset> Factory =
    [
        new("Clean", Chain(("comp", "compressor", [("threshold", -24), ("ratio", 3), ("makeup", 4)]),
            ("eq", "eq", [("lowcut", 70), ("highgain", 2)]), ("reverb", "reverb", [("mix", 15), ("decay", 1.5f)]))),
        new("Crunch", Chain(("gate", "gate", [("threshold", -48)]), ("od", "overdrive", [("drive", 22), ("tone", 55)]),
            ("eq", "eq", [("lowcut", 80), ("midgain", 3), ("midfreq", 900)]), ("reverb", "reverb", [("mix", 12)]))),
        new("Lead", Chain(("gate", "gate", [("threshold", -48)]), ("comp", "compressor", [("threshold", -30), ("ratio", 4)]),
            ("dist", "distortion", [("drive", 36), ("tone", 60)]), ("delay", "delay", [("time", 380), ("feedback", 30), ("mix", 25)]),
            ("reverb", "reverb", [("mix", 18)]))),
        // Pick a model and an IR in the amp and cab blocks (files aren't shipped: TONE3000 captures have their own licenses).
        new("Amp + cab", Chain(("gate", "gate", [("threshold", -48)]), ("amp", "amp", []), ("cab", "cab", []),
            ("eq", "eq", []), ("reverb", "reverb", [("mix", 12)]))),
        new("Fuzz", Chain(("fuzz", "fuzz", [("drive", 40), ("tone", 45)]), ("eq", "eq", [("midgain", 4), ("midfreq", 700)]))),
        new("Ambient", Chain(("chorus", "chorus", [("mix", 40)]), ("delay", "delay", [("time", 600), ("feedback", 55), ("mix", 35), ("pingpong", 1)]),
            ("reverb", "reverb", [("decay", 6), ("mix", 45), ("predelay", 30)]))),
    ];

    private static ChainSpec Chain(params (string Id, string Type, (string, float)[] Params)[] blocks) => new()
    {
        Blocks = [.. blocks.Select(b => new BlockSpec { Id = b.Id, Type = b.Type, Params = b.Params.ToDictionary(p => p.Item1, p => p.Item2) })],
    };

    public string? Refresh()
    {
        var list = new List<Preset>();
        string? error = null;
        if (Directory.Exists(directory))
            foreach (var file in Directory.EnumerateFiles(directory, "*.json").Order(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    var preset = JsonSerializer.Deserialize(File.ReadAllText(file), SettingsJson.Default.Preset);
                    if (preset?.Chain is not null) list.Add(preset with { Name = Path.GetFileNameWithoutExtension(file) });
                }
                catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
                {
                    error = $"Skipped preset {Path.GetFileName(file)}: {e.Message}";
                }
            }
        User = list;
        return error;
    }

    public void Save(Preset preset)
    {
        Directory.CreateDirectory(directory);
        var path = PathOf(preset.Name);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(preset, SettingsJson.Default.Preset));
        File.Move(path + ".tmp", path, overwrite: true);
        Refresh();
    }

    public void Delete(string name)
    {
        File.Delete(PathOf(name));
        Refresh();
    }

    /// <summary>A file name from the preset name (characters invalid in file names replaced).</summary>
    private string PathOf(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string([.. name.Trim().Select(c => invalid.Contains(c) || c == '/' || c == '\\' ? '_' : c)]);
        return Path.Combine(directory, safe + ".json");
    }
}
