using RiffRind.Songs.Guitar;

namespace RiffRind.Charts.Guitar.Hands;

/// <summary>A kind of fingering no player would choose, whatever the music (<see cref="FingeringLint"/>).</summary>
public enum Oddity
{
    /// <summary>The same note struck again under another finger.</summary>
    Swap,
    /// <summary>The hand goes a fret along and straight back.</summary>
    Wobble,
    /// <summary>One finger plays two frets of a string in a row, quickly, without a slide.</summary>
    Slip,
    /// <summary>A higher finger on the fret the hand's position gives a lower one that is free (the middle finger on the index's fret).</summary>
    Tucked,
    /// <summary>A lower finger stretched to a fret whose own finger is free.</summary>
    Stretched,
    /// <summary>Two notes in a row with the higher finger on the lower fret, the hand staying.</summary>
    Crossed,
    /// <summary>One finger from a string to another fret of another string, quickly.</summary>
    Hop,
}

/// <summary>Where a plan has an <see cref="Oddity"/>, and on which notes.</summary>
public readonly record struct OddFingering(Oddity Kind, double Time, int Note, int Other);

/// <summary>
/// Looks through a fingering for what is plainly wrong without knowing the music: the checks a player makes at a
/// glance (docs/fingering.md, "Trivial mistakes"). A list to read and to count, not a score: some of what it finds is
/// right in its place (a chart's own finger, a bend under the ring finger).
/// </summary>
public static class FingeringLint
{
    /// <summary>Notes this close (seconds) follow each other quickly; a note struck again within this long is the same note again.</summary>
    public const double Quick = 0.3, Again = 2;

    public static List<OddFingering> Find(GuitarNote[] notes, Fingering plan, int[] nextOnString)
    {
        var found = new List<OddFingering>();
        var fingers = plan.Fingers.ToArray();
        var tapped = plan.Tapped.ToArray();
        var fromChart = plan.FromChart.ToArray(); // (what the chart fingers itself is the chart's business)
        bool Fingered(int i) => fingers[i] >= 1 && notes[i].Fret > 0 && !tapped[i];
        bool Joined(int i) => notes[i].SlideTarget > 0 || notes[i].Has(Technique.LinkNext);
        for (var i = 0; i < notes.Length; i++)
        {
            if (!Fingered(i)) continue;
            var j = nextOnString[i];
            if (j >= 0 && Fingered(j) && !Joined(i))
            {
                var gap = notes[j].Time - notes[i].Time;
                if (notes[j].Fret == notes[i].Fret && fingers[j] != fingers[i] && gap < Again && !(fromChart[i] && fromChart[j])) found.Add(new(Oddity.Swap, notes[j].Time, j, i));
                if (notes[j].Fret != notes[i].Fret && fingers[j] == fingers[i] && gap < Quick && !notes[j].Has(Technique.HammerOn | Technique.PullOff)
                    && plan.PositionAt(notes[i].Time) == plan.PositionAt(notes[j].Time))
                {
                    found.Add(new(Oddity.Slip, notes[j].Time, j, i));
                }
            }
            // The note struck next (not together with this one).
            var next = i + 1;
            while (next < notes.Length && notes[next].Time - notes[i].Time < Chart.Together) next++;
            var alone = (i == 0 || notes[i].Time - notes[i - 1].Time >= Chart.Together) && next == i + 1;
            if (alone && next < notes.Length && Fingered(next) && notes[next].Time - notes[i].Time < Quick
                && (next + 1 >= notes.Length || notes[next + 1].Time - notes[next].Time >= Chart.Together)
                && plan.PositionAt(notes[i].Time) == plan.PositionAt(notes[next].Time) && !Joined(i))
            {
                var apart = notes[next].Fret - notes[i].Fret;
                if (apart != 0 && Math.Sign(fingers[next] - fingers[i]) == -Math.Sign(apart)) found.Add(new(Oddity.Crossed, notes[next].Time, next, i));
                if (apart != 0 && notes[next].String != notes[i].String && fingers[next] == fingers[i]) found.Add(new(Oddity.Hop, notes[next].Time, next, i));
            }
            // Against a finger per fret from where the plan has the hand.
            if (!alone || fromChart[i] || notes[i].MaxBend > 0 || notes[i].Has(Technique.Vibrato | Technique.Harmonic) || Joined(i)) continue;
            // (The frame's finger, a real hand on a real neck: HandReach.FrameFinger, the planner's own.)
            var natural = plan.Reach.FrameFinger(plan.PositionAt(notes[i].Time), notes[i].Fret);
            if (natural is < 1 or > 4 || natural == fingers[i]) continue;
            // (Its own finger is free: not on anything that sounds.)
            var free = true;
            for (var k = i - 1; k >= 0 && notes[i].Time - notes[k].Time < Again && free; k--)
                free = fingers[k] != natural || notes[k].Time + notes[k].Sustain <= notes[i].Time || plan.HeldUntil[k] <= notes[i].Time;
            // (The ring or little finger a fret past its own is the rock hand's reach, not a mistake.)
            if (fingers[i] >= 3 && natural == fingers[i] + 1) continue;
            // (Where the hand doesn't span four frets, low on a bass, the little finger takes the third: one, two, four.)
            var position = plan.PositionAt(notes[i].Time);
            if (fingers[i] == 4 && natural == 3 && !plan.Reach.Fits(position, 1, position + 3, 4)) continue;
            if (free) found.Add(new(fingers[i] > natural ? Oddity.Tucked : Oddity.Stretched, notes[i].Time, i, -1));
        }
        var shifts = plan.PositionArray;
        for (var k = 2; k < shifts.Length; k++)
        {
            if (shifts[k].Fret == shifts[k - 2].Fret && Math.Abs(shifts[k - 1].Fret - shifts[k].Fret) == 1 && shifts[k].Time - shifts[k - 2].Time < 2 * Again / 2)
                found.Add(new(Oddity.Wobble, shifts[k - 1].Time, -1, -1));
        }

        found.Sort(static (a, b) => a.Time.CompareTo(b.Time));
        return found;
    }
}
