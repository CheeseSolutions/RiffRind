using System.Numerics;
using CheeseSolutions.Theme;
using RiffRind.Render;
using RiffRind.Ui;
using RiffRind.Ui.Guitar;

namespace RiffRind.App;

/// <summary>
/// Every widget of <see cref="RiffRind.Ui"/> on one screen (<c>riffrind --gallery</c>): the place to try the UI layer
/// with the keyboard alone and the mouse alone, and to see a theme or scale change. Needs no engine.
/// </summary>
internal sealed class UiGallery
{
    private static readonly string[] Scales = ["75 %", "100 %", "125 %", "150 %", "200 %"];
    private static readonly float[] ScaleValues = [0.75f, 1, 1.25f, 1.5f, 2];
    private static readonly string[] Palettes = ["Standard", "Colour-blind"];
    private static readonly string[] Views = ["Highway", "Tab", "Technical tab", "Highway + tab"];
    private static readonly string[] Themes = ["Dark", "Light", "High contrast", "Loud (a test: every token its own colour)"];
    private static readonly PaletteVariant[] Variants = [PaletteVariant.Dark, PaletteVariant.Light, PaletteVariant.HighContrast];
    private static readonly string[] Pages = ["Lists and chords", "Drawing and icons"];
    private static readonly Icon[] AllIcons = [.. Enum.GetValues<Icon>().Where(i => i != Icon.None)];
    /// <summary>Worked out, not drawn by hand: the first fingering of each chord in standard tuning (the barre A is the second).</summary>
    private static readonly (string Name, RiffRind.Music.Guitar.ChordFingering Fingering)[] Chords =
    [
        .. new[] { "C", "F" }.Select(n => (n, RiffRind.Music.Guitar.ChordFingerings.For(RiffRind.Music.ChordSymbol.Parse(n)!.Value, RiffRind.Music.Guitar.TuningPresets.Default)[0])),
        ("A", RiffRind.Music.Guitar.ChordFingerings.For(RiffRind.Music.ChordSymbol.Parse("A")!.Value, RiffRind.Music.Guitar.TuningPresets.Default)[1]),
        ("C", RiffRind.Music.Guitar.ChordFingerings.For(RiffRind.Music.ChordSymbol.Parse("C")!.Value, RiffRind.Music.Guitar.TuningPresets.Default)[0]),
    ];

    private readonly Gui _ui;
    private readonly string[] _songs = [.. Enumerable.Range(1, 10_000).Select(i => $"Song number {i}")];
    private readonly string[] _artists = [.. Enumerable.Range(1, 10_000).Select(i => $"Artist {(i * 7919) % 97 + 1}")];
    private readonly TextBuffer _name = new("Player 1", 32);
    private int _scale = 1, _palette, _view, _song, _page, _theme;
    private float _volume = -6, _speed = 12, _time;
    private bool _mute, _detection = true, _leftHanded;
    private readonly bool[] _options = new bool[8];

    private UiGallery(Gui ui) => _ui = ui;

    /// <summary>The chosen theme (the last is the loud test, over Dark) with the chosen string colours.</summary>
    private void ApplyTheme() =>
        _ui.Theme = (_theme < Variants.Length ? Theme.For(Variants[_theme]) : ThemeLibrary.Loud(Theme.Dark)) with { Strings = _palette == 0 ? StringPalette.Standard : StringPalette.ColorBlind };

    public static void Run(StartOptions options)
    {
        using var window = new GameWindow("RiffRind widget gallery", 1280, 720, options.Vsync, framed: true);
        using var font = new Font();
        using var renderer = new DrawListRenderer(window.Renderer, font);
        var ui = new Gui(font) { Animate = !options.TakesPictures, Frame = new WindowFrame(window, stills: false) };
        UiAssets.Load(window.Renderer, ui);
        // --screen drawing opens on the page of what the draw list draws.
        var gallery = new UiGallery(ui)
        {
            _page = options.Screen == "drawing" ? 1 : 0,
            _theme = options.Screen == "loud" ? Themes.Length - 1 : options.Variant is { } v ? Array.IndexOf(Variants, v) : 0,
        };
        gallery.ApplyTheme();
        AppLoop.Run(options, window, ui.Input, () => new Vector3(ui.Theme.Background.X, ui.Theme.Background.Y, ui.Theme.Background.Z), () => { }, dt =>
        {
            var (w, h) = window.FramebufferSize;
            ui.Begin(w, h, (float)dt, pointerScale: (float)w / Math.Max(1, window.Size.W));
            gallery.Draw((float)dt);
            ui.End();
            window.TextInput = ui.AcceptsText;
            renderer.Draw(ui.Draw, w, h);
        });
        UiAssets.Release(window.Renderer, ui);
    }

    private void Draw(float dt)
    {
        var ui = _ui;
        _time += dt;
        var content = ui.Page;
        var half = (content.W - 24) / 2;

        ui.BeginPanel(new RectF(content.X, content.Y, half, content.H), frame: true);
        ui.Label("Widget gallery", TextStyle.Title);
        ui.Label("Everything here works with the keyboard alone and with the mouse alone.", TextStyle.Small, dim: true);
        ui.Space(4);
        ui.BeginScroll("widgets", ui.Remaining); // the column scrolls when the window is small or the scale large
        ui.BeginRow([0, 0, 0]);
        ui.FocusByDefault();
        if (ui.Button("Info toast")) ui.Toast("Saved the preset.");
        if (ui.Button("Warning toast")) ui.Toast("The input is clipping.", ToastKind.Warning);
        if (ui.Button("Error toast")) ui.Toast("The audio device was unplugged.", ToastKind.Error, 6);
        ui.EndRow();
        ui.Choice("On the right", ref _page, Pages);
        if (ui.Choice("UI scale", ref _scale, Scales)) ui.Scale = ScaleValues[_scale];
        // (Both are live: the next frame is drawn in the new theme.)
        if (ui.Choice("Theme", ref _theme, Themes) | ui.Choice("String colours", ref _palette, Palettes))
            ApplyTheme();
        ui.Slider("Output volume", ref _volume, -60, 0, 0.5f, "0.0", " dB");
        ui.Toggle("Mute", ref _mute);
        ui.TextField("Player name", _name);
        ui.Meter("Input level", 0.5f + 0.45f * MathF.Sin(_time * 1.7f), hold: 0.95f);
        ui.BeginDisabled();
        ui.Button("A disabled button");
        ui.EndDisabled();
        ui.Separator();
        ui.Label("More settings", TextStyle.Heading);
        ui.Choice("View", ref _view, Views);
        ui.Slider("Note speed", ref _speed, 4, 20, 0.5f);
        ui.Toggle("Note detection", ref _detection);
        ui.Toggle("Left-handed", ref _leftHanded);
        Span<char> label = stackalloc char[24];
        for (var i = 0; i < _options.Length; i++)
        {
            ui.PushId(i);
            label.TryWrite($"Option {i + 1}##option", out var n);
            ui.Toggle(label[..n], ref _options[i]);
            ui.PopId();
        }
        ui.EndScroll();
        ui.EndPanel();

        if (_page == 1) DrawDrawing(new RectF(content.X + half + 24, content.Y, half, content.H));
        else DrawLists(new RectF(content.X + half + 24, content.Y, half, content.H));

        ui.HintBar(NavHints.Form);
        if (ui.Back()) ui.Toast("Back: a screen would close here.");
    }

    private void DrawLists(RectF area)
    {
        var ui = _ui;
        ui.BeginPanel(area, frame: true);
        ui.Label("A list of 10,000 rows", TextStyle.Heading);
        var range = ui.BeginList("songs", _songs.Length, ref _song, ui.Remaining - 70 - 190);
        for (var i = range.First; i < range.End; i++)
        {
            if (ui.ListRow(i, out var row)) ui.Toast($"Opened {_songs[i]}.", ToastKind.Good);
            ui.TextIn(row, _songs[i], ui.Theme.Text);
            ui.TextIn(row, _artists[i], ui.Theme.TextDim, TextStyle.Small, Align.Right);
        }
        ui.EndList();
        ui.Label("Chord boxes (the last one left-handed)", TextStyle.Small, dim: true);
        var boxes = ui.Reserve(160);
        for (var i = 0; i < Chords.Length; i++)
        {
            var fingering = Chords[i].Fingering;
            ui.ChordDiagram(new RectF(boxes.X + i * boxes.W / Chords.Length, boxes.Y, boxes.W / Chords.Length, boxes.H).Inset(4, 0), Chords[i].Name, fingering.Frets, fingering.Fingers, mirrored: i == Chords.Length - 1);
        }
        ui.Label("String colours (low to high)", TextStyle.Small, dim: true);
        ui.BeginRow([0, 0, 0, 0, 0, 0], 24);
        for (var s = 0; s < 6; s++) ui.Draw.Rect(ui.Px(ui.Reserve()), ui.Theme.Strings.Color(s, 6), 4 * ui.Unit);
        ui.EndRow();
        ui.EndPanel();
    }

    /// <summary>What the draw list draws beyond flat rectangles: shadows, gradients, corners, lines, arcs and the icons.</summary>
    private void DrawDrawing(RectF area)
    {
        var ui = _ui;
        var theme = ui.Theme;
        var u = ui.Unit;
        ui.BeginPanel(area, frame: true);
        ui.Label("Shadows, gradients, corners", TextStyle.Heading);
        var row = ui.Reserve(110);
        var w = (row.W - 2 * 20) / 3;
        // A card: its shadow first, then a gradient from a lighter top, a header with only the top corners round.
        var card = new RectF(row.X + 6, row.Y + 6, w - 12, row.H - 26);
        ui.Draw.Shadow(ui.Px(card), theme.Shadow, 10 * u, blur: 14 * u, dy: 8 * u);
        ui.Draw.Gradient(ui.Px(card), theme.ControlHover, theme.Surface, 10 * u);
        ui.Draw.Rect(ui.Px(card with { H = 26 }), theme.Accent, Corners.Top(10 * u));
        ui.Draw.Border(ui.Px(card), theme.ControlActive, MathF.Max(1, MathF.Round(u)), 10 * u);
        ui.TextIn(card with { H = 26 }, "A card", theme.Background, TextStyle.Small, Align.Center);
        // A button with a glow of its own colour under it.
        var glow = new RectF(row.X + w + 20 + 6, row.Y + 24, w - 12, 44);
        ui.Draw.Shadow(ui.Px(glow), theme.Accent with { W = 0.45f }, 8 * u, blur: 12 * u, dy: 6 * u);
        ui.Draw.Gradient(ui.Px(glow), Theme.Lighter(theme.Accent, 0.25f), theme.Accent, 8 * u);
        ui.TextIn(glow, "Play", theme.Background, TextStyle.Heading, Align.Center);
        // One round corner each, and a sideways gradient.
        var corners = new RectF(row.X + 2 * (w + 20) + 6, row.Y + 12, w - 12, 70);
        ui.Draw.Gradient(ui.Px(corners), theme.Good, theme.Warn, new Corners(28 * u, 4 * u, 28 * u, 4 * u), sideways: true);

        ui.Label("Lines and arcs", TextStyle.Heading);
        row = ui.Reserve(110);
        // A knob as arcs and a line: the scale, its lit part, the cap and the pointer.
        var value = 0.5f + 0.4f * MathF.Sin(_time);
        float cx = (row.X + 60) * u, cy = (row.Y + 58) * u, r = 40 * u;
        ui.Draw.Arc(cx, cy, r, -45, 225, theme.Inset, 6 * u);
        ui.Draw.Arc(cx, cy, r, 225 - 270 * value, 225, theme.Accent, 6 * u);
        ui.Draw.Shadow(new RectF(cx - 28 * u, cy - 28 * u, 56 * u, 56 * u), theme.Shadow, 28 * u, blur: 6 * u, dy: 4 * u);
        ui.Draw.Gradient(new RectF(cx - 28 * u, cy - 28 * u, 56 * u, 56 * u), theme.ControlActive, theme.Control, 28 * u);
        var angle = (225 - 270 * value) * MathF.PI / 180;
        ui.Draw.Line(cx + MathF.Cos(angle) * 8 * u, cy - MathF.Sin(angle) * 8 * u, cx + MathF.Cos(angle) * 23 * u, cy - MathF.Sin(angle) * 23 * u, theme.Text, 3 * u);
        // Lines at angles, thin and thick: their edges stay smooth.
        for (var k = 0; k < 9; k++)
        {
            var x = (row.X + 150 + k * 30) * u;
            ui.Draw.Line(x, (row.Y + 96) * u, x + (k - 2) * 12 * u, (row.Y + 14) * u, theme.Strings.Color(k % 6, 6), (1 + k * 0.6f) * u);
        }

        ui.Label("Icons (Lucide), at three sizes", TextStyle.Heading);
        var grid = ui.Reserve(ui.Remaining);
        const int perRow = 14;
        var cell = grid.W / perRow;
        ui.Draw.PushClip(ui.Px(grid));
        for (var i = 0; i < AllIcons.Length; i++)
            ui.Icon(AllIcons[i], new RectF(grid.X + i % perRow * cell, grid.Y + i / perRow * cell, cell, cell).Inset((cell - 24) / 2, (cell - 24) / 2), theme.Text);
        var below = grid.Y + ((AllIcons.Length + perRow - 1) / perRow) * cell + 8;
        var at = grid.X;
        foreach (var size in (ReadOnlySpan<float>)[16, 20, 32, 48])
        {
            ui.Icon(Icon.Guitar, new RectF(at, below, size, size), theme.Accent);
            ui.Icon(Icon.Settings, new RectF(at + size + 8, below, size, size), theme.TextDim);
            at += 2 * size + 28;
        }
        ui.Draw.PopClip();
        ui.EndPanel();
    }
}
