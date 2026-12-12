using RiffRind.Music.Guitar;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;

using static RiffRind.Charts.Guitar.Hands.GuitarHandTiming;
using static RiffRind.Charts.Hands.HandTiming;

namespace RiffRind.Charts.Guitar.Hands;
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
    /// <summary>Pushes closer than this are braced as one. [EST]</summary>
    private const double BraceKept = 0.4;

    private static GripSpan[] GripsOf(List<FingerHold>[] holds, GuitarNote[] notes, Fingering fingering, out GripSpan[] braces)
    {
        var spans = new List<GripSpan>();
        var pushes = new List<GripSpan>();
        for (var f = 0; f < 4; f++)
        {
            foreach (var hold in holds[f])
            {
                var end = hold.Until;
                if (end <= hold.Start) continue;
                // Past the heel the thumb can't follow.
                if (FretHand.Position(Math.Max(hold.Fret, hold.EndFret), f + 1) >= NeckShape.Heel) spans.Add(new(hold.Start, end, Grip.High));
                // (Not instead of the others: past the heel a barre is still a barre. Across counts the strings beyond the first.)
                if (!hold.Supports && hold.Across >= BarreAcross - 1.5f)
                {
                    spans.Add(new(hold.Start, end, Grip.Barre));
                }
                // A bend turns about the thumb over the neck's edge as far as its force needs the wrist behind it
                // (docs/string-forces.md, section 3), where the school has the thumb there at all; a long vibrato
                // comes from the wrist too, however light. (Past the heel too: the thumb stays there but hooks over.)
                else if (!hold.Supports && hold.Note >= 0 && !hold.OnWire)
                {
                    var hook = fingering.Load.Hook(hold.Note);
                    if (fingering.Style.ThumbOver && notes[hold.Note].Has(Technique.Vibrato) && end - hold.Start >= VibratoBacked) hook = Math.Max(hook, VibratoHook);
                    if (hook > 0) spans.Add(new(hold.Start, end, Grip.Over, hook));
                }
            }
        }
        // A note the thumb frets is played over the top whatever the school.
        for (var i = 0; i < notes.Length; i++)
        {
            if (fingering.Fingers[i] == Fingering.Thumb && notes[i].Fret > 0 && !fingering.Tapped[i])
                spans.Add(new(notes[i].Time, fingering.HeldEnd(i, notes[i]), Grip.Over));
        }
        // Per kind in time order, what is close together merged.
        var merged = new List<GripSpan>();
        foreach (var kind in spans.GroupBy(s => s.Grip).OrderBy(g => g.Key))
        {
            foreach (var span in kind.OrderBy(s => s.From))
            {
                if (merged.Count > 0 && merged[^1].Grip == span.Grip && span.From - merged[^1].To <= GripKept)
                    merged[^1] = merged[^1] with { To = Math.Max(merged[^1].To, span.To), Degree = Math.Max(merged[^1].Degree, span.Degree) };
                else merged.Add(span);
            }
        }
        // (The pushes themselves: every bent note while it sounds, not as long as its finger stays down after it.)
        for (var i = 0; i < notes.Length; i++)
        {
            if (fingering.Load.Hook(i) > 0 && notes[i].MaxBend > 0)
                pushes.Add(new(notes[i].Time, notes[i].Time + Math.Max(notes[i].Sustain, 0), Grip.Over, fingering.Load.Hook(i)));
        }
        // The braces: each push by itself, those that overlap or follow at once as one.
        var braced = new List<GripSpan>();
        foreach (var push in pushes.OrderBy(s => s.From))
        {
            if (braced.Count > 0 && push.From - braced[^1].To <= BraceKept)
                braced[^1] = braced[^1] with { To = Math.Max(braced[^1].To, push.To), Degree = Math.Max(braced[^1].Degree, push.Degree) };
            else braced.Add(push);
        }

        braces = [.. braced];
        return [.. merged];
    }
}
