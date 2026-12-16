namespace RiffRind.Ui;

/// <summary>
/// The string table: every text a screen shows is looked up by key, so a translation is another table. English is
/// built in; a key without an entry shows as the key itself (visible, not a crash).
/// </summary>
public sealed class Strings
{
    private readonly Dictionary<string, string> _texts = new()
    {
        ["ui.on"] = "On",
        ["ui.off"] = "Off",
        ["ui.hint.move"] = "Move",
        ["ui.hint.change"] = "Change",
        ["ui.hint.select"] = "Select",
        ["ui.hint.back"] = "Back",
        ["ui.list.add"] = "Add",
        ["ui.list.copy"] = "Make a copy",
        ["ui.list.edit"] = "Edit",
        ["ui.list.up"] = "Move up",
        ["ui.list.down"] = "Move down",
        ["ui.list.star"] = "Make it the default",
        ["ui.list.delete"] = "Delete",
        ["ui.frame.minimize"] = "Minimize",
        ["ui.frame.maximize"] = "Maximize",
        ["ui.frame.restore"] = "Restore",
        ["ui.frame.close"] = "Close",
        ["ui.key.updown"] = "Up / Down",
        ["ui.key.leftright"] = "Left / Right",
        ["ui.key.tab"] = "Tab",
        ["ui.key.enter"] = "Enter",
        ["ui.key.esc"] = "Esc",
        ["ui.strip.start"] = "Left / Right: start  ·  Select: move the end",
        ["ui.strip.end"] = "Left / Right: end  ·  Select: move the start",
    };

    /// <summary>
    /// A sentence of the table with its places filled in: "{name}" is replaced by the value called so, "{name:0.0}"
    /// by the value in that format (numbers the same on every machine). The one way the screens fill a sentence in;
    /// a place nothing was given for stays as written. (The views fill theirs without allocating: <c>ViewTexts.Fill</c>.)
    /// </summary>
    public static string Fill(string template, ReadOnlySpan<(string Name, object Value)> args)
    {
        if (args.IsEmpty || !template.Contains('{')) return template;
        var text = new System.Text.StringBuilder(template.Length + 16);
        for (var i = 0; i < template.Length;)
        {
            var open = template.IndexOf('{', i);
            var close = open < 0 ? -1 : template.IndexOf('}', open);
            if (close < 0) { text.Append(template, i, template.Length - i); break; }
            text.Append(template, i, open - i);
            var place = template.AsSpan(open + 1, close - open - 1);
            var colon = place.IndexOf(':');
            var name = colon < 0 ? place : place[..colon];
            var format = colon < 0 ? default : place[(colon + 1)..];
            var filled = false;
            foreach (var (argName, value) in args)
            {
                if (!name.SequenceEqual(argName)) continue;
                text.Append(value is IFormattable f ? f.ToString(format.IsEmpty ? null : format.ToString(), System.Globalization.CultureInfo.InvariantCulture) : value.ToString());
                filled = true;
                break;
            }
            if (!filled) text.Append(template, open, close - open + 1);
            i = close + 1;
        }
        return text.ToString();
    }

    /// <summary>
    /// The key of a sentence that counts something: <paramref name="key"/> with ".one" for exactly one and ".many"
    /// otherwise, so each number has a sentence of its own instead of "file(s)".
    /// </summary>
    public static string Counted(string key, long count) => count == 1 ? key + ".one" : key + ".many";

    public string this[string key] => _texts.TryGetValue(key, out var text) ? text : Fallback?.Invoke(key) ?? key;

    /// <summary>
    /// Asked for a key the table has no entry for: texts that are known only once the code that writes them has run
    /// (a lesson's words, written as the lesson is built). Entries in the table (a translation) come first.
    /// </summary>
    public Func<string, string?>? Fallback { get; set; }

    /// <summary>Adds or replaces entries (a screen's own texts, or a translation).</summary>
    public Strings Add(IEnumerable<KeyValuePair<string, string>> entries)
    {
        foreach (var (key, text) in entries) _texts[key] = text;
        return this;
    }

    public Strings Add(string key, string text)
    {
        _texts[key] = text;
        return this;
    }
}
