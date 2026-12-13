using System.Numerics;
using CheeseSolutions.Theme;
using RiffRind.Ui;

namespace RiffRind.Ui.Tests;

/// <summary>Dark, Light and High contrast (CheeseHub theming.md, D10): the suite's contrast rules hold in each.</summary>
public class ThemeVariantTests
{
    public static TheoryData<PaletteVariant> Variants => [PaletteVariant.Dark, PaletteVariant.Light, PaletteVariant.HighContrast];

    private static Rgba Opaque(Vector4 c, Vector4 ground)
    {
        static byte B(float v) => (byte)MathF.Round(Math.Clamp(v, 0, 1) * 255);
        return new Rgba(B(c.X), B(c.Y), B(c.Z), B(c.W)).Over(new Rgba(B(ground.X), B(ground.Y), B(ground.Z)));
    }

    private static void Readable(Vector4 text, Vector4 ground, string what, double needed = Contrast.Text)
    {
        var ratio = Contrast.Ratio(Opaque(text, ground), Opaque(ground, ground));
        Assert.True(ratio >= needed, $"{what}: {ratio:0.00}:1, needs {needed}:1");
    }

    [Fact]
    public void Each_variant_has_its_theme()
    {
        Assert.Same(Theme.Dark, Theme.For(PaletteVariant.Dark));
        Assert.Same(Theme.Light, Theme.For(PaletteVariant.Light));
        Assert.Same(Theme.HighContrast, Theme.For(PaletteVariant.HighContrast));
    }

    [Fact]
    public void The_system_variant_is_light_only_when_the_desktop_says_light()
    {
        Assert.Equal(PaletteVariant.Light, Theme.SystemVariant(prefersDark: false));
        Assert.Equal(PaletteVariant.Dark, Theme.SystemVariant(prefersDark: true));
        Assert.Equal(PaletteVariant.Dark, Theme.SystemVariant(prefersDark: null));
    }

    [Fact]
    public void A_theme_file_is_read_over_the_chosen_variant()
    {
        var folder = Path.Combine(Path.GetTempPath(), "riffrind-variant-" + Guid.NewGuid().ToString("N"));
        try
        {
            var themes = new ThemeLibrary(folder);
            var name = themes.Export(Theme.Dark, "Mine")!;
            File.WriteAllText(themes.FileOf(name), """{ "Accent": "#00FF00" }""");
            themes.Basis = Theme.Light;
            Assert.True(themes.Update(name, 0));
            Assert.Equal(Theme.Light.Background, themes.Current.Background);
            Assert.Equal(new Vector4(0, 1, 0, 1), themes.Current.Accent);

            themes.Basis = Theme.HighContrast;
            Assert.True(themes.Update(name, 0)); // a new basis shows at once
            Assert.Equal(Theme.HighContrast.Background, themes.Current.Background);
            themes.Basis = Theme.HighContrast;
            Assert.False(themes.Update(name, 0));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Dark_is_the_suite_dark_palette_token_for_token()
    {
        // The initial values and the palette must not drift apart.
        Assert.Equal(ThemeFile.Write(Theme.Dark, "x"), ThemeFile.Write(Theme.Suited(PaletteVariant.Dark), "x"));
    }

    [Theory]
    [MemberData(nameof(Variants))]
    public void Text_reads_on_every_ground(PaletteVariant variant)
    {
        var t = Theme.For(variant);
        foreach (var (ground, name) in new[] { (t.Background, "background"), (t.Surface, "surface"), (t.Control, "control"), (t.ControlHover, "control under the pointer") })
        {
            Readable(t.Text, ground, $"text on {name}");
            Readable(t.TextDim, ground, $"dim text on {name}");
        }
        Readable(t.Text, t.Selected, "text on the chosen row");
        Readable(t.Text, t.Inset, "text in an inset");
    }

    [Theory]
    [MemberData(nameof(Variants))]
    public void Accent_and_status_colours_read_on_the_background(PaletteVariant variant)
    {
        var t = Theme.For(variant);
        Readable(t.Accent, t.Background, "accent");
        Readable(t.OnAccent, t.Accent, "text on the accent");
        Readable(t.Good, t.Background, "good");
        Readable(t.Warn, t.Background, "warning");
        Readable(t.Bad, t.Background, "bad");
    }

    [Theory]
    [MemberData(nameof(Variants))]
    public void The_panel_and_the_hint_bar_read(PaletteVariant variant)
    {
        var t = Theme.For(variant);
        Readable(t.PanelText, t.Panel, "panel lettering");
        Readable(t.PanelText, t.PanelShade, "panel lettering on its shade");
        Readable(t.TextDim, t.Bar, "hint text on the hint bar");
        Readable(t.Text, t.Hairline, "a key's name on its cap");
        Readable(t.Hairline, t.Background, "a line between rows", 1.2);
        // The panel stands out from the page it heads.
        Readable(t.Panel, t.Background, "panel against the background", Contrast.Graphics);
    }

    [Theory]
    [MemberData(nameof(Variants))]
    public void The_gear_is_the_same_gear(PaletteVariant variant)
    {
        var t = Theme.For(variant);
        Assert.Equal(Theme.Dark.Effects, t.Effects);
        Assert.Equal(Theme.Dark.EffectFamilies, t.EffectFamilies);
        Assert.Equal(Theme.Dark.Seats, t.Seats);
        Assert.Same(Theme.Dark.Strings, t.Strings);
        Assert.Equal(Theme.Dark.Cable, t.Cable);
        Assert.Equal(Theme.Dark.Trim, t.Trim);
        Assert.Equal(Theme.Dark.Led, t.Led);
        Assert.Equal(Theme.Dark.Readout, t.Readout);
        Readable(t.ReadoutText, t.Readout, "a pedal's readout");
        Readable(t.KnobMark, t.KnobFace, "a knob's pointer", Contrast.Graphics);
    }

    [Fact]
    public void High_contrast_gear_is_brighter_and_light_shadows_are_softer()
    {
        Assert.True(Theme.HighContrast.KnobRim.X > Theme.Dark.KnobRim.X);
        Assert.True(Theme.HighContrast.KnobMark.X >= Theme.Dark.KnobMark.X);
        Assert.True(Theme.Light.Shadow.W < Theme.Dark.Shadow.W);
    }
}
