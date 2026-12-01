using Fretbuzz.Ui.Guitar;
using System.Numerics;
using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.App;

/// <summary>
/// Every widget of <see cref="Fretbuzz.Ui"/> on one screen (<c>fretbuzz --gallery</c>): the place to try the UI layer
/// with the keyboard alone and the mouse alone, and to see a theme or scale change. Needs no engine.
/// </summary>
internal sealed class UiGallery
{
    private static readonly string[] Scales = ["75 %", "100 %", "125 %", "150 %", "200 %"];
    private static readonly float[] ScaleValues = [0.75f, 1, 1.25f, 1.5f, 2];
    private static readonly string[] Palettes = ["Standard", "Colour-blind"];
    private static readonly string[] Views = ["Highway", "Tab", "Technical tab", "Highway + tab"];
    /// <summary>Worked out, not drawn by hand: the first fingering of each chord in standard tuning (the barre A is the second).</summary>
    private static readonly (string Name, Fretbuzz.Music.Guitar.ChordFingering Fingering)[] Chords =
    [
        .. new[] { "C", "F" }.Select(n => (n, Fretbuzz.Music.Guitar.ChordFingerings.For(Fretbuzz.Music.ChordSymbol.Parse(n)!.Value, Fretbuzz.Music.Guitar.TuningPresets.Default)[0])),
        ("A", Fretbuzz.Music.Guitar.ChordFingerings.For(Fretbuzz.Music.ChordSymbol.Parse("A")!.Value, Fretbuzz.Music.Guitar.TuningPresets.Default)[1]),
        ("C", Fretbuzz.Music.Guitar.ChordFingerings.For(Fretbuzz.Music.ChordSymbol.Parse("C")!.Value, Fretbuzz.Music.Guitar.TuningPresets.Default)[0]),
    ];
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back"),
    ];

    private readonly Gui _ui;
    private readonly string[] _songs = [.. Enumerable.Range(1, 10_000).Select(i => $"Song number {i}")];
    private readonly string[] _artists = [.. Enumerable.Range(1, 10_000).Select(i => $"Artist {(i * 7919) % 97 + 1}")];
    private readonly TextBuffer _name = new("Player 1", 32);
    private int _scale = 1, _palette, _view, _song;
    private float _volume = -6, _speed = 12, _time;
    private bool _mute, _detection = true, _leftHanded;
    private readonly bool[] _options = new bool[8];

    private UiGallery(Gui ui) => _ui = ui;

    public static void Run()
    {
        using var window = new GameWindow("Fretbuzz widget gallery", 1280, 720, vsync: Environment.GetEnvironmentVariable("FRETBUZZ_VSYNC") != "0");
        using var font = new Font();
        using var renderer = new DrawListRenderer(window.Renderer, font);
        var ui = new Gui(font);
        var gallery = new UiGallery(ui);
        AppLoop.Run(window, ui.Input, new Vector3(ui.Theme.Background.X, ui.Theme.Background.Y, ui.Theme.Background.Z), () => { }, dt =>
        {
            var (w, h) = window.FramebufferSize;
            ui.Begin(w, h, (float)dt, pointerScale: (float)w / Math.Max(1, window.Size.W));
            gallery.Draw((float)dt);
            ui.End();
            window.TextInput = ui.WantsText;
            renderer.Draw(ui.Draw, w, h);
        });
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
        if (ui.Choice("UI scale", ref _scale, Scales)) ui.Scale = ScaleValues[_scale];
        if (ui.Choice("String colours", ref _palette, Palettes))
            ui.Theme = ui.Theme with { Strings = _palette == 0 ? StringPalette.Standard : StringPalette.ColorBlind };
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

        ui.BeginPanel(new RectF(content.X + half + 24, content.Y, half, content.H), frame: true);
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

        ui.HintBar(Hints);
        if (ui.Back()) ui.Toast("Back: a screen would close here.");
    }
}
