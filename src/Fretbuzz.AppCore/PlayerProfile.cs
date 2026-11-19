using System.Text.Json;
using System.Text.Json.Serialization;
using Fretbuzz.Analysis.Detection;
using Fretbuzz.Engine;
using Fretbuzz.Game;
using Fretbuzz.Music;

namespace Fretbuzz.AppCore;

/// <summary>A user-defined tuning as stored in a profile: notes low to high, e.g. "D2 A2 D3 G3 B3 E4".</summary>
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
/// What belongs to a player: tone, tuning, how they see charts, their calibrated guitars, where they left off.
/// Player k plays input k (<see cref="MachineSettings.Inputs"/>). Persisted as JSON, one file per player
/// (<see cref="AppPaths.ProfileFile"/>). Immutable in use, settable for the JSON source generator (see
/// <see cref="MachineSettings"/>).
/// </summary>
public sealed record PlayerProfile
{
    public string Name { get; set; } = "";

    /// <summary>The player's effect chain. Treat it as immutable: edits build a new one.</summary>
    public ChainSpec Tone { get; set; } = new();

    // Tuner
    public string TuningId { get; set; } = TuningPresets.Default.Id;
    public float ReferenceA { get; set; } = 440f;
    public bool Chromatic { get; set; }
    public bool TunerMutesOutput { get; set; } = true;
    public IReadOnlyList<CustomTuningData> CustomTunings { get; set; } = [];

    /// <summary>The built-in tunings plus this player's own.</summary>
    [JsonIgnore] public IReadOnlyList<Tuning> Tunings => [.. TuningPresets.All, .. CustomTunings.Select(c => c.ToTuning()).OfType<Tuning>()];
    /// <summary>The tuning the player's instrument is in (<see cref="TuningId"/>; standard if it is gone).</summary>
    [JsonIgnore] public Tuning Tuning => Tunings.FirstOrDefault(t => t.Id == TuningId) ?? TuningPresets.Default;

    // Playing songs
    /// <summary>Song backing audio level relative to the guitar (mixed in the engine before the master volume).</summary>
    public float SongVolumeDb { get; set; } = -6f;
    /// <summary>The library key of the song the player had open (restored at start), and the track's name.</summary>
    public string PlaySong { get; set; } = "";
    public string PlayTrack { get; set; } = "";
    public ViewSettings View { get; set; } = new();
    /// <summary>
    /// Which preset plays for each tone a song names (ADR 0014): by song and track (<see cref="SongTones.Key"/>), then
    /// by the chart's tone name. A tone without an entry plays the preset of the same name if there is one, else
    /// the player's own tone.
    /// </summary>
    public Dictionary<string, Dictionary<string, string>> SongTones { get; set; } = new();
    /// <summary>Plucking open strings moves through the menus (ADR 0013).</summary>
    public bool GuitarNavigation { get; set; } = true;
    /// <summary>String colours that stay apart for the common kinds of colour blindness.</summary>
    public bool ColorBlindStrings { get; set; }
    /// <summary>Verify what's played against the chart (M9).</summary>
    public bool Detection { get; set; } = true;
    public Strictness Strictness { get; set; } = Strictness.Lenient;
    /// <summary>Guitars calibrated for note detection (M9 stage 3); <see cref="Guitar"/> is the one in use.</summary>
    public List<GuitarProfile> Guitars { get; set; } = [];
    public string ActiveGuitar { get; set; } = "";
    [JsonIgnore] public GuitarProfile? Guitar => Guitars.FirstOrDefault(g => g.Name == ActiveGuitar) ?? Guitars.FirstOrDefault();
    /// <summary>Calibrate latency by strumming the guitar (exact timing) rather than pressing Space.</summary>
    public bool CalibrateWithGuitar { get; set; } = true;

    /// <summary>Adds or replaces the guitar with <paramref name="guitar"/>'s name and makes it the one in use.</summary>
    public PlayerProfile WithGuitar(GuitarProfile guitar) =>
        this with { Guitars = [.. Guitars.Where(g => g.Name != guitar.Name), guitar], ActiveGuitar = guitar.Name };

    public bool Equals(PlayerProfile? other) => other is not null && ToJson() == other.ToJson();
    public override int GetHashCode() => ToJson().GetHashCode(StringComparison.Ordinal);
    internal string ToJson() => JsonSerializer.Serialize(this, AppCoreJson.Default.PlayerProfile);

    /// <summary>Repairs what a hand-edited file set to null or out of range.</summary>
    internal PlayerProfile Normalized(int player)
    {
        var defaults = new PlayerProfile();
        return this with
        {
            Name = string.IsNullOrWhiteSpace(Name) ? $"Player {player + 1}" : Name,
            Tone = Sanitize(Tone),
            TuningId = string.IsNullOrEmpty(TuningId) ? defaults.TuningId : TuningId,
            ReferenceA = ReferenceA is >= 400 and <= 480 ? ReferenceA : defaults.ReferenceA,
            CustomTunings = CustomTunings?.Where(c => c is not null && !string.IsNullOrWhiteSpace(c.Name)).ToList() ?? [],
            PlaySong = PlaySong ?? "",
            PlayTrack = PlayTrack ?? "",
            View = View ?? new(),
            Strictness = Enum.IsDefined(Strictness) ? Strictness : Strictness.Lenient,
            Guitars = Guitars?.Where(g => g is not null && !string.IsNullOrWhiteSpace(g.Name))
                .Select(g => g with { Tuning = g.Tuning ?? [], Plucks = g.Plucks?.Where(p => p is not null).Select(p => p with { Partials = p.Partials ?? [] }).ToList() ?? [] })
                .ToList() ?? [],
            ActiveGuitar = ActiveGuitar ?? "",
            SongTones = SongTones?.Where(e => e.Value is not null).ToDictionary(e => e.Key, e => e.Value) ?? new(),
        };
    }

    internal static ChainSpec Sanitize(ChainSpec? chain) => new()
    {
        Blocks = [.. (chain?.Blocks ?? []).Where(b => b is not null && b.Type is not null)
            .Select(b => b with { Id = b.Id ?? "", Params = b.Params ?? [] })],
    };
}

/// <summary>A named chain, stored as JSON in the presets directory (or built in).</summary>
public sealed record Preset(string Name, ChainSpec Chain);

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(MachineSettings))]
[JsonSerializable(typeof(PlayerProfile))]
[JsonSerializable(typeof(Preset))]
[JsonSerializable(typeof(LegacySettings))]
internal sealed partial class AppCoreJson : JsonSerializerContext;
