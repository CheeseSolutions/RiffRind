using System.Text.Json;
using System.Text.Json.Serialization;
using Fretbuzz.Analysis.Detection;
using Fretbuzz.Engine;
using Fretbuzz.Game;
using Fretbuzz.Music;

namespace Fretbuzz.AppCore;

/// <summary>A user-defined tuning as stored in the settings: notes low to high, e.g. "D2 A2 D3 G3 B3 E4".</summary>
public sealed record CustomTuningData(string Name, Instrument Instrument, string Notes)
{
    /// <summary>Null if the stored notes don't parse (hand-edited file).</summary>
    public Tuning? ToTuning()
    {
        try { return Tuning.Parse(Name, Instrument, Notes, isCustom: true); }
        catch (FormatException) { return null; }
    }
}

/// <summary>
/// A human playing (docs/flows.md): how they see charts, how strictly they are judged, how they drive the menus.
/// Persisted as JSON, one file per profile (<see cref="AppPaths.ProfileFile"/>). Immutable in use, settable for the
/// JSON source generator (see <see cref="MachineSettings"/>).
/// </summary>
public sealed record Profile
{
    /// <summary>The file's name; never changes.</summary>
    [JsonIgnore] public string Id { get; set; } = "";
    public string Name { get; set; } = "";

    public ViewSettings View { get; set; } = new();
    /// <summary>Plucking open strings moves through the menus (ADR 0013).</summary>
    public bool GuitarNavigation { get; set; } = true;
    /// <summary>String colours that stay apart for the common kinds of colour blindness.</summary>
    public bool ColorBlindStrings { get; set; }
    /// <summary>Verify what's played against the chart (M9).</summary>
    public bool Detection { get; set; } = true;
    public Strictness Strictness { get; set; } = Strictness.Lenient;
    /// <summary>The part played last per song (library key → track name).</summary>
    public Dictionary<string, string> Parts { get; set; } = new();

    public bool Equals(Profile? other) => other is not null && Id == other.Id && ToJson() == other.ToJson();
    public override int GetHashCode() => ToJson().GetHashCode(StringComparison.Ordinal);
    internal string ToJson() => JsonSerializer.Serialize(this, AppCoreJson.Default.Profile);

    /// <summary>Repairs what a hand-edited file set to null or out of range.</summary>
    internal Profile Normalized() => this with
    {
        Name = string.IsNullOrWhiteSpace(Name) ? "Player" : Name,
        View = View is null ? new() : Enum.IsDefined(View.Theory) ? View : View with { Theory = TheoryLabels.NamesAndNumerals },
        Strictness = Enum.IsDefined(Strictness) ? Strictness : Strictness.Lenient,
        Parts = Parts ?? new(),
    };
}

/// <summary>A named chain of the tone library, stored as JSON in the tones directory (or built in).</summary>
public sealed record Tone(string Name, ChainSpec Chain)
{
    /// <summary>Hand-edited files: no null blocks, ids or parameters.</summary>
    internal static ChainSpec Sanitize(ChainSpec? chain) => new()
    {
        Blocks = [.. (chain?.Blocks ?? []).Where(b => b is not null && b.Type is not null)
            .Select(b => b with { Id = b.Id ?? "", Params = b.Params ?? [] })],
    };
}

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(MachineSettings))]
[JsonSerializable(typeof(Profile))]
[JsonSerializable(typeof(Tone))]
internal sealed partial class AppCoreJson : JsonSerializerContext;
