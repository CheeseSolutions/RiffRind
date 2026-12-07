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
    /// <summary>The radii the sliders reach (7" to 20"); beyond the largest the board is flat.</summary>
    public const float MinRadiusMm = 177.8f, MaxRadiusMm = 508f;
    /// <summary>What the other measures may be (the look screen's sliders and <see cref="Normalized"/> agree on them).</summary>
    public const float MinGapMm = 5f, MaxNutGapMm = 12f, MaxBridgeGapMm = 16f, MinThicknessMm = 16f, MaxThicknessMm = 28f, MinCurveScale = 1f, MaxCurveScale = 4f;
    public const int MinFrets = 19, MaxFrets = 27;
    /// <summary>The scale lengths the slider reaches (a short guitar's to a long bass's).</summary>
    public const float MinScaleMm = 570f, MaxScaleMm = 915f;

    /// <summary>A preset's id (<c>Fretbuzz.Views.Guitar.NeckShape.Presets</c>) or <see cref="Custom"/>.</summary>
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
    /// <summary>
    /// Nut to bridge in mm (a Les Paul's 24.75", a Stratocaster's 648, a bass's 864): how far apart the neck's frets
    /// are. The gear's own whichever shape it names (choosing a preset sets it to that neck's): the highway spaces its
    /// frets by it and the fingering is planned for it.
    /// </summary>
    public float ScaleLengthMm { get; set; } = DefaultScaleMm;
    /// <summary>The default preset's scale length (a Les Paul's).</summary>
    public const float DefaultScaleMm = (float)Music.Guitar.HandReach.GibsonScale;
    /// <summary>How the frets are spaced on the highway: 0 as on the real neck (the default), 1 as on the classic
    /// highway (wider, narrowing less up the neck).</summary>
    public float FretWidening { get; set; }

    /// <summary>The tremolo arm the gear has (<c>Fretbuzz.Views.Guitar.TremoloArmShape</c>'s id): drawn where a part
    /// uses the bar.</summary>
    public string TremoloArm { get; set; } = DefaultTremoloArm;
    public const string DefaultTremoloArm = "strat";

    public bool IsCustom => Preset == Custom;

    /// <summary>Repairs what a hand-edited file put out of range.</summary>
    internal NeckSettings Normalized()
    {
        // (A board is flat at both ends or at neither.)
        float nut = Radius(NutRadiusMm), bridge = Radius(BridgeRadiusMm);
        if (nut <= 0 || bridge <= 0) nut = bridge = 0;
        return this with
        {
            Preset = string.IsNullOrWhiteSpace(Preset) ? DefaultPreset : Preset,
            NutRadiusMm = nut,
            BridgeRadiusMm = bridge,
            NutGapMm = Clamp(NutGapMm, MinGapMm, MaxNutGapMm, 7),
            BridgeGapMm = Clamp(BridgeGapMm, MinGapMm, MaxBridgeGapMm, 10.4f),
            ThicknessMm = Clamp(ThicknessMm, MinThicknessMm, MaxThicknessMm, 22),
            CurveScale = Clamp(CurveScale, MinCurveScale, MaxCurveScale, 4),
            Frets = Math.Clamp(Frets, MinFrets, MaxFrets),
            ScaleLengthMm = Clamp(ScaleLengthMm, MinScaleMm, MaxScaleMm, DefaultScaleMm),
            FretWidening = Clamp(FretWidening, 0, 1, 0),
        };
    }

    /// <summary>A radius the sliders can show: 0 (flat) or between the smallest and the largest.</summary>
    private static float Radius(float mm) => !float.IsFinite(mm) || mm <= 0 || mm > MaxRadiusMm ? 0 : Math.Max(mm, MinRadiusMm);

    private static float Clamp(float value, float min, float max, float otherwise) =>
        float.IsFinite(value) ? Math.Clamp(value, min, max) : otherwise;
}
