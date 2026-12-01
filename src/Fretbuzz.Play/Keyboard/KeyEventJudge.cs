using Fretbuzz.Analysis.Detection;
using Fretbuzz.Audio.Engine;
using Fretbuzz.Charts;
using Fretbuzz.Music;

namespace Fretbuzz.Play.Keyboard;

/// <summary>
/// Where a player's note events can be had on the UI thread: an instrument that reports its notes (a keyboard),
/// whatever device they come from. A sink added here is sent every event in order, once a frame, before the screens
/// are drawn.
/// </summary>
public interface INoteFeed
{
    /// <summary>There is a device to play on.</summary>
    bool Connected { get; }
    void Add(INoteSink sink);
    void Remove(INoteSink sink);
}

/// <summary>
/// The judge of an instrument that reports its notes: the keys that go down are compared with the chart's groups.
/// A key struck within <see cref="NoteVerifier.TimingReach"/> of a note of its pitch plays it; a held note's key must
/// still be down where the chart checks it; while following (wait mode) every strike is an attack on the next group,
/// and keys struck within <see cref="ChordSpan"/> of each other are one attack. Nothing is listened to: there is no
/// strictness, tuning or noise here. Keys that aren't in the chart cost nothing in time (as with a guitar).
/// </summary>
public sealed class KeyEventJudge(INoteFeed feed, Func<long>? nowNs = null) : INoteJudge, INoteSink
{
    /// <summary>Keys of a chord go down within this of the first (seconds): one attack.</summary>
    public const double ChordSpan = 0.06;
    /// <summary>A key let go this long before a hold's check still held the note (seconds): the hand leaves early for the next.</summary>
    public const double ReleaseGrace = 0.08;
    private const int Keys = 128;
    private static readonly long WindowNs = (long)(NoteVerifier.TimingReach * 1e9);
    private static readonly long SpanNs = (long)(ChordSpan * 1e9);
    private static readonly long GraceNs = (long)(ReleaseGrace * 1e9);

    private readonly Func<long> _now = nowNs ?? Monotonic.NowNs;
    private readonly Queue<NoteVerdict> _verdicts = new();

    /// <summary>A group waited for in time. <see cref="Left"/>: which of its pitches aren't played yet (a bit each).</summary>
    private struct Pending
    {
        public int Group;
        public long At;
        public int[] Midis;
        public ulong Left;
    }
    private readonly List<Pending> _groups = [];
    private readonly List<(int Hold, int Pitch, long At)> _holds = [];
    private readonly bool[] _down = new bool[Keys];
    private readonly long[] _upAt = new long[Keys];

    // Following (wait mode): the stretch, the next group to play, and the attack being gathered.
    private Chart? _followed;
    private int _next, _end;
    private long _attack = -1, _attackAt;
    private bool _attackOpen;
    private ulong _attackHeard; // which of the next group's pitches this attack struck
    private bool _attackStray;  // it struck a key the group doesn't have
    private long _attacks;

    public bool Available => feed.Connected;
    public bool Listening { get; private set; }

    public bool Update()
    {
        if (!Listening) return false;
        var now = _now();
        // Groups whose time has passed: what wasn't struck was missed.
        for (var i = 0; i < _groups.Count; i++)
        {
            var g = _groups[i];
            if (now <= g.At + WindowNs) continue;
            Finish(g, hit: false);
            _groups.RemoveAt(i--);
        }
        for (var i = 0; i < _holds.Count; i++)
        {
            var (hold, pitch, at) = _holds[i];
            if (now < at) continue;
            var held = (uint)pitch < Keys && (_down[pitch] || _upAt[pitch] > at - GraceNs);
            _verdicts.Enqueue(new NoteVerdict(NoteVerdictKind.Hold, hold, pitch, held, double.NaN, 1));
            _holds.RemoveAt(i--);
        }
        if (_attackOpen && now - _attackAt > SpanNs) CloseAttack();
        return true;
    }

    public bool Start()
    {
        Stop();
        if (!feed.Connected) return false;
        feed.Add(this);
        return Listening = true;
    }

    public void Stop()
    {
        if (Listening) feed.Remove(this);
        Listening = false;
        Clear();
        Array.Clear(_down);
    }

    public void Clear()
    {
        _groups.Clear();
        _holds.Clear();
        _verdicts.Clear();
        _followed = null;
        _attackOpen = false;
    }

    public bool Places(long atNs) => true;

    public bool ExpectGroup(Chart chart, int group, long atNs, long nextNs)
    {
        var midis = chart.Groups[group].Midis;
        _groups.Add(new Pending { Group = group, At = atNs, Midis = midis, Left = midis.Length >= 64 ? ulong.MaxValue : (1UL << midis.Length) - 1 });
        return true;
    }

    public bool ExpectHold(Chart chart, int hold, long atNs)
    {
        _holds.Add((hold, (int)Math.Round(chart.Holds[hold].Midi), atNs));
        return true;
    }

    public void Follow(Chart chart, int from, int to)
    {
        (_followed, _next, _end) = (chart, from, to);
        _attackOpen = false;
    }

    public bool TryTake(out NoteVerdict verdict) => _verdicts.TryDequeue(out verdict);

    /// <summary>A key of the player's went down or up (the UI thread, in order).</summary>
    public void Send(in NoteEvent e)
    {
        if (!Listening || (uint)e.Pitch >= Keys) return;
        _down[e.Pitch] = e.On;
        if (!e.On) { _upAt[e.Pitch] = e.TimeNs; return; }
        if (_followed is not null) Attack(e);
        else Strike(e);
    }

    /// <summary>In time: the strike plays the nearest group that still waits for its pitch (or for any attack).</summary>
    private void Strike(in NoteEvent e)
    {
        var (best, bestAt, slot) = (-1, long.MaxValue, -1);
        for (var i = 0; i < _groups.Count; i++)
        {
            var g = _groups[i];
            var off = Math.Abs(e.TimeNs - g.At);
            if (off > WindowNs || off >= bestAt) continue;
            var k = g.Midis.Length == 0 ? (g.Left != 0 ? 0 : -1) : Array.IndexOf(g.Midis, e.Pitch);
            if (k < 0 || k < 64 && (g.Left & (1UL << k)) == 0 && g.Midis.Length > 0) continue;
            (best, bestAt, slot) = (i, off, k);
        }
        if (best < 0) return;
        var hit = _groups[best];
        var timing = (e.TimeNs - hit.At) / 1e9;
        if (hit.Midis.Length == 0)
        {
            _verdicts.Enqueue(new NoteVerdict(NoteVerdictKind.Attack, hit.Group, -1, true, timing, 0));
            _groups.RemoveAt(best);
            return;
        }
        _verdicts.Enqueue(new NoteVerdict(NoteVerdictKind.Attack, hit.Group, e.Pitch, true, timing, hit.Midis.Length));
        hit.Left &= ~(1UL << slot);
        if (hit.Left == 0) _groups.RemoveAt(best); else _groups[best] = hit;
    }

    /// <summary>What is left of a group whose time is over.</summary>
    private void Finish(in Pending g, bool hit)
    {
        if (g.Midis.Length == 0) { _verdicts.Enqueue(new NoteVerdict(NoteVerdictKind.Attack, g.Group, -1, hit, double.NaN, 0)); return; }
        for (var k = 0; k < g.Midis.Length; k++)
            if (k >= 64 || (g.Left & (1UL << k)) != 0) _verdicts.Enqueue(new NoteVerdict(NoteVerdictKind.Attack, g.Group, g.Midis[k], hit, double.NaN, g.Midis.Length));
    }

    /// <summary>Following: the strike belongs to the attack going on, or begins one.</summary>
    private void Attack(in NoteEvent e)
    {
        if (_next >= _end) return;
        if (_attackOpen && e.TimeNs - _attackAt > SpanNs) CloseAttack();
        if (_next >= _end) return;
        if (!_attackOpen)
        {
            (_attackOpen, _attack, _attackAt, _attackHeard, _attackStray) = (true, _attacks++, e.TimeNs, 0, false);
        }
        var midis = _followed!.Groups[_next].Midis;
        var k = Array.IndexOf(midis, e.Pitch);
        if (midis.Length == 0) _attackHeard = 1;
        else if (k is >= 0 and < 64) _attackHeard |= 1UL << k;
        else _attackStray = true;
        // Everything the group has is down (or it has no pitch, or a single note was missed): no need to wait out the span.
        var all = midis.Length == 0 || System.Numerics.BitOperations.PopCount(_attackHeard) == Math.Min(midis.Length, 64);
        if (all || midis.Length == 1) CloseAttack();
    }

    /// <summary>The attack is over: its verdicts, one per pitch of the group it was judged on. Played (by the rule every
    /// judge shares, <see cref="NoteVerifier.Enough"/>, and without a stray key in a single note or dyad): on to the next.</summary>
    private void CloseAttack()
    {
        _attackOpen = false;
        if (_followed is null || _next >= _end) return;
        var midis = _followed.Groups[_next].Midis;
        if (midis.Length == 0)
        {
            _verdicts.Enqueue(new NoteVerdict(NoteVerdictKind.Attack, _next, -1, true, double.NaN, 0, _attack));
            _next++;
            return;
        }
        var hits = System.Numerics.BitOperations.PopCount(_attackHeard);
        var enough = NoteVerifier.Enough(hits, midis.Length);
        var played = enough && !(_attackStray && hits < midis.Length);
        // A chord short of a key with a wrong one beside it is not the chord: none of it counts as struck right (the
        // verdicts alone must say "not played" to whoever counts them by the same rule).
        var none = enough && !played;
        for (var k = 0; k < midis.Length; k++)
        {
            var heard = k < 64 && (_attackHeard & (1UL << k)) != 0;
            _verdicts.Enqueue(new NoteVerdict(NoteVerdictKind.Attack, _next, midis[k], heard && !none, double.NaN, midis.Length, _attack));
        }
        if (played) _next++;
    }

    public bool StartTake(string path) => false;
    public bool Anchor(double chartTime, long nowNs) => false;
    public JudgeTake? StopTake() => null;
    public void Dispose() => Stop();
}
