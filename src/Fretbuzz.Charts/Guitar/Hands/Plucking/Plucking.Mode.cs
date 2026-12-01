using Fretbuzz.Songs;
using Fretbuzz.Songs.Guitar;

namespace Fretbuzz.Charts.Guitar.Hands;

/// <summary>The first decision: a pick, the fingers, or both.</summary>
public sealed partial class Plucking
{
    /// <summary>Playing with less than this between attacks is one stretch: the hand can't take up a pick or put
    /// one away within it. [EST]</summary>
    private const double StretchGap = 1.5;
    /// <summary>A stretch of a picked part is played with the fingers when this share of its attacks, and at least
    /// <see cref="PinchesAtLeast"/>, sound strings together that don't lie side by side. [EST: no published
    /// classifier; docs/fingering.md, section 4.]</summary>
    private const double PinchShare = 0.15;
    private const int PinchesAtLeast = 2;
    /// <summary>Strums over this many strings or more are a pick's.</summary>
    private const int WideStrum = 5;

    private static PluckMode DefaultMode(bool bass, GuitarKind kind, PluckChoice choice) => choice switch
    {
        PluckChoice.Pick => PluckMode.Pick,
        PluckChoice.Fingers => PluckMode.Fingers,
        // (A bass is played with the fingers, nylon strings too; the rest with a pick.)
        _ => bass || kind == GuitarKind.Nylon ? PluckMode.Fingers : PluckMode.Pick,
    };

    /// <summary>
    /// The mode per event, decided per stretch of playing: what the chart marks (plucking fingers: the fingers;
    /// strokes: a pick), else the player's choice, else the instrument's way; and within a picked part what the
    /// notes ask for: strings sounded together that a pick can't cross in one stroke are plucked with the fingers
    /// as well (hybrid), and where that is most of what is played and nothing asks for a pick, with the fingers alone.
    /// </summary>
    private static PluckMode[] ModesOf(Struck[] struck, GuitarNote[] notes, bool bass, GuitarKind kind, PluckChoice choice)
    {
        var modes = new PluckMode[struck.Length];
        var usual = DefaultMode(bass, kind, choice);
        for (var from = 0; from < struck.Length;)
        {
            var to = from + 1;
            while (to < struck.Length && struck[to].Time - Math.Max(struck[to - 1].Time, struck[to - 1].End) < StretchGap) to++;
            int marked = 0, strokes = 0, pinches = 0, picks = 0;
            for (var n = from; n < to; n++)
            {
                var e = struck[n];
                foreach (var i in e.Notes) if (notes[i].Pluck != Pluck.Unknown) { marked++; break; }
                if (e.Stroke != Stroke.Unknown && !e.Strummed) strokes++;
                if (Apart(e)) pinches++;
                if (e.Tremolo || e.PalmMute || e.Pinch || e.Strings.Length >= WideStrum) picks++;
            }
            var mode = usual;
            if (marked > 0) mode = PluckMode.Fingers;
            else if (strokes > 0 && choice != PluckChoice.Fingers) mode = pinches > 0 ? PluckMode.Hybrid : PluckMode.Pick;
            else if (mode == PluckMode.Pick && pinches > 0)
                mode = choice == PluckChoice.Auto && picks == 0 && pinches >= PinchesAtLeast && pinches >= PinchShare * (to - from) ? PluckMode.Fingers : PluckMode.Hybrid;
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
