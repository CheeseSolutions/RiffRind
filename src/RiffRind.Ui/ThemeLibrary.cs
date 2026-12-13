using System.Numerics;
using System.Reflection;

namespace RiffRind.Ui;

/// <summary>
/// The themes there are to choose from: the built-in one (the empty name) and every <c>*.json</c> in a folder
/// (<see cref="ThemeFile"/>), by its file's name. The chosen file is looked at again a few times a second, so a theme
/// changes on screen as its file is saved: a broken file keeps what could be read and says what couldn't.
/// </summary>
public sealed class ThemeLibrary(string folder)
{
    /// <summary>The built-in theme's name in settings.</summary>
    public const string BuiltIn = "";
    private const double CheckSeconds = 0.25;

    private readonly List<string> _problems = [];
    private string[] _names = [];
    private string _chosen = BuiltIn;
    private DateTime _read, _listed;
    private double _sinceCheck = CheckSeconds;
    private bool _started;

    public string Folder { get; } = folder;
    /// <summary>The built-in look a theme file is read over: the variant's theme (Dark, Light or High contrast).</summary>
    public Theme Basis
    {
        get => _basis;
        set { if (!ReferenceEquals(value, _basis)) { _basis = value; _started = false; } }
    }
    private Theme _basis = Theme.Dark;
    /// <summary>The chosen theme over <see cref="Basis"/>, with the standard string colours.</summary>
    public Theme Current { get; private set; } = Theme.Dark;
    /// <summary>The files' names without ".json", in order; the built-in theme is not among them.</summary>
    public IReadOnlyList<string> Names => _names;
    /// <summary>What the chosen file has that couldn't be read, a line each; empty when all of it was.</summary>
    public IReadOnlyList<string> Problems => _problems;

    public string FileOf(string name) => Path.Combine(Folder, name + ".json");

    /// <summary>
    /// Once a frame: <paramref name="chosen"/> is the setting. True when <see cref="Current"/> or <see cref="Names"/>
    /// changed (another theme was chosen, its file was saved, a file came or went).
    /// </summary>
    public bool Update(string chosen, double dt)
    {
        var changed = !_started || chosen != _chosen;
        _sinceCheck += dt;
        if (!changed && _sinceCheck < CheckSeconds) return false;
        _sinceCheck = 0;
        _started = true;
        var listed = Directory.Exists(Folder) ? Directory.GetLastWriteTimeUtc(Folder) : default;
        if (listed != _listed || changed)
        {
            _listed = listed;
            var names = Directory.Exists(Folder)
                ? Directory.GetFiles(Folder, "*.json").Select(f => Path.GetFileNameWithoutExtension(f)!).Order(StringComparer.OrdinalIgnoreCase).ToArray()
                : [];
            if (!names.AsSpan().SequenceEqual(_names)) { _names = names; changed = true; }
        }
        var written = chosen != BuiltIn && File.Exists(FileOf(chosen)) ? File.GetLastWriteTimeUtc(FileOf(chosen)) : default;
        if (!changed && written == _read) return false;
        _chosen = chosen;
        _read = written;
        _problems.Clear();
        Current = _basis;
        if (chosen == BuiltIn) return true;
        try { Current = ThemeFile.Read(File.ReadAllText(FileOf(chosen)), _basis, _problems); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _problems.Add(e.Message); }
        return true;
    }

    /// <summary>Writes <paramref name="theme"/> with every token as a file to start one's own from; its name, or null when it couldn't be written.</summary>
    public string? Export(Theme theme, string name)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var free = name;
            for (var n = 2; File.Exists(FileOf(free)); n++) free = $"{name} {n}";
            File.WriteAllText(FileOf(free), ThemeFile.Write(theme, free));
            return free;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// A theme for testing, not for eyes: every colour token a loud colour of its own, so anything on screen still in
    /// the look of <paramref name="basis"/> is a colour that doesn't come from the theme.
    /// </summary>
    public static Theme Loud(Theme basis)
    {
        var theme = basis with { };
        var k = 0;
        foreach (var token in typeof(Theme).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.CanWrite && p.PropertyType == typeof(Vector4)))
        {
            var was = (Vector4)token.GetValue(theme)!;
            // Hues by the golden angle; dark tokens stay darker than light ones, so text stays readable.
            var hue = k++ * 0.618034f % 1 * 6;
            var value = 0.35f + 0.65f * Math.Max(was.X, Math.Max(was.Y, was.Z));
            float Channel(float shift) => value * (1 - Math.Clamp(MathF.Abs((hue + shift) % 6 - 3) - 1, 0, 1));
            token.SetValue(theme, new Vector4(Channel(3), Channel(1), Channel(5), was.W));
        }
        return theme;
    }
}
