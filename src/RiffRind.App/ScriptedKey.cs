using System.Text;
using RiffRind.Render;

namespace RiffRind.App;

/// <summary>
/// One step of RIFFRIND_KEYS, as the window would have sent it:
/// <list type="bullet">
/// <item><c>down</c>, <c>enter</c>: a key by its name (<see cref="Key"/>), pressed and released;</item>
/// <item><c>ctrl+a</c>, <c>ctrl+shift+left</c>: the same with modifiers held (<see cref="KeyMods"/>);</item>
/// <item><c>text:abc</c>: typed characters (no comma: it separates the steps);</item>
/// <item><c>hold:q</c>: a key by its place (<see cref="Scan"/>), pressed and kept down: a note key held for a still.</item>
/// </list>
/// </summary>
internal readonly record struct ScriptedKey(Key Key, Scan Scan, KeyMods Mods, bool Hold, string? Text)
{
    private const string HoldPrefix = "hold:", TextPrefix = "text:";

    public static ScriptedKey[] Parse(IEnumerable<string> steps) => [.. steps.Select(Parse)];

    public static ScriptedKey Parse(string step)
    {
        if (step.StartsWith(TextPrefix, StringComparison.OrdinalIgnoreCase)) return new(Key.None, Scan.None, KeyMods.None, false, step[TextPrefix.Length..]);
        if (step.StartsWith(HoldPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var name = step[HoldPrefix.Length..];
            return new(Enum.TryParse<Key>(name, true, out var k) ? k : Key.None, Enum.Parse<Scan>(name, ignoreCase: true), KeyMods.None, true, null);
        }
        var parts = step.Split('+', StringSplitOptions.TrimEntries);
        var mods = KeyMods.None;
        foreach (var mod in parts.AsSpan(0, parts.Length - 1)) mods |= Enum.Parse<KeyMods>(mod, ignoreCase: true);
        return new(Enum.Parse<Key>(parts[^1], ignoreCase: true), Scan.None, mods, false, null);
    }

    public void Press(IWindowEvents events)
    {
        if (Text is not null)
        {
            foreach (var rune in Text.EnumerateRunes()) events.Handle(new InputEvent { Kind = InputKind.Text, Char = rune });
            return;
        }
        events.Handle(new InputEvent { Kind = InputKind.KeyDown, Key = Key, Scan = Scan, Mods = Mods });
        if (!Hold) events.Handle(new InputEvent { Kind = InputKind.KeyUp, Key = Key, Scan = Scan, Mods = Mods });
    }
}
