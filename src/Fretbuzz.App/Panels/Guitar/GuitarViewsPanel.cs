using Fretbuzz.Music.Guitar;
using Fretbuzz.App.Panels.Guitar;
using Fretbuzz.Ui.Guitar;
using Fretbuzz.Views.Guitar;
using Fretbuzz.Charts.Guitar;
using Fretbuzz.Charts;
using Fretbuzz.Play;
using System.Numerics;
using Fretbuzz.AppCore;
using Fretbuzz.Render;
using Fretbuzz.Ui;
using Fretbuzz.Views;
using Fretbuzz.App.Screens;

namespace Fretbuzz.App.Panels.Guitar;

/// <summary>
/// A guitar or bass part as one player sees it: the highway and/or the tab as their view settings say
/// (<see cref="GuitarViewSettings"/>), in their string colours, on their gear's neck. Nothing allocates per frame;
/// the views' options change only when the profile's do.
/// </summary>
internal sealed class GuitarViewsPanel : IPartViews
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
    public GuitarViewsPanel(ShellContext shell, float minTab = 120)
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

    private static readonly PalmPath ExperimentPalm = Enum.TryParse<PalmPath>(Environment.GetEnvironmentVariable("FRETBUZZ_PALM"), ignoreCase: true, out var palm) ? palm : PalmPath.Averaged;
    private static readonly PalmFit ExperimentFit = Enum.TryParse<PalmFit>(Environment.GetEnvironmentVariable("FRETBUZZ_FIT"), ignoreCase: true, out var fit) ? fit : PalmFit.Cold;

    public void Draw(Gui ui, RectF pixels, Chart part, double time, Profile profile, Gear? gear)
    {
        var chart = (GuitarChart)part;
        var neck = gear?.Guitar.Neck ?? SettingsStore.DefaultNeck;
        var view = profile.View;
        Apply(view, neck, ShellContext.PaletteOf(profile));
        // (The ghost hand is the player's own size, where they said it; else a medium one.)
        _options.HandSize = profile.Guitar.Hand is { } hand ? (float)(HandReach.Stretch(hand) / HandReach.Stretch(HandSize.Medium)) : 1f;
        // (An experiment to look at in play: FRETBUZZ_PALM=planned, FRETBUZZ_FIT=followed; docs/ghost-hands.md.)
        (_options.PalmPath, _options.PalmFit) = (ExperimentPalm, ExperimentFit);
        var tabHeight = view.Guitar.Mode switch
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
            _tab.Draw(_tabTarget, (int)tab.W, (int)tab.H, chart, time, view.Guitar.Mode == ViewMode.TechnicalTab);
            ui.Draw.Image(_tabTarget.Texture, tab, Vector4.One);
        }
    }

    /// <summary>The player's settings in the views' terms, when they changed (records are replaced on a change).</summary>
    private void Apply(ViewSettings view, NeckSettings neck, StringPalette palette)
    {
        if (!ReferenceEquals(neck, _neckOf))
        {
            _neckOf = neck;
            _options.Neck = Necks.Shape(neck);
            _options.Frets = neck.Frets;
        }
        if (ReferenceEquals(view, _settingsOf) && ReferenceEquals(palette, _paletteOf)) return;
        _settingsOf = view;
        _options.NoteSpeed = view.NoteSpeed;
        _options.LeftHanded = view.Guitar.LeftHanded;
        _options.LowStringOnTop = view.Guitar.LowStringOnTop;
        _options.FretNumbersOnNotes = view.Guitar.ShowFretNumbersOnNotes;
        _options.TabSpeed = view.Guitar.TabSpeed;
        _options.Fingers = view.Guitar.ShowFingers;
        _options.Theory = view.Theory != TheoryLabels.Off;
        _options.Numerals = view.Theory == TheoryLabels.NamesAndNumerals;
        _options.ScalePositions = view.Guitar.ScalePositions;
        _options.ScaleDegrees = view.Guitar.ScaleDegrees;
        _options.HideNotes = view.HideNotes;
        _options.Facing = view.Guitar.Facing == AppCore.NeckFacing.Toward ? Views.Guitar.NeckFacing.Toward : Views.Guitar.NeckFacing.Away;
        _options.Hands = view.Guitar.GhostHands;
        _options.FingerNumbers = view.Guitar.FingerNumbers;
        _options.PluckMarks = view.Guitar.PluckMarks;
        _options.Ringing = view.Guitar.RingingStrings;
        _options.StringBends = view.Guitar.StringBends;
        _options.StringPress = view.Guitar.StringPress;
        if (!ReferenceEquals(palette, _paletteOf)) _options.StringColor = palette.Color;
        _paletteOf = palette;
    }

    public void Dispose()
    {
        _highway.Dispose();
        _tab.Dispose();
        _highwayTarget.Dispose();
        _tabTarget.Dispose();
    }
}
