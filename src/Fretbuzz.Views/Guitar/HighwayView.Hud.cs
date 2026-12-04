using Fretbuzz.Charts.Guitar;
using System.Numerics;

namespace Fretbuzz.Views.Guitar;

/// <summary>The words over the picture (<see cref="ChartHud"/>): the section and its scale or arpeggio, the next section, the score, the latest verdict.</summary>
public sealed partial class HighwayView
{
    private void DrawHud(GuitarChart chart, double time)
    {
        // (The latest verdict's word: above the now line.)
        var top = StringY(Options.LowStringOnTop ? 0 : chart.Strings - 1, chart.Strings, _camX);
        Vector2? verdictAt = Project(new Vector3(_camX, top + 0.55f, 0), out var at, out _) ? at : null;
        // (A chord picked string by string, now or within a second: its name instead of the passage's scale.)
        var named = _buffer.AsSpan();
        named = chart.Theory.ArpeggioAt(time, ahead: 1) is var a and >= 0 && chart.Theory.ArpeggioNames[a].Length > 0
            ? named[..ViewTexts.Fill(named, Options.Texts.Arpeggio, "name", chart.Theory.ArpeggioNames[a])] : default;
        _hud.Draw(chart, time, _width, _height, _textScale, Options.Texts, Options.Theory, named, chart.Theory.Necks, Results, verdictAt);
    }
}
