using RiffRind.Songs;
using RiffRind.Songs.Guitar;

namespace RiffRind.Charts.Guitar.Hands;

/// <summary>The strokes of a pick.</summary>
public sealed partial class Plucking
{
    /// <summary>Single notes with this long to the ones around them are all picked down [EST]; palm-muted ones (the
    /// driving eighths of rock and metal rhythm playing, kept up to about 200 a minute [S]) with this long.</summary>
    private const double Fast = 0.22, FastMuted = 0.15;
    /// <summary>A strum is four strings or more (a power chord's two or three are driven like single notes: down
    /// while there is time, as rock rhythm parts are played). Strums nearer than <see cref="StrumAlternates"/> to another within
    /// <see cref="StrumAround"/> are a pattern on the hand's pendulum: down on the pattern's even steps, up between,
    /// whatever steps are left out (Premier Guitar: the strumming hand keeps swinging through rests; section 4b).
    /// Slower ones are all down. [EST: the sizes.]</summary>
    private const int StrumStrings = 4;
    private const double StrumAlternates = 0.4, StrumAround = 1.3;
    /// <summary>The hand's pendulum is kept through a gap of this many of a run's steps at most, and this long (seconds). [EST]</summary>
    private const double PendulumSteps = 4.5, PendulumKept = 0.7;
    /// <summary>One note a string over neighbouring strings, each within this long of the last, is swept: the pick
    /// goes on in the direction of travel (economy picking). [EST: the time.]</summary>
    private const double Swept = 0.16;

    /// <summary>
    /// Whether event <paramref name="n"/> is picked up. In order: the chart's stroke; a tremolo and a pinch harmonic
    /// start down; with time around it, down; a sweep goes the way the strings go; in a run the hand swings on as it
    /// did (a pendulum: a step missed, by a rest or a slurred note, is a stroke through the air), which makes
    /// alternate picking, down-down-up gallops and strumming patterns; a run's first note is down on the beat and the
    /// half beat, up between.
    /// </summary>
    private static bool StrokeOf(Struck[] struck, int n, PluckMode[] modes, List<Attack> attacks, int lastPick, Beat[] beats, ref int beat)
    {
        var e = struck[n];
        if (e.Stroke != Stroke.Unknown) return e.Stroke == Stroke.Up;
        if (e.Tremolo || e.Pinch) return false;
        var time = e.Time;
        var last = lastPick >= 0 ? attacks[lastPick] : default;
        var since = lastPick >= 0 ? time - Math.Max(last.Time, last.End) : double.MaxValue;
        var next = n + 1;
        while (next < struck.Length && modes[next] == PluckMode.Fingers) next++;
        var until = next < struck.Length ? struck[next].Time - time : double.MaxValue;
        while (beat + 1 < beats.Length && beats[beat + 1].Time <= time + 0.01) beat++;
        var at = beat;
        bool? Between(double step) => OnTheGrid(beats, at, time, step);
        // A strummed pattern: the pendulum runs at the pattern's quickest step, on the beat.
        if (e.Strings.Length >= StrumStrings && !e.PalmMute)
        {
            var quickest = double.MaxValue;
            for (var k = n; k > 0 && time - struck[k].Time < StrumAround; k--)
                if (struck[k].Strings.Length >= StrumStrings && struck[k - 1].Strings.Length >= StrumStrings) quickest = Math.Min(quickest, struck[k].Time - struck[k - 1].Time);
            for (var k = n; k + 1 < struck.Length && struck[k].Time - time < StrumAround; k++)
                if (struck[k].Strings.Length >= StrumStrings && struck[k + 1].Strings.Length >= StrumStrings) quickest = Math.Min(quickest, struck[k + 1].Time - struck[k].Time);
            if (quickest >= StrumAlternates) return false;
            if (Between(Math.Max(quickest, 0.03)) is { } up) return up;
        }
        else if (Math.Min(since, until) >= (e.PalmMute ? FastMuted : Fast))
        {
            return false;
        }

        // A sweep: this note, the one before and the one after (or the two before) each on the next string the same way.
        int Step(int a, int b) =>
            a >= 0 && b < struck.Length && struck[a].Strings.Length == 1 && struck[b].Strings.Length == 1 && struck[b].Time - struck[a].Time < Swept
                ? struck[b].Strings[0] - struck[a].Strings[0] : 0;
        int into = Step(n - 1, n), on = Step(n, n + 1);
        if (Math.Abs(on) == 1 && (into == on || Step(n + 1, n + 2) == on)) return on < 0;
        if (Math.Abs(into) == 1 && Step(n - 2, n - 1) == into) return into < 0;

        // The pendulum: as many steps on from the last stroke as the time between them is.
        var step = Math.Max(Math.Min(lastPick >= 0 ? time - last.Time : double.MaxValue, until), 0.03);
        if (lastPick >= 0 && !last.Tremolo && time - last.Time < PendulumSteps * step && time - last.Time < PendulumKept)
            return last.Up ^ ((int)Math.Round((time - last.Time) / step) % 2 != 0);

        // A run's first note: where it is in its beat, counted in the run's note length.
        return Between(step) ?? false;
    }

    /// <summary>Where a moment is in its beat (<paramref name="beat"/>: the beat it is in), counted in steps of a
    /// length: whether its step is an odd one (up; even: down). None without a beat grid.</summary>
    private static bool? OnTheGrid(Beat[] beats, int beat, double time, double step)
    {
        if (beats.Length < 2 || beats[beat].Time > time + 0.01) return null;
        var length = beat + 1 < beats.Length ? beats[beat + 1].Time - beats[beat].Time : beats[beat].Time - beats[beat - 1].Time;
        // (The step as a division of the beat: 1, 2, 3, 4, 6, 8 a beat.)
        var division = Math.Clamp(Math.Round(length / step), 1, 8);
        return (int)Math.Round((time - beats[beat].Time) / (length / division)) % 2 != 0;
    }
}
