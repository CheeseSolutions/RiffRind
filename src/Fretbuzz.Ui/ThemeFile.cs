using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Text.Json;

namespace Fretbuzz.Ui;

/// <summary>
/// A <see cref="Theme"/> as a file a person edits: one JSON object, a property per token under the theme's own
/// names (any case). Colours are "#RRGGBB" or "#RRGGBBAA", sizes are numbers in layout units, <c>Seats</c> is a list
/// of colours, <c>Effects</c> and <c>EffectFamilies</c> are objects of colours. A file names only what it changes:
/// everything else stays as in the theme it is read over, so a file written for an older build still reads.
/// The string colours are not a theme's: they are chosen with the colour-blind setting.
/// </summary>
public static class ThemeFile
{
    private static readonly Dictionary<string, PropertyInfo> Tokens = typeof(Theme).GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p.CanWrite && Kind(p.PropertyType) is not null).ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);

    private static string? Kind(Type type) =>
        type == typeof(Vector4) ? "colour" : type == typeof(float) ? "number" : type == typeof(bool) ? "true or false" : type == typeof(IReadOnlyList<Vector4>) ? "colours"
        : type == typeof(IReadOnlyDictionary<string, Vector4>) ? "named colours" : null;

    /// <summary>
    /// <paramref name="json"/> read over <paramref name="basis"/>. What can't be read is left as it was and named in
    /// <paramref name="problems"/> (a line each, in plain words): a theme being edited never takes the screen away.
    /// </summary>
    public static Theme Read(string json, Theme basis, List<string>? problems = null)
    {
        JsonDocument document;
        try { document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }); }
        catch (JsonException e)
        {
            problems?.Add($"not JSON (line {e.LineNumber + 1}): {e.Message}");
            return basis;
        }
        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                problems?.Add("a theme is one JSON object");
                return basis;
            }
            var theme = basis with { }; // a copy: the tokens are set on it
            foreach (var entry in document.RootElement.EnumerateObject())
            {
                if (entry.Name.Equals("Name", StringComparison.OrdinalIgnoreCase)) continue; // for people
                if (!Tokens.TryGetValue(entry.Name, out var token)) { problems?.Add($"{entry.Name}: no such token"); continue; }
                if (Value(entry.Value, token.PropertyType, token.GetValue(theme)) is { } value) token.SetValue(theme, value);
                else problems?.Add($"{entry.Name}: not a {Kind(token.PropertyType)}");
            }
            return theme;
        }
    }

    private static object? Value(JsonElement json, Type type, object? current)
    {
        if (type == typeof(float)) return json.ValueKind == JsonValueKind.Number && json.TryGetSingle(out var number) && float.IsFinite(number) ? number : null;
        if (type == typeof(bool)) return json.ValueKind is JsonValueKind.True or JsonValueKind.False ? json.GetBoolean() : null;
        if (type == typeof(Vector4)) return Color(json);
        if (type == typeof(IReadOnlyList<Vector4>))
        {
            if (json.ValueKind != JsonValueKind.Array) return null;
            var list = new List<Vector4>();
            foreach (var item in json.EnumerateArray())
            {
                if (Color(item) is not { } color) return null;
                list.Add(color);
            }
            return list.Count > 0 ? list : null;
        }
        if (json.ValueKind != JsonValueKind.Object) return null;
        // Named colours: the file's over the ones there are.
        var named = new Dictionary<string, Vector4>((IReadOnlyDictionary<string, Vector4>)current!);
        foreach (var item in json.EnumerateObject())
        {
            if (Color(item.Value) is not { } color) return null;
            named[item.Name] = color;
        }
        return named;
    }

    private static Vector4? Color(JsonElement json) => json.ValueKind == JsonValueKind.String ? Color(json.GetString()) : null;

    /// <summary>"#RRGGBB" or "#RRGGBBAA" as a colour; null when it is neither.</summary>
    public static Vector4? Color(string? text)
    {
        if (text is not ['#', ..] || text.Length is not (7 or 9) || !uint.TryParse(text.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value)) return null;
        if (text.Length == 7) value = value << 8 | 0xFF;
        return new Vector4((value >> 24 & 0xFF) / 255f, (value >> 16 & 0xFF) / 255f, (value >> 8 & 0xFF) / 255f, (value & 0xFF) / 255f);
    }

    public static string Color(Vector4 color)
    {
        static int Byte(float v) => (int)MathF.Round(Math.Clamp(v, 0, 1) * 255);
        var rgb = $"#{Byte(color.X):X2}{Byte(color.Y):X2}{Byte(color.Z):X2}";
        return Byte(color.W) == 255 ? rgb : rgb + Byte(color.W).ToString("X2", CultureInfo.InvariantCulture);
    }

    /// <summary>Every token of <paramref name="theme"/> as a file: the one to start a theme of one's own from.</summary>
    public static string Write(Theme theme, string name)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            json.WriteStartObject();
            json.WriteString("Name", name);
            // In the order the theme declares them: related tokens stay together.
            foreach (var token in typeof(Theme).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => Tokens.ContainsValue(p)))
            {
                switch (token.GetValue(theme))
                {
                    case bool flag: json.WriteBoolean(token.Name, flag); break;
                    case float number: json.WriteNumber(token.Name, MathF.Round(number, 3)); break;
                    case Vector4 color: json.WriteString(token.Name, Color(color)); break;
                    case IReadOnlyList<Vector4> colors:
                        json.WriteStartArray(token.Name);
                        foreach (var color in colors) json.WriteStringValue(Color(color));
                        json.WriteEndArray();
                        break;
                    case IReadOnlyDictionary<string, Vector4> named:
                        json.WriteStartObject(token.Name);
                        foreach (var (key, color) in named.OrderBy(n => n.Key, StringComparer.Ordinal)) json.WriteString(key, Color(color));
                        json.WriteEndObject();
                        break;
                }
            }
            json.WriteEndObject();
        }
        return System.Text.Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }
}
