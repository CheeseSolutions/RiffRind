namespace Fretbuzz.Views;

public enum NoteState : byte { Pending, Hit, Miss }

/// <summary>
/// Detection results per note of a <see cref="ChartData"/> (M9), written by the app as verdicts arrive and read by
/// the views. UI thread.
/// </summary>
public sealed class NoteResults(ChartData chart)
{
    public ChartData Chart { get; } = chart;
    public NoteState[] State { get; } = new NoteState[chart.Notes.Length];
    /// <summary>Seconds early (negative) or late of the attack that was judged; NaN when none was found.</summary>
    public float[] Timing { get; } = new float[chart.Notes.Length];

    /// <summary>Forgets the results from <paramref name="time"/> on (after a seek or restart).</summary>
    public void ResetFrom(double time)
    {
        for (var i = 0; i < State.Length; i++)
            if (Chart.Notes[i].Time >= time - 0.001) { State[i] = NoteState.Pending; Timing[i] = float.NaN; }
    }

    public NoteState this[int note] => State[note];
}
