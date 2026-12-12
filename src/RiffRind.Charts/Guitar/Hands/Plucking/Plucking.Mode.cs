using RiffRind.Songs;
using RiffRind.Songs.Guitar;

namespace RiffRind.Charts.Guitar.Hands;

/// <summary>The first decision: a pick, the fingers, or both.</summary>
public sealed partial class Plucking
{
    /// <summary>Playing with less than this between attacks is one stretch: the hand can't take up a pick or put
    /// one away within it. [EST]</summary>
    private const double StretchGap = 1.5;

    private static PluckMode ModeOf(PluckChoice choice) => choice == PluckChoice.Fingers ? PluckMode.Fingers : PluckMode.Pick;

    /// <summary>
    /// The mode per event, decided per stretch of playing: the fingers where the chart marks plucking fingers, else
    /// what was chosen for the part (<see cref="PluckChoice"/>; nothing is guessed from the instrument or the notes).
    /// A pick can't sound strings together that it can't cross in one stroke: there the middle and ring finger pluck
    /// as well (hybrid), the pick staying in the hand.
    /// </summary>
    private static PluckMode[] ModesOf(Struck[] struck, GuitarNote[] notes, PluckChoice choice)
    {
        var modes = new PluckMode[struck.Length];
        for (var from = 0; from < struck.Length;)
        {
            var to = from + 1;
            while (to < struck.Length && struck[to].Time - Math.Max(struck[to - 1].Time, struck[to - 1].End) < StretchGap) to++;
            bool marked = false, pinches = false;
            for (var n = from; n < to; n++)
            {
                var e = struck[n];
                foreach (var i in e.Notes) if (notes[i].Pluck != Pluck.Unknown) { marked = true; break; }
                if (Apart(e)) pinches = true;
            }
            var mode = marked ? PluckMode.Fingers : ModeOf(choice);
            if (mode == PluckMode.Pick && pinches) mode = PluckMode.Hybrid;
            for (var n = from; n < to; n++) modes[n] = mode;
            from = to;
        }
        return modes;
    }

    /// <summary>A pick strums through one string that isn't to sound (the fretting hand stops it: octaves, sixths),
    /// not through more.</summary>
    private const int StrummedThrough = 1;

    /// <summary>Strings sounded together with more between them than a pick strums through: no single stroke of a
    /// pick. (Not what the chart marks as strummed.)</summary>
    private static bool Apart(in Struck e) => !e.Strummed && Together(e) < e.Strings.Length - 1;

    /// <summary>The last of an event's strings (as an index into them) a stroke from its lowest reaches.</summary>
    private static int Together(in Struck e)
    {
        var k = 0;
        while (k + 1 < e.Strings.Length && e.Strings[k + 1] - e.Strings[k] - 1 <= StrummedThrough) k++;
        return k;
    }
}
