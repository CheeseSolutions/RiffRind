using Fretbuzz.Music.Guitar;
using Fretbuzz.Songs.Guitar;

namespace Fretbuzz.Charts.Guitar.Hands;

public sealed partial class HandIntent
{
    /// <summary>
    /// Which way each bent or shaken note's string goes (docs/fingering.md, section 4b, "Bends"): where the board has
    /// room (<see cref="FretHand.BendToward"/>); strings bent together under one finger go one way, the way of the
    /// highest of them (they stay parallel); and never into a string another finger holds still next to it while the
    /// other side is free (a unison or oblique bend: the still string must not move).
    /// </summary>
    internal static sbyte[] BendDirections(GuitarNote[] notes, Fingering fingering, int strings)
    {
        var toward = new sbyte[notes.Length];
        bool Moves(in GuitarNote n) => n.Fret > 0 && (n.MaxBend > 0 || n.Has(Technique.Vibrato));
        // A string held still by another finger while note i is bent: fretted, not bent itself, sounding with it.
        bool Still(int i, int s)
        {
            ref readonly var bent = ref notes[i];
            var end = bent.Time + Math.Max(bent.Sustain, 0);
            for (var j = i; j >= 0 && notes[j].Time > bent.Time - LongGone; j--)
                if (notes[j].String == s && notes[j].Fret > 0 && !Moves(notes[j]) && fingering.Fingers[j] != fingering.Fingers[i]
                    && Math.Max(fingering.HeldUntil[j], notes[j].Time + notes[j].Sustain) > bent.Time) return true;
            for (var j = i + 1; j < notes.Length && notes[j].Time < end; j++)
                if (notes[j].String == s && notes[j].Fret > 0 && !Moves(notes[j]) && fingering.Fingers[j] != fingering.Fingers[i]
                    && notes[j].Time < bent.Time + GuitarChart.Together) return true;
            return false;
        }
        for (var i = 0; i < notes.Length; i++)
        {
            if (!Moves(notes[i]) || toward[i] != 0) continue;
            // The strings one finger bends together (struck together, at one fret).
            int last = i, high = i;
            for (var j = i + 1; j < notes.Length && notes[j].Time - notes[i].Time < GuitarChart.Together; j++)
                if (Moves(notes[j]) && notes[j].Fret == notes[i].Fret && fingering.Fingers[j] == fingering.Fingers[i])
                {
                    last = j;
                    if (notes[j].String > notes[high].String) high = j;
                }
            int low = i;
            for (var j = i; j <= last; j++)
                if (Moves(notes[j]) && notes[j].Fret == notes[i].Fret && fingering.Fingers[j] == fingering.Fingers[i] && notes[j].String < notes[low].String) low = j;
            var way = FretHand.BendToward(notes[high].String, strings);
            int ahead = way > 0 ? notes[high].String + 1 : notes[low].String - 1, behind = way > 0 ? notes[low].String - 1 : notes[high].String + 1;
            if (ahead >= 0 && ahead < strings && Still(i, ahead) && behind >= 0 && behind < strings && !Still(i, behind)) way = -way;
            for (var j = i; j <= last; j++)
                if (Moves(notes[j]) && notes[j].Fret == notes[i].Fret && fingering.Fingers[j] == fingering.Fingers[i]) toward[j] = (sbyte)way;
        }
        return toward;
    }
}
