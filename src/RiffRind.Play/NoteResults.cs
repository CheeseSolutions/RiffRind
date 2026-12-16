
using System.Diagnostics;
using RiffRind.Charts;
using RiffRind.Charts.Guitar;

namespace RiffRind.Play;

public enum NoteState : byte { Pending, Hit, Miss }

/// <summary>How many notes of a stretch were judged and how many of them were hit (<see cref="NoteResults.Score"/>).</summary>
public readonly record struct NoteScore(int Hits, int Judged)
{
    /// <summary>Hits out of everything judged, 0–1 (0 before anything was judged).</summary>
    public double Accuracy => Judged > 0 ? (double)Hits / Judged : 0;
}

/// <summary>
/// Detection results per note of a <see cref="Chart"/> (M9), written by the app as verdicts arrive and read by
/// the views, plus the running score. Effects are timed from <see cref="JudgedAt"/> (verdicts arrive 0.1–0.25 s
/// after the note). UI thread.
/// </summary>
public sealed class NoteResults
{
    public NoteResults(Chart chart)
    {
        Chart = chart;
        State = new NoteState[chart.Sounds.Length];
        Timing = new float[chart.Sounds.Length];
        JudgedAt = new double[chart.Sounds.Length];
        Array.Fill(Timing, float.NaN);
        Array.Fill(JudgedAt, double.NaN);
        HoldState = new NoteState[chart.Holds.Length];
        Technique = new NoteState[chart.Sounds.Length];
        _holdsPassed = new int[chart.Sounds.Length];
        // A note's technique is judged by its holds other than ties (a tie is the note's only check).
        _techniqueHolds = (int[])chart.HoldCount.Clone();
        foreach (var h in chart.Holds)
            if (h.Kind == HoldKind.Tie) _techniqueHolds[h.Note]--;
    }

    private readonly int[] _techniqueHolds;

    /// <summary>Per hold in <see cref="Chart.Holds"/>.</summary>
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
        else if (Technique[h.Note] != NoteState.Miss && ++_holdsPassed[h.Note] >= _techniqueHolds[h.Note]) Technique[h.Note] = NoteState.Hit;
    }

    public Chart Chart { get; }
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
    /// Practice waiting for the notes: the group (<see cref="Chart.Groups"/>) to play next, which the views show
    /// clearly instead of misses; −1 when the song doesn't wait for notes.
    /// </summary>
    public int Next { get; set; } = -1;
    /// <summary>The song stands still at <see cref="Next"/> until it is played.</summary>
    public bool Waiting { get; set; }
    /// <summary>
    /// Seconds since the latest wrong attack at <see cref="Next"/>, on a steady clock (the song's time stands still
    /// while it waits); infinity when there was none.
    /// </summary>
    public double SinceWrong => _wrongStamp == 0 ? double.PositiveInfinity : Stopwatch.GetElapsedTime(_wrongStamp).TotalSeconds;
    private long _wrongStamp;
    /// <summary>The notes of <see cref="Next"/> that sounded in the latest wrong attack (indices into the chart's notes).</summary>
    private readonly int[] _heard = new int[16];
    private int _heardCount;

    /// <summary>
    /// A wrong attack while waiting for <see cref="Next"/>: a miss in the score, shown on the note to play (not as a
    /// "miss"). <paramref name="heard"/>: the group's pitches that did sound (a chord with a string missing), so the
    /// views can point at the notes that didn't.
    /// </summary>
    public void Wrong(ReadOnlySpan<int> heard = default)
    {
        Judged++;
        Streak = 0;
        _wrongStamp = Stopwatch.GetTimestamp();
        _heardCount = 0;
        if (Next < 0 || Next >= Chart.Groups.Length || heard.IsEmpty) return;
        var group = Chart.Groups[Next];
        for (var i = group.First; i < group.First + group.Count && _heardCount < _heard.Length; i++)
            if (Chart.Sounds[i].Attack is { } midi && heard.Contains(midi)) _heard[_heardCount++] = i;
    }

    /// <summary>Whether note <paramref name="note"/> (of <see cref="Next"/>) sounded in the latest wrong attack.</summary>
    public bool HeardInWrong(int note) => _heard.AsSpan(0, _heardCount).Contains(note);

    /// <summary>Attacks this close to the note (seconds, either way) are on time; the views name the others early or late.</summary>
    public const double OnTime = 0.035;

    /// <summary>Hits out of everything judged, 0–1 (0 before anything was judged).</summary>
    public double Accuracy => Judged > 0 ? (double)Hits / Judged : 0;

    /// <summary>How the notes from <paramref name="from"/> up to <paramref name="to"/> (chart time) went: each note once, as it was judged last.</summary>
    public NoteScore Score(double from = double.NegativeInfinity, double to = double.PositiveInfinity)
    {
        int hits = 0, judged = 0;
        for (var i = 0; i < State.Length; i++)
        {
            if (State[i] == NoteState.Pending || Chart.Sounds[i].Time < from || Chart.Sounds[i].Time >= to) continue;
            judged++;
            if (State[i] == NoteState.Hit) hits++;
        }
        return new NoteScore(hits, judged);
    }

    /// <summary>Whether a note of group <paramref name="group"/> has no verdict yet.</summary>
    public bool Open(int group)
    {
        var g = Chart.Groups[group];
        for (var i = g.First; i < g.First + g.Count; i++)
            if (Chart.GroupOfNote[i] == group && State[i] == NoteState.Pending) return true;
        return false;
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
        else
        {
            Streak = 0;
        }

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
        {
            if (Chart.Sounds[i].Time >= time - 0.001)
            {
                State[i] = NoteState.Pending;
                Timing[i] = float.NaN;
                JudgedAt[i] = double.NaN;
                Technique[i] = NoteState.Pending;
                _holdsPassed[i] = 0;
            }
        }

        for (var h = 0; h < HoldState.Length; h++)
            if (Chart.Holds[h].Time >= time - 0.001) HoldState[h] = NoteState.Pending;
        LastAt = double.NaN;
        _wrongStamp = 0;
        _heardCount = 0;
    }
}
