
using System.Numerics.Tensors;
using RiffRind.Music;

namespace RiffRind.Analysis.Detection;

/// <summary>
/// Notes expected together, in input-stream samples: <see cref="Start"/> is the first string's expected onset,
/// <see cref="Last"/> the last one's (a strum spreads out; equal for a single note), <see cref="Next"/> the next
/// group's onset (the analysis window stops before it; <see cref="long.MaxValue"/> if none), <see cref="Cents"/> the
/// track's detuning from A440 (Rocksmith's cent offset). <see cref="Kind"/> <see cref="GroupKind.Onset"/>: unpitched
/// (dead notes, pinch harmonics): any attack counts, <see cref="Midis"/> is ignored.
/// </summary>
public sealed record ExpectedGroup(long Id, long Start, long Last, long Next, int[] Midis, double Cents = 0, GroupKind Kind = GroupKind.Pitch)
{
    /// <summary>
    /// Played on purpose, with time to get it right (practice waiting for a note): it needs its own detected attack,
    /// <see cref="Thresholds.DeliberateLevel"/> over the noise floor and at least the normal strictness's pitch rules,
    /// tightened against an octave, fifth or fourth (<see cref="DetectionPreset.Deliberate"/>), so a string brushed in
    /// passing or another note of the scale doesn't count.
    /// </summary>
    public bool Deliberate { get; init; }

    /// <summary>
    /// A bent note: the attack may sound anywhere from <see cref="BendLow"/> to <see cref="BendHigh"/> semitones off
    /// <see cref="Midis"/> (a bend on its way up during the attack window, a pre-bend picked unbent and pushed up at
    /// once). Each half semitone of the range is tried; the note is played when one of them passes.
    /// </summary>
    public double BendLow { get; init; }
    /// <inheritdoc cref="BendLow"/>
    public double BendHigh { get; init; }

    /// <summary>
    /// Notes the chart had just before (not in <see cref="Midis"/>) that probably still ring. They are not held
    /// against this group: a ringing note a fret or two away is no "stronger neighbour", and its partials are no
    /// sign of a lower note that this pitch would only be an overtone of. In a quick run the note before always rings.
    /// The game leaves it empty: measured, it buys a point or two of true notes for five or six of rejected wrong
    /// ones (docs/detection-accuracy.md). Kept for `tools/spikes/S4.Detection --study` (RING=seconds) to try again.
    /// </summary>
    public int[] Ringing { get; init; } = [];
}

public enum GroupKind { Pitch, Onset }

/// <summary>
/// A pitch that must sound at sample <see cref="At"/> (M9 stage 4): late in a sustain, at a bend's target, at a slide's
/// end fret, a note tied in without a new attack. <see cref="Midi"/> may be fractional (a half-step bend lands on a
/// semitone, a quarter-tone on half of one). <see cref="GroupId"/>: the attack it follows (−1: none); the check moves
/// with that attack's measured timing. <see cref="Others"/>: pitches sounding with it (a chord), whose partials are skipped.
/// </summary>
public sealed record ExpectedHold(long Id, long GroupId, long At, double Midi, int[] Others, double Cents = 0);

public enum VerdictKind { Attack, Hold }

/// <summary>
/// The verdict on one expected note. <see cref="TimingError"/>: seconds from the expected onset to the player's
/// attack the analysis anchored on (positive: late), NaN when no attack was found in the timing window.
/// </summary>
/// <see cref="Kind"/> <see cref="VerdictKind.Hold"/>: <see cref="GroupId"/> is the hold's id; an onset-only group
/// gives one verdict with <see cref="Midi"/> −1.
/// <see cref="Attack"/>: for a note followed (<see cref="NoteVerifier.Follow"/>), the sample of the attack it was judged on; −1 otherwise.
public readonly record struct Verdict(long GroupId, int Midi, bool Hit, NoteFeatures Features, int GroupSize, double TimingError, VerdictKind Kind = VerdictKind.Attack, long Attack = -1);

/// <summary>A note group to play in turn (<see cref="NoteVerifier.Follow"/>): its id for the verdicts, its pitches, whether it is unpitched.</summary>
public readonly record struct FollowNote(long Id, int[] Midis, GroupKind Kind = GroupKind.Pitch)
{
    /// <summary>The bend range (semitones from <see cref="Midis"/>; see <see cref="ExpectedGroup.BendLow"/>).</summary>
    public double BendLow { get; init; }
    /// <inheritdoc cref="BendLow"/>
    public double BendHigh { get; init; }
}

/// <summary>
/// Score-informed note verification on a stream (M9, from S4). Push the input as it arrives and <see cref="Expect"/>
/// the chart's notes ahead of time; a group is judged once its analysis window is complete (about
/// <see cref="DecisionDelay"/> after its last string) and the verdicts come out of <see cref="Push"/>.
/// Single-threaded (an analysis thread); reuses its buffers.
/// </summary>
public sealed class NoteVerifier
{
    private const double WindowSeconds = 0.04644, MinWindowSeconds = 0.02322, FrameSeconds = 0.02322, FrameHopSeconds = 0.0029025;
    private readonly int _rate, _window, _minWindow, _frame, _frameHop;
    private readonly float[] _history;
    private readonly HarmonicSpectrum _spectrum;
    private readonly OnsetTracker _onsetTracker;
    private readonly long[] _onsets = new long[256];
    private int _onsetHead, _onsetCount;
    private readonly List<ExpectedGroup> _queue = [];
    private readonly List<ExpectedHold> _holds = [];
    // Each judged group's shift to the player's attack (for its holds), oldest first.
    private readonly Dictionary<long, long> _shifts = [];
    private readonly Queue<long> _shiftOrder = new();
    private readonly double[] _hold = new double[HarmonicSpectrum.Padded / 2];
    private readonly double[] _after = new double[HarmonicSpectrum.Padded / 2], _before = new double[HarmonicSpectrum.Padded / 2];
    private readonly List<double[]> _frames = [];
    private readonly List<double> _frameFloors = [];
    private readonly float[] _segment = new float[HarmonicSpectrum.Padded];
    private readonly double[] _energies = new double[512];
    private readonly Action<long> _addOnset;
    private long _position;
    // The latest attack a note played on purpose was anchored on (ExpectedGroup.Deliberate).
    private long _claimed = long.MinValue;
    // Following (practice waiting for the notes): the notes in turn, the next one to play, the attacks heard and not judged yet.
    private FollowNote[]? _follow;
    private int _followAt, _followEnd;
    private double _followCents;
    private long _lastAccepted = long.MinValue / 2; // halved: attack − this must not overflow
    private readonly List<long> _attacks = [];
    /// <summary>One pluck may be heard as two attacks: one this close after an accepted attack plays no other note.</summary>
    private const double MinAttackGap = 0.04;
    // The input's noise floor: RMS of 10 ms blocks over the last 30 s, their 1st percentile (playing rarely stops
    // for long, so a short window measures the quiet ends of notes instead).
    private readonly double[] _blockRms = new double[3000], _sortedRms = new double[3000];
    private int _blockHead, _blockCount, _blockFill, _blockSize;
    private double _blockSum;
    /// <summary>Below this RMS (−80 dBFS) the floor is taken as this, so digital silence doesn't make everything "loud".</summary>
    private const double MinNoise = 1e-4;

    public NoteVerifier(int sampleRate, double historySeconds = 4)
    {
        _rate = sampleRate;
        _window = (int)Math.Round(WindowSeconds * sampleRate);
        _minWindow = (int)Math.Round(MinWindowSeconds * sampleRate);
        _frame = (int)Math.Round(FrameSeconds * sampleRate);
        _frameHop = (int)Math.Round(FrameHopSeconds * sampleRate);
        _history = new float[(int)(historySeconds * sampleRate)];
        _spectrum = new HarmonicSpectrum(sampleRate);
        _onsetTracker = new OnsetTracker(sampleRate);
        _addOnset = AddOnset;
        _blockSize = Math.Max(1, sampleRate / 100);
    }

    public DetectionPreset Preset { get; set; } = DetectionPreset.Lenient;
    /// <summary>How long after a group's (anchored) last string it's judged (the analysis window must have arrived).</summary>
    public double DecisionDelay { get; init; } = 0.08;
    /// <summary>
    /// The attack window covers at least this many periods of the group's lowest note (46 ms otherwise): low chord
    /// notes' partials, a few Hz from their neighbours', need it to be told apart. Their verdict waits for it (an E2
    /// chord: ~155 ms after the attack instead of ~80 ms). 10 periods, from the user's technique-tour take: strict
    /// chord notes accepted 64 % → 97 %, wrong ±1 rejected 93 % → 99 %; GuitarSet players 03–05 (streaming): every
    /// preset equal or better, normal chord ±1 rejects 85.7 → 92.4 %. 0 keeps 46 ms.
    /// </summary>
    public double MinPeriods { get; set; } = HarmonicSpectrum.WindowPeriods;
    /// <summary>
    /// How far (seconds) from the expected time to look for the player's attack; the analysis then anchors on it.
    /// 0 judges at the expected time (S4's evaluation).
    /// </summary>
    public double TimingWindow { get; set; } = TimingReach;
    /// <summary>How far from its time an attack may be and still be the note's (seconds, either way): the same for
    /// every judge, however it hears the player.</summary>
    public const double TimingReach = 0.1;
    /// <summary>Samples pushed so far: the index of the next sample.</summary>
    public long Position => _position;
    public int SampleRate => _rate;
    public int Pending => _queue.Count;
    /// <summary>A measured noise floor (RMS, from the calibration); 0 estimates it from the stream.</summary>
    public double KnownNoiseFloor { get; set; }

    /// <summary>Queues a group to verify (any order; groups whose window already passed the history are dropped).</summary>
    public void Expect(ExpectedGroup group)
    {
        var i = _queue.Count;
        while (i > 0 && _queue[i - 1].Last > group.Last) i--;
        _queue.Insert(i, group);
    }

    /// <summary>Queues a hold check.</summary>
    public void Expect(ExpectedHold hold)
    {
        var i = _holds.Count;
        while (i > 0 && _holds[i - 1].At > hold.At) i--;
        _holds.Insert(i, hold);
    }

    /// <summary>Forgets every queued group and hold (seek, stop).</summary>
    public void Clear()
    {
        _queue.Clear();
        _holds.Clear();
        _follow = null;
        _attacks.Clear();
    }

    /// <summary>
    /// Practice waiting for the notes: from now on every attack heard is judged, in order, against the next of
    /// <paramref name="notes"/>[<paramref name="from"/>..<paramref name="to"/>) to play (as played on purpose,
    /// <see cref="ExpectedGroup.Deliberate"/>), whenever it comes: no time window, nothing about the song's clock. A
    /// group played well enough (<see cref="Enough"/>) makes the next one the one to play; a wrong attack changes
    /// nothing. Each attack's verdicts carry it in <see cref="Verdict.Attack"/>. Null stops following.
    /// </summary>
    public void Follow(FollowNote[]? notes, int from, int to, double cents = 0)
    {
        _follow = notes;
        _followAt = from;
        _followEnd = notes is null ? 0 : Math.Min(to, notes.Length);
        _followCents = cents;
        _attacks.Clear();
        // Attacks before now were for something else.
        _claimed = Math.Max(_claimed, _position);
    }

    /// <summary>The index of the next note to play while following.</summary>
    public int FollowPosition => _followAt;

    /// <summary>
    /// Whether a group counts as played: every string of a single note or dyad, all but one of three or four strings,
    /// three quarters of a bigger chord (a chord's strings are heard less surely than a single note).
    /// </summary>
    public static bool Enough(int hits, int strings) => strings <= 2 ? hits == strings : strings <= 4 ? hits >= strings - 1 : 4 * hits >= 3 * strings;

    public int PendingHolds => _holds.Count;

    /// <summary>Appends the next input samples; judges every group that became complete, adding to <paramref name="verdicts"/>.</summary>
    public void Push(ReadOnlySpan<float> samples, List<Verdict> verdicts)
    {
        _onsetTracker.Push(samples, _addOnset);
        for (var i = 0; i < samples.Length; i++)
        {
            var x = samples[i];
            _history[(_position + i) % _history.Length] = x;
            _blockSum += x * x;
            if (++_blockFill < _blockSize) continue;
            _blockRms[(_blockHead + _blockCount) % _blockRms.Length] = Math.Sqrt(_blockSum / _blockSize);
            if (_blockCount < _blockRms.Length) _blockCount++; else _blockHead = (_blockHead + 1) % _blockRms.Length;
            _blockFill = 0;
            _blockSum = 0;
        }
        _position += samples.Length;
        // Onsets are reported ~46 ms late, and the attack may be up to TimingWindow late: wait for both, unless an
        // attack close to the expected time is already known (on time: judged ~130 ms after the note, not ~230 ms).
        var delay = (long)((DecisionDelay + TimingWindow + (TimingWindow > 0 ? 0.05 : 0)) * _rate);
        var early = (long)(DecisionDelay * _rate);
        var close = (long)(0.03 * _rate);
        for (var q = 0; q < _queue.Count;)
        {
            var group = _queue[q];
            var wait = Math.Max(early, AttackWindow(group) + (long)(0.02 * _rate));
            var ready = group.Last + Math.Max(delay, wait + (long)(TimingWindow * _rate)) <= _position;
            if (!ready && TimingWindow > 0 && NearestOnset(group.Start, close) is { } d) ready = group.Last + d + wait <= _position;
            if (!ready)
            {
                // Sorted by Last: nothing after this can be due by the full delay; the close-attack check still can.
                q++;
                if (group.Last - close > _position) break;
                continue;
            }
            _queue.RemoveAt(q);
            if (_position - group.Start + (long)(0.1 * _rate) > _history.Length) { Remember(group.Id, 0); continue; } // too old to judge
            Judge(group, verdicts);
        }
        JudgeFollowed(verdicts);
        JudgeHolds(verdicts);
    }

    /// <summary>Judges the attacks heard while following, oldest first, once each one's window has arrived.</summary>
    private void JudgeFollowed(List<Verdict> verdicts)
    {
        var early = (long)(DecisionDelay * _rate);
        while (_follow is { } notes && _attacks.Count > 0)
        {
            if (_followAt >= _followEnd) { _attacks.Clear(); return; }
            var attack = _attacks[0];
            var target = notes[_followAt];
            var next = _attacks.Count > 1 ? _attacks[1] : long.MaxValue;
            var group = new ExpectedGroup(target.Id, attack, attack, next, target.Midis, _followCents, target.Kind) { Deliberate = true, BendLow = target.BendLow, BendHigh = target.BendHigh };
            if (attack + Math.Max(early, AttackWindow(group) + (long)(0.02 * _rate)) > _position) return;
            _attacks.RemoveAt(0);
            if (attack <= _claimed || attack - _lastAccepted < (long)(MinAttackGap * _rate)) continue;
            if (_position - attack + (long)(0.1 * _rate) > _history.Length) continue;
            var first = verdicts.Count;
            Judge(group, verdicts);
            var hits = 0;
            for (var k = first; k < verdicts.Count; k++)
            {
                verdicts[k] = verdicts[k] with { Attack = attack };
                if (verdicts[k].Hit) hits++;
            }
            var played = target.Kind == GroupKind.Onset ? hits > 0 : Enough(hits, verdicts.Count - first);
            if (!played) continue;
            _followAt++;
            _lastAccepted = attack;
        }
    }

    /// <summary>The analysis window after a group's attack: 46 ms, or <see cref="MinPeriods"/> of its lowest note.</summary>
    private int AttackWindow(ExpectedGroup g)
    {
        if (MinPeriods <= 0 || g.Midis.Length == 0 || g.Kind != GroupKind.Pitch) return _window;
        var lowest = double.MaxValue;
        foreach (var m in g.Midis) lowest = Math.Min(lowest, m);
        return (int)Math.Clamp(MinPeriods / Notes.Frequency(lowest + g.Cents / 100) * _rate, _window, HarmonicSpectrum.LongestWindowSeconds * _rate);
    }

    private void Remember(long groupId, long shift)
    {
        _shifts[groupId] = shift;
        _shiftOrder.Enqueue(groupId);
        while (_shiftOrder.Count > 1024) _shifts.Remove(_shiftOrder.Dequeue());
    }

    private bool Queued(long groupId)
    {
        foreach (var g in _queue)
            if (g.Id == groupId) return true;
        return false;
    }

    /// <summary>Judges every hold whose window (moved with its attack's timing) has arrived.</summary>
    /// <summary>
    /// A hold's analysis window: about ten periods of its pitch (46–120 ms). A held pitch is stable, and a decayed
    /// low note has few partials left, so it needs the finer resolution to tell semitones apart.
    /// </summary>
    private int HoldWindow(double midi) => (int)(Math.Clamp(HarmonicSpectrum.WindowPeriods / Notes.Frequency(midi), WindowSeconds, HarmonicSpectrum.LongestWindowSeconds) * _rate);

    private void JudgeHolds(List<Verdict> verdicts)
    {
        for (var i = 0; i < _holds.Count;)
        {
            var h = _holds[i];
            if (h.At - (long)(TimingWindow * _rate) > _position) break;   // sorted: nothing later can be due
            long shift = 0;
            if (h.GroupId >= 0)
            {
                if (Queued(h.GroupId)) { i++; continue; }   // its attack isn't judged yet
                _shifts.TryGetValue(h.GroupId, out shift);
            }
            var at = h.At + shift;
            var half = HoldWindow(h.Midi) / 2;
            if (at + half + (long)(0.01 * _rate) > _position) { i++; continue; }
            _holds.RemoveAt(i);
            if (_position - at + half > _history.Length) continue;
            JudgeHold(h, at, verdicts);
        }
    }

    private void JudgeHold(ExpectedHold h, long at, List<Verdict> verdicts)
    {
        var length = HoldWindow(h.Midi);
        var samples = Segment(at - length / 2, length);
        var level = LevelDb(samples);
        _spectrum.Transform(samples, _hold);
        var floor = _spectrum.Floor(_hold);
        var salience = _spectrum.Salience(_hold, h.Midi, floor, h.Others, cents: h.Cents);
        double neighbor = 0;
        foreach (var d in (ReadOnlySpan<double>)[-2, -1, 1, 2])
        {
            var m = h.Midi + d;
            if (Array.IndexOf(h.Others, (int)Math.Round(m)) >= 0 && Math.Abs(m - Math.Round(m)) < 0.01) continue;
            neighbor = Math.Max(neighbor, _spectrum.Salience(_hold, m, floor, h.Others, cents: h.Cents));
        }
        var features = new NoteFeatures(double.NaN, salience, neighbor, 0, 0, level);
        verdicts.Add(new Verdict(h.Id, (int)Math.Round(h.Midi), Preset.Hold.Accept(features), features, h.Others.Length + 1, double.NaN, VerdictKind.Hold));
    }

    /// <summary>The offset (samples) of the detected onset nearest <paramref name="start"/> within ±<paramref name="window"/>, if any.</summary>
    /// <param name="after">Onsets at or before this sample are not looked at (taken by an earlier note).</param>
    private long? NearestOnset(long start, long window, long after = long.MinValue)
    {
        long? best = null;
        for (var k = 0; k < _onsetCount; k++)
        {
            var at = _onsets[(_onsetHead + k) % _onsets.Length];
            if (at <= after) continue;
            var d = at - start;
            if (Math.Abs(d) <= window && (best is null || Math.Abs(d) < Math.Abs(best.Value))) best = d;
        }
        return best;
    }

    /// <summary>The input's noise floor (RMS): the 1st percentile of the last 30 s of 10 ms blocks, or <see cref="KnownNoiseFloor"/>.</summary>
    public double NoiseFloor
    {
        get
        {
            if (KnownNoiseFloor > 0) return Math.Max(MinNoise, KnownNoiseFloor);
            if (_blockCount == 0) return MinNoise;
            Array.Copy(_blockRms, _sortedRms, _blockRms.Length);
            Array.Sort(_sortedRms, 0, _blockCount);
            return Math.Max(MinNoise, _sortedRms[_blockCount / 100]);
        }
    }

    private void AddOnset(long index)
    {
        if (_follow is not null && index > _claimed) _attacks.Add(index);
        _onsets[(_onsetHead + _onsetCount) % _onsets.Length] = index;
        if (_onsetCount < _onsets.Length) _onsetCount++;
        else _onsetHead = (_onsetHead + 1) % _onsets.Length;
    }

    /// <summary>RMS level over the noise floor, in dB.</summary>
    private double LevelDb(ReadOnlySpan<float> samples) =>
        20 * Math.Log10(Math.Max(1e-12, TensorPrimitives.Norm(samples) / Math.Sqrt(samples.Length)) / NoiseFloor);

    /// <summary>Copies stream samples [start, start + length) into <see cref="_segment"/> (zeros outside the history).</summary>
    private Span<float> Segment(long start, int length)
    {
        var span = _segment.AsSpan(0, length);
        for (var i = 0; i < length; i++)
        {
            var j = start + i;
            span[i] = j >= 0 && j < _position && _position - j <= _history.Length ? _history[j % _history.Length] : 0;
        }
        return span;
    }

    /// <summary>The octave, the twelfth and two octaves: a note is among the overtones of the notes this far below it.</summary>
    private static readonly int[] SubIntervals = [12, 19, 24];
    /// <summary>Nothing strung lower sounds on the instruments of the plan (an 8-string's F♯1 is 30, a 5-string bass's B0 23).</summary>
    private const int LowestNote = 23;

    private readonly double[] _rises = new double[8];

    /// <summary>
    /// How much a pitch's partials rose from just before the attack to after it (dB): the second biggest rise of its
    /// first eight partials (one may be another note's). +∞ when none of them sounds.
    /// </summary>
    private double PartialRise(double f0, double floor)
    {
        var n = 0;
        for (var h = 1; h <= _rises.Length && h * f0 < 5000; h++)
        {
            double a = _spectrum.PeakAt(_after, h * f0), b = _spectrum.PeakAt(_before, h * f0);
            if (a <= 0 && b <= 0) continue;
            _rises[n++] = 20 * Math.Log10((a + floor) / (b + floor));
        }
        if (n == 0) return double.PositiveInfinity;
        Array.Sort(_rises, 0, n);
        return n >= 2 ? _rises[n - 2] : _rises[0];
    }

    /// <summary>
    /// <see cref="NoteFeatures.Fresh"/>: the pitch's partial rise against the biggest rise of any other pitch sounding
    /// after the attack (its fundamental or second partial within 20 dB of the strongest peak; not the group's other
    /// notes, which are struck with it, nor the octaves, twelfths and so on of its notes, which share their partials).
    /// +∞ when nothing else sounds.
    /// </summary>
    private double Fresh(int midi, int[] set, double cents, double floor, double strongest, double own)
    {
        if (double.IsPositiveInfinity(own)) return own;
        var loud = strongest * 0.1;
        var rival = double.NegativeInfinity;
        for (var p = FreshLow; p <= FreshHigh; p++)
        {
            var related = false;
            foreach (var m in set) related |= Math.Abs(p - m) is 0 or 12 or 19 or 24 or 28 or 31;
            if (related) continue;
            var f = Music.Notes.Frequency(p + cents / 100);
            if (_spectrum.PeakAt(_after, f) < loud && _spectrum.PeakAt(_after, 2 * f) < loud) continue;
            rival = Math.Max(rival, PartialRise(f, floor));
        }
        return double.IsNegativeInfinity(rival) ? double.PositiveInfinity : own - rival;
    }

    /// <summary>The pitches <see cref="Fresh"/> compares with: a 7-string's B1 to the 24th fret of a high E.</summary>
    private const int FreshLow = 35, FreshHigh = 88;

    private void Judge(ExpectedGroup expected, List<Verdict> verdicts)
    {
        // Anchor on the player's attack: the detected onset nearest the expected time, within the timing window.
        var shift = 0L;
        var timing = double.NaN;
        // A note played on purpose takes its attack for itself: one pluck doesn't play the notes around it as well.
        if (TimingWindow > 0 && NearestOnset(expected.Start, (long)(TimingWindow * _rate), expected.Deliberate ? _claimed : long.MinValue) is { } best)
        {
            shift = best;
            timing = best / (double)_rate;
            if (expected.Deliberate) _claimed = Math.Max(_claimed, expected.Start + best);
        }
        Remember(expected.Id, shift);
        var g = shift == 0 ? expected : expected with { Start = expected.Start + shift, Last = expected.Last + shift, Next = expected.Next == long.MaxValue ? long.MaxValue : expected.Next + shift };
        if (g.Kind == GroupKind.Onset)
        {
            // Unpitched: an attack near the expected time, loud enough to be played.
            var found = TimingWindow > 0 ? !double.IsNaN(timing) : NearestOnset(expected.Start, (long)(0.06 * _rate)) is not null;
            var window = Segment(g.Last, _minWindow);
            var lvl = LevelDb(window);
            var f = new NoteFeatures(double.IsNaN(timing) ? double.MaxValue : timing, 0, 0, 0, 0, lvl);
            var loud = lvl >= (g.Deliberate ? Thresholds.DeliberateLevel : Thresholds.MinLevel);
            verdicts.Add(new Verdict(g.Id, -1, found && loud && (!g.Deliberate || !double.IsNaN(timing)), f, g.Midis.Length, timing));
            return;
        }
        var set = g.Midis;
        var thresholds = (g.Deliberate ? Preset.Deliberate : Preset).For(set.Length);
        var struck = !g.Deliberate || !double.IsNaN(timing);
        // After the attack (until the next expected onset), and the same length just before the onset.
        var start = g.Last + (long)(0.015 * _rate);
        var end = Math.Min(start + AttackWindow(g), g.Next - (long)(0.005 * _rate));
        var length = (int)Math.Max(_minWindow, end - start);
        var afterSamples = Segment(start, length);
        var level = LevelDb(afterSamples);
        _spectrum.Transform(afterSamples, _after);
        var floor = _spectrum.Floor(_after);
        _spectrum.Transform(Segment(g.Start - (long)(0.005 * _rate) - length, length), _before);
        // Short frames from 50 ms before the onset to 50 ms after the last string, for the strike.
        var frames = 0;
        double frameFloor = 0;
        for (var x = g.Start - (long)(0.05 * _rate); x <= g.Last + (long)(0.05 * _rate) && frames < _energies.Length; x += _frameHop, frames++)
        {
            if (_frames.Count <= frames) { _frames.Add(new double[HarmonicSpectrum.Padded / 2]); _frameFloors.Add(0); }
            _spectrum.Transform(Segment(x - _frame / 2, _frame), _frames[frames]);
            _frameFloors[frames] = _spectrum.Floor(_frames[frames]);
            frameFloor = Math.Max(frameFloor, _frameFloors[frames]);
        }
        // The nearest detected onset, signed, in seconds.
        var onset = double.MaxValue;
        for (var k = 0; k < _onsetCount; k++)
        {
            var d = (_onsets[(_onsetHead + k) % _onsets.Length] - g.Start) / (double)_rate;
            if (Math.Abs(d) < Math.Abs(onset)) onset = d;
        }

        var strongest = _spectrum.Strongest(_after);
        foreach (var midi in set)
        {
            // A bent note is tried along its bend, half a semitone at a time; the unbent pitch's features are reported when none passes.
            NoteFeatures features = default, reported = default;
            var accepted = false;
            for (var bent = g.BendLow; ; bent = Math.Min(bent + 0.5, g.BendHigh))
            {
                var cents = g.Cents + 100 * bent;
                var salience = _spectrum.Salience(_after, midi, floor, set, cents: cents);
                double neighbor = 0;
                for (var d = -2; d <= 2; d++)
                {
                    if (d != 0 && Array.IndexOf(set, midi + d) < 0 && Array.IndexOf(g.Ringing, midi + d) < 0)
                        neighbor = Math.Max(neighbor, _spectrum.Salience(_after, midi + d, floor, set, cents: cents));
                }

                var before = _spectrum.Salience(_before, midi, floor, set, cents: cents);
                double strike = 0;
                for (var i = 0; i < frames; i++)
                {
                    _energies[i] = _spectrum.Energy(_frames[i], midi, frameFloor, set, cents: cents);
                    if (i >= 4) strike = Math.Max(strike, _energies[i] - Math.Min(Math.Min(_energies[i - 4], _energies[i - 3]), _energies[i - 2]));
                }
                // Against the loudest thing sounding, and against lower notes this pitch is an overtone of.
                var f0 = Music.Notes.Frequency(midi + cents / 100);
                double low = 0;
                for (var h = 1; h <= 3; h++) low = Math.Max(low, _spectrum.PeakAt(_after, h * f0));
                var relative = 20 * Math.Log10(Math.Max(low, 1e-12) / strongest);
                double sub = double.PositiveInfinity, subBefore = double.PositiveInfinity;
                double own = _spectrum.Own(_after, midi, floor, cents), ownBefore = _spectrum.Own(_before, midi, floor, cents);
                for (var k = 0; k < SubIntervals.Length; k++)
                {
                    if (midi - SubIntervals[k] < LowestNote || Array.IndexOf(set, midi - SubIntervals[k]) >= 0) continue;
                    // The lower note itself rang on from the chart: only striking this pitch over it tells (SubRise).
                    var others = Array.IndexOf(g.Ringing, midi - SubIntervals[k]) >= 0 ? default : g.Ringing.AsSpan();
                    sub = Math.Min(sub, own - _spectrum.Between(_after, midi, k + 2, floor, cents, others));
                    subBefore = Math.Min(subBefore, ownBefore - _spectrum.Between(_before, midi, k + 2, floor, cents, others));
                }
                var rise = PartialRise(f0, floor);
                var fresh = Fresh(midi, set, cents, floor, strongest, rise);
                var super = double.PositiveInfinity;
                for (var k = 2; k <= 4; k++) super = Math.Min(super, _spectrum.Unshared(_after, midi, k, floor, cents, set));
                features = new NoteFeatures(onset, salience, neighbor, before, strike, level, relative, sub, double.IsPositiveInfinity(sub) ? sub : sub - subBefore, fresh, super, rise);
                if (bent == 0 || bent == g.BendLow) reported = features;
                accepted = thresholds.Accept(features) && struck;
                if (accepted || bent >= g.BendHigh) break;
            }
            if (!accepted) features = reported;
            verdicts.Add(new Verdict(g.Id, midi, accepted, features, set.Length, timing));
        }
    }
}
