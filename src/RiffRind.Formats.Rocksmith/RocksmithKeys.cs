using System.Text.Json;

namespace RiffRind.Formats.Rocksmith;

/// <summary>
/// The AES keys Rocksmith 2014 archives are encrypted with. RiffRind doesn't ship them (PLAN §2): the user puts them in
/// <c>~/.config/CheeseHub/RiffRind/rocksmith-keys.json</c> as hex strings:
/// <code>{ "psarc": "64 hex digits", "sngPc": "64 hex digits", "sngMac": "64 hex digits (optional)" }</code>
/// </summary>
public sealed record RocksmithKeys(byte[] Psarc, byte[]? SngPc, byte[]? SngMac)
{
    /// <summary>
    /// In the app's default configuration folder (the user's application data: $XDG_CONFIG_HOME or ~/.config on Linux,
    /// %APPDATA% on Windows), the same folder <c>AppPaths.Default</c> uses.
    /// </summary>
    public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CheeseHub", "RiffRind", "rocksmith-keys.json");

    /// <summary>Reads the key file; on failure <paramref name="error"/> says what's wrong in user terms.</summary>
    public static RocksmithKeys? Load(string path, out string? error)
    {
        error = null;
        if (!File.Exists(path))
        {
            error = $"Rocksmith songs need the Rocksmith 2014 keys, which RiffRind doesn't include. Put them in {path} " +
                    "as {\"psarc\": \"...\", \"sngPc\": \"...\", \"sngMac\": \"...\"} (64 hex digits each; sngMac is only needed for Mac files).";
            return null;
        }
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var root = doc.RootElement;
            var psarc = Hex(root, "psarc", required: true, ref error);
            var pc = Hex(root, "sngPc", required: false, ref error);
            var mac = Hex(root, "sngMac", required: false, ref error);
            if (error is not null) { error = $"{path}: {error}"; return null; }
            return new RocksmithKeys(psarc!, pc, mac);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            error = $"{path}: {e.Message}";
            return null;
        }
    }

    /// <summary>
    /// Takes the key file at <paramref name="from"/> (wherever the user keeps it) into <paramref name="to"/> (the app's:
    /// <see cref="DefaultPath"/>), once it reads as keys. Returns the keys; on failure <paramref name="error"/> says
    /// what's wrong and nothing is replaced.
    /// </summary>
    public static RocksmithKeys? Install(string from, string to, out string? error)
    {
        var keys = Load(from, out error);
        if (keys is null) return null;
        if (Path.GetFullPath(from) == Path.GetFullPath(to)) return keys;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(from, to, overwrite: true);
            return keys;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            error = $"{to}: {e.Message}";
            return null;
        }
    }

    private static byte[]? Hex(JsonElement root, string name, bool required, ref string? error)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null || value.GetString() is not { Length: > 0 } text)
        {
            if (required) error ??= $"\"{name}\" is missing";
            return null;
        }
        text = text.Replace(" ", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal);
        try
        {
            var bytes = Convert.FromHexString(text);
            if (bytes.Length == 32) return bytes;
            error ??= $"\"{name}\" has {bytes.Length} bytes, expected 32 (64 hex digits)";
        }
        catch (FormatException) { error ??= $"\"{name}\" isn't a hex string"; }
        return null;
    }
}
