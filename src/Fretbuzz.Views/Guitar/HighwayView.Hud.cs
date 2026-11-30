using Fretbuzz.Charts.Guitar;
using Fretbuzz.Charts;
using Fretbuzz.Play;
using System.Numerics;

namespace Fretbuzz.Views.Guitar;

/// <summary>The words over the picture: the section and its scale, the next section, the score, the latest verdict.</summary>
public sealed partial class HighwayView
{
    private void DrawHud(GuitarChart chart, double time)
    {
        var s = _textScale;
        var texts = Options.Texts;
        var dim = new Vector4(0.7f, 0.7f, 0.78f, 1);
        var section = chart.SectionAt(time);
        if (section >= 0) _text.AddCentered(Options.Theory ? chart.Theory.SectionTitles[section] : chart.Sections[section].Name, _width / 2f, 30 * s, 26 * s, new Vector4(1, 1, 1, 0.95f), face: 1);
        // The scale of the passage being played (or coming within two seconds) under the section.
        var nextY = 58 * s;
        // (A chord picked string by string: its name instead.)
        if (Options.Theory && chart.Theory.ArpeggioAt(time, ahead: 1) is var a and >= 0 && chart.Theory.ArpeggioNames[a].Length > 0)
        {
            var size = 20 * s;
            var span = _buffer.AsSpan();
            if (span.TryWrite($"{chart.Theory.ArpeggioNames[a]} {texts.Arpeggio}", out var n))
                _text.AddCentered(span[..n], _width / 2f, nextY, size, ViewColors.Bend, face: 1);
            nextY += 28 * s;
        }
        else if (Options.Theory && chart.Theory.PhraseAt(time, ahead: 2) is var p and >= 0)
        {
            var phrase = chart.Theory.Phrases[p];
            var detail = PhraseDetail(chart, p);
            var size = 20 * s;
            var gap = 8 * s;
            var nameWidth = _text.Font.Width(phrase.Name, size, 1);
            var x = _width / 2f - (nameWidth + gap + _text.Font.Width(detail, size * 0.85f)) / 2;
            _text.Add(phrase.Name, x, nextY - size * 0.62f, size, ViewColors.Bend, face: 1);
            _text.Add(detail, x + nameWidth + gap, nextY - size * 0.85f * 0.62f, size * 0.85f, dim);
            nextY += 28 * s;
        }
        if (section + 1 < chart.Sections.Length)
        {
            var next = chart.Sections[section + 1];
            var span = _buffer.AsSpan();
            if (span.TryWrite($"{texts.NextSection} {next.Name} {texts.In} {Math.Max(0, next.Start - time):0}{texts.Seconds}", out var n))
                _text.AddCentered(span[..n], _width / 2f, nextY, 15 * s, dim);
        }
        if (Results is { } results && ReferenceEquals(results.Chart, chart)) DrawScore(chart, results, time);
        var firstNote = chart.Notes.Length > 0 ? chart.Notes[0].Time : 0;
        if (time < firstNote - 0.5 && _buffer.AsSpan().TryWrite($"{texts.FirstNoteIn} {firstNote - time:0.0}{texts.Seconds}", out var k))
            _text.AddCentered(_buffer.AsSpan(0, k), _width / 2f, _height * 0.42f, 22 * s, new Vector4(1, 1, 1, 0.8f));
    }

    private string[] _phraseDetails = [];
    private (GuitarChart? Chart, ViewTexts? Texts) _phraseDetailsOf;

    /// <summary>A passage's range in words, worked out once per chart (and when the words change).</summary>
    private string PhraseDetail(GuitarChart chart, int phrase)
    {
        if (!ReferenceEquals(_phraseDetailsOf.Chart, chart) || !ReferenceEquals(_phraseDetailsOf.Texts, Options.Texts))
        {
            _phraseDetailsOf = (chart, Options.Texts);
            _phraseDetails = [.. chart.Theory.Phrases.Select((p, i) => Options.Texts.Describe(p.Range, chart.Theory.Necks[i]))];
        }
        return _phraseDetails[phrase];
    }

    /// <summary>How long the latest verdict's word shows above the now line.</summary>
    private const double VerdictWord = 0.6;

    /// <summary>Streak and accuracy at the top left; the latest verdict's word above the now line.</summary>
    private void DrawScore(GuitarChart chart, NoteResults r, double time)
    {
        var s = _textScale;
        var texts = Options.Texts;
        if (r.Judged > 0)
        {
            if (_buffer.AsSpan().TryWrite($"{r.Streak}", out var n))
                _text.Add(_buffer.AsSpan(0, n), 16 * s, 40 * s, 48 * s, r.Streak > 0 ? ViewColors.Hit : new Vector4(0.7f, 0.7f, 0.78f, 1), face: 1);
            var w = _text.Font.Width(_buffer.AsSpan(0, n), 48 * s, 1);
            if (_buffer.AsSpan().TryWrite($"{texts.Streak}   {100 * r.Accuracy:0}% {texts.Of} {r.Judged}", out var m))
                _text.Add(_buffer.AsSpan(0, m), 24 * s + w, 62 * s, 20 * s, new Vector4(0.75f, 0.75f, 0.82f, 1));
        }
        var ago = time - r.LastAt;
        if (!(ago is >= 0 and < VerdictWord)) return;
        var top = StringY(Options.LowStringOnTop ? 0 : chart.Strings - 1, chart.Strings, _camX);
        if (!Project(new Vector3(_camX, top + 0.55f, 0), out var p, out _)) return;
        var alpha = (float)Math.Clamp((VerdictWord - ago) / 0.25, 0, 1);
        var rise = (float)ago * 40 * s;
        if (!r.LastHit)
            _text.AddCentered(texts.Miss, p.X, p.Y - rise, 30 * s, ViewColors.Miss with { W = alpha }, face: 1);
        else if (Math.Abs(r.LastTiming) >= NoteResults.OnTime)
        {
            if (_buffer.AsSpan().TryWrite($"{(r.LastTiming < 0 ? texts.Early : texts.Late)} {Math.Abs(r.LastTiming) * 1000:0} ms", out var n))
                _text.AddCentered(_buffer.AsSpan(0, n), p.X, p.Y - rise, 24 * s, ViewColors.Mark with { W = alpha }, face: 1);
        }
    }
}
