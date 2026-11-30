using Fretbuzz.Music.Guitar;
using Fretbuzz.Songs.Guitar;
using Fretbuzz.Music;
using Fretbuzz.Songs;

namespace Fretbuzz.Charts.Guitar.Hands;

/// <summary>The ways to hold an event and what each costs by itself.</summary>
public static partial class FingeringPlanner
{
    /// <summary>The ways to hold an event's notes, each with what it costs by itself.</summary>
    private static void Candidates(Event e, GuitarNote[] notes, int strings, HandPosition[] hands, bool useChart, sbyte[] own, Held? held, Habits? habits, HandReach reach)
    {
        var struck = new List<int>();
        int low = int.MaxValue, high = 0;
        var open = new bool[Math.Max(strings, 1)];
        for (var k = 0; k < e.Count; k++)
        {
            ref readonly var note = ref notes[e.First + k];
            if (note.Fret == 0 && (uint)note.String < (uint)open.Length) open[note.String] = true;
            if (!Fretted(note)) continue;
            struck.Add(e.First + k);
            low = Math.Min(low, note.Fret);
            high = Math.Max(high, note.Fret);
        }
        if (struck.Count == 0) return;
        var anchor = Anchor(hands, e.Time);
        float PullAt(int position) => anchor > 0 ? AnchorPull * Math.Abs(position - anchor) : 0;
        float Pull(Hold hold) => PullAt(hold.Position);

        // The chart's own fingers, when every fretted note has one and a hand can hold them.
        if (ChartFingers(struck, notes, own, reach) is { } chart)
        {
            e.Fixed = true;
            // (Notes of one held shape: the hand is where the whole shape has it, whichever of its notes is played.)
            var shape = held?.Of[struck[0]] ?? -1;
            for (var k = 1; k < struck.Count && shape >= 0; k++) if (held!.Of[struck[k]] != shape) shape = -1;
            e.Holds.Add(new Hold(shape >= 0 && held!.Shapes[shape].Position > 0 ? held.Shapes[shape].Position : PositionOf(struck, notes, chart), [.. struck], chart, 0));
            return;
        }
        // What the hand keeps down of a shape the chart holds, under these notes: with the shape's own fingers.
        bool Pinned(int note) => note < e.First && held != null && held.Of[note] >= 0 && own[note] >= 1;
        sbyte[] Pins(int[] set) => [.. set.Select(i => Pinned(i) ? own[i] : (sbyte)0)];
        // A chord: the fingers a chord book would give the shape.
        if (struck.Count >= ChordNotes)
        {
            var frets = new int[Math.Max(strings, 1)];
            Array.Fill(frets, -1);
            for (var k = 0; k < e.Count; k++)
            {
                ref readonly var note = ref notes[e.First + k];
                if ((uint)note.String < (uint)frets.Length) frets[note.String] = Tapped(note) ? -1 : note.Fret;
            }
            var perString = new int[frets.Length];
            if (ChordFingerings.Assign(frets, perString) && struck.All(i => (uint)notes[i].String < (uint)perString.Length && perString[notes[i].String] >= 1))
            {
                sbyte[] hold = [.. struck.Select(i => (sbyte)perString[notes[i].String])];
                var position = PositionOf(struck, notes, hold);
                e.Holds.Add(new Hold(position, [.. struck], hold, PullAt(position) - (e.Ring.Length > 0 ? KnownShape : 0)));
                // (More notes than there are other ways worth trying.)
                if (struck.Count > Fingers) return;
                // Nothing rings: the book's way first, the others (dearer) for a hand that keeps most of its fingers
                // where they were (a sus4 out of the chord adds the little finger).
                if (e.Ring.Length == 0)
                {
                    var others = new List<Hold>();
                    Enumerate([.. struck], notes, OtherWay, others, open, null, e.First, reach);
                    foreach (var other in others.OrderBy(h => h.Cost + Pull(h)).Take(Keep)) e.Holds.Add(other with { Cost = other.Cost + Pull(other) });
                    return;
                }
            }
        }
        // Every way fingers can hold the notes: with what still rings held under them, and letting it go.
        var found = new List<Hold>();
        if (e.Ring.Length > 0 && struck.Count + e.Ring.Length <= Fingers)
        {
            int[] all = [.. e.Ring, .. struck];
            Enumerate(all, notes, 0, found, open, Pins(all), e.First, reach);
            // The shape they make together, as a chord book fingers it, is the one hands know.
            // (Not with a hammered or pulled-off note among them: that one is added to a shape, it doesn't make one.)
            if (all.Length >= ChordNotes && !all.Any(i => notes[i].Has(Technique.HammerOn) || notes[i].Has(Technique.PullOff)))
            {
                var frets = new int[Math.Max(strings, 1)];
                Array.Fill(frets, -1);
                foreach (var i in all) if ((uint)notes[i].String < (uint)frets.Length) frets[notes[i].String] = notes[i].Fret;
                var book = new int[frets.Length];
                if (ChordFingerings.Assign(frets, book))
                    for (var h = 0; h < found.Count; h++)
                    {
                        var known = true;
                        for (var k = 0; k < all.Length && known; k++) known = (uint)notes[all[k]].String < (uint)book.Length && book[notes[all[k]].String] == found[h].Fingers[k];
                        if (known) found[h] = found[h] with { Cost = found[h].Cost - KnownShape };
                    }
            }
        }
        // (And with one of the ringing notes let go: its finger may be the one that is needed.)
        if (e.Ring.Length >= 2 && struck.Count + e.Ring.Length - 1 <= Fingers)
            foreach (var dropped in e.Ring)
                if (!Pinned(dropped)) Enumerate([.. e.Ring.Where(r => r != dropped), .. struck], notes, 0, found, open, Pins([.. e.Ring.Where(r => r != dropped), .. struck]), e.First, reach);
        // (A held shape isn't let go for a note the free fingers reach.)
        if (struck.Count <= Fingers && !(found.Count > 0 && e.Ring.Any(Pinned))) Enumerate([.. struck], notes, 0, found, open, null, e.First, reach);
        // A note or two picked out of a chord played around them: as the chord has them, the hand where the chord
        // has it (a D chord's high string under the middle finger, the hand not a fret lower for it).
        // (With nothing held under them: what rings is fingered together with them above.)
        if (habits != null && struck.Count <= 2 && e.Ring.Length == 0)
            for (var after = 0; after < 2; after++)
            {
                var fingers = new sbyte[struck.Count];
                int position = 0, k = 0;
                var cost = 0f;
                for (; k < struck.Count && habits.Near(notes[struck[k]], after == 1, out var habit) && (k == 0 || habit.Position == position); k++)
                {
                    (fingers[k], position) = (habit.Finger, habit.Position);
                    cost += FingerCost(notes[struck[k]], habit.Finger);
                }
                if (k < struck.Count || position < 1) continue;
                // (Two of them: of one chord, so on two fingers in fret order, or under one lying across.)
                if (struck.Count == 2 && (fingers[0] == fingers[1] ? notes[struck[0]].Fret != notes[struck[1]].Fret : Math.Sign(fingers[1] - fingers[0]) * Math.Sign(notes[struck[1]].Fret - notes[struck[0]].Fret) < 0)) continue;
                found.Add(new Hold(position, [.. struck], fingers, cost));
            }
        foreach (var hold in found.OrderBy(h => h.Cost + Pull(h)).Take(Keep)) e.Holds.Add(hold with { Cost = hold.Cost + Pull(hold) });
        if (e.Holds.Count == 0)
        {
            // Wider than a hand: lowest note the index, highest the pinky, the rest in between.
            sbyte[] hold = [.. struck.Select(i => (sbyte)Math.Clamp(1 + (notes[i].Fret - low) * 3 / Math.Max(1, high - low), 1, 4))];
            e.Holds.Add(new Hold(low, [.. struck], hold, WiderThanAHand));
        }
    }

    /// <summary>Every assignment of fingers to <paramref name="set"/> a hand can make, with its cost, into <paramref name="found"/>.</summary>
    /// <paramref name="open"/>: the strings that sound open with them (a finger can't lie across those).
    /// <paramref name="pins"/>: per note the finger that has it already (0: any).
    /// <paramref name="first"/>: the event's first note (the notes before it are held from earlier).
    private static void Enumerate(int[] set, GuitarNote[] notes, float extra, List<Hold> found, bool[] open, sbyte[]? pins, int first, HandReach reach)
    {
        var assigned = new sbyte[set.Length];
        // A finger lying across strings stops every string between its notes at its fret: none of them may sound
        // lower there (an open string, another finger's note behind it).
        bool Lies()
        {
            for (var a = 0; a < set.Length; a++)
                for (var b = a + 1; b < set.Length; b++)
                {
                    if (assigned[a] != assigned[b]) continue;
                    int from = Math.Min(notes[set[a]].String, notes[set[b]].String), until = Math.Max(notes[set[a]].String, notes[set[b]].String);
                    for (var on = from + 1; on < until; on++) if ((uint)on < (uint)open.Length && open[on]) return false;
                    for (var q = 0; q < set.Length; q++)
                        if (notes[set[q]].String > from && notes[set[q]].String < until && FretHand.Stops(notes[set[a]].Fret, notes[set[q]].Fret)) return false;
                }
            return true;
        }
        void Next(int k, float cost)
        {
            if (k == set.Length)
            {
                if (!Lies()) return;
                // The index finger's fret, from the lowest note; and the same hold with the hand a fret higher (the
                // index reaching back) or lower (the pinky reaching up).
                int lowest = 0, highest = 0;
                for (var m = 1; m < set.Length; m++)
                {
                    if (FretHand.Places(notes[set[m]].Fret, assigned[m], notes[set[lowest]].Fret, assigned[lowest])) lowest = m;
                    if (notes[set[m]].Fret > notes[set[highest]].Fret) highest = m;
                }
                var position = FretHand.Position(notes[set[lowest]].Fret, assigned[lowest]);
                sbyte[] copy = [.. assigned];
                if (position >= 1) found.Add(new Hold(position, set, copy, cost + extra));
                if (assigned[lowest] == 1) found.Add(new Hold(position + 1, set, copy, cost + extra + IndexStretch));
                if (assigned[highest] == 4 && position >= 2 && notes[set[highest]].Fret - (position - 1) <= 4) found.Add(new Hold(position - 1, set, copy, cost + extra + PinkyStretch));
                // No index finger down: the hand may as well be a fret further up, its lowest finger tucked in toward
                // the index's fret (two fingers side by side on one fret, one after the other; the middle finger on a
                // D chord's high string with the hand where the chord has it).
                if (assigned[lowest] >= 2) found.Add(new Hold(position + 1, set, copy, cost + extra + Tucked));
                return;
            }
            ref readonly var note = ref notes[set[k]];
            for (sbyte finger = 1; finger <= 4; finger++)
            {
                if (pins != null && pins[k] > 0 && pins[k] != finger) continue;
                var c = cost + FingerCost(note, finger);
                if (note.Has(Technique.Harmonic)) c += HarmonicFinger(finger);
                var ok = true;
                for (var m = 0; m < k && ok; m++)
                {
                    ref readonly var other = ref notes[set[m]];
                    var g = assigned[m];
                    if (g == finger)
                    {
                        // One finger on two notes: lying across one fret.
                        if (other.Fret != note.Fret) ok = false;
                        // (The index lies flat by nature; another finger does it when it has to, the little one hardly ever.)
                        else c += (Math.Abs(other.String - note.String) == 1 ? BarreNeighbours : BarreWide) + (finger == 1 ? 0 : finger == 4 ? PinkyBarre : FingerBarre)
                            // (To keep a note ringing under the next one, only the index lies down gladly: another
                            // finger goes over to the next string.)
                            + (finger != 1 && (set[m] < first) != (set[k] < first) ? LaidLater : 0)
                            // (A finger that bends one string doesn't hold another still.)
                            + ((other.MaxBend > 0) != (note.MaxBend > 0) ? BendBarre : 0);
                        continue;
                    }
                    // Fingers in fret order; on one fret the lower string has the lower finger.
                    int frets = FretHand.Spread(other.Fret, g, note.Fret, finger), apart = Math.Abs(finger - g);
                    if (frets < 0) { ok = false; break; }
                    if (frets == 0 && Math.Sign(note.String - other.String) != Math.Sign(finger - g)) c += OneFretOrder;
                    var low = Math.Min(other.Fret, note.Fret);
                    if (frets > reach.Most(low, apart)) { ok = false; break; }
                    if (reach.Stretches(low, apart, frets)) c += Math.Min(finger, g) >= 3 ? PinkyStretch : IndexStretch;
                    else if (frets < apart) c += Squeeze * (apart - frets);
                }
                if (!ok) continue;
                // A finger lying across strings with another finger's note on a string between them is harder to hold.
                for (var m = 0; m < k; m++)
                {
                    if (assigned[m] != finger) continue;
                    int from = Math.Min(notes[set[m]].String, note.String), until = Math.Max(notes[set[m]].String, note.String);
                    for (var q = 0; q < k; q++)
                        if (assigned[q] != finger && notes[set[q]].String > from && notes[set[q]].String < until) c += BarreOverNote;
                }
                assigned[k] = finger;
                Next(k + 1, c);
            }
        }
        Next(0, 0);
    }

    /// <summary>What a note costs on a finger by itself: the later fingers a little more, the little finger more, a bend
    /// or vibrato on a finger that does it badly.</summary>
    private static float FingerCost(in GuitarNote note, int finger) => FingerOrder * (finger - 1) + (finger == 4 ? PinkyUse : 0) + BendCost(note, finger);

    /// <summary>What a bend or a vibrato costs on a finger: the ring finger bends best, with the fingers behind it helping.</summary>
    private static float BendCost(in GuitarNote note, int finger)
    {
        var weight = note.MaxBend > 0 ? (note.MaxBend > WideBend ? WideBendWeight : 1f) : note.Has(Technique.Vibrato) ? VibratoWeight : 0f;
        return weight * finger switch { 3 => 0f, 2 => 0.3f, 1 => 0.8f, _ => 1.4f };
    }

    /// <summary>What a harmonic costs on a finger: the index touches it best, then the ring finger.</summary>
    private static float HarmonicFinger(int finger) => finger switch { 1 => 0f, 3 => 0.2f, 2 => 0.4f, _ => 0.8f };

    /// <summary>The chart's fingers for an event's fretted notes, or null when one has none or no hand holds them like that.</summary>
    private static sbyte[]? ChartFingers(List<int> struck, GuitarNote[] notes, sbyte[] own, HandReach reach)
    {
        var hold = new sbyte[struck.Count];
        for (var k = 0; k < hold.Length; k++)
        {
            if (own[struck[k]] is < 0 or > 4) return null;
            hold[k] = own[struck[k]];
        }
        // A higher finger is never on a lower fret (the thumb aside), one finger is on one fret, and the fingers reach
        // a fret further than a hand stretches (a chart's fingers are trusted that far: a big hand's).
        for (var a = 0; a < hold.Length; a++)
            for (var b = 0; b < hold.Length; b++)
            {
                if (hold[a] < 1 || hold[b] < 1) continue;
                int fa = notes[struck[a]].Fret, fb = notes[struck[b]].Fret;
                if (hold[a] > hold[b] && fa < fb) return null;
                if (hold[a] == hold[b] && fa != fb) return null;
                if (Math.Abs(fa - fb) > reach.Most(Math.Min(fa, fb), Math.Abs(hold[a] - hold[b])) + ChartSlack) return null;
            }
        return hold;
    }

    private static int PositionOf(List<int> struck, GuitarNote[] notes, sbyte[] hold)
    {
        // Where the index finger is, counted from the lowest fretted note (fingers squeezed onto fewer frets than
        // they span don't pull the hand down the neck).
        var position = int.MaxValue;
        var lowest = -1;
        for (var k = 0; k < hold.Length; k++)
            if (hold[k] >= 1 && (lowest < 0 || FretHand.Places(notes[struck[k]].Fret, hold[k], notes[struck[lowest]].Fret, hold[lowest]))) lowest = k;
        if (lowest >= 0) position = FretHand.Position(notes[struck[lowest]].Fret, hold[lowest]);
        if (position == int.MaxValue)
            for (var k = 0; k < hold.Length; k++)
                if (hold[k] == 0) position = Math.Min(position, notes[struck[k]].Fret);
        return Math.Max(1, position == int.MaxValue ? 1 : position);
    }

    private static int Anchor(HandPosition[] hands, double time)
    {
        if (hands.Length == 0) return 0;
        var i = GuitarChart.LowerBound(hands, time + 1e-6, static h => h.Time) - 1;
        return hands[Math.Max(0, i)].Fret;
    }
}
