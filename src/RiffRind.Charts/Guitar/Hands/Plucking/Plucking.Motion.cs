using System.Diagnostics.CodeAnalysis;
using RiffRind.Charts.Hands;
using RiffRind.Music.Guitar;
using RiffRind.Songs;

namespace RiffRind.Charts.Guitar.Hands;

/// <summary>One plucking finger at a moment.</summary>
[SuppressMessage("Design", "CA1051", Justification = "A pose is plain data, set in place every frame without allocating; its fields are read and set by ref.")]
public struct PluckFinger
{
    /// <summary>The string its tip is at (fractional on its way, and while it brushes over several).</summary>
    public float String;
    /// <summary>0: off the strings, 1: on its string (planted before a note, or brushing).</summary>
    public float Touch;
    /// <summary>0: at its string, 1: through it and followed through (a finger toward the palm, the thumb away
    /// from it). With <see cref="PluckPose.RestStroke"/> it stays there, on the next string.</summary>
    public float Pull;
    /// <summary>1: the attack is a slap (the thumb's side struck onto the string from off it, bouncing back) or a
    /// pop (the finger hooked under the string and pulled away from the board), not a pluck across.</summary>
    public float Strike;
    /// <summary>1: it rests on its string as the hand's anchor and plays nothing (a bassist's thumb).</summary>
    public float Anchor;
}

/// <summary>The picking hand at a moment (<see cref="Plucking.At"/>).</summary>
[SuppressMessage("Design", "CA1051", Justification = "A pose is plain data, set in place every frame without allocating; its fields are read and set by ref.")]
public struct PluckPose
{
    /// <summary>1: the hand holds a pick and what the pick's fields say goes; 0: it plays with its fingers.</summary>
    public float Pick;
    /// <summary>Where the pick is across the strings: a string index, fractional between and beside them.</summary>
    public float Row;
    /// <summary>0: lifted off the strings, 1: going through them.</summary>
    public float Through;
    /// <summary>0: the hand is off the strings, 1: its heel lies on them at the bridge (a palm mute).</summary>
    public float Mute;
    /// <summary>How fast the pick moves across the strings and which way: positive toward the highest string (a down
    /// stroke), 1 at a full strum's speed.</summary>
    public float Swing;
    /// <summary>Where the stroke comes from: 0 the wrist (single notes: the hand pivots, the forearm stays), 1 the forearm (strums).</summary>
    public float Arm;
    /// <summary>0: playing, 1: time enough between strokes that the hand comes away from the strings and relaxes.</summary>
    public float Rest;
    /// <summary>The plucking fingers: thumb (p), index (i), middle (m), ring (a). In hybrid picking the middle and
    /// ring finger pluck while the hand holds the pick.</summary>
    public PluckFinger Thumb, Index, Middle, Ring;
    /// <summary>The string the fingers' hand is over (where its index finger is at home).</summary>
    public float Home;
    /// <summary>1: the little finger rests on the guitar's top (<see cref="PluckStyle.Braced"/>), and the ring
    /// finger with it (<see cref="RingBraced"/>) unless the passage has it pluck.</summary>
    public float Braced, RingBraced;
    /// <summary>1: the hand holds a pick and plucks with its middle and ring finger as well (hybrid picking): they
    /// hover over their strings instead of curling into the palm.</summary>
    public float Hybrid;
    /// <summary>How hard the hand is playing, against an ordinary stroke (accents, strums coming back up).</summary>
    public float Force;
    /// <summary>1: the thumb's side follows the pick onto the string (a pinch harmonic): little of the pick shows.</summary>
    public float Pinch;
    /// <summary>The finger this hand taps with on the neck: the middle finger while it holds a pick (which stays
    /// between thumb and index), the index when it holds none (Guitar World; docs/fingering.md, section 4b).</summary>
    public readonly int TapFinger => Pick > 0.5f ? 1 : 0;
    /// <summary>1: a finger comes to rest on the next lower string after its note (<see cref="PluckStyle.RestStrokes"/>).</summary>
    public float RestStroke;
    /// <summary>1: the hand has left the strings and holds the tremolo bar in its fist (<see cref="BarGrip.Reach"/>).</summary>
    public float Bar;
    /// <summary>1: some of the hand's fingers hold the bar while it plays on (<see cref="BarGrip.Hold"/>).</summary>
    public float BarHold;
    /// <summary>Where the hand has the bar: semitones, negative pushed down (a dive), positive pulled up.</summary>
    public float BarPush;
    /// <summary>1: the bar is in the picture (it comes in before the hand goes for it and leaves after).</summary>
    public float BarShown;

    /// <summary>Finger 0 (thumb) to 3 (ring).</summary>
    [System.Diagnostics.CodeAnalysis.UnscopedRef]
    public ref PluckFinger this[int finger]
    {
        get
        {
            switch (finger)
            {
                case 0: return ref Thumb;
                case 1: return ref Index;
                case 2: return ref Middle;
                case 3: return ref Ring;
                default: throw new ArgumentOutOfRangeException(nameof(finger));
            }
        }
    }
}

/// <summary>The picking hand's motion: the attacks carried out.</summary>
public sealed partial class Plucking
{
    /// <summary>A single string is crossed by the pick in this long (a strum: and its <see cref="Attack.Spread"/>).</summary>
    private const double Cross = 0.045;
    private const float Beside = 0.45f; // how far beside a string the pick starts and ends, in strings
    private const double TremoloRate = 13;
    /// <summary>A finger is on its string this long before a note with time before it (planted: Niedt), at most this
    /// share of the time since its last; it is through the string in this long and back over the strings in this
    /// long. [EST: no measurements in what could be read.]</summary>
    private const double Plant = 0.12, PlantShare = 0.4, PullThrough = 0.05, PullBack = 0.16;
    /// <summary>A finger crosses to a string this far away in this long at its quickest (a string, and each further
    /// one), and comes down onto its string in this long at its quickest: with time both are made calmly
    /// (<see cref="HandTiming.Length"/>). A finger that hasn't played yet goes to its first string this long ahead. [EST]</summary>
    private const double CrossFirst = 0.06, CrossMore = 0.02, SettleQuickest = 0.03, FirstAhead = 0.6;
    /// <summary>A fingertip or a pick presses on its string for this long before it lets it go (the pressure phase:
    /// the string is pushed aside, the tip with it). A planted finger is on its string before. [EST: Perez-Carrillo's
    /// pressure phase has no published length.]</summary>
    public const double Loads = 0.04;
    /// <summary>The hand changes between pick and fingers over this long, done this long before the first attack the new way. [EST]</summary>
    private const double ModeChange = 0.4, ModeAhead = 0.15;
    /// <summary>The heel comes onto the strings this long before a muted attack, stays this long after the last and
    /// leaves over this long. [EST]</summary>
    private const double MuteOn = 0.15, MuteKept = 1.0, MuteOff = 0.3;
    /// <summary>The hand's force follows the attacks over this long; the thumb's touch for a pinch harmonic is there
    /// this long around the stroke. [EST]</summary>
    private const double ForceEases = 0.12, PinchAround = 0.12;

    private Attack[] _picks = [];
    private readonly Attack[][] _fingers = new Attack[4][];
    private Attack[] _plucked = [];
    private bool[] _ringPlucks = [];
    private Attack[] _set = [];
    private int _strings;

    private void Prepare(int strings)
    {
        _strings = strings;
        _picks = [.. Attacks.Where(a => a.With == PluckWith.Pick)];
        _plucked = [.. Attacks.Where(a => a.With != PluckWith.Pick)];
        for (var f = 0; f < 4; f++)
            _fingers[f] = [.. Attacks.Where(a => FingerOf(a.With) == f)];
        _set = [.. _plucked.Where(a => FingerOf(a.With) >= 1)];
        // Per stretch of one mode: whether the ring finger plucks in it (else it may brace the hand).
        _ringPlucks = new bool[Modes.Length];
        foreach (var a in _fingers[3]) _ringPlucks[Math.Max(0, GuitarChart.LowerBound(Modes, a.Time + 1e-9, static m => m.From) - 1)] = true;
    }

    /// <summary>Which of the four plucking fingers an attack is made with (-1: the pick). A slap is the thumb's, a pop the index's.</summary>
    public static int FingerOf(PluckWith with) => with switch
    {
        PluckWith.Thumb or PluckWith.Slap => 0,
        PluckWith.Index or PluckWith.Pop => 1,
        PluckWith.Middle => 2,
        PluckWith.Ring or PluckWith.Little => 3,
        _ => -1,
    };

    /// <summary>The index finger's string with the hand's set of fingers where an attack has it: the attack's
    /// finger on its string, the others on the strings beside it (a bass: the string played).</summary>
    private float SetAt(in Attack a) =>
        Style.Rakes ? a.LowString : Math.Clamp((a.Up ? a.HighString : a.LowString) - (FingerOf(a.With) - 1), 1, Math.Max(1, _strings - 3));

    /// <summary>The picking hand at <paramref name="time"/>.</summary>
    public void At(double time, ref PluckPose pose)
    {
        pose = default;
        // Pick or fingers: changed ahead of the first attack the new way.
        var m = Math.Max(0, GuitarChart.LowerBound(Modes, time + 1e-9, static x => x.From) - 1);
        static float Holds(PluckMode mode) => mode == PluckMode.Fingers ? 0 : 1;
        pose.Pick = Holds(Modes[m].Mode);
        if (m + 1 < Modes.Length)
            pose.Pick = float.Lerp(pose.Pick, Holds(Modes[m + 1].Mode), (float)Ease((time - (Modes[m + 1].From - ModeAhead - ModeChange)) / ModeChange));
        static float Both(PluckMode mode) => mode == PluckMode.Hybrid ? 1 : 0;
        pose.Hybrid = Both(Modes[m].Mode);
        float ring = _ringPlucks[m] ? 0 : 1;
        if (m + 1 < Modes.Length)
        {
            var change = (float)Ease((time - (Modes[m + 1].From - ModeAhead - ModeChange)) / ModeChange);
            pose.Hybrid = float.Lerp(pose.Hybrid, Both(Modes[m + 1].Mode), change);
            ring = float.Lerp(ring, _ringPlucks[m + 1] ? 0 : 1, change);
        }
        pose.Braced = Style.Braced ? 1 - pose.Pick : 0;
        pose.RingBraced = pose.Braced * ring;
        pose.RestStroke = Style.RestStrokes ? 1 : 0;
        Picked(time, ref pose);
        Played(time, ref pose);
        BarAt(time, ref pose);
        // Where the hand is: its set of fingers moves across the strings with what they play (a guitarist's
        // index, middle and ring on three neighbouring strings, moved down for a chord on inner strings; a bassist's
        // hand goes with every string change). The thumb's notes don't move it.
        pose.Home = Home(1, _strings);
        if (_set.Length > 0)
        {
            var n = GuitarChart.LowerBound(_set, time + 1e-9, static a => a.Time);
            float last = SetAt(_set[Math.Max(0, n - 1)]), next = SetAt(_set[Math.Min(n, _set.Length - 1)]);
            pose.Home = last;
            if (n < _set.Length)
            {
                // (It goes when its fingers are through their last strings, to where they wait for the next: a move
                // like any other, HandTiming.)
                var (from, to) = HandTiming.MoveAtOnce(n > 0 ? _set[n - 1].Time + _set[n - 1].Spread + PullThrough : _set[n].Time - FirstAhead, _set[n].Time - Plant, Crossing(next - last));
                pose.Home = float.Lerp(last, next, (float)Ease((time - from) / Math.Max(1e-6, to - from)));
            }
        }
        // (A finger with nothing to play is where the hand has it: beside the index, each on its string. The thumb
        // stays over the bass strings.)
        for (var f = 0; f < 4; f++) Plucked(_fingers[f], f, f == 0 ? Home(0, _strings) : Math.Clamp(pose.Home + f - 1, 0, _strings - 1), time, ref pose[f]);
        // A bassist's thumb is the hand's anchor: it rests on the string below the one played (on the pickup for
        // the lowest), and moves with the hand ("floating thumb"; docs/fingering.md, section 4b).
        if (Style.Rakes && _fingers[0].Length == 0) pose.Thumb = new PluckFinger { String = pose.Home - 1, Touch = 1 - pose.Pick, Anchor = 1 };
    }

    /// <summary>How long a plucking finger (or the hand's set of them) takes to another string at its quickest.</summary>
    private static double Crossing(float strings) => Math.Abs(strings) < 0.5f ? 0.02 : CrossFirst + CrossMore * (Math.Abs(strings) - 1);

    /// <summary>
    /// One plucking finger. Its stroke: through the string at the note (the tip stays in among the strings until it
    /// is past its string), back over the strings (or, a rest stroke, resting on the next string until it goes on),
    /// and with that over to the string of its next note, where it waits low over the strings; it comes down onto
    /// the string calmly and is planted on it before the note where there is time, which it presses then
    /// (<see cref="Loads"/>). With nothing to play it is over its <paramref name="home"/> string.
    /// </summary>
    private void Plucked(Attack[] attacks, int f, float home, double time, ref PluckFinger pose)
    {
        pose = new PluckFinger { String = home };
        if (attacks.Length == 0) return;
        static float Struck(in Attack a) => a.With is PluckWith.Slap or PluckWith.Pop ? 1 : 0;
        var n = GuitarChart.LowerBound(attacks, time + 1e-9, static a => a.Time);
        var hasNext = n < attacks.Length;
        // (A slap and a pop come from off the strings: they aren't planted.)
        double Lead(int k) => attacks[k].With is PluckWith.Slap or PluckWith.Pop ? 0 : Math.Min(Plant, PlantShare * (k > 0 ? attacks[k].Time - attacks[k - 1].Time : double.MaxValue));
        static float First(in Attack a) => a.Up ? a.HighString : a.LowString;
        static float Last(in Attack a) => a.Up ? a.LowString : a.HighString;
        // When it is through the string of its last note: free to go on.
        var free = double.MinValue;
        if (n > 0)
        {
            ref readonly var on = ref attacks[n - 1];
            var u = time - on.Time;
            // (A brush goes over its strings first.)
            pose.String = float.Lerp(First(on), Last(on), on.Spread > 0 ? (float)Math.Clamp(u / on.Spread, 0, 1) : 1);
            var after = u - on.Spread;
            // (The tip stays in the string's way until it is past it: for the first half of its way through.)
            pose.Touch = after < 0 ? 1 : 1 - (float)Ease(2 * after / PullThrough - 1);
            pose.Strike = Struck(on);
            // (A slap bounces back and a pop lets go: neither comes to rest on the next string.)
            pose.Pull = after < 0 ? 0 : after < PullThrough ? (float)Ease(after / PullThrough) : Style.RestStrokes && pose.Strike == 0 ? 1 : 1 - (float)Ease((after - PullThrough) / PullBack);
            free = on.Time + on.Spread + PullThrough;
        }
        if (!hasNext) return;
        ref readonly var next = ref attacks[n];
        var lead = Lead(n);
        var planted = next.Time - lead;
        if (n == 0) free = planted - FirstAhead;
        // Over to its string as soon as it is through the last, there to wait; down onto it as late as that is calm.
        var (leaves, there) = HandTiming.MoveAtOnce(free, planted, Crossing(First(next) - pose.String));
        var (settles, settled) = HandTiming.Move(free, planted, SettleQuickest, settle: 0);
        var go = (float)Ease((time - leaves) / Math.Max(1e-6, there - leaves));
        pose.String = float.Lerp(pose.String, First(next), go);
        pose.Pull *= 1 - go;
        pose.Strike = float.Lerp(pose.Strike, Struck(next), go);
        pose.Touch = Math.Max(pose.Touch * (1 - go), lead > 0 ? go * (float)Ease((time - settles) / Math.Max(1e-6, settled - settles)) : 0);
    }

    /// <summary>The pick's part of the pose.</summary>
    private void Picked(double time, ref PluckPose pose)
    {
        if (_picks.Length == 0) return;
        pose.Row = RowAt(time, out pose.Through, out pose.Arm, out pose.Rest, out var n);
        // The speed across the strings, from where the pick was a moment ago.
        const double dt = 0.006;
        pose.Swing = Math.Clamp((pose.Row - RowAt(time - dt, out _, out _, out _, out _)) / (float)dt / StrumSpeed, -1, 1);

    }

    /// <summary>What every attack has, a pick's or a finger's: the heel on the strings for muted ones (it stays
    /// between them, comes on just before one and leaves after a while), how hard, the thumb's touch of a pinch.</summary>
    private void Played(double time, ref PluckPose pose)
    {
        pose.Force = 1;
        if (Attacks.Length == 0) return;
        var n = GuitarChart.LowerBound(Attacks, time + 1e-9, static a => a.Time);
        double was = 0, force = 1, pinch = 0;
        if (n > 0)
        {
            ref readonly var on = ref Attacks[n - 1];
            var done = Math.Max(on.Time + on.Spread, on.End);
            was = on.PalmMute ? 1 - Ease((time - done - MuteKept) / MuteOff) : 0;
            force = on.Force;
            pinch = on.Pinch ? 1 - Ease((time - on.Time) / PinchAround) : 0;
        }
        if (n < Attacks.Length)
        {
            ref readonly var next = ref Attacks[n];
            was += ((next.PalmMute ? 1 : 0) - was) * Ease(1 - (next.Time - time) / MuteOn);
            force += (next.Force - force) * Ease(1 - (next.Time - time) / ForceEases);
            pinch = Math.Max(pinch, next.Pinch ? Ease(1 - (next.Time - time) / PinchAround) : 0);
        }
        (pose.Mute, pose.Force, pose.Pinch) = ((float)was, (float)force, (float)pinch);
    }

    /// <summary>How long the pick takes through an event's strings.</summary>
    private static double Length(in Attack e) => Cross + e.Spread;
    private static float From(in Attack e) => e.Up ? e.HighString + Beside : e.LowString - Beside;
    private static float To(in Attack e) => e.Up ? e.LowString - Beside : e.HighString + Beside;
    private static double Start(in Attack e) => e.Time - Length(e) / 2;
    /// <summary>When <paramref name="string"/> is struck in the attack: a strum crosses its strings one after the
    /// other, centred on the attack's time.</summary>
    public static double StruckAt(in Attack e, int @string)
    {
        if (e.HighString == e.LowString) return e.Time;
        var share = (float)(@string - e.LowString) / (e.HighString - e.LowString);
        return e.Time + e.Spread * ((e.Up ? 1 - share : share) - 0.5);
    }

    private static double Done(in Attack e) => Math.Max(Start(e) + Length(e), e.End);
    /// <summary>How much of a stroke the forearm makes: a strum across many strings, not a single string's flick of the wrist.</summary>
    private static float ArmOf(in Attack e) => Math.Clamp((e.HighString - e.LowString - 0.5f) / 3f, 0, 1);

    /// <summary>A stroke speeds up into its strings over at most this long and follows through past them as long (seconds).</summary>
    private const double Swing = 0.06;
    /// <summary>How far past its strings a stroke follows through, at most (strings): a palm-muted one hardly.</summary>
    private const float Over = 1.1f, MutedOver = 0.35f;
    /// <summary>The pick's speed across the strings that counts as a full strum's (strings a second).</summary>
    private const float StrumSpeed = 60;
    /// <summary>With this long between strokes the hand comes away from the strings.</summary>
    private const double Breathe = 0.45;

    /// <summary>How long event <paramref name="k"/> speeds up into its strings (lead-in) and follows through past them,
    /// as the time around it allows; and how fast it crosses them (strings a second, signed).</summary>
    private (double In, double Out, float Speed) Ends(int k)
    {
        ref readonly var e = ref _picks[k];
        var speed = (To(e) - From(e)) / (float)Length(e);
        // (A harder stroke carries further past its strings.)
        var over = (e.PalmMute ? MutedOver : Over) * e.Force;
        // (The speed comes up from nothing over the lead-in: the pick covers half of it at full speed.)
        var most = 2 * over / Math.Max(1e-3, Math.Abs(speed));
        var before = k > 0 ? Start(e) - Done(_picks[k - 1]) : double.MaxValue;
        var after = k + 1 < _picks.Length ? Start(_picks[k + 1]) - Done(e) : double.MaxValue;
        var lead = Math.Min(Math.Min(Swing, most), 0.4 * before);
        var follow = e.Tremolo ? 0 : Math.Min(Math.Min(Swing, most), 0.4 * after);
        return (Math.Max(0, lead), Math.Max(0, follow), speed);
    }

    /// <summary>
    /// Where the pick is across the strings at <paramref name="time"/>: through its strings at constant speed, sped up
    /// into them and following through past them (further for a wide strum), then on to where its next stroke starts.
    /// </summary>
    private float RowAt(double time, out float through, out float arm, out float rest, out int n)
    {
        // A stroke is centred on its note: the next event is the first that hasn't begun. (Found by the notes' times,
        // which are in order; a wide strum begins earlier than a single note just before it.)
        n = GuitarChart.LowerBound(_picks, time + 1e-9, static e => e.Time);
        if (n < _picks.Length && Start(_picks[n]) <= time) n++;
        through = 0;
        rest = 0;
        if (n == 0)
        {
            ref readonly var first = ref _picks[0];
            var (into, _, speed) = Ends(0);
            arm = ArmOf(first);
            var t = Start(first) - time;
            rest = (float)Ease((t - Breathe) / 0.3);
            if (t < into) { through = (float)Ease(1 - t / Math.Max(0.03, into)); return From(first) - speed * (float)(t * t / (2 * Math.Max(1e-4, into))); }
            return From(first) - speed * (float)(into / 2);
        }
        ref readonly var on = ref _picks[n - 1];
        var (_, follow, v) = Ends(n - 1);
        var start = Start(on);
        var length = Length(on);
        var done = Done(on);
        arm = ArmOf(on);
        if (time < done)
        {
            through = 1;
            if (on.Tremolo && time > start + length)
            {
                // Back and forth over the string, as long as the note lasts.
                var swing = Math.Cos((time - (start + length)) * Math.PI * TremoloRate);
                return (on.LowString + on.HighString) / 2f + (float)swing * (To(on) - (on.LowString + on.HighString) / 2f);
            }
            return From(on) + (To(on) - From(on)) * (float)((time - start) / length);
        }
        // Following through, slowing down past the strings.
        var u = time - done;
        var past = To(on) + v * (float)(follow / 2);
        if (u < follow)
        {
            through = (float)(1 - Ease(u / Math.Max(0.03, follow)));
            return To(on) + v * (float)(u - u * u / (2 * follow));
        }
        through = (float)(1 - Ease(u / 0.03));
        if (n >= _picks.Length) { rest = (float)Ease((u - Breathe) / 0.3); return past; }

        // To where the next stroke's lead-in starts: straight away when it comes soon, else in its own time.
        ref readonly var next = ref _picks[n];
        var (lead, _, w) = Ends(n);
        var nextStart = Start(next);
        var leadFrom = From(next) - w * (float)(lead / 2);
        var free = nextStart - lead - (done + follow);
        // (With time between strokes the hand comes away from the strings, and back for the next.)
        rest = (float)Math.Min(Ease((u - follow) / 0.25), Ease((nextStart - time - 0.1) / 0.25)) * (float)Ease((free - Breathe) / 0.3);
        arm = float.Lerp(arm, ArmOf(next), (float)Ease((time - (done + follow)) / Math.Max(0.03, free)));
        if (time >= nextStart - lead)
        {
            var t = nextStart - time;
            through = Math.Max(through, (float)Ease(1 - t / Math.Max(0.03, lead)));
            return From(next) - w * (float)(t * t / (2 * Math.Max(1e-4, lead)));
        }
        var travel = Math.Min(free, 0.2);
        var k = (float)Ease((time - (done + follow)) / Math.Max(1e-4, travel));
        through = Math.Max(through, (float)Ease(1 - (nextStart - lead - time) / 0.03));
        return past + (leadFrom - past) * k;
    }

    private static double Ease(double u) => Easing.Smoother(u);
}
