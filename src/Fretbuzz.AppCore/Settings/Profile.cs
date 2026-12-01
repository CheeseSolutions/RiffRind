using System.Text.Json;
using System.Text.Json.Serialization;
using Fretbuzz.Analysis.Detection;
using Fretbuzz.Audio.Engine;
using Fretbuzz.Music;

namespace Fretbuzz.AppCore;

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
    /// <summary>What they chose as a guitar or bass player.</summary>
    public GuitarPlaying Guitar { get; set; } = new();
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
        View = (View ?? new()).Normalized(),
        Guitar = Guitar ?? new(),
        Strictness = Enum.IsDefined(Strictness) ? Strictness : Strictness.Lenient,
        Parts = Parts ?? new(),
    };
}

/// <summary>A profile's choices that only mean something on a guitar or a bass.</summary>
public sealed record GuitarPlaying
{
    /// <summary>The size of the hand fingerings are planned for and the ghost hand is drawn as
    /// (<see cref="Music.Guitar.HandReach"/>; null: medium).</summary>
    public Music.Guitar.HandSize? Hand { get; set; }
    /// <summary>The school fingerings follow (<see cref="Music.Guitar.FingeringStyle.Id"/>; unknown or missing: rock).</summary>
    public string Style { get; set; } = Music.Guitar.FingeringStyle.Rock.Id;
    /// <summary>How the picking hand plays where the chart doesn't say: as the passage suggests, always with a pick,
    /// or always with the fingers.</summary>
    public Charts.Guitar.Hands.PluckChoice Plucking { get; set; }
    /// <summary>Plucking open strings moves through the menus (ADR 0013).</summary>
    public bool Navigation { get; set; } = true;
    /// <summary>String colours that stay apart for the common kinds of colour blindness.</summary>
    public bool ColorBlindStrings { get; set; }
}
