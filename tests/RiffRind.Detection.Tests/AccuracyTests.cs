using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.Json;
using RiffRind.Detection.Benchmark;

namespace RiffRind.Detection.Tests;

/// <summary>A test that needs GuitarSet (not in the repository, see docs/detection-accuracy.md): skipped where it isn't.</summary>
public sealed class GuitarSetFactAttribute : FactAttribute
{
    public static string Root => Environment.GetEnvironmentVariable("RIFFRIND_GUITARSET")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache/riffrind/datasets/guitarset");

    public GuitarSetFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        if (!Directory.Exists(Path.Combine(Root, "annotation"))) Skip = $"GuitarSet is not at {Root} (set RIFFRIND_GUITARSET).";
    }
}

/// <summary>
/// The accuracy of note detection, kept from sliding: how often each strictness accepts a played note and rejects
/// what was not played (a fret off, another note, an overtone of a ringing string, a note that wasn't struck), on
/// synthesized passages and on GuitarSet. Each rate is compared with detection-baseline.json: it may not fall more
/// than the tolerance below it, and never below the floors here, which are what the game needs. After a deliberate
/// change, RIFFRIND_UPDATE_BASELINE=1 rewrites the baseline; the diff of that file is the change in accuracy.
/// </summary>
public sealed class AccuracyTests(ITestOutputHelper output)
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>
    /// What the game needs whatever the baseline says, in percent of right decisions on GuitarSet. From the user's
    /// noodling take (2026-11-20): before these held, playing something else scored 88-97 %.
    /// </summary>
    private static readonly (string Key, double AtLeast)[] Floors =
    [
        ("Lenient/single/pos", 90), ("Lenient/single/w1", 93), ("Lenient/single/w2", 93), ("Lenient/single/other", 85), ("Lenient/single/over", 70), ("Lenient/single/notstruck", 80),
        ("Lenient/single/rings", 80), // a skipped note of an arpeggio, still ringing, isn't played
        ("Lenient/chord/pos", 83), ("Lenient/chord/other", 75), ("Lenient/chord/over", 70),
        ("Normal/single/pos", 88), ("Normal/single/other", 88),
        ("Strict/single/w1", 97), ("Strict/single/w2", 97), ("Strict/single/other", 95),
    ];

    [Fact]
    public void Synthesized_passages_are_judged_as_well_as_before()
    {
        var rows = new ConcurrentBag<Row>();
        Parallel.ForEach(Synthetic.Takes(), take => { foreach (var r in Checks.Extract(take)) rows.Add(r); });
        var failures = Compare("synthetic", Checks.Rates(rows), tolerance: 2);
        // Per passage, for whoever reads the output after a change.
        foreach (var style in rows.GroupBy(r => r.Style).OrderBy(g => g.Key))
            output.WriteLine($"{style.Key}: " + string.Join(", ", Checks.Rates([.. style]).Where(r => r.Key.StartsWith("Lenient/")).Select(r => $"{r.Key[8..]} {r.Value:0.#}")));
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    [GuitarSetFact]
    public void GuitarSet_is_judged_as_well_as_before()
    {
        // Players 03-05 (the thresholds were tuned on 00-02), every fifth take: about 50 s.
        var names = GuitarSet.Names(GuitarSetFactAttribute.Root).Where(n => !(n.StartsWith("00") || n.StartsWith("01") || n.StartsWith("02"))).Where((_, i) => i % 5 == 0).ToArray();
        var rows = new ConcurrentBag<Row>();
        Parallel.ForEach(names, name => { foreach (var r in Checks.Extract(GuitarSet.Load(GuitarSetFactAttribute.Root, name))) rows.Add(r); });
        var rates = Checks.Rates(rows);
        var failures = Compare("guitarset", rates, tolerance: 1);
        foreach (var (key, atLeast) in Floors)
            if (rates.TryGetValue(key, out var rate) && rate < atLeast) failures.Add($"{key}: {rate:0.0} % is under the floor of {atLeast} % the game needs");
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    /// <summary>The rates against the baseline's section; prints all of them with their change. With RIFFRIND_UPDATE_BASELINE=1 the section is rewritten instead.</summary>
    private List<string> Compare(string section, SortedDictionary<string, double> rates, double tolerance)
    {
        var path = BaselinePath();
        var baseline = File.Exists(path) ? JsonSerializer.Deserialize<SortedDictionary<string, SortedDictionary<string, double>>>(File.ReadAllText(path)) ?? [] : [];
        var before = baseline.GetValueOrDefault(section) ?? [];
        var failures = new List<string>();
        foreach (var (key, rate) in rates)
        {
            var known = before.TryGetValue(key, out var was);
            output.WriteLine($"{key,-28} {rate,6:0.0} %" + (known ? Math.Abs(rate - was) >= 0.05 ? $"  ({rate - was:+0.0;-0.0} from {was:0.0})" : "" : "  (new)"));
            if (!known) failures.Add($"{section}: {key} is not in the baseline");
            else if (rate < was - tolerance) failures.Add($"{section}: {key} fell from {was:0.0} % to {rate:0.0} %");
        }
        foreach (var key in before.Keys.Where(k => !rates.ContainsKey(k))) failures.Add($"{section}: {key} is in the baseline but was not measured");
        if (Environment.GetEnvironmentVariable("RIFFRIND_UPDATE_BASELINE") != "1")
        {
            if (failures.Count > 0) failures.Add("If the change is meant, run the tests with RIFFRIND_UPDATE_BASELINE=1 and commit detection-baseline.json.");
            return failures;
        }
        baseline[section] = rates;
        File.WriteAllText(path, JsonSerializer.Serialize(baseline, Indented) + "\n");
        output.WriteLine($"Baseline section '{section}' rewritten: {path}");
        return [];
    }

    private static string BaselinePath([CallerFilePath] string source = "") => Path.Combine(Path.GetDirectoryName(source)!, "detection-baseline.json");
}
