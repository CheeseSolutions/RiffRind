namespace Fretbuzz.AppCore;

/// <summary>
/// How a gear's neck looks on the highway (saved with the gear: the neck belongs to the instrument, whoever plays it).
/// <see cref="Preset"/> names one of the views' necks; <see cref="Custom"/> takes the measures below instead. The
/// measures are kept either way, so choosing "custom" starts from the neck last seen. Settable for the JSON source
/// generator.
/// </summary>
public sealed record NeckSettings
{
    public const string Custom = "custom";
    public const string DefaultPreset = "lespaul";
    /// <summary>The largest radius the sliders reach; beyond it the board is flat.</summary>
    public const float MaxRadiusMm = 508f;

    /// <summary>A preset's id (<c>Fretbuzz.Views.NeckShape.Presets</c>) or <see cref="Custom"/>.</summary>
    public string Preset { get; set; } = DefaultPreset;
    /// <summary>The fretboard's radius at the nut and at the bridge in mm; 0: flat.</summary>
    public float NutRadiusMm { get; set; } = 304.8f;
    public float BridgeRadiusMm { get; set; } = 304.8f;
    /// <summary>The space between two strings at the nut and at the bridge in mm.</summary>
    public float NutGapMm { get; set; } = 7f;
    public float BridgeGapMm { get; set; } = 10.4f;
    /// <summary>The neck from the board to its back in mm.</summary>
    public float ThicknessMm { get; set; } = 22f;
    /// <summary>How many times deeper than a real one the board's curve is drawn.</summary>
    public float CurveScale { get; set; } = 4f;
    /// <summary>The neck's frets (a chart that goes higher gets more).</summary>
    public int Frets { get; set; } = 22;

    public bool IsCustom => Preset == Custom;

    /// <summary>Repairs what a hand-edited file put out of range.</summary>
    internal NeckSettings Normalized() => this with
    {
        Preset = string.IsNullOrWhiteSpace(Preset) ? DefaultPreset : Preset,
        NutRadiusMm = Radius(NutRadiusMm),
        BridgeRadiusMm = Radius(BridgeRadiusMm),
        NutGapMm = Clamp(NutGapMm, 5, 12, 7),
        BridgeGapMm = Clamp(BridgeGapMm, 5, 16, 10.4f),
        ThicknessMm = Clamp(ThicknessMm, 16, 28, 22),
        CurveScale = Clamp(CurveScale, 1, 4, 4),
        Frets = Math.Clamp(Frets, 19, 27),
    };

    /// <summary>A radius the sliders can show: 0 (flat) or 7" to 20".</summary>
    private static float Radius(float mm) => !float.IsFinite(mm) || mm <= 0 || mm > MaxRadiusMm ? 0 : Math.Max(mm, 177.8f);

    private static float Clamp(float value, float min, float max, float otherwise) =>
        float.IsFinite(value) ? Math.Clamp(value, min, max) : otherwise;
}
