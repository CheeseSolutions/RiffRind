using System.Text.Json;

namespace Fretbuzz.AppCore;

/// <summary>
/// What amp models and cabinet IRs are called on screen (docs/flows.md, Studio): the name the user gave the file,
/// else the name inside a model's own metadata, else the file name tidied up. The detail line says what it is (the
/// modelled gear and who captured it, or the folder it is in). One thread (the UI's); files are looked at once.
/// </summary>
public sealed class ResourceNames(SettingsStore settings)
{
    private readonly Dictionary<string, (string Name, string Detail)> _read = new(StringComparer.Ordinal);

    /// <summary>The name to show for a file.</summary>
    public string Name(string path) =>
        settings.Machine.ResourceNames.TryGetValue(path, out var given) && given.Length > 0 ? given : Read(path).Name;

    /// <summary>What the file is, for a second line: gear and author of a model, else its folder below <paramref name="root"/>.</summary>
    public string Detail(string path, string root)
    {
        var detail = Read(path).Detail;
        if (detail.Length > 0) return detail;
        try { return Path.GetDirectoryName(Path.GetRelativePath(root, path)) ?? ""; }
        catch (ArgumentException) { return ""; }
    }

    /// <summary>Gives a file another name on screen; empty goes back to its own.</summary>
    public void Rename(string path, string name)
    {
        name = name.Trim();
        var machine = settings.Machine;
        var names = new Dictionary<string, string>(machine.ResourceNames);
        if (name.Length == 0 || name == Read(path).Name) names.Remove(path); else names[path] = name;
        settings.Set(machine with { ResourceNames = names });
    }

    private (string Name, string Detail) Read(string path)
    {
        if (_read.TryGetValue(path, out var known)) return known;
        var result = (Name: Tidy(Path.GetFileNameWithoutExtension(path)), Detail: "");
        if (path.EndsWith(".nam", StringComparison.OrdinalIgnoreCase) && Metadata(path) is { } meta)
        {
            using (meta)
            {
                var root = meta.RootElement;
                if (Text(root, "name") is { Length: > 0 } name) result.Name = Tidy(name);
                var gear = Text(root, "gear_make") ?? "";
                if (Text(root, "gear_model") is { Length: > 0 } model && !gear.Contains(model, StringComparison.OrdinalIgnoreCase)) gear = $"{gear} {model}".Trim();
                var kind = Text(root, "gear_type") switch
                {
                    "amp" => "amp", "amp_cab" => "amp + cab", "pedal" => "pedal", "pedal_amp" => "pedal + amp", "preamp" => "preamp", "studio" => "studio", _ => "",
                };
                var by = Text(root, "modeled_by") is { Length: > 0 } author ? $"by {author}" : "";
                result.Detail = string.Join(" · ", new[] { gear, kind, by }.Where(p => p.Length > 0));
            }
        }
        _read[path] = result;
        return result;
    }

    private static string? Text(JsonElement root, string property) =>
        root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>Underscores and runs of spaces out of a name.</summary>
    private static string Tidy(string name) => string.Join(' ', name.Replace('_', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// The "metadata" object of a .nam file. The file is megabytes of weights with the metadata near its start, so
    /// only the start is read.
    /// </summary>
    private static JsonDocument? Metadata(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            var buffer = new byte[16384];
            var n = file.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            var text = System.Text.Encoding.UTF8.GetString(buffer, 0, n);
            var at = text.IndexOf("\"metadata\"", StringComparison.Ordinal);
            var open = at < 0 ? -1 : text.IndexOf('{', at);
            if (open < 0) return null;
            // The matching brace, skipping strings.
            int depth = 0, i = open;
            for (var inString = false; i < text.Length; i++)
            {
                var c = text[i];
                if (inString) { if (c == '\\') i++; else if (c == '"') inString = false; }
                else if (c == '"') inString = true;
                else if (c == '{') depth++;
                else if (c == '}' && --depth == 0) break;
            }
            return i < text.Length ? JsonDocument.Parse(text.AsMemory(open, i - open + 1)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }
}
