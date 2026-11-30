using Fretbuzz.Charts;
using Fretbuzz.Play;
using Fretbuzz.Render;

namespace Fretbuzz.Views;

/// <summary>
/// A way to see a chart being played, whatever instrument it is for: draws the chart at a time into a render target
/// and shows what the judge found. An instrument brings its own (the guitar: <see cref="Guitar.HighwayView"/> and
/// <see cref="Guitar.TabView"/>); a view is only ever handed charts of its instrument.
/// </summary>
public interface IChartView : IDisposable
{
    /// <summary>Detection results to show; null shows the chart only.</summary>
    NoteResults? Results { get; set; }
    void Draw(RenderTarget target, int width, int height, Chart chart, double time);
}
