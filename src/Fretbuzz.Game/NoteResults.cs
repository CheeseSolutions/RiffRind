
namespace Fretbuzz.Game;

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
        HoldState = new NoteState[chart.Holds.Length];
        Technique = new NoteState[chart.Notes.Length];
        _holdsPassed = new int[chart.Notes.Length];
    }

    /// <summary>Per hold in <see cref="ChartData.Holds"/>.</summary>
    public NoteState[] HoldState { get; }
    /// <summary>Per note: its holds (sustain, bend, slide): Hit once all passed, Miss as soon as one failed; Pending otherwise or without holds.</summary>
    public NoteState[] Technique { get; }
    private readonly int[] _holdsPassed;
    public int TechniquesJudged { get; private set; }
    public int TechniquesHit { get; private set; }

    /// <summary>
    /// Records a hold's verdict. A tied note's hold is its only check, so it sets the note's state and counts in the
    /// score like an attack; the others count as techniques.
    /// </summary>
    public void SetHold(int hold, bool hit, double at)
    {
        var h = Chart.Holds[hold];
        HoldState[hold] = hit ? NoteState.Hit : NoteState.Miss;
        if (h.Kind == HoldKind.Tie)
        {
            Set(h.Note, hit, double.NaN, at);
            Count(hit, double.NaN, at);
            return;
        }
        TechniquesJudged++;
        if (hit) TechniquesHit++;
        if (!hit) Technique[h.Note] = NoteState.Miss;
        else if (Technique[h.Note] != NoteState.Miss && ++_holdsPassed[h.Note] >= Chart.HoldCount[h.Note] - CountTies(h.Note)) Technique[h.Note] = NoteState.Hit;
    }

    private int CountTies(int note)
    {
        var n = 0;
        foreach (var h in Chart.Holds)
            if (h.Note == note && h.Kind == HoldKind.Tie) n++;
        return n;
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

    /// <summary>
    /// Practice waiting for the notes: the group (<see cref="ChartData.Groups"/>) to play next, which the views show
    /// clearly instead of misses; −1 when the song doesn't wait for notes.
    /// </summary>
    public int Next { get; set; } = -1;
    /// <summary>The song stands still at <see cref="Next"/> until it is played.</summary>
    public bool Waiting { get; set; }
    /// <summary>
    /// When the latest wrong attack at <see cref="Next"/> came, in <see cref="WallNow"/> seconds (the song's time
    /// stands still while it waits); NaN when none.
    /// </summary>
    public double WrongAt { get; private set; } = double.NaN;

    /// <summary>Seconds on a steady clock, for effects that run while the song stands still.</summary>
    public static double WallNow => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;

    private readonly int[] _heard = new int[16];
    private int _heardCount;

    /// <summary>
    /// A wrong attack while waiting for <see cref="Next"/>: a miss in the score, shown on the note to play (not as a
    /// "miss"). <paramref name="heard"/>: the group's pitches that did sound (a chord with a string missing), so the
    /// views can point at the ones that didn't.
    /// </summary>
    public void Wrong(ReadOnlySpan<int> heard = default)
    {
        Judged++;
        Streak = 0;
        WrongAt = WallNow;
        _heardCount = Math.Min(heard.Length, _heard.Length);
        heard[.._heardCount].CopyTo(_heard);
    }

    /// <summary>Whether note <paramref name="note"/> (of <see cref="Next"/>) sounded in the latest wrong attack.</summary>
    public bool HeardInWrong(int note)
    {
        if (DetectionPlan.AttackPitch(Chart.Notes[note], Chart.Track) is not { } midi) return false;
        return _heard.AsSpan(0, _heardCount).Contains(midi);
    }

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
        Judged = Hits = Streak = BestStreak = TechniquesJudged = TechniquesHit = 0;
        LastAt = double.NaN;
    }

    /// <summary>Forgets the results from <paramref name="time"/> on (after a seek or restart).</summary>
    public void ResetFrom(double time)
    {
        for (var i = 0; i < State.Length; i++)
            if (Chart.Notes[i].Time >= time - 0.001)
            {
                State[i] = NoteState.Pending;
                Timing[i] = float.NaN;
                JudgedAt[i] = double.NaN;
                Technique[i] = NoteState.Pending;
                _holdsPassed[i] = 0;
            }
        for (var h = 0; h < HoldState.Length; h++)
            if (Chart.Holds[h].Time >= time - 0.001) HoldState[h] = NoteState.Pending;
        LastAt = double.NaN;
        WrongAt = double.NaN;
    }
}
