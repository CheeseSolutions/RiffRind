using System.Numerics;
using Fretbuzz.Charts;
using Fretbuzz.Charts.Guitar;
using Fretbuzz.Play;
using Fretbuzz.Render;

namespace Fretbuzz.Views;

/// <summary>
/// The words over a chart's picture, the same in every view that has them: the section, the passage's scale, the next
/// section, the score, the latest verdict, the wait for the first note. Sizes are for a picture 720 high times
/// <c>s</c>. Nothing allocates per frame.
/// </summary>
internal sealed class ChartHud(TextBatch text)
{
    /// <summary>Where the line under the section's title starts, and how far lines are apart.</summary>
    public const float FirstLine = 58, LineHeight = 28;
    /// <summary>How long the latest verdict's word shows above the now line.</summary>
    public const double VerdictWord = 0.6;
    private static readonly Vector4 DimText = new(0.7f, 0.7f, 0.78f, 1);

    private readonly char[] _buffer = new char[128];
    private string[] _phraseDetails = [];
    private (Chart? Chart, ViewTexts? Texts) _phraseDetailsOf;

    /// <summary>The section at <paramref name="time"/> as the title; returns its index (−1: none yet).</summary>
    public int Section(Chart chart, double time, int width, float s, bool theory)
    {
        var section = chart.SectionAt(time);
        if (section >= 0) text.AddCentered(theory ? chart.Theory.SectionTitles[section] : chart.Sections[section].Name, width / 2f, 30 * s, 26 * s, new Vector4(1, 1, 1, 0.95f), face: 1);
        return section;
    }

    /// <summary>A line naming what is played (a chord picked note by note); returns the next line's y.</summary>
    public float Named(ReadOnlySpan<char> name, int width, float y, float s)
    {
        text.AddCentered(name, width / 2f, y, 20 * s, ViewColors.Bend, face: 1);
        return y + LineHeight * s;
    }

    /// <summary>The scale of the passage being played with where it runs; returns the next line's y.</summary>
    public float Passage(string name, string detail, int width, float y, float s)
    {
        var size = 20 * s;
        var gap = 8 * s;
        var nameWidth = text.Font.Width(name, size, 1);
        var x = width / 2f - (nameWidth + gap + text.Font.Width(detail, size * 0.85f)) / 2;
        text.Add(name, x, y - size * 0.62f, size, ViewColors.Bend, face: 1);
        text.Add(detail, x + nameWidth + gap, y - size * 0.85f * 0.62f, size * 0.85f, DimText);
        return y + LineHeight * s;
    }

    /// <summary>A passage's range in words, worked out once per chart (and when the words change). <paramref name="necks"/>: where each lies on a guitar's neck, for a guitar's chart.</summary>
    public string PhraseDetail(Chart chart, int phrase, ViewTexts texts, PhraseNeck[]? necks = null)
    {
        if (!ReferenceEquals(_phraseDetailsOf.Chart, chart) || !ReferenceEquals(_phraseDetailsOf.Texts, texts))
        {
            _phraseDetailsOf = (chart, texts);
            _phraseDetails = [.. chart.Theory.Phrases.Select((p, i) => texts.Describe(p.Range, necks?[i]))];
        }
        return _phraseDetails[phrase];
    }

    /// <summary>"next: Chorus in 12 s", when a section follows <paramref name="section"/>.</summary>
    public void NextSection(Chart chart, int section, double time, int width, float y, float s, ViewTexts texts)
    {
        if (section + 1 >= chart.Sections.Length) return;
        var next = chart.Sections[section + 1];
        var span = _buffer.AsSpan();
        if (span.TryWrite($"{texts.NextSection} {next.Name} {texts.In} {Math.Max(0, next.Start - time):0}{texts.Seconds}", out var n))
            text.AddCentered(span[..n], width / 2f, y, 15 * s, DimText);
    }

    /// <summary>Before the first note: how long until it comes.</summary>
    public void FirstNote(Chart chart, double time, int width, int height, float s, ViewTexts texts)
    {
        var firstNote = chart.Sounds.Length > 0 ? chart.Sounds[0].Time : 0;
        if (time < firstNote - 0.5 && _buffer.AsSpan().TryWrite($"{texts.FirstNoteIn} {firstNote - time:0.0}{texts.Seconds}", out var k))
            text.AddCentered(_buffer.AsSpan(0, k), width / 2f, height * 0.42f, 22 * s, new Vector4(1, 1, 1, 0.8f));
    }

    /// <summary>Streak and accuracy at the top left.</summary>
    public void Score(NoteResults r, float s, ViewTexts texts)
    {
        if (r.Judged <= 0) return;
        if (_buffer.AsSpan().TryWrite($"{r.Streak}", out var n))
            text.Add(_buffer.AsSpan(0, n), 16 * s, 40 * s, 48 * s, r.Streak > 0 ? ViewColors.Hit : DimText, face: 1);
        var w = text.Font.Width(_buffer.AsSpan(0, n), 48 * s, 1);
        if (_buffer.AsSpan().TryWrite($"{texts.Streak}   {100 * r.Accuracy:0}% {texts.Of} {r.Judged}", out var m))
            text.Add(_buffer.AsSpan(0, m), 24 * s + w, 62 * s, 20 * s, new Vector4(0.75f, 0.75f, 0.82f, 1));
    }

    /// <summary>Whether the latest verdict still has its word to show (<see cref="Verdict"/>).</summary>
    public static bool HasVerdict(NoteResults r, double time) => time - r.LastAt is >= 0 and < VerdictWord;

    /// <summary>The latest verdict's word rising from <paramref name="at"/> (pixels): a miss, or how early or late a hit was.</summary>
    public void Verdict(NoteResults r, double time, Vector2 at, float s, ViewTexts texts)
    {
        var ago = time - r.LastAt;
        if (!(ago is >= 0 and < VerdictWord)) return;
        var alpha = (float)Math.Clamp((VerdictWord - ago) / 0.25, 0, 1);
        var rise = (float)ago * 40 * s;
        if (!r.LastHit)
            text.AddCentered(texts.Miss, at.X, at.Y - rise, 30 * s, ViewColors.Miss with { W = alpha }, face: 1);
        else if (Math.Abs(r.LastTiming) >= NoteResults.OnTime)
        {
            if (_buffer.AsSpan().TryWrite($"{(r.LastTiming < 0 ? texts.Early : texts.Late)} {Math.Abs(r.LastTiming) * 1000:0} ms", out var n))
                text.AddCentered(_buffer.AsSpan(0, n), at.X, at.Y - rise, 24 * s, ViewColors.Mark with { W = alpha }, face: 1);
        }
    }
}
