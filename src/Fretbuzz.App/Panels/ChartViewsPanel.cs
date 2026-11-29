using System.Numerics;
using Fretbuzz.AppCore;
using Fretbuzz.Game;
using Fretbuzz.Render;
using Fretbuzz.Ui;
using Fretbuzz.Views;
using Fretbuzz.App.Screens;

namespace Fretbuzz.App.Panels;

/// <summary>
/// A part as one player sees it: the highway and/or the tab as their view settings say (<see cref="ViewSettings"/>),
/// in their string colours, drawn into render targets and put on the screen. The Play screen has one per seat, the
/// sync screen one. Nothing allocates per frame; the views' options change only when the profile's do.
/// </summary>
internal sealed class ChartViewsPanel : IDisposable
{
    private readonly RenderTarget _highwayTarget, _tabTarget;
    private readonly HighwayView _highway;
    private readonly TabView _tab;
    private readonly ViewOptions _options = new();
    private readonly float _minTab;
    private ViewSettings? _settingsOf;
    private StringPalette? _paletteOf;
    private NeckSettings? _neckOf;

    /// <param name="minTab">The tab's least height (pixels) when it shares the view with the highway.</param>
    public ChartViewsPanel(ShellContext shell, float minTab = 120)
    {
        var renderer = shell.Window.Renderer;
        _highwayTarget = new RenderTarget(renderer, samples: 4);
        _tabTarget = new RenderTarget(renderer, samples: 4);
        _highway = new HighwayView(renderer, shell.Font) { Options = _options };
        _tab = new TabView(renderer, shell.Font) { Options = _options };
        _minTab = minTab;
        _options.Texts = new ViewTexts(shell.T("view.next"), shell.T("view.in"), shell.T("view.seconds"), shell.T("view.firstnote"),
            shell.T("view.streak"), shell.T("view.of"), shell.T("view.miss"), shell.T("view.early"), shell.T("view.late"),
            shell.T("view.downto"), shell.T("view.upto"), shell.T("view.to"), shell.T("view.fret"), shell.T("view.frets"), shell.T("view.arpeggio"));
    }

    /// <summary>Detection results to show; null shows the chart only.</summary>
    public NoteResults? Results
    {
        set => _highway.Results = _tab.Results = value;
    }

    /// <summary>Draws <paramref name="chart"/> at <paramref name="time"/> into <paramref name="pixels"/> (window pixels) for
    /// <paramref name="profile"/> on a gear with <paramref name="neck"/>.</summary>
    public void Draw(Gui ui, RectF pixels, ChartData chart, double time, Profile profile, NeckSettings neck)
    {
        var view = profile.View;
        Apply(view, neck, ShellContext.PaletteOf(profile));
        var tabHeight = view.Mode switch
        {
            ViewMode.Highway => 0,
            ViewMode.HighwayAndTab => MathF.Round(Math.Clamp(pixels.H * 0.36f, _minTab, 420)),
            _ => pixels.H,
        };
        var highway = new RectF(pixels.X, pixels.Y, pixels.W, pixels.H - tabHeight);
        var tab = new RectF(pixels.X, pixels.Bottom - tabHeight, pixels.W, tabHeight);
        if (highway.H >= 16)
        {
            _highway.Draw(_highwayTarget, (int)highway.W, (int)highway.H, chart, time);
            ui.Draw.Image(_highwayTarget.Texture, highway, Vector4.One);
        }
        if (tab.H >= 16)
        {
            _tab.Draw(_tabTarget, (int)tab.W, (int)tab.H, chart, time, view.Mode == ViewMode.TechnicalTab);
            ui.Draw.Image(_tabTarget.Texture, tab, Vector4.One);
        }
    }

    /// <summary>The player's settings in the views' terms, when they changed (records are replaced on a change).</summary>
    private void Apply(ViewSettings view, NeckSettings neck, StringPalette palette)
    {
        if (!ReferenceEquals(neck, _neckOf))
        {
            _neckOf = neck;
            _options.Neck = Shape(neck);
            _options.Frets = neck.Frets;
        }
        if (ReferenceEquals(view, _settingsOf) && ReferenceEquals(palette, _paletteOf)) return;
        _settingsOf = view;
        _options.NoteSpeed = view.NoteSpeed;
        _options.LeftHanded = view.LeftHanded;
        _options.LowStringOnTop = view.LowStringOnTop;
        _options.FretNumbersOnNotes = view.ShowFretNumbersOnNotes;
        _options.TabSpeed = view.TabSpeed;
        _options.Fingers = view.ShowFingers;
        _options.Theory = view.Theory != TheoryLabels.Off;
        _options.Numerals = view.Theory == TheoryLabels.NamesAndNumerals;
        _options.ScalePositions = view.ScalePositions;
        _options.ScaleDegrees = view.ScaleDegrees;
        _options.HideNotes = view.HideNotes;
        _options.Facing = view.Facing == AppCore.NeckFacing.Toward ? Views.NeckFacing.Toward : Views.NeckFacing.Away;
        _options.Hands = view.GhostHands;
        _options.FingerNumbers = view.FingerNumbers;
        _options.Ringing = view.RingingStrings;
        _options.StringBends = view.StringBends;
        _options.StringPress = view.StringPress;
        if (!ReferenceEquals(palette, _paletteOf)) _options.StringColor = palette.Color;
        _paletteOf = palette;
    }

    /// <summary>A gear's neck in the views' terms: the preset it names, or its own measures (0: a flat board).</summary>
    public static NeckShape Shape(NeckSettings neck)
    {
        if (!neck.IsCustom)
        {
            foreach (var preset in NeckShape.Presets)
                if (preset.Id == neck.Preset) return preset;
            return NeckShape.Presets[0];
        }
        static float Radius(float mm) => mm <= 0 ? float.PositiveInfinity : mm;
        return new NeckShape(NeckSettings.Custom, neck.NutGapMm, neck.BridgeGapMm, Radius(neck.NutRadiusMm), Radius(neck.BridgeRadiusMm),
            neck.ThicknessMm, neck.CurveScale);
    }

    public void Dispose()
    {
        _highway.Dispose();
        _tab.Dispose();
        _highwayTarget.Dispose();
        _tabTarget.Dispose();
    }
}
