using RiffRind.Songs;

namespace RiffRind.Formats.Rocksmith;

/// <summary>Rocksmith's vocals (the XML's and the SNG's) as the song's lyrics.</summary>
internal static class RocksmithVocals
{
    /// <summary>One syllable: a trailing "-" joins the next syllable, a trailing "+" ends the line.</summary>
    public static Lyric Lyric(double time, double length, string text)
    {
        var ends = text.EndsWith('+');
        if (ends) text = text[..^1];
        var joins = text.EndsWith('-') && text.Length > 1;
        if (joins) text = text[..^1];
        return new Lyric(time, length, text, joins, ends);
    }
}
