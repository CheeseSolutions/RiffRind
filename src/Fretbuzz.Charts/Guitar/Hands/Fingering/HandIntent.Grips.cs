using Fretbuzz.Music.Guitar;
using Fretbuzz.Songs.Guitar;
using Fretbuzz.Songs;

namespace Fretbuzz.Charts.Guitar.Hands;

using static HandTiming;

/// <summary>The grip: how the hand holds the neck, decided ahead of the passage that needs it.</summary>
public sealed partial class HandIntent
{
    /// <summary>A finger lying across this many strings or more (the index, or the ring finger of an A shape) is a
    /// barre the whole hand sets itself up for: thumb behind the neck, low (StringKick; section 4b, "Barres").</summary>
    private const float BarreAcross = 3;
    /// <summary>Spans of one grip closer than this are one: the hand doesn't change its grip and back in between.</summary>
    private const double GripKept = 1.5;
    /// <summary>How far the thumb comes over for a long vibrato that needs no strength: the wrist's pivot. [EST]</summary>
    private const float VibratoHook = 0.5f;

    private static GripSpan[] GripsOf(List<FingerHold>[] holds, GuitarNote[] notes, Fingering fingering)
    {
        var spans = new List<GripSpan>();
        for (var f = 0; f < 4; f++)
            foreach (var hold in holds[f])
            {
                var end = Math.Min(hold.End, hold.Cut);
                if (end <= hold.Start) continue;
                // Past the heel the thumb can't follow.
                if (Math.Max(hold.Fret, hold.EndFret) - f >= RealNeck.Heel) spans.Add(new(hold.Start, end, Grip.High));
                // (Not instead of the others: past the heel a barre is still a barre. Across counts the strings beyond the first.)
                if (!hold.Supports && hold.Across >= BarreAcross - 1.5f) spans.Add(new(hold.Start, end, Grip.Barre));
                // A bend turns about the thumb over the neck's edge as far as its force needs the wrist behind it
                // (docs/string-forces.md, section 3), where the school has the thumb there at all; a long vibrato
                // comes from the wrist too, however light. (Past the heel too: the thumb stays there but hooks over.)
                else if (!hold.Supports && hold.Note >= 0 && hold.Wire == 0)
                {
                    var hook = fingering.Load.Hook(hold.Note);
                    if (fingering.Style.ThumbOver && notes[hold.Note].Has(Technique.Vibrato) && end - hold.Start >= VibratoBacked) hook = Math.Max(hook, VibratoHook);
                    if (hook > 0) spans.Add(new(hold.Start, end, Grip.Over, hook));
                }
            }
        // A note the thumb frets is played over the top whatever the school.
        for (var i = 0; i < notes.Length; i++)
            if (fingering.Fingers[i] == Fingering.Thumb && notes[i].Fret > 0 && !fingering.Tapped[i])
                spans.Add(new(notes[i].Time, fingering.HeldEnd(i, notes[i]), Grip.Over));
        // Per kind in time order, what is close together merged.
        var merged = new List<GripSpan>();
        foreach (var kind in spans.GroupBy(s => s.Grip).OrderBy(g => g.Key))
            foreach (var span in kind.OrderBy(s => s.From))
                if (merged.Count > 0 && merged[^1].Grip == span.Grip && span.From - merged[^1].To <= GripKept)
                    merged[^1] = merged[^1] with { To = Math.Max(merged[^1].To, span.To), Degree = Math.Max(merged[^1].Degree, span.Degree) };
                else merged.Add(span);
        return [.. merged];
    }
}
