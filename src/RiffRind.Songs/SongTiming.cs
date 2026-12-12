namespace RiffRind.Songs;

/// <summary>Tempo and meter derived from a beat grid (for sources that only have beats, like Rocksmith).</summary>
public static class SongTiming
{
    /// <summary>A tempo change wherever the beat length changes by more than ~0.5 BPM; one entry per stretch.</summary>
    public static List<TempoChange> TemposFromBeats(IReadOnlyList<Beat> beats)
    {
        var result = new List<TempoChange>();
        for (var i = 0; i + 1 < beats.Count; i++)
        {
            var length = beats[i + 1].Time - beats[i].Time;
            if (length <= 0) continue;
            var bpm = Math.Round(60 / length, 1);
            if (result.Count == 0 || Math.Abs(result[^1].Bpm - bpm) > 0.5) result.Add(new TempoChange(beats[i].Time, bpm));
        }
        return result;
    }

    /// <summary>Beats per bar (over 4) wherever the count between downbeats changes.</summary>
    public static List<TimeSignature> SignaturesFromBeats(IReadOnlyList<Beat> beats)
    {
        var result = new List<TimeSignature>();
        var start = -1;
        for (var i = 0; i <= beats.Count; i++)
        {
            if (i < beats.Count && !beats[i].IsDownbeat) continue;
            if (start >= 0 && i < beats.Count)
            {
                var count = i - start;
                if (result.Count == 0 || result[^1].Numerator != count) result.Add(new TimeSignature(beats[start].Time, count, 4));
            }
            start = i;
        }
        return result;
    }

    /// <summary>The beat index at or before <paramref name="time"/> (-1 before the first beat).</summary>
    public static int BeatAt(IReadOnlyList<Beat> beats, double time)
    {
        int lo = 0, hi = beats.Count - 1, found = -1;
        while (lo <= hi)
        {
            var mid = (lo + hi) / 2;
            if (beats[mid].Time <= time) { found = mid; lo = mid + 1; }
            else
            {
                hi = mid - 1;
            }
        }
        return found;
    }
}
