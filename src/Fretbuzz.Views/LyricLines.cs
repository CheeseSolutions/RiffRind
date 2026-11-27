using Fretbuzz.Songs;

namespace Fretbuzz.Views;

/// <summary>
/// A song's words as lines to show while it plays: each line's text, when it is sung, and for every syllable where
/// in the text it ends (so the part already sung can be told from the rest). Built once per song; looking a time
/// up allocates nothing.
/// </summary>
public sealed class LyricLines
{
    /// <summary>A line longer than this many characters is broken at a word, whatever the source says.</summary>
    private const int MaxLength = 64;
    /// <summary>A line shows this long before its first word and stays this long after its last.</summary>
    public const double ShowBefore = 1.5, KeepAfter = 1.0;

    public readonly record struct Line(string Text, double Start, double End, int First, int Count);

    private readonly List<Line> _lines = [];
    private readonly List<(double Time, int TextEnd)> _syllables = [];
    private int _last;

    public LyricLines(IReadOnlyList<Lyric> lyrics)
    {
        var text = new System.Text.StringBuilder();
        var first = 0;
        double start = 0, end = 0;
        void Close()
        {
            if (text.Length > 0) _lines.Add(new Line(text.ToString().TrimEnd(), start, end, first, _syllables.Count - first));
            text.Clear();
            first = _syllables.Count;
        }
        for (var i = 0; i < lyrics.Count; i++)
        {
            var l = lyrics[i];
            // A long silence ends a line too: sources without line marks still read as lines.
            if (text.Length > 0 && (l.Time - end > 4 || (text.Length + l.Text.Length > MaxLength && text[^1] == ' '))) Close();
            if (text.Length == 0) start = l.Time;
            text.Append(l.Text);
            _syllables.Add((l.Time, text.Length));
            end = l.Time + Math.Max(0, l.Length);
            if (!l.JoinsNext) text.Append(' ');
            if (l.EndsLine) Close();
        }
        Close();
    }

    public int Count => _lines.Count;
    public Line this[int index] => _lines[index];

    /// <summary>
    /// The line to show at <paramref name="time"/> (−1: none: between verses) and how many of its characters have
    /// been sung.
    /// </summary>
    public int At(double time, out int sung)
    {
        sung = 0;
        if (_lines.Count == 0) return -1;
        // From where it was last time: the time mostly moves forward a frame at a time.
        var i = Math.Clamp(_last, 0, _lines.Count - 1);
        while (i > 0 && time < _lines[i].Start - ShowBefore) i--;
        while (i < _lines.Count - 1 && time >= _lines[i + 1].Start - Math.Min(ShowBefore, Math.Max(0, (_lines[i + 1].Start - _lines[i].End) / 2))) i++;
        _last = i;
        var line = _lines[i];
        if (time < line.Start - ShowBefore || time > line.End + KeepAfter) return -1;
        for (var s = line.First; s < line.First + line.Count && _syllables[s].Time <= time; s++) sung = _syllables[s].TextEnd;
        sung = Math.Min(sung, line.Text.Length);
        return i;
    }
}
