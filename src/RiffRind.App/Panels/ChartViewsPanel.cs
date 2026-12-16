using RiffRind.App.Screens;
using RiffRind.AppCore;
using RiffRind.Charts;
using RiffRind.Music;
using RiffRind.Play;
using RiffRind.Render;
using RiffRind.Ui;

namespace RiffRind.App.Panels;

/// <summary>
/// A part as one player sees it, drawn into render targets and put on the screen: the views of the part's instrument
/// (<see cref="InstrumentUi.Views"/>), as the player's view settings say. The Play screen has one per seat, the sync
/// screen one. The views of a kind of instrument are made when a chart is first drawn with them
/// (<see cref="InstrumentUi.ViewsFor"/>).
/// </summary>
internal sealed class ChartViewsPanel(ShellContext shell, float minStrip = 120) : IDisposable
{
    private readonly List<(InstrumentKind Kind, IPartViews Views)> _views = [];
    private NoteResults? _results;

    /// <summary>Detection results to show; null shows the chart only.</summary>
    public NoteResults? Results
    {
        set
        {
            _results = value;
            foreach (var (_, views) in _views) views.Results = value;
        }
    }

    /// <summary>Draws <paramref name="chart"/> at <paramref name="time"/> into <paramref name="pixels"/> (window pixels) for
    /// <paramref name="profile"/> playing <paramref name="gear"/> (null: nobody's gear, the instrument as it comes).
    /// True when the picture shows the score itself (<see cref="IPartViews.Draw"/>).</summary>
    public bool Draw(Gui ui, RectF pixels, Chart chart, double time, Profile profile, Gear? gear) =>
        ViewsOf(InstrumentUi.ViewsFor(chart, gear)).Draw(ui, pixels, chart, time, profile, gear);

    private IPartViews ViewsOf(InstrumentKind kind)
    {
        foreach (var (k, views) in _views) if (k == kind) return views;
        var made = InstrumentUi.Views(kind, shell, minStrip);
        made.Results = _results;
        _views.Add((kind, made));
        return made;
    }

    public void Dispose()
    {
        foreach (var (_, views) in _views) views.Dispose();
        _views.Clear();
    }
}
