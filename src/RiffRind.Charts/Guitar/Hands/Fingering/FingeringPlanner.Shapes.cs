using RiffRind.Music.Guitar;
using RiffRind.Songs.Guitar;

namespace RiffRind.Charts.Guitar.Hands;

/// <summary>The second pass: the ways a hand can hold each event, and what each asks of it.</summary>
public static partial class FingeringPlanner
{
    private sealed partial class Planning
    {
        public void Shapes()
        {
            foreach (var e in _events) Candidates(e);
        }

        private void Candidates(Event e)
        {
            var struck = e.Struck;
            var anchor = Anchor(e.Time);
            // (Anywhere the chart's position has the index: a wide one leaves it room.)
            var room = Math.Max(0, AnchorWidth(e.Time) - FretHand.Frets);
            // (Not for two strings bent together: the chart's position is where its one finger for both has the hand,
            // and the plan gives them a finger each.)
            var bentTogether = struck.Length == 2 && notes[struck[0]].BentWith(notes[struck[1]]);
            float Pull(int position) => anchor > 0 && !bentTogether ? AnchorPull * Math.Max(0, Math.Max(anchor - position, position - anchor - room)) : 0;

            // The chart's own fingers, when every fretted note has one and a hand can hold them.
            if (ChartFingers(struck) is { } chart)
            {
                e.Fixed = true;
                // (Notes of one held shape: the hand is where the whole shape has it, whichever of its notes is played.)
                var shape = held?.Of[struck[0]] ?? -1;
                for (var k = 1; k < struck.Length && shape >= 0; k++) if (held!.Of[struck[k]] != shape) shape = -1;
                e.Holds.Add(new Hold(shape >= 0 && held!.Shapes[shape].Position > 0 ? held.Shapes[shape].Position : PositionOf(struck, chart), struck, chart, 0));
                return;
            }
            // What the hand keeps down of a held shape under these notes: with the shape's own fingers.
            bool Pinned(int note) => note < e.First && held != null && held.Of[note] >= 0 && _own[note] >= 1;
            sbyte[] Pins(int[] set) => [.. set.Select(i => Pinned(i) ? _own[i] : (sbyte)0)];

            var found = new List<Hold>();
            // A chord: the fingers a chord book gives the shape are the ones hands know.
            var book = struck.Length >= ChordNotes ? ByTheBook(struck, e) : null;
            if (struck.Length > Fingers)
            {
                // (More notes than there are other ways worth trying.)
                if (book != null) e.Holds.Add(new Hold(PositionOf(struck, book), struck, book, Pull(PositionOf(struck, book))));
            }
            else
            {
                // With what still rings held under them, with one of those let go (its finger may be the one that is
                // needed), and by themselves. (A held shape isn't let go for a note the free fingers reach.)
                if (e.Ring.Length > 0 && struck.Length + e.Ring.Length <= Fingers)
                {
                    int[] all = [.. e.Ring, .. struck];
                    var from = found.Count;
                    Enumerate(all, Pins(all), e, found);
                    // (Not with a hammered or pulled-off note among them: that one is added to a shape, it doesn't make one.)
                    if (all.Length >= ChordNotes && !all.Any(i => notes[i].Has(Technique.HammerOn | Technique.PullOff)) && ByTheBook(all, null) is { } together)
                    {
                        for (var h = from; h < found.Count; h++)
                            if (found[h].Fingers.AsSpan().SequenceEqual(together)) found[h] = found[h] with { Cost = found[h].Cost - BookOverHeld };
                    }
                }
                if (e.Ring.Length >= 2 && struck.Length + e.Ring.Length - 1 <= Fingers)
                {
                    foreach (var dropped in e.Ring)
                        if (!Pinned(dropped) && (int[])[.. e.Ring.Where(r => r != dropped), .. struck] is var rest) Enumerate(rest, Pins(rest), e, found);
                }

                if (!(found.Count > 0 && e.Ring.Any(Pinned)))
                {
                    var from = found.Count;
                    if (struck.Length == 1) InTheFrame(struck, e, found); else Enumerate(struck, null, e, found);
                    if (book != null)
                    {
                        var known = false;
                        for (var h = from; h < found.Count; h++)
                            if (found[h].Fingers.AsSpan().SequenceEqual(book)) (found[h], known) = (found[h] with { Cost = found[h].Cost - Book }, true);
                        // (The book's way even where this hand wouldn't reach it by the millimetre: it is what is played.)
                        if (!known) found.Add(new Hold(PositionOf(struck, book), struck, book, Stretch - Book));
                    }
                }
                // Where the chart fingers only some of the notes, those fingers are still what it wants.
                foreach (var hold in found)
                {
                    var against = 0;
                    for (var k = 0; k < hold.Notes.Length; k++)
                        if (hold.Notes[k] >= e.First && _own[hold.Notes[k]] >= 1 && _own[hold.Notes[k]] != hold.Fingers[k]) against++;
                    e.Holds.Add(hold with { Cost = hold.Cost + against * AgainstChart + Pull(hold.Position) });
                }
                e.Holds.Sort((a, b) => a.Cost.CompareTo(b.Cost));
                if (e.Holds.Count > Keep) e.Holds.RemoveRange(Keep, e.Holds.Count - Keep);
            }
            if (e.Holds.Count == 0)
            {
                // Wider than a hand: lowest note the index, highest the pinky, the rest in between.
                int low = struck.Min(i => notes[i].Fret), high = struck.Max(i => notes[i].Fret);
                sbyte[] hold = [.. struck.Select(i => (sbyte)Math.Clamp(1 + (notes[i].Fret - low) * 3 / Math.Max(1, high - low), 1, 4))];
                e.Holds.Add(new Hold(low, struck, hold, WiderThanAHand));
            }
        }

        /// <summary>The chord book's fingers for the notes of <paramref name="set"/> (with the open strings of
        /// <paramref name="with"/>), or null when it has none for all of them.</summary>
        private sbyte[]? ByTheBook(int[] set, Event? with)
        {
            var frets = new int[Math.Max(strings, 1)];
            Array.Fill(frets, -1);
            if (with != null)
            {
                for (var k = 0; k < with.Count; k++)
                {
                    ref readonly var note = ref notes[with.First + k];
                    if ((uint)note.String < (uint)frets.Length) frets[note.String] = Tapped(note) ? -1 : note.Fret;
                }
            }

            foreach (var i in set) if ((uint)notes[i].String < (uint)frets.Length) frets[notes[i].String] = notes[i].Fret;
            var perString = new int[frets.Length];
            if (!ChordFingerings.Assign(frets, perString)) return null;
            var fingers = new sbyte[set.Length];
            for (var k = 0; k < set.Length; k++)
            {
                if ((uint)notes[set[k]].String >= (uint)perString.Length || perString[notes[set[k]].String] < 1) return null;
                fingers[k] = (sbyte)perString[notes[set[k]].String];
            }
            return fingers;
        }

        /// <summary>
        /// A single note is played from the hand's frame: with the index at a fret, the note's fret says the finger (a
        /// finger per fret). So the ways to play it are the places for the hand, not the fingers: inside the chart's
        /// position where the note lies in it (a wide one leaves the index room), else wherever one of the four fingers
        /// has it (<see cref="HandReach.FrameFinger"/>: a real hand on a real neck). The named exceptions: a higher
        /// finger tucked in under its fret (a chord's finger coming back to its note); the ring finger on the little
        /// finger's fret (the rock hand's reach: for a bend or a shaken note, the fingers behind it helping, and
        /// wherever it gets there without a stretch); the index reaching back a fret; the little finger a fret past
        /// the frame.
        /// </summary>
        private void InTheFrame(int[] struck, Event e, List<Hold> found)
        {
            ref readonly var note = ref notes[struck[0]];
            var anchor = Anchor(e.Time);
            var last = anchor + Math.Max(0, AnchorWidth(e.Time) - FretHand.Frets);
            var charted = anchor > 0 && note.Fret >= anchor && note.Fret <= last + FretHand.Frets - 1;
            void Add(int position, int finger, float extra)
            {
                if (position < 1 || (charted && (position < anchor || position > last))) return;
                var cost = Asks(struck, [(sbyte)finger], e);
                if (!float.IsInfinity(cost)) found.Add(new Hold(position, struck, [(sbyte)finger], cost + extra));
            }
            for (var position = Math.Max(1, note.Fret - FretHand.Frets + 1); position <= note.Fret; position++)
            {
                var finger = reach.FrameFinger(position, note.Fret);
                if (finger < 1) continue;
                Add(position, finger, 0);
                // (The finger before it reaching up a fret, where it is there already: fingers side by side in one
                // fret, the one on the lower string going to the next string down, not the other across it.)
                if (finger is 3 or 4 && reach.Fits(position, 1, note.Fret, finger - 1)) Add(position, finger - 1, ReachUp);
                // (A higher finger tucked in under its fret, as a chord's shape leaves it.)
                for (var tucked = finger + 1; tucked <= FretHand.Frets; tucked++) Add(position, tucked, Tucked * (tucked - finger));
            }
            // (The ring finger where the little finger would be: free while it reaches without a stretch, as it does
            // high on the neck.)
            if (note.Fret > 3 && reach.FrameFinger(note.Fret - 3, note.Fret) == 4)
                Add(note.Fret - 3, 3, note.MaxBend > 0 || note.Has(Technique.Vibrato) ? 0 : style.RingReach + RingPast * (float)Math.Min(1, reach.Strain(note.Fret - 3, 1, note.Fret, 3)));
            Add(note.Fret + 1, 1, IndexBack);
            // (The little finger past the frame, as far as this hand reaches on this neck: a fret low on the neck,
            // two where the frets are short.)
            for (var position = note.Fret - FretHand.Frets; position >= 1 && reach.Fits(position, 1, note.Fret, 4); position--)
                Add(position, 4, LittlePast * (note.Fret - FretHand.Frets + 1 - position));
        }

        /// <summary>
        /// Every assignment of fingers to <paramref name="set"/> a hand can make, with where the hand is for it and
        /// what it costs, into <paramref name="found"/>. <paramref name="pins"/>: per note the finger that has it
        /// already (0: any).
        /// </summary>
        private void Enumerate(int[] set, sbyte[]? pins, Event e, List<Hold> found)
        {
            var assigned = new sbyte[set.Length];
            void Next(int k)
            {
                if (k == set.Length)
                {
                    var cost = Asks(set, assigned, e);
                    if (float.IsInfinity(cost)) return;
                    sbyte[] copy = [.. assigned];
                    var lowest = 0;
                    for (var m = 1; m < set.Length; m++)
                        if (FretHand.Places(notes[set[m]].Fret, assigned[m], notes[set[lowest]].Fret, assigned[lowest])) lowest = m;
                    int fret = notes[set[lowest]].Fret, finger = assigned[lowest];
                    if (finger == 1)
                    {
                        found.Add(new Hold(fret, set, copy, cost));
                        // The index reaching back a fret, the hand where the other fingers are.
                        if (set.Length > 1) found.Add(new Hold(fret + 1, set, copy, cost + IndexBack));
                        return;
                    }
                    // No index finger down: wherever it would be within its reach of the others, down to a finger per
                    // fret below them and up to their lowest fret (tucked in).
                    for (var position = Math.Max(1, fret - finger); position <= fret; position++)
                    {
                        // (Fingers held together sit as their shape has them, two on one fret and all: only how far
                        // the idle index is from them counts.)
                        var idle = position == fret ? TuckedShape : 0f;
                        var fits = true;
                        for (var m = 0; m < set.Length && fits; m++)
                        {
                            fits = reach.Fits(position, 1, notes[set[m]].Fret, assigned[m]);
                            idle += Lean * Math.Abs(FretHand.Position(notes[set[m]].Fret, assigned[m]) - position);
                        }
                        if (fits) found.Add(new Hold(position, set, copy, cost + idle));
                    }
                    return;
                }
                ref readonly var note = ref notes[set[k]];
                for (sbyte finger = 1; finger <= 4; finger++)
                {
                    if (pins != null && pins[k] > 0 && pins[k] != finger) continue;
                    var ok = true;
                    for (var m = 0; m < k && ok; m++) ok = reach.Fits(notes[set[m]].Fret, assigned[m], note.Fret, finger);
                    if (!ok) continue;
                    assigned[k] = finger;
                    Next(k + 1);
                }
            }
            Next(0);
        }

        /// <summary>What holding <paramref name="set"/> with <paramref name="fingers"/> asks of the hand, whatever
        /// came before (infinite: a hand can't).</summary>
        private float Asks(int[] set, sbyte[] fingers, Event e)
        {
            var cost = 0f;
            for (var k = 0; k < set.Length; k++)
            {
                ref readonly var note = ref notes[set[k]];
                var finger = fingers[k];
                // (Two strings bent together are pushed by two fingers side by side, the strongest two that are free:
                // their own price, not a lone bend's.)
                var together = false;
                for (var m = 0; m < set.Length; m++) together |= m != k && note.BentWith(notes[set[m]]);
                cost += style.Use[finger] + (together ? BendTogether[finger] : 0) + BendCost(note, finger, together);
                if (note.Has(Technique.Harmonic)) cost += HarmonicFinger(finger);
                var lying = false;
                for (var m = 0; m < k; m++)
                {
                    ref readonly var other = ref notes[set[m]];
                    var g = fingers[m];
                    if (g == finger)
                    {
                        // One finger on two notes lies across one fret. It stops every string between them there:
                        // none may sound lower (an open string, another finger's note behind it).
                        int from = Math.Min(other.String, note.String), until = Math.Max(other.String, note.String);
                        for (var on = from + 1; on < until; on++) if ((uint)on < (uint)e.Open.Length && e.Open[on]) return float.PositiveInfinity;
                        for (var q = 0; q < set.Length; q++)
                        {
                            if (notes[set[q]].String <= from || notes[set[q]].String >= until) continue;
                            if (FretHand.Stops(note.Fret, notes[set[q]].Fret)) return float.PositiveInfinity;
                            if (fingers[q] != finger) cost += BarreOverNote;
                        }
                        // (The index lies flat by nature; another finger does it when it has to.)
                        cost += (lying ? 0 : style.Barre[finger]) + BarreString * Math.Max(0, until - from - 1)
                            // (To keep a note ringing under the next one, only the index lies down gladly.)
                            + (finger != 1 && (set[m] < e.First) != (set[k] < e.First) ? LaidLater : 0)
                            // (A finger that bends one string doesn't hold another still.)
                            + ((other.MaxBend > 0) != (note.MaxBend > 0) ? BendBarre : 0);
                        // (Nor does one finger bend two strings: each has a finger of its own under it.)
                        if (other.MaxBend > 0 && note.MaxBend > 0) return float.PositiveInfinity;
                        lying = true;
                        continue;
                    }
                    var strain = (float)reach.Strain(other.Fret, g, note.Fret, finger);
                    cost += Stretch * strain * (Math.Min(finger, g) >= 2 ? WeakPair : 1) + Crowd * (float)reach.Crowding(other.Fret, g, note.Fret, finger);
                    if (other.Fret == note.Fret && Math.Sign(note.String - other.String) != Math.Sign(finger - g)) cost += OneFretOrder;
                }
            }
            return cost;
        }

        /// <summary>
        /// What a bend or a vibrato costs on a finger, by the force its string pushes back with
        /// (docs/string-forces.md). The school's habit (the ring finger bends) counts by how heavy the push is: a
        /// vibrato or a quarter tone goes on any finger, a whole step on the top string wants the bending finger.
        /// And the effort: the force against what the finger has for it with the fingers below it behind it and the
        /// thumb hooked as far as the school hooks it (of two strings bent together each finger has its own string
        /// and nobody behind it).
        /// </summary>
        private float BendCost(in GuitarNote note, int finger, bool together)
        {
            var force = HandLoad.Peak(forces, note);
            if (force <= 0) return 0;
            var habit = together ? 0 : style.Bend[finger] * (float)Math.Min(force / OrdinaryBend, HeavyBend);
            var hooked = style.ThumbOver ? _strength.Hook(force * (together ? 2 : 1)) : 0;
            return habit + Effort * (float)HandStrength.Cost(_strength.BendEffort(force, finger, together ? 0 : finger - 1, hooked));
        }

        /// <summary>What a harmonic costs on a finger: the index touches it best, then the ring finger. [EST]</summary>
        private static float HarmonicFinger(int finger) => finger switch { 1 => 0f, 3 => 0.2f, 2 => 0.4f, _ => 0.8f };

        /// <summary>The chart's fingers for an event's fretted notes, or null when one has none or no hand holds them like that.</summary>
        private sbyte[]? ChartFingers(int[] struck)
        {
            var hold = new sbyte[struck.Length];
            for (var k = 0; k < hold.Length; k++)
            {
                if (_own[struck[k]] is < 0 or > 4) return null;
                hold[k] = _own[struck[k]];
            }
            for (var a = 0; a < hold.Length; a++)
            {
                for (var b = a + 1; b < hold.Length; b++)
                    if (hold[a] >= 1 && hold[b] >= 1 && !reach.Fits(notes[struck[a]].Fret, hold[a], notes[struck[b]].Fret, hold[b], ChartSlack)) return null;
            }

            return hold;
        }

        /// <summary>Where the index finger is for a hold, counted a finger per fret from its lowest fretted note.</summary>
        private int PositionOf(int[] struck, sbyte[] hold)
        {
            var position = int.MaxValue;
            var lowest = -1;
            for (var k = 0; k < hold.Length; k++)
                if (hold[k] >= 1 && (lowest < 0 || FretHand.Places(notes[struck[k]].Fret, hold[k], notes[struck[lowest]].Fret, hold[lowest]))) lowest = k;
            if (lowest >= 0) position = FretHand.Position(notes[struck[lowest]].Fret, hold[lowest]);
            if (position == int.MaxValue)
            {
                for (var k = 0; k < hold.Length; k++)
                    if (hold[k] == 0) position = Math.Min(position, notes[struck[k]].Fret);
            }

            return Math.Max(1, position == int.MaxValue ? 1 : position);
        }

        private int AnchorWidth(double time)
        {
            if (hands.Length == 0) return 0;
            var i = GuitarChart.LowerBound(hands, time + 1e-6, static h => h.Time) - 1;
            return hands[Math.Max(0, i)].Width;
        }

        private int Anchor(double time)
        {
            if (hands.Length == 0) return 0;
            var i = GuitarChart.LowerBound(hands, time + 1e-6, static h => h.Time) - 1;
            return hands[Math.Max(0, i)].Fret;
        }
    }
}
