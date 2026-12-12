using RiffRind.Songs.Guitar;

namespace RiffRind.Charts.Guitar.Hands;

/// <summary>The third pass: the cheapest path through the events' holds, and what a move from one to the next costs.</summary>
public static partial class FingeringPlanner
{
    private sealed partial class Planning
    {
        /// <summary>
        /// The cheapest path: per event the index of its hold. Each hold remembers, along the cheapest way to it,
        /// where every finger last was (so a move is judged against more than the note before).
        /// <paramref name="figures"/>: how figures that come again are fingered (<see cref="Figures"/>), to lean on.
        /// </summary>
        public int[] Path(Figured? figures)
        {
            var scratch = new Finger[Fingers + 1];
            for (var n = 0; n < _events.Count; n++)
            {
                var e = _events[n];
                var count = e.Holds.Count;
                e.Best = new float[count];
                e.From = new int[count];
                e.Memory = new Finger[count * (Fingers + 1)];
                var previous = n > 0 ? _events[n - 1] : null;
                for (var h = 0; h < count; h++)
                {
                    var hold = e.Holds[h];
                    var own = hold.Cost + (figures?.Unlikeness(n, hold, e) ?? 0);
                    e.From[h] = -1;
                    var best = float.MaxValue;
                    if (previous != null)
                    {
                        for (var g = 0; g < previous.Holds.Count; g++)
                        {
                            var move = Move(previous, previous.Holds[g], previous.Memory.AsSpan(g * (Fingers + 1), Fingers + 1), e, hold);
                            var cost = previous.Best[g] + move;
                            if (cost < best) (best, e.From[h]) = (cost, g);
                        }
                    }

                    e.Best[h] = own + (previous != null ? best : 0);
                    // Where that leaves the fingers.
                    var memory = e.Memory.AsSpan(h * (Fingers + 1), Fingers + 1);
                    if (e.From[h] >= 0) previous!.Memory.AsSpan(e.From[h] * (Fingers + 1), Fingers + 1).CopyTo(memory);
                    for (var k = 0; k < hold.Notes.Length; k++)
                    {
                        var i = hold.Notes[k];
                        if (i < e.First || hold.Fingers[k] < 1) continue;
                        ref readonly var note = ref notes[i];
                        var slides = note.SlideTarget > 0;
                        ref var finger = ref memory[hold.Fingers[k]];
                        // (Lying across strings: from its lowest to its highest.)
                        var lies = finger.Fret > 0 && finger.Struck == e.Time && finger.Note >= e.First;
                        finger = new Finger
                        {
                            Note = i,
                            Struck = e.Time,
                            String = (sbyte)(lies ? Math.Min(finger.String, note.String) : note.String),
                            To = (sbyte)(lies ? Math.Max(finger.To, note.String) : note.String),
                            Fret = (sbyte)(slides ? note.SlideTarget : note.Fret),
                            Position = hold.Position + (slides ? e.Slide : 0),
                        };
                    }
                }
            }
            var path = new int[_events.Count];
            if (_events.Count == 0) return path;
            Trace?.Invoke(this, figures);
            var last = _events[^1];
            var at = 0;
            for (var h = 1; h < last.Holds.Count; h++) if (last.Best[h] < last.Best[at]) at = h;
            for (var n = _events.Count - 1; n >= 0; n--)
            {
                path[n] = at;
                at = _events[n].From[at];
            }
            return path;
        }

        /// <summary>For the tools: called after each search, to print what it weighed (<see cref="Explain"/>).</summary>
        public static Action<Planning, Figured?>? Trace;

        /// <summary>The holds of the events from <paramref name="start"/> to <paramref name="end"/> (seconds), cheapest
        /// path first, each with its own cost, the cheapest way to it and the move from the hold it came from.</summary>
        /// <paramref name="ways"/>: under each hold, the cheapest holds before it and the move from each.
        public IEnumerable<string> Explain(double start, double end, bool ways)
        {
            for (var n = 0; n < _events.Count; n++)
            {
                var e = _events[n];
                if (e.Time < start || e.Time > end) continue;
                yield return $"{e.Time:0.000}  {string.Join(" ", e.Struck.Select(i => $"s{notes[i].String}f{notes[i].Fret}"))}{(e.Ring.Length > 0 ? "  over " + string.Join(" ", e.Ring.Select(i => $"s{notes[i].String}f{notes[i].Fret}")) : "")}{(e.Free ? "  free" : "")}{(e.Fixed ? "  chart" : "")}";
                foreach (var h in Enumerable.Range(0, e.Holds.Count).OrderBy(h => e.Best[h]).Take(6))
                {
                    var hold = e.Holds[h];
                    var move = n > 0 && e.From[h] >= 0 ? Move(_events[n - 1], _events[n - 1].Holds[e.From[h]], _events[n - 1].Memory.AsSpan(e.From[h] * (Fingers + 1), Fingers + 1), e, hold) : 0;
                    yield return $"    at {hold.Position,2}  {string.Join(" ", hold.Notes.Select((i, k) => $"s{notes[i].String}f{notes[i].Fret}:{hold.Fingers[k]}")),-28} own {hold.Cost,6:0.00}  move {move,6:0.00}  from {(e.From[h] >= 0 ? string.Join("", _events[n - 1].Holds[e.From[h]].Fingers) + "@" + _events[n - 1].Holds[e.From[h]].Position : "-"),-8} sum {e.Best[h]:0.00}";
                    if (n > 0 && ways)
                    {
                        foreach (var g in Enumerable.Range(0, _events[n - 1].Holds.Count).OrderBy(g => _events[n - 1].Best[g]).Take(5))
                            yield return $"          via {string.Join("", _events[n - 1].Holds[g].Fingers)}@{_events[n - 1].Holds[g].Position}: {_events[n - 1].Best[g]:0.00} + {Move(_events[n - 1], _events[n - 1].Holds[g], _events[n - 1].Memory.AsSpan(g * (Fingers + 1), Fingers + 1), e, hold):0.00}";
                    }
                }
            }
        }

        /// <summary>The hand moves along its strings with the fingers it has on them (a guide finger, a shape sliding).</summary>
        private bool Guided(Hold a, Event to, Hold b)
        {
            var guided = false;
            for (var k = 0; k < b.Notes.Length; k++)
            {
                if (b.Notes[k] < to.First) return false; // something is held: no slide
                for (var j = 0; j < a.Notes.Length; j++)
                {
                    if (notes[a.Notes[j]].String != notes[b.Notes[k]].String) continue;
                    if (a.Fingers[j] != b.Fingers[k]) return false;
                    // (The hand goes with the finger: as far along the neck as it does. A finger that lands somewhere
                    // else in the hand than it left from has been put down anew.)
                    var slid = notes[a.Notes[j]].SlideTarget > 0 ? notes[a.Notes[j]].SlideTarget : notes[a.Notes[j]].Fret;
                    if (notes[b.Notes[k]].Fret - slid != b.Position - Math.Max(1, a.Position + (notes[a.Notes[j]].SlideTarget > 0 ? slid - notes[a.Notes[j]].Fret : 0))) return false;
                    guided = true;
                }
            }
            return guided;
        }

        /// <summary>The same shape a few frets along (two strings or more, each by the same frets), under other fingers.</summary>
        private bool Moved(Hold a, Event to, Hold b)
        {
            if (b.Notes.Length < 2 || b.Notes.Length != a.Notes.Length || b.Notes[0] < to.First) return false;
            var by = notes[b.Notes[0]].Fret - notes[a.Notes[0]].Fret;
            var other = false;
            for (var k = 0; k < b.Notes.Length; k++)
            {
                if (notes[b.Notes[k]].String != notes[a.Notes[k]].String || notes[b.Notes[k]].Fret - notes[a.Notes[k]].Fret != by) return false;
                other |= a.Fingers[k] != b.Fingers[k];
            }
            return by != 0 && other;
        }

        /// <summary>What it costs to go from hold <paramref name="a"/> of one event, the fingers last at
        /// <paramref name="fingers"/>, to hold <paramref name="b"/> of the next.</summary>
        private float Move(Event from, Hold a, ReadOnlySpan<Finger> fingers, Event to, Hold b)
        {
            var dt = Math.Max(Instant, to.Time - from.Time);
            // A slide has carried the hand along.
            var arrived = Math.Max(1, a.Position + from.Slide);
            var shift = b.Position - arrived;
            var chord = to.Struck.Length >= ChordNotes;
            var cost = 0f;
            // (A chord a fret further along is formed by the fingers: the hand hardly moves for it.)
            var formed = Math.Abs(shift) == 1 && chord;
            if (shift != 0)
            {
                // Lifting the hand at all is most of it (one shift of three frets, not three of one); a move shorter
                // than a hand's width is the hand leaning over.
                var mm = (float)Math.Abs(reach.Wire(b.Position) - reach.Wire(arrived));
                var hurry = (float)Math.Clamp(ShiftTime / dt, RestedShift, HurriedShift);
                cost = (ShiftBase * Math.Min(1, mm / ShiftFull) + ShiftMm * mm) * hurry * (to.Free ? FreeShift : 1);
                if (Guided(a, to, b)) cost *= GuidedShift;
                else if (formed) cost *= NearChord;
            }
            // Letting go of what still rings costs, unless the hand moves on (then nothing can be held).
            else
            {
                foreach (var ringing in to.Ring)
                    if (b.FingerOf(ringing) < 0) cost += LetGo;
            }
            // A shape that moves along the neck keeps its fingers.
            if (Moved(a, to, b)) cost += Reshaped;
            // How many of the notes are the ones the hand was on already (same string, same fret): the more of the shape
            // stays, the less a finger changes its note.
            var common = 0;
            for (var k = 0; k < b.Notes.Length; k++)
            {
                for (var j = 0; j < a.Notes.Length; j++)
                    if (notes[a.Notes[j]].String == notes[b.Notes[k]].String && notes[a.Notes[j]].Fret == notes[b.Notes[k]].Fret && notes[a.Notes[j]].SlideTarget <= 0) { common++; break; }
            }

            var step = new Step(shift, chord, formed, dt, common);
            for (var k = 0; k < b.Notes.Length; k++)
            {
                var i = b.Notes[k];
                var finger = b.Fingers[k];
                if (i < to.First)
                {
                    // Still held from before: by the finger that has it; what was let go doesn't come back.
                    // (A note of a held shape is down all along, under the shape's finger.)
                    if (held != null && held.Of[i] >= 0 && _own[i] == finger) continue;
                    var had = a.FingerOf(i);
                    if (had != finger && !(had < 0 && from.Fixed)) cost += Impossible;
                    continue;
                }
                if (finger < 1) continue;
                ref readonly var note = ref notes[i];
                var legato = note.Has(Technique.HammerOn | Technique.PullOff);

                var lead = _before[i];
                var (led, joined) = Led(ref cost, fingers, to, b, k, step);
                Travelled(ref cost, from, fingers, to, b, k, joined);
                Beside(ref cost, from, fingers, to, b, k, step, lead, led, legato);
            }
            return cost;
        }

        /// <summary>What a move from one event to the next is, for every note of it: how far the hand shifts, whether
        /// it lands on a chord (one a fret along is <paramref name="Formed"/> by the fingers), the time it has, and how
        /// many notes stay where they were.</summary>
        private readonly record struct Step(int Shift, bool Chord, bool Formed, double Dt, int Common);

        /// <summary>
        /// What the note before on the string asks of note <paramref name="k"/>'s finger: a slide or a tie keeps its
        /// finger, a hammer-on has a lower finger behind it, a pull-off goes to one. Returns the finger that had that
        /// note (-1: none) and whether the two are joined (one finger's).
        /// </summary>
        private (int Led, bool Joined) Led(ref float cost, ReadOnlySpan<Finger> fingers, Event to, Hold b, int k, in Step step)
        {
            var i = b.Notes[k];
            var finger = b.Fingers[k];
            ref readonly var note = ref notes[i];
            var (shift, chord, formed, dt, common) = step;
            var legato = note.Has(Technique.HammerOn | Technique.PullOff);
            var lead = _before[i];
            // What the note before on the string asks: a slide or a tie keeps its finger, a hammer-on has a lower
            // finger behind it, a pull-off goes to one.
            var led = -1;
            if (lead >= 0)
            {
                for (var g = 1; g <= Fingers && led < 0; g++)
                {
                    if (fingers[g].Fret > 0 && (fingers[g].Note == lead || (Math.Abs(fingers[g].Struck - notes[lead].Time) <= Chart.Together
                        && notes[lead].String >= fingers[g].String && notes[lead].String <= fingers[g].To && notes[fingers[g].Note].Fret == notes[lead].Fret)))
                    {
                        led = g;
                    }
                }
            }

            var joined = false;
            if (led >= 1)
            {
                ref readonly var previous = ref notes[lead];
                joined = previous.Has(Technique.LinkNext) || (previous.SlideTarget == note.Fret && previous.SlideTarget > 0);
                // (A chord struck where a slide ends is a shape of its own: the hand forms it anew.)
                if (joined && finger != led) cost += chord && !previous.Has(Technique.LinkNext) ? Guide : BrokenSlide;
                // A hammered note is a finger coming down: not one that holds another string already.
                if (note.Has(Technique.HammerOn))
                {
                    for (var m = 0; m < b.Notes.Length; m++)
                        if (b.Notes[m] < to.First && b.Fingers[m] == finger) cost += BrokenLegato;
                }

                if (!joined && legato && to.Time - previous.Time < 2 * InPassage)
                {
                    if (shift != 0) cost += BrokenLegato;
                    var up = note.Fret - previous.Fret;
                    if (up != 0 && Math.Sign(finger - led) != Math.Sign(up)) cost += BrokenLegato;
                }
            }

            return (led, joined);
        }

        /// <summary>Note <paramref name="k"/>'s finger itself: how far and how fast it comes from its last note, and
        /// what it can't do on the way (hop in a hurry, slip along a string, change fret while the hand stays, leave a bend).</summary>
        private void Travelled(ref float cost, Event from, ReadOnlySpan<Finger> fingers, Event to, Hold b, int k, bool joined)
        {
            var i = b.Notes[k];
            var finger = b.Fingers[k];
            ref readonly var note = ref notes[i];
            // The finger itself: how far and how fast it comes from its last note.
            // (Once for a finger that lies across strings: from the strings it lay on to the nearest of its new ones.)
            ref readonly var was = ref fingers[finger];
            var first = true;
            for (var m = 0; m < k && first; m++) first = b.Fingers[m] != finger || b.Notes[m] < to.First;
            if (first && was.Fret > 0 && was.Note != i && to.Time - was.Struck is var since && since < InPassage && b.FingerOf(was.Note) != finger && !joined)
            {
                int low = note.String, high = note.String;
                for (var m = k + 1; m < b.Notes.Length; m++)
                    if (b.Fingers[m] == finger) (low, high) = (Math.Min(low, notes[b.Notes[m]].String), Math.Max(high, notes[b.Notes[m]].String));
                var along = reach.Wire(note.Fret) - reach.Wire(b.Position) - (reach.Wire(was.Fret) - reach.Wire(Math.Max(1, was.Position)));
                var across = Math.Max(0, Math.Max(low - was.To, was.String - high)) * StringGap;
                cost += Travel * (float)Math.Min(1, Math.Sqrt(along * along + across * across) / (FingerSpeed * Math.Max(Instant, since)));
                var beside = was.Fret == note.Fret && across > 0 && across <= StringGap;
                // One finger hopping to another string in a hurry (in a line of single notes; a chord change moves
                // every finger anyway). A roll onto the neighbouring string at the same fret is easier.
                // (Consecutive notes, as the rule has it: with another finger's note between them the finger has had
                // its time to go over.)
                if (across > 0 && since < Hurry && to.Count == 1 && was.Struck >= from.Time - Chart.Together) cost += beside ? Hop * style.Roll : Hop;
                // One finger for two frets of a string in a row, in a line with nothing between them: it has to slip
                // along (heard as a slide, which the chart would say).
                if (across == 0 && was.Fret != note.Fret && since < 2 * Hurry && was.Struck >= from.Time - Chart.Together && to.Count == 1 && !to.Free) cost += Slip;
                // The fingers keep their frets while the hand stays.
                if (was.Fret != note.Fret && was.Position == b.Position && to.Count == 1) cost += TwoFrets * (was.Struck >= from.Time - Chart.Together ? 1 : Earlier);
                // The finger that has bent a string doesn't go over to the next one at the same fret.
                // (Straight from the bend: once another finger has played, the string is back and so is the finger.)
                if (beside && notes[was.Note].MaxBend > 0 && note.MaxBend <= 0 && was.Struck >= from.Time - Chart.Together) cost += BendHop;
            }

        }

        /// <summary>Note <paramref name="k"/>'s finger beside the others: in fret order with where they just were, a
        /// fret being one finger's while the hand stays, a string keeping its finger.</summary>
        private void Beside(ref float cost, Event from, ReadOnlySpan<Finger> fingers, Event to, Hold b, int k, in Step step, int lead, int led, bool legato)
        {
            var i = b.Notes[k];
            var finger = b.Fingers[k];
            ref readonly var note = ref notes[i];
            var (shift, chord, formed, dt, common) = step;
            // The other fingers: in fret order with where they just were, a string keeping its finger.
            for (var g = 1; g <= Fingers; g++)
            {
                ref readonly var other = ref fingers[g];
                if (g == finger || other.Fret == 0 || to.Time - other.Struck >= InPassage) continue;
                if (b.FingerOf(other.Note) >= 0) continue; // still held: the shape itself says how they sit
                var recent = other.Struck >= from.Time - Chart.Together;
                var weight = recent ? 1f : Earlier;
                var apart = note.Fret - other.Fret;
                if (!chord && Math.Abs(b.Position - other.Position) <= 1)
                {
                    if (Math.Sign(finger - g) * Math.Sign(apart) < 0) cost += Crossed * weight;
                    // (And within reach of each other, as if held together: the hand doesn't open and close note by note.)
                    else cost += InTurn * weight * Stretch * (float)Math.Min(MostStrain, reach.Strain(other.Fret, g, note.Fret, finger)) * (Math.Min(finger, g) >= 3 && recent ? RingLittle : Math.Min(finger, g) >= 2 ? WeakPair : 1);
                    if (apart == 0 && Math.Sign(note.String - other.String) * Math.Sign(finger - g) < 0) cost += Order * weight;
                    // (Nor does a finger go over another one beside it in the fret, to the string on its far side.)
                    ref readonly var own = ref fingers[finger];
                    if (apart == 0 && own.Fret == note.Fret && to.Time - own.Struck < InPassage
                        && Math.Sign(note.String - other.String) * Math.Sign(own.String - other.String) < 0)
                    {
                        cost += Crossed * weight;
                    }
                    // (The hand's frame: while it stays, a fret is one finger's, on whichever string.)
                    // (Not while its note still sounds, which the finger has to stay on; nor after a bend, which
                    // leaves its finger pushed aside.)
                    // (On its own string the note is the finger's own: it comes back to it, as when it is struck again.)
                    var sameString = note.String == notes[other.Note].String;
                    if (apart == 0 && b.Position == other.Position && (!sameString || g != led)
                        && notes[other.Note].Time + notes[other.Note].Sustain <= to.Time && !notes[other.Note].Has(Technique.LetRing)
                        && (sameString || (notes[other.Note].MaxBend <= 0 && note.MaxBend <= 0)))
                    {
                        cost += (sameString ? Restruck : SameFret) * weight;
                    }
                }
                if (g != led) continue;
                // A string keeps its finger when the hand moves along it in a quick change; the same note struck
                // again is under the same finger; a shape left ringing moves along the neck as it is.
                // (Not where the chart itself moves the hand between the two: it says the note is taken anew, as the
                // little finger's note is by the ring finger that then bends it.)
                var regripped = shift != 0 && Anchor(from.Time) is var before && Anchor(to.Time) is var now && before > 0 && now > 0 && now != before;
                if (regripped) continue;
                if (shift != 0 && !formed && dt < GuideTime && !legato) cost += Guide;
                if (apart == 0 && notes[lead].SlideTarget <= 0) cost += Restruck * common;
            }
        }
    }
}
