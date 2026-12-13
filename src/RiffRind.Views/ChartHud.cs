using System.Numerics;
using RiffRind.Charts;
using RiffRind.Charts.Guitar;
using RiffRind.Play;
using RiffRind.Render;

namespace RiffRind.Views;

/// <summary>
/// The words over a chart's picture, the same in every view that has them: the section, the passage's scale, the next
/// section, the score, the latest verdict, the wait for the first note. Sizes are for a picture 720 high times
/// <c>s</c>. Nothing allocates per frame.
/// </summary>
internal sealed class ChartHud(TextBatch text)
{
    /// <summary>Where the line under the section's title starts, and how far lines are apart.</summary>
    private const float FirstLine = 58, LineHeight = 28;
    /// <summary>How long the latest verdict's word shows above the now line.</summary>
    public const double VerdictWord = 0.6;
    /// <summary>The colours it draws in: its view's.</summary>
    public ViewPalette Colors { get; set; } = ViewPalette.Stage;

    private Vector4 DimText => Colors.HudDim;

    private readonly char[] _buffer = new char[128];
    private string[] _phraseDetails = [];
    private (Chart? Chart, ViewTexts? Texts) _phraseDetailsOf;

    /// <summary>
    /// All the words over the picture at <paramref name="time"/>, in a picture <paramref name="width"/> by
    /// <paramref name="height"/>. With <paramref name="theory"/> the passage's scale under the section, or instead
    /// what is played by its name (<paramref name="named"/>: a guitar's chord picked note by note; empty: none);
    /// <paramref name="necks"/>: where each passage lies on a guitar's neck. <paramref name="results"/>: the score,
    /// and the latest verdict's word rising from <paramref name="verdictAt"/> (pixels; null: not in the picture).
    /// </summary>
    public void Draw(Chart chart, double time, int width, int height, float s, ViewTexts texts, bool theory, ReadOnlySpan<char> named,
        PhraseNeck[]? necks, NoteResults? results, Vector2? verdictAt)
    {
        var section = Section(chart, time, width, s, theory);
        var nextY = FirstLine * s;
        if (theory && named.Length > 0) nextY = Named(named, width, nextY, s);
        else if (theory && chart.Theory.PhraseAt(time, ahead: 2) is var p and >= 0)
            nextY = Passage(chart.Theory.Phrases[p].Name, PhraseDetail(chart, p, texts, necks), width, nextY, s);
        NextSection(chart, section, time, width, nextY, s, texts);
        if (results is not null && ReferenceEquals(results.Chart, chart))
        {
            Score(results, s, texts);
            if (verdictAt is { } at) Verdict(results, time, at, s, texts);
        }
        FirstNote(chart, time, width, height, s, texts);
    }

    /// <summary>The section at <paramref name="time"/> as the title; returns its index (−1: none yet).</summary>
    private int Section(Chart chart, double time, int width, float s, bool theory)
    {
        var section = chart.SectionAt(time);
        if (section >= 0) text.AddCentered(theory ? chart.Theory.SectionTitles[section] : chart.Sections[section].Name, width / 2f, 30 * s, 26 * s, new Vector4(1, 1, 1, 0.95f), face: 1, edge: true);
        return section;
    }

    /// <summary>A line naming what is played (a chord picked note by note); returns the next line's y.</summary>
    private float Named(ReadOnlySpan<char> name, int width, float y, float s)
    {
        text.AddCentered(name, width / 2f, y, 20 * s, Colors.Bend, face: 1, edge: true);
        return y + LineHeight * s;
    }

    /// <summary>The scale of the passage being played with where it runs; returns the next line's y.</summary>
    private float Passage(string name, string detail, int width, float y, float s)
    {
        var size = 20 * s;
        var gap = 8 * s;
        var nameWidth = text.Font.Width(name, size, 1);
        var x = width / 2f - (nameWidth + gap + text.Font.Width(detail, size * 0.85f)) / 2;
        text.Add(name, x, y - size * 0.62f, size, Colors.Bend, face: 1, edge: true);
        text.Add(detail, x + nameWidth + gap, y - size * 0.85f * 0.62f, size * 0.85f, DimText, edge: true);
        return y + LineHeight * s;
    }

    /// <summary>A passage's range in words, worked out once per chart (and when the words change). <paramref name="necks"/>: where each lies on a guitar's neck, for a guitar's chart.</summary>
    private string PhraseDetail(Chart chart, int phrase, ViewTexts texts, PhraseNeck[]? necks = null)
    {
        if (!ReferenceEquals(_phraseDetailsOf.Chart, chart) || !ReferenceEquals(_phraseDetailsOf.Texts, texts))
        {
            _phraseDetailsOf = (chart, texts);
            _phraseDetails = [.. chart.Theory.Phrases.Select((p, i) => texts.Describe(p.Range, necks?[i]))];
        }
        return _phraseDetails[phrase];
    }

    /// <summary>"next: Chorus in 12 s", when a section follows <paramref name="section"/>.</summary>
    private void NextSection(Chart chart, int section, double time, int width, float y, float s, ViewTexts texts)
    {
        if (section + 1 >= chart.Sections.Length) return;
        var next = chart.Sections[section + 1];
        var span = _buffer.AsSpan();
        Span<char> seconds = stackalloc char[16];
        if (!Math.Max(0, next.Start - time).TryFormat(seconds, out var digits, "0", System.Globalization.CultureInfo.InvariantCulture)) return;
        var n = ViewTexts.Fill(span, texts.NextSection, "name", next.Name, "seconds", seconds[..digits]);
        text.AddCentered(span[..n], width / 2f, y, 15 * s, DimText, edge: true);
    }

    /// <summary>Before the first note: how long until it comes.</summary>
    private void FirstNote(Chart chart, double time, int width, int height, float s, ViewTexts texts)
    {
        var firstNote = chart.Sounds.Length > 0 ? chart.Sounds[0].Time : 0;
        Span<char> seconds = stackalloc char[16];
        if (time >= firstNote - 0.5 || !(firstNote - time).TryFormat(seconds, out var digits, "0.0", System.Globalization.CultureInfo.InvariantCulture)) return;
        var k = ViewTexts.Fill(_buffer, texts.FirstNote, "seconds", seconds[..digits]);
        text.AddCentered(_buffer.AsSpan(0, k), width / 2f, height * 0.42f, 22 * s, new Vector4(1, 1, 1, 0.8f), edge: true);
    }

    /// <summary>Streak and accuracy at the top left.</summary>
    private void Score(NoteResults r, float s, ViewTexts texts)
    {
        if (r.Judged <= 0) return;
        if (_buffer.AsSpan().TryWrite($"{r.Streak}", out var n))
            text.Add(_buffer.AsSpan(0, n), 16 * s, 40 * s, 48 * s, r.Streak > 0 ? Colors.Hit : DimText, face: 1, edge: true);
        var w = text.Font.Width(_buffer.AsSpan(0, n), 48 * s, 1);
        Span<char> percent = stackalloc char[16], notes = stackalloc char[16];
        if (!(100 * r.Accuracy).TryFormat(percent, out var p, "0", System.Globalization.CultureInfo.InvariantCulture) || !r.Judged.TryFormat(notes, out var j)) return;
        var m = ViewTexts.Fill(_buffer, texts.Score, "percent", percent[..p], "notes", notes[..j]);
        text.Add(_buffer.AsSpan(0, m), 24 * s + w, 62 * s, 20 * s, Colors.HudScore, edge: true);
    }

    /// <summary>The latest verdict's word rising from <paramref name="at"/> (pixels): a miss, or how early or late a hit was.</summary>
    private void Verdict(NoteResults r, double time, Vector2 at, float s, ViewTexts texts)
    {
        var ago = time - r.LastAt;
        if (!(ago is >= 0 and < VerdictWord)) return;
        var alpha = (float)Math.Clamp((VerdictWord - ago) / 0.25, 0, 1);
        var rise = (float)ago * 40 * s;
        if (!r.LastHit)
        {
            text.AddCentered(texts.Miss, at.X, at.Y - rise, 30 * s, Colors.Miss with { W = alpha }, face: 1, edge: true);
        }
        else if (Math.Abs(r.LastTiming) >= NoteResults.OnTime)
        {
            Span<char> ms = stackalloc char[16];
            var n = (Math.Abs(r.LastTiming) * 1000).TryFormat(ms, out var digits, "0", System.Globalization.CultureInfo.InvariantCulture)
                ? ViewTexts.Fill(_buffer, r.LastTiming < 0 ? texts.Early : texts.Late, "ms", ms[..digits]) : 0;
            text.AddCentered(_buffer.AsSpan(0, n), at.X, at.Y - rise, 24 * s, Colors.Mark with { W = alpha }, face: 1, edge: true);
        }
    }
}
