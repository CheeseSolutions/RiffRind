using Fretbuzz.Charts.Guitar;
using System.Numerics;

namespace Fretbuzz.Views.Guitar;

/// <summary>The words over the picture (<see cref="ChartHud"/>): the section and its scale or arpeggio, the next section, the score, the latest verdict.</summary>
public sealed partial class HighwayView
{
    private void DrawHud(GuitarChart chart, double time)
    {
        var s = _textScale;
        var texts = Options.Texts;
        var section = _hud.Section(chart, time, _width, s, Options.Theory);
        // The scale of the passage being played (or coming within two seconds) under the section.
        var nextY = ChartHud.FirstLine * s;
        // (A chord picked string by string: its name instead.)
        if (Options.Theory && chart.Theory.ArpeggioAt(time, ahead: 1) is var a and >= 0 && chart.Theory.ArpeggioNames[a].Length > 0)
        {
            var span = _buffer.AsSpan();
            if (span.TryWrite($"{chart.Theory.ArpeggioNames[a]} {texts.Arpeggio}", out var n)) _hud.Named(span[..n], _width, nextY, s);
            nextY += ChartHud.LineHeight * s;
        }
        else if (Options.Theory && chart.Theory.PhraseAt(time, ahead: 2) is var p and >= 0)
            nextY = _hud.Passage(chart.Theory.Phrases[p].Name, _hud.PhraseDetail(chart, p, texts, chart.Theory.Necks), _width, nextY, s);
        _hud.NextSection(chart, section, time, _width, nextY, s, texts);
        if (Results is { } results && ReferenceEquals(results.Chart, chart))
        {
            _hud.Score(results, s, texts);
            // The latest verdict's word above the now line.
            var top = StringY(Options.LowStringOnTop ? 0 : chart.Strings - 1, chart.Strings, _camX);
            if (ChartHud.HasVerdict(results, time) && Project(new Vector3(_camX, top + 0.55f, 0), out var at, out _)) _hud.Verdict(results, time, at, s, texts);
        }
        _hud.FirstNote(chart, time, _width, _height, s, texts);
    }
}
