namespace Fretbuzz.Views;

public enum NoteState : byte { Pending, Hit, Miss }

/// <summary>
/// Detection results per note of a <see cref="ChartData"/> (M9), written by the app as verdicts arrive and read by
/// the views, plus the running score. Effects are timed from <see cref="JudgedAt"/> (verdicts arrive 0.1–0.25 s
/// after the note). UI thread.
/// </summary>
public sealed class NoteResults
{
    public NoteResults(ChartData chart)
    {
        Chart = chart;
        State = new NoteState[chart.Notes.Length];
        Timing = new float[chart.Notes.Length];
        JudgedAt = new double[chart.Notes.Length];
        Array.Fill(Timing, float.NaN);
        Array.Fill(JudgedAt, double.NaN);
    }

    public ChartData Chart { get; }
    public NoteState[] State { get; }
    /// <summary>Seconds early (negative) or late of the attack that was judged; NaN when none was found.</summary>
    public float[] Timing { get; }
    /// <summary>The chart (view) time the verdict arrived at; NaN while pending.</summary>
    public double[] JudgedAt { get; }

    public int Judged { get; private set; }
    public int Hits { get; private set; }
    public int Streak { get; private set; }
    public int BestStreak { get; private set; }
    /// <summary>The latest verdict: when (view time), whether it was a hit, its timing (NaN if unknown).</summary>
    public double LastAt { get; private set; } = double.NaN;
    public bool LastHit { get; private set; }
    public double LastTiming { get; private set; } = double.NaN;

    public NoteState this[int note] => State[note];

    /// <summary>Records the verdict on one pitch of a group (every note of the group with that pitch).</summary>
    public void Set(int note, bool hit, double timing, double at)
    {
        State[note] = hit ? NoteState.Hit : NoteState.Miss;
        Timing[note] = (float)timing;
        JudgedAt[note] = at;
    }

    /// <summary>Counts one judged pitch in the score.</summary>
    public void Count(bool hit, double timing, double at)
    {
        Judged++;
        if (hit) { Hits++; Streak++; BestStreak = Math.Max(BestStreak, Streak); }
        else Streak = 0;
        LastAt = at;
        LastHit = hit;
        LastTiming = timing;
    }

    public void ResetScore()
    {
        Judged = Hits = Streak = BestStreak = 0;
        LastAt = double.NaN;
    }

    /// <summary>Forgets the results from <paramref name="time"/> on (after a seek or restart).</summary>
    public void ResetFrom(double time)
    {
        for (var i = 0; i < State.Length; i++)
            if (Chart.Notes[i].Time >= time - 0.001) { State[i] = NoteState.Pending; Timing[i] = float.NaN; JudgedAt[i] = double.NaN; }
        LastAt = double.NaN;
    }
}
