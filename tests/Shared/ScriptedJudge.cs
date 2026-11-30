using Fretbuzz.Charts;
using Fretbuzz.Play;

namespace Fretbuzz.Tests.Tones;

/// <summary>
/// A judge that is told what the player does: <paramref name="plays"/> says for each group of the chart whether it is
/// played right. Every group it is asked about gets its verdicts at once, as an instrument that reports its notes would.
/// </summary>
public sealed class ScriptedJudge(Func<int, bool> plays) : INoteJudge
{
    private readonly Queue<NoteVerdict> _verdicts = new();
    private long _attacks;

    public bool Available => true;
    public bool Listening { get; private set; }
    /// <summary>How often it was asked to follow (wait mode) and to expect a group in time.</summary>
    public int Follows { get; private set; }
    public int Expected { get; private set; }

    public bool Update() => Listening;
    public bool Start() => Listening = true;
    public void Stop() => Listening = false;
    public void Clear() => _verdicts.Clear();
    public bool Places(long atNs) => true;

    private void Judge(Chart chart, int group, long attack)
    {
        var g = chart.Groups[group];
        var hit = plays(group);
        if (g.Midis.Length == 0) _verdicts.Enqueue(new NoteVerdict(NoteVerdictKind.Attack, group, -1, hit, 0, 0, attack));
        foreach (var pitch in g.Midis) _verdicts.Enqueue(new NoteVerdict(NoteVerdictKind.Attack, group, pitch, hit, 0, g.Midis.Length, attack));
    }

    public bool ExpectGroup(Chart chart, int group, long atNs, long nextNs)
    {
        Expected++;
        Judge(chart, group, -1);
        return true;
    }

    public bool ExpectHold(Chart chart, int hold, long atNs)
    {
        _verdicts.Enqueue(new NoteVerdict(NoteVerdictKind.Hold, hold, -1, true, double.NaN, 1));
        return true;
    }

    /// <summary>The player plays the stretch through, one attack per group; a group played wrong is tried once more, right.</summary>
    public void Follow(Chart chart, int from, int to)
    {
        Follows++;
        for (var group = from; group < to; group++)
        {
            Judge(chart, group, _attacks++);
            if (plays(group)) continue;
            var g = chart.Groups[group];
            foreach (var pitch in g.Midis) _verdicts.Enqueue(new NoteVerdict(NoteVerdictKind.Attack, group, pitch, true, 0, g.Midis.Length, _attacks));
            _attacks++;
        }
    }

    public bool TryTake(out NoteVerdict verdict) => _verdicts.TryDequeue(out verdict);
    public bool StartTake(string path) => false;
    public bool Anchor(double chartTime, long nowNs) => false;
    public JudgeTake? StopTake() => null;
    public void Dispose() => Listening = false;
}
