using CheeseSolutions.Theme;
using RiffRind.Views;

namespace RiffRind.App.Panels;

/// <summary>Which colours the chart views draw in for a theme (CheeseHub D10): the highway and keyboard are a dark stage in every theme, brighter in High contrast; the tab and staff are paper that follows the theme.</summary>
internal static class ViewPalettes
{
    public static ViewPalette Stage(PaletteVariant variant) =>
        variant == PaletteVariant.HighContrast ? ViewPalette.StageHighContrast : ViewPalette.Stage;

    public static ViewPalette Paper(PaletteVariant variant) => variant switch
    {
        PaletteVariant.Light => ViewPalette.LightPaper,
        PaletteVariant.HighContrast => ViewPalette.HighContrastPaper,
        _ => ViewPalette.Stage,
    };
}
