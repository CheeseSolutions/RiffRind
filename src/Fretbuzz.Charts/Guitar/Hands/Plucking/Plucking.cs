using Fretbuzz.Music;
using Fretbuzz.Music.Guitar;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Guitar;

namespace Fretbuzz.Charts.Guitar.Hands;

/// <summary>How the picking hand plays a stretch of a part.</summary>
public enum PluckMode : byte
{
    /// <summary>With a pick.</summary>
    Pick,
    /// <summary>With the fingers, no pick in the hand.</summary>
    Fingers,
    /// <summary>With a pick, and the middle and ring finger for strings the pick can't reach at the same time.</summary>
    Hybrid,
}

/// <summary>What sounds a string.</summary>
public enum PluckWith : byte { None, Pick, Thumb, Index, Middle, Ring, Little, Slap, Pop }

/// <summary>How the picking hand plays a part, where the chart doesn't mark plucking fingers: with a pick unless
/// the fingers are chosen.</summary>
public enum PluckChoice : byte { Pick, Fingers }

/// <summary>
/// One attack of the picking hand: the strings from <see cref="LowString"/> to <see cref="HighString"/> sounded at
/// <see cref="Time"/> by <see cref="With"/>, going down (toward the highest string) or up, taking <see cref="Spread"/>
/// from its first string to its last. <see cref="End"/>: until when a tremolo goes on (else <see cref="Time"/>).
/// <see cref="Force"/>: how hard, against an ordinary stroke (an accent, a slap or a pop more; a strum coming back
/// up, a ghost note or a tremolo's strokes less). <see cref="Push"/>: what its strings push back with in all just
/// before they are let go, newtons (their tension, where they are fretted and the force: docs/string-forces.md).
/// <see cref="Pinch"/>: the thumb's side touches the string right after the pick (a pinch harmonic).
/// </summary>
public readonly record struct Attack(double Time, PluckWith With, bool Up, int LowString, int HighString, bool PalmMute, bool Tremolo, double End, bool FromChart, double Spread = 0, float Force = 1, bool Pinch = false, float Push = 0);

/// <summary>The picking hand plays by <see cref="Mode"/> from <see cref="From"/> on.</summary>
public readonly record struct ModeSpan(double From, PluckMode Mode);

/// <summary>
/// How the picking hand plays a chart (docs/fingering.md, section 4; ADR 0021), built once per track
/// (<see cref="At"/> allocates nothing). One model for a pick and for fingers: an <see cref="Attack"/> says which
/// strings sound, with what, which way. In passes:
/// <list type="number">
/// <item><b>Struck</b>: which notes are attacked at all (not hammer-ons, pull-offs, taps, what a tie runs into).</item>
/// <item><b>Mode</b>: pick, fingers or both, per stretch of playing: the chart's marks, else what was chosen for
/// the part.</item>
/// <item><b>Strokes</b> (a pick): the chart's own; else down with time, the hand's pendulum kept through rests and
/// slurred notes in a run, sweeps in the direction of travel.</item>
/// <item><b>Fingers</b>: a finger per string, as a cheapest path like the fretting hand's (home strings, no finger
/// twice in a row, no crossing).</item>
/// <item><b>Bar</b>: how the hand works the tremolo bar, per stretch of its uses: reached for between strokes, or
/// held by some fingers while the others play (<see cref="BarVisits"/>).</item>
/// </list>
/// </summary>
public sealed partial class Plucking
{
    /// <summary>Every attack, in time order (struck together: from the lowest string).</summary>
    public Attack[] Attacks { get; }
    /// <summary>How the hand plays over time (at least one entry).</summary>
    public ModeSpan[] Modes { get; }
    /// <summary>Per chart note: its attack in <see cref="Attacks"/>, -1 when the picking hand doesn't sound it.</summary>
    public int[] AttackOf { get; }
    /// <summary>The way of the fingers the part is planned with.</summary>
    public PluckStyle Style { get; }

    /// <summary>How hard an accented attack is, and a strum coming back up, against an ordinary stroke; a ghost
    /// note, a tremolo's light strokes, a slap and a pop (struck and snapped, not plucked across). [EST]</summary>
    private const float Accented = 1.35f, UpStrum = 0.75f, Ghosted = 0.6f, TremoloStroke = 0.8f, Slapped = 1.5f, Popped = 1.4f;

    /// <summary>Notes struck together, of which <see cref="Strings"/> are attacked (ascending; <see cref="Notes"/> the chart notes on them).</summary>
    private readonly record struct Struck(double Time, int[] Strings, int[] Notes, bool PalmMute, bool Tremolo, double End, Stroke Stroke, bool Pinch, bool Strummed, Technique Any, bool Accent = false);

    public Plucking(GuitarNote[] notes, Chord[] chords, Beat[] beats, int[] nextOnString, int strings = 6, Instrument? instrument = null,
        GuitarKind kind = GuitarKind.Unknown, PluckChoice choice = PluckChoice.Pick, PluckStyle? style = null, StringForces? forces = null,
        GuitarBar? bar = null)
    {
        var bass = instrument == Instrument.Bass;
        // (A bass has its own way whatever the school; else the player's school, else the instrument's.)
        Style = bass ? PluckStyle.Bass : style ?? (kind == GuitarKind.Nylon ? PluckStyle.Classical : PluckStyle.ThumbAndTwo);
        var struck = Gather(notes, chords);
        var modes = ModesOf(struck, notes, choice);
        var fingers = Fingers(struck, modes, notes, strings);

        var attacks = new List<Attack>();
        AttackOf = new int[notes.Length];
        Array.Fill(AttackOf, -1);
        var beat = 0;
        var lastPick = -1;
        for (var n = 0; n < struck.Length; n++)
        {
            var e = struck[n];
            var until = n + 1 < struck.Length ? struck[n + 1].Time - e.Time : double.MaxValue;
            void Add(PluckWith with, bool up, int from, int to, bool chart, double spread = 0)
            {
                for (var k = from; k <= to; k++) AttackOf[e.Notes[k]] = attacks.Count;
                // (An up strum catches the strings lighter than a down strum: section 4, "Strums".)
                var force = (e.Accent ? Accented : 1) * (with == PluckWith.Pick && up && to - from >= 2 ? UpStrum : 1)
                    * (e.Tremolo ? TremoloStroke : 1) * (with == PluckWith.Slap ? Slapped : with == PluckWith.Pop ? Popped : 1);
                // (A ghost note is its own soft attack, whatever the others struck with it.)
                var ghost = true;
                for (var k = from; k <= to; k++) ghost &= notes[e.Notes[k]].Has(Technique.Ghost);
                if (ghost) force *= Ghosted;
                // What the strings push back with in all, just before they are let go (docs/string-forces.md).
                var push = 0.0;
                for (var k = from; k <= to && forces != null; k++)
                    push += force * forces.PluckForce(e.Strings[k], notes[e.Notes[k]].Fret, StringForces.OrdinaryPluck);
                attacks.Add(new Attack(e.Time, with, up, e.Strings[from], e.Strings[to], e.PalmMute, e.Tremolo, e.Tremolo ? e.End : e.Time, chart, spread, force, e.Pinch && with == PluckWith.Pick, (float)push));
            }
            // What is slapped or popped is, whatever else the hand does.
            if ((e.Any & (Technique.Slap | Technique.Pop)) != 0)
            {
                for (var k = 0; k < e.Strings.Length; k++) Add(notes[e.Notes[k]].Has(Technique.Pop) ? PluckWith.Pop : PluckWith.Slap, notes[e.Notes[k]].Has(Technique.Pop), k, k, true);
                continue;
            }
            if (modes[n] == PluckMode.Fingers)
            {
                var given = fingers[n];
                if (given == null)
                {
                    // More strings than fingers: brushed, with the thumb going down or the index coming up.
                    var up = e.Stroke == Stroke.Up;
                    Add(up || float.IsInfinity(Style.Use[0]) ? PluckWith.Index : PluckWith.Thumb, up, 0, e.Strings.Length - 1, e.Stroke != Stroke.Unknown,
                        Strumming.PerString(e.Strings.Length, until) * (e.Strings[^1] - e.Strings[0]));
                    continue;
                }
                // (The thumb plucks down, toward the highest string; a finger up, toward the palm.)
                for (var k = 0; k < e.Strings.Length; k++) Add(given[k], given[k] != PluckWith.Thumb, k, k, notes[e.Notes[k]].Pluck != Pluck.Unknown);
                continue;
            }
            // A pick: the strings it can cross in one stroke (all of them; in hybrid picking the lowest ones that lie
            // side by side, the fingers taking the rest).
            var picked = e.Strings.Length - 1;
            if (modes[n] == PluckMode.Hybrid && Apart(e)) picked = Together(e);
            var stroke = StrokeOf(struck, n, modes, attacks, lastPick, beats, ref beat);
            lastPick = attacks.Count;
            Add(PluckWith.Pick, stroke, 0, picked, e.Stroke != Stroke.Unknown, Strumming.PerString(picked + 1, until) * (e.Strings[picked] - e.Strings[0]));
            for (var k = picked + 1; k < e.Strings.Length; k++)
                Add((k - picked) switch { 1 => PluckWith.Middle, 2 => PluckWith.Ring, _ => PluckWith.Little }, true, k, k, false);
        }
        Attacks = [.. attacks];
        var spans = new List<ModeSpan>();
        for (var n = 0; n < struck.Length; n++)
            if (spans.Count == 0 || spans[^1].Mode != modes[n]) spans.Add(new ModeSpan(struck[n].Time, modes[n]));
        if (spans.Count == 0) spans.Add(new ModeSpan(0, ModeOf(choice)));
        Modes = [.. spans];
        Prepare(strings);
        PlanBar(bar ?? GuitarBar.None);
    }

    /// <summary>The events the picking hand has a part in: per moment the strings it attacks.</summary>
    private static Struck[] Gather(GuitarNote[] notes, Chord[] chords)
    {
        var joined = Array.ConvertAll(GuitarPart.TiedFrom(notes), from => from >= 0); // a tie or a linked slide runs into the note
        var events = new List<Struck>();
        var on = new List<int>();
        for (var i = 0; i < notes.Length;)
        {
            var j = GuitarChart.StruckWith(notes, i);
            on.Clear();
            bool mute = false, tremolo = false, pinch = false, strummed = false, accent = false;
            var stroke = Stroke.Unknown;
            var any = Technique.None;
            var end = notes[i].Time;
            for (var k = i; k < j; k++)
            {
                ref readonly var note = ref notes[k];
                if (joined[k] || note.Has(Technique.HammerOn) || note.Has(Technique.PullOff) || note.Has(Technique.Tap)) continue;
                // (One attack a string: a unison marked twice is one.)
                if (on.Count > 0 && notes[on[^1]].String == note.String) continue;
                on.Add(k);
                any |= note.Techniques;
                accent |= note.Has(Technique.Accent);
                mute |= note.Has(Technique.PalmMute);
                pinch |= note.Has(Technique.PinchHarmonic);
                if (note.Has(Technique.Tremolo)) { tremolo = true; end = Math.Max(end, note.Time + note.Sustain); }
                if (note.Stroke != Stroke.Unknown) stroke = note.Stroke;
                if ((uint)note.Chord < (uint)chords.Length)
                {
                    var style = chords[note.Chord].Style;
                    mute |= (style & ChordStyle.PalmMute) != 0;
                    accent |= (style & ChordStyle.Accent) != 0;
                    strummed |= (style & (ChordStyle.StrumUp | ChordStyle.StrumDown)) != 0;
                    if ((style & ChordStyle.StrumUp) != 0) stroke = Stroke.Up;
                    else if ((style & ChordStyle.StrumDown) != 0) stroke = Stroke.Down;
                }
            }
            var time = notes[i].Time;
            i = j;
            if (on.Count == 0) continue;
            events.Add(new Struck(time, [.. on.Select(k => notes[k].String)], [.. on], mute, tremolo, end, stroke, pinch, strummed, any, accent));
        }
        return [.. events];
    }
}
