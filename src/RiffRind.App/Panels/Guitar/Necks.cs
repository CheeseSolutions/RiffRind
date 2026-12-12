using RiffRind.AppCore;
using RiffRind.Music.Guitar;
using RiffRind.Views;
using RiffRind.Views.Guitar;

namespace RiffRind.App.Panels.Guitar;

/// <summary>A gear's neck settings and the views' <see cref="NeckShape"/>, both ways.</summary>
internal static class Necks
{
    /// <summary>The neck in the views' terms: the preset it names, or its own measures (radius 0: a flat board).</summary>
    public static NeckShape Shape(NeckSettings neck)
    {
        // (The scale length and the frets' widening are the gear's own, whichever neck it names: NeckSettings.ScaleLengthMm.)
        static float Radius(float mm) => mm <= 0 ? float.PositiveInfinity : mm;
        var shape = neck.IsCustom
            ? new NeckShape(NeckSettings.Custom, neck.NutGapMm, neck.BridgeGapMm, Radius(neck.NutRadiusMm), Radius(neck.BridgeRadiusMm), neck.ThicknessMm, neck.CurveScale)
            : NeckShape.Presets[PresetIndex(neck)];
        return shape with { ScaleLengthMm = neck.ScaleLengthMm, FretWidening = neck.FretWidening };
    }

    /// <summary>The tremolo arm the neck's gear names in <see cref="TremoloArmShape.All"/> (an unknown one: the first).</summary>
    public static int ArmIndex(NeckSettings neck) => Math.Max(0, Array.FindIndex(TremoloArmShape.All, a => a.Id == neck.TremoloArm));

    /// <summary>The neck's settings with the measures of <paramref name="shape"/> (a flat board's radius: 0).</summary>
    public static NeckSettings Measures(NeckSettings neck, NeckShape shape) => neck with
    {
        NutRadiusMm = float.IsFinite(shape.NutRadiusMm) ? shape.NutRadiusMm : 0,
        BridgeRadiusMm = float.IsFinite(shape.BridgeRadiusMm) ? shape.BridgeRadiusMm : 0,
        NutGapMm = shape.NutGapMm,
        BridgeGapMm = shape.BridgeGapMm,
        ThicknessMm = shape.ThicknessMm,
        CurveScale = shape.ArchScale,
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
