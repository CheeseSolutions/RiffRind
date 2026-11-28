namespace Fretbuzz.Songs.Sync;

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
        double T(double time) => map.Map(time);
        double Span(double start, double length) => length <= 0 ? length : map.Map(start + length) - map.Map(start);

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
        foreach (var track in song.Tracks)
        {
            Note Map(Note n) => n with
            {
                Time = T(n.Time),
                Sustain = Span(n.Time, n.Sustain),
                Bend = n.Bend is null ? null : [.. n.Bend.Select(b => b with { Time = T(b.Time) })],
            };
            result.Tracks.Add(new Track
            {
                Name = track.Name, Role = track.Role, Instrument = track.Instrument, Tuning = track.Tuning, CentOffset = track.CentOffset,
                Capo = track.Capo, IsAlternate = track.IsAlternate, Shapes = track.Shapes, BaseTone = track.BaseTone,
                ToneDefinitions = track.ToneDefinitions,
                Sections = track.Sections is null ? null : [.. track.Sections.Select(s => s with { Start = T(s.Start), End = T(s.End) })],
                Notes = [.. track.Notes.Select(Map)],
                Chords = [.. track.Chords.Select(c => c with { Time = T(c.Time), Sustain = Span(c.Time, c.Sustain) })],
                HandPositions = [.. track.HandPositions.Select(h => h with { Time = T(h.Time) })],
                ShapeSpans = [.. track.ShapeSpans.Select(s => s with { Start = T(s.Start), End = T(s.End) })],
                Tones = [.. track.Tones.Select(t => t with { Time = T(t.Time) })],
                Phrases = [.. track.Phrases.Select(p => p with { Start = T(p.Start), End = T(p.End) })],
                Levels = [.. track.Levels.Select(level => level.Select(Map).ToList())],
            });
        }
        return result;
    }
}
