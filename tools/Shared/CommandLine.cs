using System.Globalization;

/// <summary>An option a developer tool takes: <c>--name</c>, followed by <see cref="Values"/> values.</summary>
internal sealed record Option(string Name, int Values = 0);

/// <summary>What was wrong with a command line, to print before the usage.</summary>
internal sealed class CommandLineException(string message) : Exception(message);

/// <summary>
/// The command line of a developer tool, read against the options it declares: an option and its values are taken
/// out, what is left are the positional arguments in their order. An option nobody declared is an error (a typo must
/// not run something else silently). An option with one value may also be written <c>--name=value</c>. Numbers are
/// read with the invariant culture. An option given twice counts the first time.
/// </summary>
internal sealed class CommandLine
{
    private readonly Dictionary<string, string[]> _given = [];
    private readonly HashSet<string> _declared = [];

    /// <summary>What is left when the options and their values are taken out, in the order given.</summary>
    public string[] Positionals { get; private set; } = [];

    /// <exception cref="CommandLineException">An option that isn't declared, or one without its values.</exception>
    public static CommandLine Parse(string[] args, IEnumerable<Option> options)
    {
        var line = new CommandLine();
        var known = options.ToDictionary(o => o.Name);
        line._declared.UnionWith(known.Keys);
        var positionals = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (!arg.StartsWith("--")) { positionals.Add(arg); continue; }
            var equals = arg.IndexOf('=');
            var name = equals < 0 ? arg : arg[..equals];
            if (!known.TryGetValue(name, out var option)) throw new CommandLineException($"unknown option {name}");
            string[] values;
            if (equals >= 0)
            {
                if (option.Values != 1) throw new CommandLineException($"{name} takes {(option.Values == 0 ? "no value" : $"{option.Values} values")}");
                values = [arg[(equals + 1)..]];
            }
            else
            {
                if (i + option.Values >= args.Length) throw new CommandLineException($"{name} needs {(option.Values == 1 ? "a value" : $"{option.Values} values")}");
                values = args[(i + 1)..(i + 1 + option.Values)];
                i += option.Values;
            }
            line._given.TryAdd(name, values);
        }
        line.Positionals = [.. positionals];
        return line;
    }

    public bool Has(string name) => _given.ContainsKey(Declared(name));

    /// <summary>The values of an option, or nothing when it wasn't given.</summary>
    public string[] Values(string name) => _given.GetValueOrDefault(Declared(name), []);

    /// <summary>The value of an option, or null when it wasn't given.</summary>
    public string? Value(string name) => Values(name) is [var value, ..] ? value : null;

    public double? Number(string name) => Value(name) is { } value ? Number(name, value) : null;

    public double Number(string name, double fallback) => Number(name) ?? fallback;

    /// <summary>The values of an option that takes several numbers.</summary>
    public double[] Numbers(string name) => [.. Values(name).Select(value => Number(name, value))];

    private static double Number(string name, string value) =>
        double.TryParse(value, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var number)
            ? number
            : throw new CommandLineException($"{name} needs a number, not {value}");

    // (A name the tool reads without declaring it would never be given: a mistake in the tool.)
    private string Declared(string name) => _declared.Contains(name) ? name : throw new InvalidOperationException($"{name} is not a declared option");
}
