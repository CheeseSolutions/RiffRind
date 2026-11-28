using Fretbuzz.Songs;

namespace Fretbuzz.Game.Hands;

/// <summary>
/// One stroke of the picking hand: the strings from <see cref="LowString"/> to <see cref="HighString"/> struck at
/// <see cref="Time"/>, down (toward the highest string) or up. <see cref="End"/>: until when a tremolo goes on (else
/// <see cref="Time"/>).
/// </summary>
public readonly record struct PickEvent(double Time, bool Up, int LowString, int HighString, bool PalmMute, bool Tremolo, double End, bool FromChart);

/// <summary>The picking hand at a moment (<see cref="Picking.At"/>).</summary>
public struct PickPose
{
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
}

/// <summary>
/// How the picking hand plays a chart with a pick, built once per track (<see cref="At"/> allocates nothing).
/// Which notes are picked: not hammer-ons, pull-offs, taps and the notes a tie or a linked slide runs into.
/// The stroke: the chart's own where it says (<see cref="Note.Stroke"/>, a chord's strum), else as players do:
/// down on the beat and on the half beats, alternating in between when the notes come faster than that; down when
/// there is time. A tremolo alternates as long as it lasts. The pick crosses its strings at the note (a chord takes
/// longer), goes to the side its next stroke starts from, and lifts off in between.
/// </summary>
public sealed class Picking
{
    private const double Together = 0.002;
    /// <summary>Notes closer than this are alternated; a single string is crossed in this long, each further one adds this.</summary>
    private const double Fast = 0.22, Cross = 0.045, PerString = 0.012;
    private const float Beside = 0.45f; // how far beside a string the pick starts and ends, in strings
    private const double TremoloRate = 13;

    public PickEvent[] Events { get; }

    public Picking(Note[] notes, Chord[] chords, Beat[] beats, int[] nextOnString)
    {
        var joined = new bool[notes.Length]; // a tie or a linked slide runs into the note
        for (var i = 0; i < notes.Length; i++)
            if (notes[i].Has(Technique.LinkNext) && nextOnString[i] >= 0) joined[nextOnString[i]] = true;

        var events = new List<PickEvent>();
        var beat = 0;
        for (var i = 0; i < notes.Length;)
        {
            var j = i + 1;
            while (j < notes.Length && notes[j].Time - notes[i].Time <= Together) j++;
            int low = int.MaxValue, high = -1;
            bool mute = false, tremolo = false;
            var stroke = Stroke.Unknown;
            double end = notes[i].Time;
            for (var k = i; k < j; k++)
            {
                ref readonly var note = ref notes[k];
                if (joined[k] || note.Has(Technique.HammerOn) || note.Has(Technique.PullOff) || note.Has(Technique.Tap)) continue;
                low = Math.Min(low, note.String);
                high = Math.Max(high, note.String);
                mute |= note.Has(Technique.PalmMute);
                if (note.Has(Technique.Tremolo)) { tremolo = true; end = Math.Max(end, note.Time + note.Sustain); }
                if (note.Stroke != Stroke.Unknown) stroke = note.Stroke;
                if ((uint)note.Chord < (uint)chords.Length)
                {
                    var style = chords[note.Chord].Style;
                    mute |= (style & ChordStyle.PalmMute) != 0;
                    if ((style & ChordStyle.StrumUp) != 0) stroke = Stroke.Up;
                    else if ((style & ChordStyle.StrumDown) != 0) stroke = Stroke.Down;
                }
            }
            var time = notes[i].Time;
            i = j;
            if (high < 0) continue;

            var up = stroke == Stroke.Up;
            if (stroke == Stroke.Unknown)
            {
                var since = events.Count > 0 ? time - Math.Max(events[^1].Time, events[^1].End) : double.MaxValue;
                var until = i < notes.Length ? notes[i].Time - time : double.MaxValue;
                if (Math.Min(since, until) >= Fast) up = false; // time enough: down
                else
                {
                    // In a run: where the note is in its beat, counted in the run's note length. Even: down.
                    while (beat + 1 < beats.Length && beats[beat + 1].Time <= time + 0.01) beat++;
                    // (After a tremolo the run's step is counted from its start: its end is where the next note is.)
                    var step = Math.Max(Math.Min(events.Count > 0 ? time - events[^1].Time : double.MaxValue, until), 0.03);
                    if (beats.Length > 1 && beats[beat].Time <= time + 0.01)
                    {
                        var length = beat + 1 < beats.Length ? beats[beat + 1].Time - beats[beat].Time : beats[beat].Time - beats[beat - 1].Time;
                        // The run's note length as a division of the beat (2, 3, 4, 6, 8 a beat).
                        var division = Math.Clamp(Math.Round(length / step), 1, 8);
                        up = (int)Math.Round((time - beats[beat].Time) / (length / division)) % 2 != 0;
                    }
                    else up = events.Count > 0 && since < Fast && !events[^1].Up;
                }
            }
            events.Add(new PickEvent(time, up, low, high, mute, tremolo, tremolo ? end : time, stroke != Stroke.Unknown));
        }
        Events = [.. events];
    }

    /// <summary>How long the pick takes through an event's strings.</summary>
    private static double Length(in PickEvent e) => Cross + PerString * (e.HighString - e.LowString);
    private static float From(in PickEvent e) => e.Up ? e.HighString + Beside : e.LowString - Beside;
    private static float To(in PickEvent e) => e.Up ? e.LowString - Beside : e.HighString + Beside;
    private static double Start(in PickEvent e) => e.Time - Length(e) / 2;
    private static double Done(in PickEvent e) => Math.Max(Start(e) + Length(e), e.End);
    /// <summary>How much of a stroke the forearm makes: a strum across many strings, not a single string's flick of the wrist.</summary>
    private static float ArmOf(in PickEvent e) => Math.Clamp((e.HighString - e.LowString - 0.5f) / 3f, 0, 1);

    /// <summary>A stroke speeds up into its strings over at most this long and follows through past them as long (seconds).</summary>
    private const double Swing = 0.06;
    /// <summary>How far past its strings a stroke follows through, at most (strings): a palm-muted one hardly.</summary>
    private const float Over = 1.1f, MutedOver = 0.35f;
    /// <summary>The pick's speed across the strings that counts as a full strum's (strings a second).</summary>
    private const float StrumSpeed = 60;
    /// <summary>With this long between strokes the hand comes away from the strings.</summary>
    private const double Breathe = 0.45;

    /// <summary>The picking hand at <paramref name="time"/>.</summary>
    public void At(double time, ref PickPose pose)
    {
        pose = default;
        if (Events.Length == 0) return;
        pose.Row = RowAt(time, out pose.Through, out pose.Arm, out pose.Rest, out var n);
        // The speed across the strings, from where the pick was a moment ago.
        const double dt = 0.006;
        pose.Swing = Math.Clamp((pose.Row - RowAt(time - dt, out _, out _, out _, out _)) / (float)dt / StrumSpeed, -1, 1);

        if (n == 0)
        {
            pose.Mute = Events[0].PalmMute ? (float)Ease(1 - (Events[0].Time - time) / 0.15) : 0;
            return;
        }
        // The heel stays on the strings between muted strokes, comes on just before one and leaves after a while.
        ref readonly var on = ref Events[n - 1];
        var done = Done(on);
        var was = on.PalmMute ? 1 - Ease((time - done - 1.0) / 0.3) : 0;
        if (n < Events.Length && Events[n].Time - time < 0.15)
            was += ((Events[n].PalmMute ? 1 : 0) - was) * Ease(1 - (Events[n].Time - time) / 0.15);
        pose.Mute = (float)was;
    }

    /// <summary>How long event <paramref name="k"/> speeds up into its strings (lead-in) and follows through past them,
    /// as the time around it allows; and how fast it crosses them (strings a second, signed).</summary>
    private (double In, double Out, float Speed) Ends(int k)
    {
        ref readonly var e = ref Events[k];
        var speed = (To(e) - From(e)) / (float)Length(e);
        var over = e.PalmMute ? MutedOver : Over;
        // (The speed comes up from nothing over the lead-in: the pick covers half of it at full speed.)
        var most = 2 * over / Math.Max(1e-3, Math.Abs(speed));
        var before = k > 0 ? Start(e) - Done(Events[k - 1]) : double.MaxValue;
        var after = k + 1 < Events.Length ? Start(Events[k + 1]) - Done(e) : double.MaxValue;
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
        n = ChartData.LowerBound(Events, time + 1e-9, static e => e.Time);
        if (n < Events.Length && Start(Events[n]) <= time) n++;
        through = 0;
        rest = 0;
        if (n == 0)
        {
            ref readonly var first = ref Events[0];
            var (into, _, speed) = Ends(0);
            arm = ArmOf(first);
            var t = Start(first) - time;
            rest = (float)Ease((t - Breathe) / 0.3);
            if (t < into) { through = (float)Ease(1 - t / Math.Max(0.03, into)); return From(first) - speed * (float)(t * t / (2 * Math.Max(1e-4, into))); }
            return From(first) - speed * (float)(into / 2);
        }
        ref readonly var on = ref Events[n - 1];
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
        if (n >= Events.Length) { rest = (float)Ease((u - Breathe) / 0.3); return past; }

        // To where the next stroke's lead-in starts: straight away when it comes soon, else in its own time.
        ref readonly var next = ref Events[n];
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
