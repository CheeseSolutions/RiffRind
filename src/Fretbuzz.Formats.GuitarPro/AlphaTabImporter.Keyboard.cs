using AlphaTab.Midi;
using Fretbuzz.Songs.Keyboard;
using AtNote = AlphaTab.Model.Note;
using AtTrack = AlphaTab.Model.Track;

namespace Fretbuzz.Formats.GuitarPro;

public static partial class AlphaTabImporter
{
    /// <summary>
    /// A track written in standard notation for a keyboard instrument (General MIDI says which:
    /// <see cref="GeneralMidi.OnKeys"/>) as a <see cref="KeyboardPart"/>: of a grand staff the upper staff is the
    /// right hand's and the lower the left's, a single staff says nothing of hands. Written fingerings (MusicXML's
    /// <c>fingering</c>, Guitar Pro's) go to the notes, pedal marks to <see cref="KeyboardPart.Pedal"/>; tied notes
    /// are one long note. Null: not a keyboard's track, or nothing in it.
    /// </summary>
    private static KeyboardPart? KeyboardOf(AtTrack track, IList<MasterBarTickLookup> bars, TickClock clock, List<string> warnings)
    {
        var staves = track.Staves.Where(s => !s.IsPercussion && !s.IsStringed).ToList();
        if (staves.Count == 0 || !GeneralMidi.OnKeys((int)track.PlaybackInfo.Program)) return null;
        if (staves.Count > 2) warnings.Add($"{Clean(track.Name)}: only the first two staves are read (the right and the left hand)");
        var part = new KeyboardPart { Name = Clean(track.Name) };
        var pedals = new List<(double Time, bool Down)>();
        for (var s = 0; s < Math.Min(staves.Count, 2); s++)
        {
            var hand = staves.Count < 2 ? KeyHand.None : s == 0 ? KeyHand.Right : KeyHand.Left;
            // Where each alphaTab note ended up, per played occurrence of its bar (for ties).
            var placed = new Dictionary<(int Occurrence, AtNote Note), int>();
            var occurrenceOfBar = new Dictionary<int, int>();
            for (var o = 0; o < bars.Count; o++)
            {
                var lookup = bars[o];
                var barIndex = (int)lookup.MasterBar.Index;
                occurrenceOfBar[barIndex] = o;
                if (barIndex >= staves[s].Bars.Count) continue;
                var bar = staves[s].Bars[barIndex];
                if (bar.SustainPedals is { } marks)
                    foreach (var mark in marks)
                        pedals.Add((clock.Seconds(lookup.Start + mark.RatioPosition * (lookup.End - lookup.Start)), mark.PedalType != AlphaTab.Model.SustainPedalMarkerType.Up));
                foreach (var voice in bar.Voices)
                foreach (var beat in voice.Beats)
                {
                    if (beat.IsRest || beat.Notes.Count == 0) continue;
                    var startTick = lookup.Start + beat.PlaybackStart;
                    var start = clock.Seconds(startTick);
                    var length = clock.Seconds(startTick + beat.PlaybackDuration) - start;
                    var struck = 0;
                    foreach (var n in beat.Notes)
                    {
                        if (n.IsTieDestination && n.TieOrigin is { } origin && occurrenceOfBar.TryGetValue((int)origin.Beat.Voice.Bar.Index, out var oo) && placed.TryGetValue((oo, origin), out var tiedTo))
                        {
                            part.Notes[tiedTo] = part.Notes[tiedTo] with { Length = start + length - part.Notes[tiedTo].Time };
                            placed[(o, n)] = tiedTo;
                            continue;
                        }
                        placed[(o, n)] = part.Notes.Count;
                        struck++;
                        part.Notes.Add(new KeyboardNote(start, n.IsStaccato ? length / 2 : length, (int)n.RealValue, KeyboardNote.Usual, hand, n.LeftHandFinger switch
                        {
                            AlphaTab.Model.Fingers.Thumb => KeyFinger.Thumb,
                            AlphaTab.Model.Fingers.IndexFinger => KeyFinger.Index,
                            AlphaTab.Model.Fingers.MiddleFinger => KeyFinger.Middle,
                            AlphaTab.Model.Fingers.AnnularFinger => KeyFinger.Ring,
                            AlphaTab.Model.Fingers.LittleFinger => KeyFinger.Little,
                            _ => KeyFinger.None,
                        }));
                    }
                    if (struck > 0 && beat.HasChord && Clean(beat.Chord?.Name) is { Length: > 0 } chord && !part.ChordNames.Any(c => c.Time == start))
                        part.ChordNames.Add((start, chord));
                }
            }
        }
        if (part.Notes.Count == 0) return null;
        // (Ties are resolved by index above: sorted only now. Stable: notes struck together keep their staves' order.)
        part.Notes = [.. part.Notes.OrderBy(n => n.Time).ThenBy(n => n.Pitch)];
        part.ChordNames.Sort((a, b) => a.Time.CompareTo(b.Time));
        double? down = null;
        foreach (var (time, isDown) in pedals.OrderBy(p => p.Time))
        {
            if (isDown) down ??= time;
            else if (down is { } from)
            {
                if (time > from) part.Pedal.Add(new PedalSpan(from, time));
                down = null;
            }
        }
        if (down is { } held && part.End > held) part.Pedal.Add(new PedalSpan(held, part.End));
        return part;
    }
}
