using Fretbuzz.Charts;
using Fretbuzz.Play;

namespace Fretbuzz.Views;

/// <summary>
/// How a note's verdict shows, the same in every view: judged (hit or miss, and how long ago), the note to play while
/// the song waits for it, and the flash of a wrong attack on it.
/// </summary>
internal readonly struct NoteLook
{
    /// <summary>How long a wrong attack flashes on the note to play.</summary>
    public const double WrongFlash = 0.6;
    /// <summary>How long a verdict's effect plays at the now line, and how often a ring leaves the note the song waits for (seconds).</summary>
    public const double Effect = 0.45, RingPeriod = 1.1;

    /// <summary>
    /// How far (0..1) the ring leaving the note to play has got: it goes by the wall clock, because the song's own
    /// time stands while it waits. <see cref="ViewStills.RingPhase"/> pins it, so that a still is the same every time.
    /// </summary>
    public static float RingPhase => ViewStills.RingPhase ??
        (float)(System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency % RingPeriod / RingPeriod);

    /// <summary>How long a note stays at the now line once its time has passed: when nothing judges it, and while its verdict is still due.</summary>
    public const double Linger = 0.12, Wait = 0.35;

    /// <summary>The note's verdict; null when the view shows no results for it (none, another chart, a tied note).</summary>
    public NoteState? State { get; init; }
    /// <summary>Seconds of chart time since the verdict; NaN while pending.</summary>
    public double JudgedAge { get; init; }
    /// <summary>The note to play next while the song waits for the notes.</summary>
    public bool Expected { get; init; }
    /// <summary>While the song waits: whether it stands still at this note.</summary>
    public bool Waiting { get; init; }
    /// <summary>A wrong attack's flash on the note to play: 1 → 0 over <see cref="WrongFlash"/> (0 when the note sounded in it).</summary>
    public float Wrong { get; init; }
    /// <summary>Whether any results apply to the chart (practice waiting for notes when <see cref="NoteResults.Next"/> ≥ 0).</summary>
    public bool Following { get; init; }

    public bool Judged => State is NoteState.Hit or NoteState.Miss;

    public static NoteLook Of(NoteResults? results, Chart chart, int note, double time)
    {
        if (results is null || !ReferenceEquals(results.Chart, chart) || chart.GroupOfNote[note] < 0) return new NoteLook { JudgedAge = double.NaN };
        var state = results.State[note];
        var expected = results.Next >= 0 && chart.GroupOfNote[note] == results.Next && state == NoteState.Pending;
        var wrong = 0f;
        if (expected && results.SinceWrong is var ago and < WrongFlash && !results.HeardInWrong(note)) wrong = (float)(1 - ago / WrongFlash);
        return new NoteLook
        {
            State = state,
            JudgedAge = time - results.JudgedAt[note],
            Expected = expected,
            Waiting = expected && results.Waiting,
            Wrong = wrong,
            Following = results.Next >= 0,
        };
    }
}
