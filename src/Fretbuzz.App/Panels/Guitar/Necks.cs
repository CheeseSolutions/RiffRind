using Fretbuzz.Views.Guitar;
using Fretbuzz.AppCore;
using Fretbuzz.Views;

namespace Fretbuzz.App.Panels.Guitar;

/// <summary>A gear's neck settings and the views' <see cref="NeckShape"/>, both ways.</summary>
internal static class Necks
{
    /// <summary>
    /// The neck in the views' terms: the preset it names, or its own measures (radius 0: a flat board). A preset's
    /// scale length is as long as that neck is on the instrument of <paramref name="gear"/> (<see cref="Gear.ScaleOf"/>;
    /// no gear: a guitar's).
    /// </summary>
    public static NeckShape Shape(NeckSettings neck, Gear? gear)
    {
        // (How much wider than real the frets are drawn is the gear's choice, whichever neck it names.)
        static float Radius(float mm) => mm <= 0 ? float.PositiveInfinity : mm;
        var preset = NeckShape.Presets[PresetIndex(neck)];
        var shape = neck.IsCustom
            ? new NeckShape(NeckSettings.Custom, neck.NutGapMm, neck.BridgeGapMm, Radius(neck.NutRadiusMm), Radius(neck.BridgeRadiusMm), neck.ThicknessMm, neck.CurveScale) { ScaleLengthMm = neck.ScaleLengthMm }
            : preset with { ScaleLengthMm = gear?.ScaleOf(preset.ScaleLengthMm) ?? preset.ScaleLengthMm };
        return shape with { FretWidening = neck.FretWidening };
    }

    /// <summary>The neck's settings with the measures of <paramref name="shape"/> (a flat board's radius: 0).</summary>
    public static NeckSettings Measures(NeckSettings neck, NeckShape shape) => neck with
    {
        NutRadiusMm = float.IsFinite(shape.NutRadiusMm) ? shape.NutRadiusMm : 0,
        BridgeRadiusMm = float.IsFinite(shape.BridgeRadiusMm) ? shape.BridgeRadiusMm : 0,
        NutGapMm = shape.NutGapMm, BridgeGapMm = shape.BridgeGapMm, ThicknessMm = shape.ThicknessMm, CurveScale = shape.ArchScale, ScaleLengthMm = shape.ScaleLengthMm,
    };

    /// <summary>The preset the neck names in <see cref="NeckShape.Presets"/> (an unknown one: the first); a custom neck: past the last.</summary>
    public static int PresetIndex(NeckSettings neck)
    {
        var presets = NeckShape.Presets;
        if (neck.IsCustom) return presets.Count;
        for (var i = 0; i < presets.Count; i++)
            if (presets[i].Id == neck.Preset) return i;
        return 0;
    }
}
