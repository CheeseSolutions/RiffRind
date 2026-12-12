using RiffRind.Charts;

namespace RiffRind.Play;

public enum NoteVerdictKind { Attack, Hold }

/// <summary>
/// A judge's verdict on something a chart expects. <see cref="Kind"/> attack: <see cref="Id"/> is the group
/// (<see cref="Chart.Groups"/>), <see cref="Pitch"/> the pitch of it that was judged (−1: a group without pitches,
/// where any attack counts), <see cref="Size"/> how many pitches the group has. Hold: <see cref="Id"/> is the hold
/// (<see cref="Chart.Holds"/>). <see cref="TimingError"/>: seconds from the expected attack to the player's
/// (positive: late), NaN when unknown. <see cref="Attack"/>: for a group followed (<see cref="INoteJudge.Follow"/>),
/// which of the player's attacks it was judged on (the verdicts of one attack share it); −1 otherwise.
/// </summary>
public readonly record struct NoteVerdict(NoteVerdictKind Kind, int Id, int Pitch, bool Hit, double TimingError, int Size, long Attack = -1);

/// <summary>
/// What a judge kept of a take (<see cref="ITakeSource.StopTake"/>): how to read the recording next to the chart.
/// <see cref="Anchors"/>: chart times and the recording's samples they were heard at.
/// </summary>
public sealed record JudgeTake(int SampleRate, string Strictness, double TuningOffsetCents, double NoiseRms, (double Chart, long Sample)[] Anchors);

/// <summary>
/// Hears what a player plays and says whether it is what the chart expects: the one thing between playing a song
/// (<see cref="PlayDetection"/>: what to expect when, waiting, the score) and an instrument. A guitar is listened to
/// (<see cref="AudioNoteJudge"/>); an instrument that reports its notes would compare them with the same groups.
/// Times are the monotonic clock's (ns): when the note is to be played. One thread (the UI's).
/// </summary>
public interface INoteJudge : IDisposable
{
    /// <summary>The player has an instrument it can hear.</summary>
    bool Available { get; }
    bool Listening { get; }
    /// <summary>Every frame: takes its settings in. False when it isn't listening to what it should (never started,
    /// or the instrument's connection changed): <see cref="Start"/> it.</summary>
    bool Update();
    /// <summary>Starts listening anew; what was expected before is forgotten. False: there is nothing to listen to.</summary>
    bool Start();
    void Stop();
    /// <summary>Forgets what was expected and followed.</summary>
    void Clear();

    /// <summary>Whether it can tell yet when <paramref name="atNs"/> is in what it hears.</summary>
    bool Places(long atNs);
    /// <summary>Expects group <paramref name="group"/> of the chart at <paramref name="atNs"/>; the group after it
    /// comes at <paramref name="nextNs"/> (long.MaxValue: none). False: it can't place the time yet, ask again.</summary>
    bool ExpectGroup(Chart chart, int group, long atNs, long nextNs);
    /// <summary>Expects hold <paramref name="hold"/> of the chart to sound at <paramref name="atNs"/>. False: as <see cref="ExpectGroup"/>.</summary>
    bool ExpectHold(Chart chart, int hold, long atNs);
    /// <summary>
    /// Follows the player through groups [<paramref name="from"/>, <paramref name="to"/>) of the chart: every attack
    /// is judged against the next group to play, whenever it comes (wait mode).
    /// </summary>
    void Follow(Chart chart, int from, int to);
    bool TryTake(out NoteVerdict verdict);
}

/// <summary>
/// A judge that can keep what it hears as a take (a recording next to the chart, to tune the judging on real
/// playing): one that listens to sound. A judge of an instrument that reports its notes has nothing to record.
/// </summary>
public interface ITakeSource
{
    /// <summary>Starts keeping what it hears at <paramref name="path"/> (a take, to tune the judging on real playing). False: it can't.</summary>
    bool StartTake(string path);
    /// <summary>While a take runs: chart time <paramref name="chartTime"/> is heard at <paramref name="nowNs"/>. False: not placed.</summary>
    bool Anchor(double chartTime, long nowNs);
    /// <summary>Ends the take; null when nothing was kept.</summary>
    JudgeTake? StopTake();
}
