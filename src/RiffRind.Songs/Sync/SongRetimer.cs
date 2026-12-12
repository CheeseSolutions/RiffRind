namespace RiffRind.Songs.Sync;

/// <summary>
/// Moves a song's times onto its music: every time in the chart goes through a <see cref="SyncMap"/>, so that the
/// rest of the app sees a chart timed to its audio, like a Rocksmith one. Lengths (sustains, shape spans) are
/// mapped by their two ends.
/// </summary>
public static class SongRetimer
{
    /// <summary>A copy of <paramref name="song"/> with its times mapped; the audio is the caller's to set.</summary>
    public static Song Retime(Song song, SyncMap map)
    {
        var to = new Retiming(map);
        double T(double time) => to.Time(time);
        double Span(double start, double length) => to.Span(start, length);

        var beats = song.Beats.Select(b => b with { Time = T(b.Time) }).ToList();
        var result = new Song
        {
            Info = song.Info with { Length = song.Info.Length > 0 ? Math.Max(0, T(song.Info.Length)) : 0 },
            Beats = beats,
            // The recording's tempo, from where its beats fall; a source without beats keeps its tempo marks, scaled.
            Tempos = beats.Count > 1
                ? SongTiming.TemposFromBeats(beats)
                : [.. song.Tempos.Select(t => new TempoChange(T(t.Time), Math.Round(t.Bpm / map.SlopeAt(t.Time), 1)))],
            TimeSignatures = [.. song.TimeSignatures.Select(s => s with { Time = T(s.Time) })],
            Sections = [.. song.Sections.Select(s => s with { Start = T(s.Start), End = T(s.End) })],
            Lyrics = [.. song.Lyrics.Select(l => l with { Time = T(l.Time), Length = Span(l.Time, l.Length) })],
            Audio = song.Audio,
        };
        foreach (var part in song.Parts) result.Parts.Add(part.Retimed(to));
        return result;
    }
}

/// <summary>Where a chart's times fall on its music: a time, and a length by its two ends (so it stretches with the music).</summary>
public readonly struct Retiming(SyncMap map)
{
    public double Time(double time) => map.Map(time);
    public double Span(double start, double length) => length <= 0 ? length : map.Map(start + length) - map.Map(start);
}
