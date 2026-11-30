using System.Text.Json;
using Fretbuzz.Audio.Engine;

namespace Fretbuzz.AppCore;

/// <summary>
/// The tone library (docs/flows.md, Studio): built-in tones plus the user's own, one file each in a folder
/// (<see cref="AppPaths.TonesDirectory"/>). An own tone with a built-in tone's name stands in for it (an edited
/// built-in tone); deleting it brings the built-in one back. Changes are in memory at once and written shortly
/// after (<see cref="SaveIfDue"/>): a slider being dragged changes a tone many times a second. One thread (the UI's).
/// </summary>
public sealed class ToneLibrary(string directory)
{
    private const double SaveDelaySeconds = 0.5;
    private readonly List<Tone> _user = [];
    private readonly HashSet<string> _dirty = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<Tone>? _all;
    private double _saveAt = double.PositiveInfinity;

    /// <summary>The user's own tones.</summary>
    public IReadOnlyList<Tone> User => _user;
    /// <summary>Counts up whenever the list of tones (not a chain in it) changes.</summary>
    public int Version { get; private set; }
    /// <summary>Why the last write or delete failed, or null.</summary>
    public Problem? Problem { get; private set; }

    public static readonly IReadOnlyList<Tone> Factory =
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
        new("Bass", Chain(("comp", "compressor", [("threshold", -26), ("ratio", 4), ("makeup", 4)]),
            ("eq", "eq", [("lowcut", 35), ("midgain", 2), ("midfreq", 800)]))),
        new("Fuzz", Chain(("fuzz", "fuzz", [("drive", 40), ("tone", 45)]), ("eq", "eq", [("midgain", 4), ("midfreq", 700)]))),
        new("Ambient", Chain(("chorus", "chorus", [("mix", 40)]), ("delay", "delay", [("time", 600), ("feedback", 55), ("mix", 35), ("pingpong", 1)]),
            ("reverb", "reverb", [("decay", 6), ("mix", 45), ("predelay", 30)]))),
    ];

    private static ChainSpec Chain(params (string Id, string Type, (string, float)[] Params)[] blocks) => new()
    {
        Blocks = [.. blocks.Select(b => new BlockSpec { Id = b.Id, Type = b.Type, Params = b.Params.ToDictionary(p => p.Item1, p => p.Item2) })],
    };

    /// <summary>Every tone by name: the user's, and the built-in ones no own tone stands in for.</summary>
    public IReadOnlyList<Tone> All => _all ??=
        [.. _user.Concat(Factory.Where(f => !IsUser(f.Name))).OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)];

    public Tone? Find(string name)
    {
        foreach (var t in _user) if (Same(t.Name, name)) return t;
        foreach (var t in Factory) if (Same(t.Name, name)) return t;
        return null;
    }

    public bool IsUser(string name) => _user.Any(t => Same(t.Name, name));
    public static bool IsFactory(string name) => Factory.Any(t => Same(t.Name, name));
    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static double Now => Environment.TickCount64 / 1000.0;

    /// <summary>Reads the folder. Returns what couldn't be read, or null.</summary>
    public Problem? Refresh()
    {
        Problem? problem = null;
        _user.Clear();
        if (Directory.Exists(directory))
            foreach (var file in Directory.EnumerateFiles(directory, "*.json").Order(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    var tone = JsonSerializer.Deserialize(File.ReadAllText(file), AppCoreJson.Default.Tone);
                    if (tone?.Chain is null) continue;
                    var name = string.IsNullOrWhiteSpace(tone.Name) ? Path.GetFileNameWithoutExtension(file) : tone.Name.Trim();
                    if (!IsUser(name)) _user.Add(new Tone(name, Tone.Sanitize(tone.Chain)));
                }
                catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
                {
                    problem = new Problem(ProblemKind.ToneSkipped, e.Message, file);
                }
            }
        Listed();
        return problem;
    }

    private void Listed()
    {
        _all = null;
        Version++;
    }

    /// <summary>Adds a tone or replaces the one of that name (an edit). Written shortly after.</summary>
    public void Set(Tone tone)
    {
        tone = tone with { Chain = tone.Chain.Stored() }; // never a host's wiring
        var index = _user.FindIndex(t => Same(t.Name, tone.Name));
        if (index >= 0)
        {
            _user[index] = tone;
            _all = null; // the same names, another chain
        }
        else
        {
            _user.Add(tone);
            Listed();
        }
        _dirty.Add(tone.Name);
        _saveAt = Now + SaveDelaySeconds;
    }

    /// <summary>A name no tone has yet, from <paramref name="wanted"/> ("Crunch" → "Crunch 2").</summary>
    public string FreeName(string wanted)
    {
        wanted = wanted.Trim();
        if (wanted.Length == 0) wanted = "Tone";
        if (Find(wanted) is not { } taken) return wanted;
        wanted = taken.Name; // as it is spelled
        for (var n = 2; ; n++)
            if (Find($"{wanted} {n}") is null) return $"{wanted} {n}";
    }

    /// <summary>Deletes an own tone (a built-in one of the same name comes back). False for built-in tones.</summary>
    public bool Delete(string name)
    {
        var index = _user.FindIndex(t => Same(t.Name, name));
        if (index < 0) return false;
        _user.RemoveAt(index);
        _dirty.Remove(name);
        Listed();
        try { File.Delete(PathOf(name)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Problem = new Problem(ProblemKind.ToneNotDeleted, e.Message); }
        return true;
    }

    /// <summary>Renames an own tone; a built-in tone gets an own copy under the new name. False when the name is taken or empty.</summary>
    public bool Rename(string name, string to)
    {
        to = to.Trim();
        if (to.Length == 0 || Find(name) is not { } tone) return false;
        if (Same(name, to)) return true;
        if (Find(to) is not null) return false;
        Delete(name);
        Set(new Tone(to, tone.Chain));
        return true;
    }

    /// <summary>Call regularly (every frame): writes edited tones once they have settled.</summary>
    public void SaveIfDue()
    {
        if (Now >= _saveAt) Flush();
    }

    /// <summary>Writes edited tones now.</summary>
    public void Flush()
    {
        _saveAt = double.PositiveInfinity;
        try
        {
            foreach (var name in _dirty.ToArray())
            {
                if (_user.FirstOrDefault(t => Same(t.Name, name)) is { } tone)
                {
                    Directory.CreateDirectory(directory);
                    var path = PathOf(tone.Name);
                    File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(tone, AppCoreJson.Default.Tone));
                    File.Move(path + ".tmp", path, overwrite: true);
                }
                _dirty.Remove(name);
            }
            Problem = null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Problem = new Problem(ProblemKind.ToneNotSaved, e.Message);
            _saveAt = Now + 10;
        }
    }

    /// <summary>A file name from the tone's name (characters invalid in file names replaced).</summary>
    private string PathOf(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string([.. name.Trim().Select(c => invalid.Contains(c) || c == '/' || c == '\\' ? '_' : c)]);
        return Path.Combine(directory, safe + ".json");
    }
}
