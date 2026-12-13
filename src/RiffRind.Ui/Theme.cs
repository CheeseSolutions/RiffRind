using System.Numerics;
using CheeseSolutions.Theme;
using RiffRind.Ui.Guitar;

namespace RiffRind.Ui;

/// <summary>Body: running text and controls. Small: notes. Emphasis: body in bold (a name, a value that matters). Heading, Title: display type.</summary>
public enum TextStyle { Body, Small, Heading, Title, Emphasis }

/// <summary>How text is set: the font's face, the room after each letter as a part of the size, capitals.</summary>
public readonly record struct TextLook(int Face, float Tracking, bool Capitals);

/// <summary>
/// The look ("Tolex", docs/ui-facelift.md §4, CheeseHub ADR 0024): the suite's dark palette (CheeseSolutions.Theme:
/// grounds, controls, text, status, scrim) with RiffRind's red accent, square corners, an amp's cream control panel
/// where a title stands; colour otherwise only where it means something (good / warning / bad, the strings). What is
/// RiffRind's own (domain tokens): the cream panel, the gear's materials, the pedals' colours, the strings and the
/// seats. Sizes are in layout units (<see cref="Gui.ReferenceHeight"/> of them make the window's height at scale 1).
/// </summary>
public sealed record Theme
{
    /// <summary>The default look; every token's initial value below is its Dark value.</summary>
    public static Theme Dark { get; } = new();

    /// <summary>The suite's palette variant it is based on (a theme file keeps its basis's).</summary>
    public PaletteVariant Variant { get; init; } = PaletteVariant.Dark;

    /// <summary>
    /// The suite's Light palette (CheeseHub D10, 2026-12-13): the gear looks the same as in Dark with a softer shadow,
    /// the amp's panel turns black with cream lettering so it still stands out, and the hint bar is a light strip.
    /// </summary>
    public static Theme Light { get; } = Suited(PaletteVariant.Light) with
    {
        Inset = Suite.Of(Tokens.Light.Hover),
        Bar = Suite.Of(Tokens.Light.Surface),
        Panel = Hex(0x1C1B19),
        PanelShade = Hex(0x0B0B0A),
        PanelText = Hex(0xF4EFE3),
        Shadow = new(0, 0, 0, 0.2f),
    };

    /// <summary>
    /// The suite's High contrast palette (D10): black grounds, white text and edges, a white panel with black
    /// lettering, and the gear's rims and marks at full brightness.
    /// </summary>
    public static Theme HighContrast { get; } = Suited(PaletteVariant.HighContrast) with
    {
        Inset = Hex(0x000000),
        Bar = Hex(0x000000),
        // (The suite's border grey is a key cap's fill in the hint bar too: darker, white lettering reads on it.)
        Hairline = Hex(0x5F5F5F),
        Panel = Hex(0xFFFFFF),
        PanelShade = Hex(0xFFFFFF),
        PanelText = Hex(0x000000),
        KnobRim = new(0.92f, 0.92f, 0.94f, 1),
        KnobRimLit = new(1, 1, 1, 1),
        KnobMark = new(1, 1, 1, 1),
        Metal = new(0.86f, 0.87f, 0.9f, 1),
        GearShade = new(0, 0, 0, 0.6f),
    };

    /// <summary>The theme for <paramref name="variant"/>.</summary>
    public static Theme For(PaletteVariant variant) => variant switch
    {
        PaletteVariant.Light => Light,
        PaletteVariant.HighContrast => HighContrast,
        _ => Dark,
    };

    /// <summary>The variant that follows the desktop: Light when it prefers light, else Dark (also when it doesn't say).</summary>
    public static PaletteVariant SystemVariant(bool? prefersDark) => prefersDark == false ? PaletteVariant.Light : PaletteVariant.Dark;

    /// <summary>The Dark theme with every token that comes from the suite's palette taken from <paramref name="variant"/>.</summary>
    internal static Theme Suited(PaletteVariant variant)
    {
        var p = Tokens.For(variant);
        var accent = Tokens.Accent(Suite.AccentName, variant);
        return new Theme
        {
            Variant = variant,
            Background = Suite.Of(p.Background),
            Surface = Suite.Of(p.Surface),
            Control = Suite.Of(p.Raised),
            ControlHover = Suite.Of(p.Hover),
            ControlActive = Suite.Of(p.BorderStrong),
            Inset = Darker(Suite.Of(p.Background), 0.55f),
            Accent = Suite.Of(accent),
            Selection = Suite.Of(Tokens.AccentStrong(Suite.AccentName, variant)),
            Text = Suite.Of(p.Text),
            TextDim = Suite.Of(p.TextMuted),
            TextDisabled = Suite.Of(p.TextFaint),
            Good = Suite.Of(p.Success),
            Warn = Suite.Of(p.Warning),
            Bad = Suite.Of(p.Danger),
            Border = Suite.Of(p.BorderStrong),
            Hairline = Suite.Of(p.Border),
            Selected = Suite.Of(accent.WithAlpha(Tokens.AccentAlphaSoft * 1.5).Over(p.Background)),
            OnAccent = Suite.Of(p.AccentForeground),
            Scrim = Suite.Of(p.Scrim),
        };
    }

    private static Vector4 Hex(uint rgb, float alpha = 1) => new((rgb >> 16 & 0xFF) / 255f, (rgb >> 8 & 0xFF) / 255f, (rgb & 0xFF) / 255f, alpha);

    /// <summary>The suite's tokens as this renderer's colours (CheeseHub theming.md).</summary>
    private static class Suite
    {
        public const SuiteAccent AccentName = SuiteAccent.Red;
        public static readonly Palette Palette = Tokens.For(PaletteVariant.Dark);
        public static Vector4 Of(Rgba c) => new(c.R / 255f, c.G / 255f, c.B / 255f, c.A / 255f);
        public static Vector4 Accent => Of(Tokens.Accent(AccentName, PaletteVariant.Dark));
        /// <summary>The accent's soft tint laid on the background, opaque: a chosen row.</summary>
        public static Vector4 AccentOnGround(double alpha) => Of(Tokens.Accent(AccentName, PaletteVariant.Dark).WithAlpha(alpha).Over(Palette.Background));
    }

    public Vector4 Background { get; init; } = Suite.Of(Suite.Palette.Background);
    /// <summary>Panels.</summary>
    public Vector4 Surface { get; init; } = Suite.Of(Suite.Palette.Surface);
    /// <summary>Buttons and setting rows: idle, under the pointer, held down.</summary>
    public Vector4 Control { get; init; } = Suite.Of(Suite.Palette.Raised);
    public Vector4 ControlHover { get; init; } = Suite.Of(Suite.Palette.Hover);
    public Vector4 ControlActive { get; init; } = Suite.Of(Suite.Palette.BorderStrong);
    /// <summary>Tracks and other insets inside a control.</summary>
    public Vector4 Inset { get; init; } = Darker(Suite.Of(Suite.Palette.Background), 0.55f);
    /// <summary>Focus, selection and the filled part of a value.</summary>
    public Vector4 Accent { get; init; } = Suite.Accent;
    /// <summary>Behind selected text.</summary>
    public Vector4 Selection { get; init; } = Suite.Of(Tokens.AccentStrong(Suite.AccentName, PaletteVariant.Dark));
    public Vector4 Text { get; init; } = Suite.Of(Suite.Palette.Text);
    public Vector4 TextDim { get; init; } = Suite.Of(Suite.Palette.TextMuted);
    public Vector4 TextDisabled { get; init; } = Suite.Of(Suite.Palette.TextFaint);
    public Vector4 Good { get; init; } = Suite.Of(Suite.Palette.Success);
    public Vector4 Warn { get; init; } = Suite.Of(Suite.Palette.Warning);
    public Vector4 Bad { get; init; } = Suite.Of(Suite.Palette.Danger);
    /// <summary>The edge of a control or a panel, and the thin line between rows.</summary>
    public Vector4 Border { get; init; } = Suite.Of(Suite.Palette.BorderStrong);
    public Vector4 Hairline { get; init; } = Suite.Of(Suite.Palette.Border);
    /// <summary>The hint bar, and the rule under the banner: the amp's black (RiffRind's own).</summary>
    public Vector4 Bar { get; init; } = Hex(0x000000);
    /// <summary>Behind the chosen row of a list or a menu: the accent, deep.</summary>
    public Vector4 Selected { get; init; } = Suite.AccentOnGround(Tokens.AccentAlphaSoft * 1.5);
    /// <summary>Text on the accent colour.</summary>
    public Vector4 OnAccent { get; init; } = Suite.Of(Suite.Palette.AccentForeground);
    /// <summary>RiffRind's own: the amp's control panel: the strip a title stands on and the rule under a page's header (from its top to its bottom), and what is written on it.</summary>
    public Vector4 Panel { get; init; } = Hex(0xF4EFE3);
    public Vector4 PanelShade { get; init; } = Hex(0xDDD6C6);
    public Vector4 PanelText { get; init; } = Hex(0x141414);
    /// <summary>Over the screen behind a dialog or an overlay.</summary>
    public Vector4 Scrim { get; init; } = Suite.Of(Suite.Palette.Scrim);

    // Gear drawn as gear (knobs, stomp switches, the pedalboard): its own materials, not the controls' colours.
    /// <summary>A knob's rim: at rest, and under the pointer or the focus.</summary>
    public Vector4 KnobRim { get; init; } = new(0.78f, 0.79f, 0.82f, 1);
    public Vector4 KnobRimLit { get; init; } = new(0.92f, 0.92f, 0.94f, 1);
    public Vector4 KnobFace { get; init; } = new(0.09f, 0.09f, 0.1f, 1);
    /// <summary>The pointer line on a knob.</summary>
    public Vector4 KnobMark { get; init; } = new(0.95f, 0.95f, 0.95f, 1);
    /// <summary>The lit part of a knob's scale on a pedal.</summary>
    public Vector4 KnobScale { get; init; } = new(1, 0.92f, 0.7f, 1);
    /// <summary>A stomp switch and other bare metal: at rest, lit, held down.</summary>
    public Vector4 Metal { get; init; } = new(0.74f, 0.75f, 0.79f, 1);
    public Vector4 MetalLit { get; init; } = new(0.9f, 0.91f, 0.94f, 1);
    public Vector4 MetalHeld { get; init; } = new(0.55f, 0.56f, 0.6f, 1);
    public Vector4 Led { get; init; } = new(1, 0.2f, 0.16f, 1);
    public Vector4 LedOff { get; init; } = new(0.12f, 0.05f, 0.05f, 1);
    /// <summary>The shade under a part that stands off its panel, and an unlit mark on a scale.</summary>
    public Vector4 GearShade { get; init; } = new(0, 0, 0, 0.35f);
    /// <summary>A pedal's value window: at rest, lit, and its text.</summary>
    public Vector4 Readout { get; init; } = new(0.08f, 0.08f, 0.09f, 1);
    public Vector4 ReadoutLit { get; init; } = new(0.16f, 0.16f, 0.18f, 1);
    public Vector4 ReadoutText { get; init; } = new(1, 0.86f, 0.55f, 1);
    public Vector4 Cable { get; init; } = new(0.03f, 0.03f, 0.035f, 1);
    public Vector4 Plug { get; init; } = new(0.7f, 0.71f, 0.74f, 1);
    /// <summary>The piping and lettering of an amp.</summary>
    public Vector4 Trim { get; init; } = new(0.86f, 0.72f, 0.42f, 1);
    /// <summary>Lettering on an enclosure.</summary>
    public Vector4 GearText { get; init; } = new(1, 1, 1, 1);
    /// <summary>A cabinet's grill cloth and its weave.</summary>
    public Vector4 GrillCloth { get; init; } = new(0.2f, 0.18f, 0.15f, 1);
    public Vector4 GrillWeave { get; init; } = new(0.1f, 0.09f, 0.08f, 1);
    /// <summary>The shadow a card, a dialog or a glowing button casts.</summary>
    public Vector4 Shadow { get; init; } = new(0, 0, 0, 0.55f);

    /// <summary><paramref name="color"/> towards black by <paramref name="amount"/> (0..1): a part switched off, a recess.</summary>
    public static Vector4 Darker(Vector4 color, float amount) => new(color.X * (1 - amount), color.Y * (1 - amount), color.Z * (1 - amount), color.W);
    /// <summary><paramref name="color"/> towards white by <paramref name="amount"/> (0..1): an edge that catches the light.</summary>
    public static Vector4 Lighter(Vector4 color, float amount) => new(color.X + (1 - color.X) * amount, color.Y + (1 - color.Y) * amount, color.Z + (1 - color.Z) * amount, color.W);

    /// <summary>A pedal's enclosure by its effect's type: a pedal of each kind looks like one.</summary>
    public IReadOnlyDictionary<string, Vector4> Effects { get; init; } = new Dictionary<string, Vector4>
    {
        ["gate"] = new(0.26f, 0.28f, 0.31f, 1),
        ["compressor"] = new(0.17f, 0.36f, 0.62f, 1),
        ["wah"] = new(0.15f, 0.15f, 0.16f, 1),
        ["overdrive"] = new(0.16f, 0.48f, 0.28f, 1),
        ["distortion"] = new(0.80f, 0.42f, 0.10f, 1),
        ["fuzz"] = new(0.58f, 0.14f, 0.17f, 1),
        ["eq"] = new(0.38f, 0.40f, 0.45f, 1),
        ["chorus"] = new(0.20f, 0.52f, 0.66f, 1),
        ["flanger"] = new(0.44f, 0.24f, 0.56f, 1),
        ["phaser"] = new(0.68f, 0.28f, 0.44f, 1),
        ["delay"] = new(0.12f, 0.44f, 0.44f, 1),
        ["reverb"] = new(0.20f, 0.24f, 0.50f, 1),
        ["volume"] = new(0.20f, 0.20f, 0.22f, 1),
        ["amp"] = new(0.11f, 0.11f, 0.12f, 1),
        ["cab"] = new(0.11f, 0.11f, 0.12f, 1),
        ["ampsim"] = new(0.11f, 0.11f, 0.12f, 1),
        ["cabsim"] = new(0.11f, 0.11f, 0.12f, 1),
        ["boost"] = new(0.74f, 0.66f, 0.22f, 1),
        ["rotary"] = new(0.42f, 0.27f, 0.16f, 1),
        ["tremolo"] = new(0.24f, 0.44f, 0.34f, 1),
        ["vibe"] = new(0.36f, 0.30f, 0.52f, 1),
        ["tape"] = new(0.50f, 0.42f, 0.30f, 1),
        ["spring"] = new(0.30f, 0.36f, 0.42f, 1),
        ["pitch"] = new(0.62f, 0.20f, 0.42f, 1),
        ["graphiceq"] = new(0.30f, 0.33f, 0.40f, 1),
        ["lofi"] = new(0.46f, 0.44f, 0.36f, 1),
        ["acoustic"] = new(0.60f, 0.46f, 0.28f, 1),
    };
    /// <summary>By the effect's family, for one without a colour of its own (a new effect, a plugin): never the grey
    /// of a pedal whose effect is missing.</summary>
    public IReadOnlyDictionary<string, Vector4> EffectFamilies { get; init; } = new Dictionary<string, Vector4>
    {
        ["Drive"] = new(0.16f, 0.48f, 0.28f, 1),
        ["Modulation"] = new(0.20f, 0.52f, 0.66f, 1),
        ["Time"] = new(0.12f, 0.44f, 0.44f, 1),
        ["Filter"] = new(0.38f, 0.40f, 0.45f, 1),
        ["Dynamics"] = new(0.17f, 0.36f, 0.62f, 1),
        ["Pitch"] = new(0.62f, 0.20f, 0.42f, 1),
        ["Amp"] = new(0.11f, 0.11f, 0.12f, 1),
    };
    public Vector4 EffectOther { get; init; } = new(0.28f, 0.29f, 0.33f, 1);

    /// <summary>The enclosure of an effect of <paramref name="type"/> in <paramref name="family"/>.</summary>
    public Vector4 EffectColor(string type, string? family) =>
        Effects.TryGetValue(type, out var own) ? own : family is not null && EffectFamilies.TryGetValue(family, out var shared) ? shared : EffectOther;

    public StringPalette Strings { get; init; } = StringPalette.Standard;
    /// <summary>A colour per seat (player 1 to 4), wherever a player is told apart from the others. The seats' own:
    /// whatever they play (they began as the four low strings' colours and still look like them).</summary>
    public IReadOnlyList<Vector4> Seats { get; init; } =
        [new(0.92f, 0.26f, 0.30f, 1), new(0.98f, 0.82f, 0.22f, 1), new(0.28f, 0.58f, 0.98f, 1), new(0.98f, 0.58f, 0.18f, 1)];
    public Vector4 SeatColor(int seat) => Seats[Math.Clamp(seat, 0, Seats.Count - 1)];

    public float RowHeight { get; init; } = 40;
    public float Gap { get; init; } = 8;
    public float Padding { get; init; } = 14;
    public float Radius { get; init; } = 3;
    public float FocusWidth { get; init; } = 2;
    public float ScrollbarWidth { get; init; } = 8;
    /// <summary>A page's header: the title's band above the body, and the strip the main menu's name stands on.</summary>
    public float HeaderHeight { get; init; } = 60;
    public float BannerHeight { get; init; } = 76;
    /// <summary>The margins of a page's body, and the room between its columns.</summary>
    public float PageMargin { get; init; } = 28;
    public float ColumnGap { get; init; } = 24;
    public float HintBarHeight { get; init; } = 38;
    public float BodySize { get; init; } = 17;
    public float SmallSize { get; init; } = 14;
    public float HeadingSize { get; init; } = 21;
    public float TitleSize { get; init; } = 36;

    public float Size(TextStyle style) => style switch
    {
        TextStyle.Small => SmallSize,
        TextStyle.Heading => HeadingSize,
        TextStyle.Title => TitleSize,
        _ => BodySize,
    };

    /// <summary>Titles and headings are set in the display face (else in bold), in capitals, with room between the letters.</summary>
    public bool DisplayFace { get; init; } = true;
    public bool DisplayCapitals { get; init; } = true;
    /// <summary>The room after each letter of display type, as a part of its size.</summary>
    public float DisplayTracking { get; init; } = 0.04f;

    /// <summary>How a style's text is set.</summary>
    public TextLook Look(TextStyle style) => style is TextStyle.Heading or TextStyle.Title
        ? DisplayFace ? new(Render.Font.Display, DisplayTracking, DisplayCapitals) : new(1, 0, false)
        : style == TextStyle.Emphasis ? new(1, 0, false) : default;
}
