namespace RiffRind.Music.Guitar;

/// <summary>What a string is made of: it decides how heavy a gauge is and how stiffly it stretches.</summary>
public enum StringMaterial
{
    /// <summary>A plain steel wire (an electric or steel-string guitar's top strings).</summary>
    PlainSteel,
    /// <summary>Nickel-plated steel wound round a steel core (an electric guitar's low strings).</summary>
    NickelWound,
    /// <summary>Phosphor bronze wound round a steel core (an acoustic guitar's low strings).</summary>
    BronzeWound,
    /// <summary>A bass guitar's nickel-wound string.</summary>
    BassWound,
    /// <summary>A plain nylon string (a classical guitar's top strings).</summary>
    Nylon,
    /// <summary>Silver-plated copper wound round nylon filaments (a classical guitar's low strings).</summary>
    NylonWound,
}

/// <summary>
/// One string of a set: its gauge in thousandths of an inch (what a pack says: a "10" is 0.010 inches) and its
/// material. Its weight per length is D'Addario's published unit weight for the gauge, its stiffness comes from
/// Grimes 2014's measurements (docs/string-forces.md, sections 1 and 2).
/// </summary>
public readonly record struct StringWire(double Gauge, StringMaterial Material)
{
    private const double PoundsPerInch = 0.45359237 / 0.0254, MillimetresPerMil = 0.0254;

    public bool Wound => Material is not (StringMaterial.PlainSteel or StringMaterial.Nylon);

    /// <summary>The string's diameter, millimetres.</summary>
    public double Diameter => Gauge * MillimetresPerMil;

    /// <summary>Kilograms per metre of string.</summary>
    public double UnitWeight => Interpolate(Weights(Material), Gauge) * 1e-5 * PoundsPerInch;

    /// <summary>
    /// How stiffly the string stretches: newtons per unit of strain (Young's modulus times the cross-section that
    /// carries the pull). A plain string carries it with all its steel; a wound string only with its core, which is
    /// why a wound D stretches (and bends) more easily than a plain G that is thinner.
    /// </summary>
    public double Stiffness => Material switch
    {
        StringMaterial.PlainSteel => SteelModulus * Area,
        StringMaterial.Nylon => NylonModulus * Area,
        StringMaterial.NylonWound => NylonWoundStiffness,
        _ => Math.Max(WoundLeast, WoundAt26 + WoundPerMil * (Gauge - 26)),
    };

    private double Area => Math.PI * Diameter * Diameter / 4 * 1e-6;

    /// <summary>Young's modulus of the plain strings, pascals: Grimes measured 177.6 to 188.4 GPa on gauges 10, 13, 17.</summary>
    private const double SteelModulus = 180e9;
    /// <summary>A wound string's stiffness in newtons, a line through Grimes' gauges 26, 36 and 46 (62, 42.2 and
    /// 32.6 GPa over the whole gauge's area: 21.2, 27.7 and 34.9 kN). Outside those gauges, bass strings and bronze
    /// included, the line is carried on: [INF].</summary>
    private const double WoundAt26 = 21_200, WoundPerMil = 685, WoundLeast = 12_000;
    /// <summary>Nylon: a few GPa in every table of plastics; no measurement of a guitar string was found. [EST]</summary>
    private const double NylonModulus = 4e9, NylonWoundStiffness = 3_000;

    /// <summary>A gauge's weight in 1e-5 pounds per inch, from the gauges around it in the chart.</summary>
    private static double Interpolate(ReadOnlySpan<(double Gauge, double Weight)> table, double gauge)
    {
        if (gauge <= table[0].Gauge) return table[0].Weight * Squared(gauge / table[0].Gauge);
        for (var i = 1; i < table.Length; i++)
        {
            if (gauge <= table[i].Gauge)
            {
                var (a, b) = (table[i - 1], table[i]);
                return a.Weight + (b.Weight - a.Weight) * (gauge - a.Gauge) / (b.Gauge - a.Gauge);
            }
        }

        return table[^1].Weight * Squared(gauge / table[^1].Gauge);

        static double Squared(double x) => x * x;
    }

    private static ReadOnlySpan<(double Gauge, double Weight)> Weights(StringMaterial material) => material switch
    {
        StringMaterial.PlainSteel => Plain,
        StringMaterial.NickelWound => Nickel,
        StringMaterial.BronzeWound => Bronze,
        StringMaterial.BassWound => Bass,
        StringMaterial.Nylon => NylonPlain,
        _ => NylonBass,
    };

    // D'Addario, "A complete technical reference for fretted instrument string tensions": unit weights in 1e-5
    // pounds per inch (PL, NW, PB and XLB items; the classical set is Pro-Arte normal tension, J4501 to J4506).
    private static readonly (double, double)[] Plain =
    [
        (7, 1.085), (8, 1.418), (9, 1.794), (9.5, 1.999), (10, 2.215), (10.5, 2.442), (11, 2.680), (12, 3.190),
        (13, 3.744), (14, 4.342), (15, 4.984), (16, 5.671), (17, 6.402), (18, 7.177), (20, 8.861), (22, 10.722),
        (24, 12.760), (26, 14.975),
    ];
    private static readonly (double, double)[] Nickel =
    [
        (17, 5.524), (20, 7.495), (22, 9.184), (24, 10.857), (26, 12.671), (28, 14.666), (30, 17.236), (32, 19.347),
        (34, 21.590), (36, 23.964), (38, 26.471), (42, 32.279), (46, 38.216), (49, 43.014), (52, 48.109),
        (54, 53.838), (56, 57.598), (59, 64.191), (62, 70.697), (64, 74.984), (68, 84.614), (70, 89.304),
        (74, 98.869), (80, 115.011),
    ];
    private static readonly (double, double)[] Bronze =
    [
        (20, 8.106), (22, 9.876), (24, 11.682), (26, 13.640), (30, 18.660), (32, 21.018), (35, 25.365),
        (36, 26.830), (39, 31.125), (42, 36.722), (45, 41.751), (47, 45.289), (49, 49.151), (52, 55.223),
        (53, 56.962), (59, 70.535), (64, 82.780), (70, 96.833),
    ];
    private static readonly (double, double)[] Bass =
    [
        (32, 19.000), (35, 22.362), (40, 29.322), (45, 37.240), (50, 46.463), (55, 54.816), (60, 66.540),
        (65, 79.569), (70, 93.218), (75, 104.973), (80, 116.023), (85, 133.702), (90, 150.277), (95, 169.349),
        (100, 179.687), (105, 198.395), (110, 227.440), (120, 250.280), (125, 274.810), (130, 301.941),
        (135, 315.944), (145, 363.204),
    ];
    private static readonly (double, double)[] NylonPlain = [(28, 2.092), (32.2, 2.827), (40.3, 4.679)];
    private static readonly (double, double)[] NylonBass = [(29, 10.754), (35, 18.416), (43, 30.632)];
}

/// <summary>
/// The strings an instrument is strung with, lowest string first: what a pack is called ("10-46") and what it holds.
/// With the tuning and the scale length it gives every string's tension (<see cref="StringForces"/>).
/// </summary>
public sealed record StringSet(string Id, Instrument Instrument, StringWire[] Strings)
{
    public int Count => Strings.Length;

    private static StringSet Steel(string id, Instrument instrument, StringMaterial wound, int plain, params double[] gaugesFromTheTop)
    {
        var wires = new StringWire[gaugesFromTheTop.Length];
        for (var i = 0; i < wires.Length; i++)
            wires[wires.Length - 1 - i] = new(gaugesFromTheTop[i], i < plain ? StringMaterial.PlainSteel : wound);
        return new(id, instrument, wires);
    }

    private static StringSet Electric(string id, params double[] gauges) => Steel(id, Instrument.Guitar, StringMaterial.NickelWound, 3, gauges);
    private static StringSet BassSet(string id, params double[] gauges) => Steel(id, Instrument.Bass, StringMaterial.BassWound, 0, gauges);

    /// <summary>Every set a gear can be strung with, an instrument's usual one first among those of its string count.</summary>
    public static IReadOnlyList<StringSet> All { get; } =
    [
        Electric("10-46", 10, 13, 17, 26, 36, 46),
        Electric("9-42", 9, 11, 16, 24, 32, 42),
        Electric("10-52", 10, 13, 17, 30, 42, 52),
        Electric("11-49", 11, 14, 18, 28, 38, 49),
        Steel("12-53 acoustic", Instrument.Guitar, StringMaterial.BronzeWound, 2, 12, 16, 24, 32, 42, 53),
        new("nylon", Instrument.Guitar,
        [
            new(43, StringMaterial.NylonWound), new(35, StringMaterial.NylonWound), new(29, StringMaterial.NylonWound),
            new(40.3, StringMaterial.Nylon), new(32.2, StringMaterial.Nylon), new(28, StringMaterial.Nylon),
        ]),
        Electric("10-59", 10, 13, 17, 26, 36, 46, 59),
        Electric("9-54", 9, 11, 16, 24, 32, 42, 54),
        Electric("10-74", 10, 13, 17, 30, 42, 54, 64, 74),
        Electric("9-65", 9, 11, 16, 24, 32, 42, 54, 65),
        BassSet("45-105", 45, 65, 85, 105),
        BassSet("40-100", 40, 60, 80, 100),
        BassSet("50-110", 50, 70, 90, 110),
        BassSet("45-130", 45, 65, 85, 105, 130),
        BassSet("32-130", 32, 45, 65, 85, 105, 130),
    ];

    /// <summary>The sets that fit an instrument with <paramref name="strings"/> strings.</summary>
    public static IEnumerable<StringSet> For(Instrument instrument, int strings) =>
        All.Where(s => s.Instrument == instrument && s.Count == strings);

    /// <summary>
    /// What <paramref name="instrument"/> is usually strung with. A string count no set is sold for takes the nearest
    /// set, carried on with the gauges the next strings would have (each lower string 1.33 times the one above it,
    /// the step between a set's wound strings).
    /// </summary>
    public static StringSet Usual(Instrument instrument, int strings)
    {
        var found = For(instrument, strings).FirstOrDefault();
        if (found is not null) return found;
        var nearest = All.Where(s => s.Instrument == instrument).OrderBy(s => Math.Abs(s.Count - strings)).First();
        var wires = new StringWire[strings];
        for (var s = strings - 1; s >= 0; s--)
        {
            var from = s - (strings - nearest.Count);
            wires[s] = from >= 0 ? nearest.Strings[from]
                : new(Math.Round(wires[s + 1].Gauge * NextLower), instrument == Instrument.Bass ? StringMaterial.BassWound : StringMaterial.NickelWound);
        }
        return new($"{nearest.Id} ({strings})", instrument, wires);
    }

    private const double NextLower = 1.33;

    /// <summary>The set called <paramref name="id"/> if it fits, else the usual one.</summary>
    public static StringSet Find(string? id, Instrument instrument, int strings) =>
        For(instrument, strings).FirstOrDefault(s => s.Id == id) ?? Usual(instrument, strings);

    public bool Equals(StringSet? other) => other is not null && Id == other.Id && Instrument == other.Instrument && Strings.AsSpan().SequenceEqual(other.Strings);
    public override int GetHashCode() => HashCode.Combine(Id, Instrument, Strings.Length);
}
