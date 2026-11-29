namespace Fretbuzz.Ui;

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
        ["ui.strip.start"] = "Left / Right: start  ·  Select: move the end",
        ["ui.strip.end"] = "Left / Right: end  ·  Select: move the start",
    };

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
