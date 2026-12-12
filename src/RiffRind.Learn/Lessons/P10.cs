using RiffRind.Learn.Guitar;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;
using static RiffRind.Learn.LessonBuilder;
using static RiffRind.Learn.Lessons.Common;

namespace RiffRind.Learn.Lessons;

/// <summary>
/// Technique unit 10: tapping, fret-hand tapping, sweep picking, the whammy bar (docs/learn.md §4, P10). The bar is in
/// Guitar Pro tabs (not in Rocksmith charts): its lesson reads, listens and watches the ghost hand work it.
/// </summary>
internal static class P10
{
    private static readonly LessonView View = Hands with { FingerNumbers = true };

    /// <summary>A triad on the highest string from fret <paramref name="root"/>: the tapped fifth, the root, the third (minor or major).</summary>
    private static (int Tap, int Root, int Third) Triad(int root, bool minor) => (root + 7, root, root + (minor ? 3 : 4));

    /// <summary>The tapped arpeggios: i, VI, VII, i on the highest string (Am, F, G, Am when it is an E string).</summary>
    private static readonly (int Root, bool Minor)[] Progression = [(5, true), (1, false), (3, false), (5, true)];

    /// <summary>
    /// One bar of tapped triplets: tap the fifth (picking hand), pull off to the root, hammer the third, four times. The
    /// fretting hand's first finger holds the root, the fourth hammers the third.
    /// </summary>
    private static void TapBar(GuitarChartBuilder chart, int s, double beat, (int Tap, int Root, int Third) t, int beats = 4)
    {
        chart.Hand(beat, t.Root);
        for (var k = 0; k < beats; k++)
        {
            var at = beat + k;
            chart.Note(at, s, t.Tap, 1 / 3.0, -1, Stroke.Unknown, Technique.Tap)
                .Note(at + 1 / 3.0, s, t.Root, 1 / 3.0, 1, Stroke.Unknown, Technique.PullOff)
                .Note(at + 2 / 3.0, s, t.Third, 1 / 3.0, 4, Stroke.Unknown, Technique.HammerOn);
        }
    }

    public static IReadOnlyList<Step> Tapping(LessonBuilder b)
    {
        var c = b.Guitar;
        var s = c.Highest;
        var a = Triad(5, true);
        // One tap and its pull-off, a beat each pair, slowly.
        var pair = b.Guitar.Chart(70);
        pair.Hand(0, 5);
        for (var k = 0; k < 8; k++)
            pair.Note(k, s, a.Tap, 0.5, -1, Stroke.Unknown, Technique.Tap).Note(k + 0.5, s, a.Root, 0.5, 1, Stroke.Unknown, Technique.PullOff);
        var triplets = b.Guitar.Chart(60);
        for (var bar = 0; bar < Progression.Length; bar++) TapBar(triplets, s, bar * 4, Triad(Progression[bar].Root, Progression[bar].Minor));

        // The examples: two bars of the triplet, clean; with open strings ringing along; uneven.
        Song Clean()
        {
            var p = b.Guitar.Phrase(90);
            TapBar(p, s, 0, a, 4);
            return b.Sound(p);
        }
        Song Unmuted()
        {
            var p = b.Guitar.Phrase(90);
            TapBar(p, s, 0, a, 4);
            // Each tap sets the strings below ringing: nothing rests on them.
            for (var k = 0; k < 4; k++)
                for (var low = Math.Max(0, s - 2); low < s; low++) p.Note(k, low, 0, 2, -1);
            return b.Sound(p);
        }
        Song Uneven()
        {
            var p = b.Guitar.Phrase(90);
            // The tap rushes, the hammer-on drags.
            for (var k = 0; k < 4; k++)
            {
                p.Note(k, s, a.Tap, 0.2, -1, Stroke.Unknown, Technique.Tap)
                    .Note(k + 0.2, s, a.Root, 0.55, 1, Stroke.Unknown, Technique.PullOff)
                    .Note(k + 0.75, s, a.Third, 0.25, 4, Stroke.Unknown, Technique.HammerOn);
            }

            return b.Sound(p);
        }
        return
        [
            b.Read("what", "The picking hand on the neck",
                "Tapping uses a finger of the picking hand (the middle one, so the pick stays in place) as a third hand on the neck: " +
                "it hammers a note down high up, then pulls off sideways to a note the fretting hand holds. The fretting hand " +
                "hammers and pulls off too, so whole arpeggios flow without picking.\n\n" +
                "On the highway a tapped note carries a T, and the ghost picking hand reaches over to the neck."),
            b.Read("pull", "Tap and pull off",
                "Tap fret {tap} on the {high} string firmly, right behind the fret wire, while the first finger of the fretting hand " +
                "holds fret {root}. Then pull the tapping finger off sideways (down toward the floor), plucking the string as it " +
                "leaves, so fret {root} sounds as loud as the tap.\n\n" +
                "Mute the strings you aren't playing: the fretting hand's fingers lie lightly across the lower strings, the picking " +
                "hand's palm on the bass strings.",
                null, Arg("tap", a.Tap), Arg("root", a.Root)),
            b.Try("pair", "Tap, pull off", "Fret {tap} tapped, pulled off to {root}, slowly and evenly.", b.Exercise(pair, View), Arg("tap", a.Tap), Arg("root", a.Root)),
            b.Read("triplet", "The tapped triplet",
                "Add the third note: tap {tap}, pull off to {root}, hammer {third} with the fourth finger, and tap again. Three even " +
                "notes to the beat, round and round: the {chord} minor arpeggio, from one string.",
                null, Arg("tap", a.Tap), Arg("root", a.Root), Arg("third", a.Third), Arg("chord", c.NoteName(s, a.Root, flats: true))),
            b.Listen("hear", "Clean and not", "The triplet clean, then with the lower strings ringing along, then uneven.",
                [("clean", "Clean: three even notes, the rest muted", Clean()), ("unmuted", "Unmuted: open strings ring along", Unmuted()), ("uneven", "Uneven: the tap rushes, the hammer-on drags", Uneven())]),
            b.Try("triplets", "Four chords",
                "The triplet on {a} minor, {f}, {g} and back to {a} minor, a bar each: the fretting hand moves, the tap shape stays.",
                b.Exercise(triplets, View),
                Arg("a", c.NoteName(s, 5, flats: true)), Arg("f", c.NoteName(s, 1, flats: true)), Arg("g", c.NoteName(s, 3, flats: true))),
        ];
    }

    public static IReadOnlyList<Step> FretHand(LessonBuilder b)
    {
        var c = b.Guitar;
        var top = Math.Min(3, c.Highest);
        // Up the pentatonic box: the first note picked, every other one hammered, the first on each new string from nowhere.
        GuitarChartBuilder Up(GuitarChartBuilder chart, double beat)
        {
            chart.Hand(beat, 5);
            for (var s = 0; s <= top; s++)
            {
                var (lo, hi) = P4.Box(c, s);
                if (s == 0) chart.Note(beat, s, lo, 0.5, 1, Stroke.Down);
                else chart.Note(beat, s, lo, 0.5, 1, Stroke.Unknown, Technique.Tap | Technique.FretHandTap);
                chart.Note(beat + 0.5, s, hi, 0.5, hi - lo + 1, Stroke.Unknown, Technique.HammerOn);
                beat += 1;
            }
            return chart;
        }
        // Down: on each string the higher note tapped from nowhere, pulled off to the lower.
        GuitarChartBuilder Down(GuitarChartBuilder chart, double beat)
        {
            chart.Hand(beat, 5);
            for (var s = top; s >= 0; s--)
            {
                var (lo, hi) = P4.Box(c, s);
                chart.Note(beat, s, hi, 0.5, hi - lo + 1, Stroke.Unknown, Technique.Tap | Technique.FretHandTap)
                    .Note(beat + 0.5, s, lo, 0.5, 1, Stroke.Unknown, Technique.PullOff);
                beat += 1;
            }
            return chart;
        }
        var up = Up(b.Guitar.Chart(70), 0);
        Up(up, top + 2);
        var both = b.Guitar.Chart(70);
        Up(both, 0);
        Down(both, top + 1);
        Up(both, 2 * top + 3);
        Down(both, 3 * top + 4);

        Song Example(bool bleed, bool dead)
        {
            var p = b.Guitar.Phrase(90);
            var beat = 0.0;
            for (var s = 0; s <= top; s++)
            {
                var (lo, hi) = P4.Box(c, s);
                // Bleeding: each string rings on under the next; dead: the from-nowhere notes miss the fret and thud.
                var length = bleed ? (top - s + 1) * 1.0 + 1 : 0.5;
                var first = s == 0 ? Technique.None : dead ? Technique.Mute : Technique.Tap | Technique.FretHandTap;
                p.Note(beat, s, lo, length, 1, s == 0 ? Stroke.Down : Stroke.Unknown, first)
                    .Note(beat + 0.5, s, hi, bleed ? length : 0.5, hi - lo + 1, Stroke.Unknown, Technique.HammerOn);
                beat += 1;
            }
            return b.Sound(p);
        }
        return
        [
            b.Read("what", "Hammer-ons from nowhere",
                "A hammer-on usually follows a note on the same string. A fret-hand tap starts a new string with one: the finger " +
                "comes down hard enough to sound the note without any picking. With it, a whole run plays legato, only the first " +
                "note picked.\n\n" +
                "Tap with the fingertip, right behind the fret, fast and from a little height. As the new string starts, the " +
                "string you leave must stop: lift the finger just enough, or let the side of the tapping finger touch it."),
            b.Try("up", "Up the box",
                "The first note picked; on every new string, the first note hammered from nowhere, the second hammered on.",
                b.Exercise(up, View)),
            b.Listen("hear", "Clean and not", "Up the box clean, then with each string ringing on under the next, then with the taps missing.",
                [("clean", "Clean: every note as loud, one at a time", Example(false, false)), ("bleed", "Bleeding: the strings ring together", Example(true, false)), ("dead", "Dead: the taps miss the fret and thud", Example(false, true))]),
            b.Try("both", "Up and down",
                "Up as before; down, each string's higher note tapped from nowhere and pulled off to the lower one.",
                b.Exercise(both, View)),
        ];
    }

    /// <summary>
    /// A triad on three neighbouring strings (<paramref name="first"/> and up), one note each, rising in pitch, within four
    /// frets: the lowest position from fret 1 that has one, the lowest string the root when it can be.
    /// </summary>
    internal static int[]? SweepShape(GuitarContext c, int first, int root, bool minor)
    {
        int[] triad = [0, minor ? 3 : 4, 7];
        bool In(int pitch) => triad.Contains(((pitch - root) % 12 + 12) % 12);
        int[]? fallback = null;
        for (var low = 1; low <= 12; low++)
        {
            for (var f0 = low; f0 <= low + 3; f0++)
            {
                if (!In(c.Pitch(first, f0))) continue;
                for (var f1 = low; f1 <= low + 3; f1++)
                {
                    if (!In(c.Pitch(first + 1, f1)) || c.Pitch(first + 1, f1) <= c.Pitch(first, f0)) continue;
                    for (var f2 = low; f2 <= low + 3; f2++)
                    {
                        if (!In(c.Pitch(first + 2, f2)) || c.Pitch(first + 2, f2) <= c.Pitch(first + 1, f1)) continue;
                        int[] shape = [f0, f1, f2];
                        // All three notes of the chord, not a root doubled.
                        if (new[] { c.Pitch(first, f0) % 12, c.Pitch(first + 1, f1) % 12, c.Pitch(first + 2, f2) % 12 }.Distinct().Count() < 3) continue;
                        if (((c.Pitch(first, f0) - root) % 12 + 12) % 12 == 0) return shape;
                        fallback ??= shape;
                    }
                }
            }
        }
        return fallback;
    }

    public static IReadOnlyList<Step> Sweeps(LessonBuilder b)
    {
        var c = b.Guitar;
        var first = Math.Max(0, c.Highest - 2);
        // The chords from the tapping lesson, named after the highest string's notes at frets 5, 1 and 3.
        var top = c.Highest;
        (int Root, bool Minor)[] chords = [(c.Pitch(top, 5) % 12, true), (c.Pitch(top, 1) % 12, false), (c.Pitch(top, 3) % 12, false), (c.Pitch(top, 5) % 12, true)];
        var shapes = chords.Select(x => SweepShape(c, first, x.Root, x.Minor) ?? [5, 5, 5]).ToArray();

        // A sweep in triplets: down through the three strings, up back through two, a rest.
        void Sweep(GuitarChartBuilder chart, double beat, int[] shape, double gap = 1 / 3.0, bool ring = false)
        {
            chart.Hand(beat, shape.Min());
            var length = ring ? 2 : gap;
            var t = ring ? Technique.LetRing : Technique.None;
            chart.Note(beat, first, shape[0], length, -1, Stroke.Down, t)
                .Note(beat + gap, first + 1, shape[1], length, -1, Stroke.Down, t)
                .Note(beat + 2 * gap, first + 2, shape[2], length, -1, Stroke.Down, t)
                .Note(beat + 3 * gap, first + 1, shape[1], length, -1, Stroke.Up, t)
                .Note(beat + 4 * gap, first, shape[0], length, -1, Stroke.Up, t);
        }
        var one = b.Guitar.Chart(50);
        for (var k = 0; k < 4; k++) Sweep(one, k * 2, shapes[0]);
        var changes = b.Guitar.Chart(60);
        for (var k = 0; k < 8; k++) Sweep(changes, k * 2, shapes[k / 2]);

        Song Example(bool ring, bool stall)
        {
            var p = b.Guitar.Phrase(90);
            for (var k = 0; k < 2; k++)
            {
                if (stall)
                {
                    // The pick stops at each string instead of falling through.
                    double[] at = [0, 0.45, 0.6, 1.1, 1.25];
                    var shape = shapes[0];
                    (int S, int F, Stroke D)[] notes = [(first, shape[0], Stroke.Down), (first + 1, shape[1], Stroke.Down), (first + 2, shape[2], Stroke.Down), (first + 1, shape[1], Stroke.Up), (first, shape[0], Stroke.Up)];
                    for (var i = 0; i < notes.Length; i++) p.Note(k * 2 + at[i], notes[i].S, notes[i].F, 1 / 3.0, -1, notes[i].D);
                }
                else
                {
                    Sweep(p, k * 2, shapes[0], ring: ring);
                }
            }

            return b.Sound(p);
        }
        return
        [
            b.Read("what", "One stroke across the strings",
                "Sweep picking plays an arpeggio, one note per string, with one motion of the pick: it falls through the strings " +
                "going down (toward the floor) and comes back up the same way, rather than picking each note down-up.\n\n" +
                "Two things make it a sweep and not a strum: the fretting hand lets each note go as the next one sounds (lifting " +
                "the finger off, or rolling it when two notes share a fret), and the pick rests on each string for a moment before " +
                "it pushes through, so every note is separate."),
            b.Read("shape", "Three strings",
                "Start small: three strings, the highest ones. Down through all three, then up through the middle one and the first " +
                "again: five notes, two strokes. The highway shows the strokes with arrows."),
            b.Listen("hear", "A sweep and its mistakes", "Clean, then ringing together like a strum, then stalling string by string.",
                [("clean", "Clean: each note on its own, evenly", Example(false, false)), ("ring", "Ringing: the notes run into a chord", Example(true, false)), ("stall", "Stalling: the pick stops at each string", Example(false, true))]),
            b.Try("one", "One shape", "One arpeggio over and over, slowly: down-down-down, up-up.", b.Exercise(one, View)),
            b.Try("changes", "Four chords", "The sweep through four chords, two arpeggios each. The hand moves on the rest.", b.Exercise(changes, View)),
        ];
    }

    public static IReadOnlyList<Step> Whammy(LessonBuilder b)
    {
        var c = b.Guitar;
        var s = Math.Min(2, c.Highest);
        Song Bar(params (double Beat, double Semitones)[] points)
        {
            var p = b.Guitar.Phrase(80);
            p.Note(0, s, 7, 5, -1, Stroke.Down).Bar(points);
            return b.Sound(p);
        }
        var shake = Enumerable.Range(0, 12).Select(k => (0.5 + k * 0.3, k % 2 == 0 ? -0.5 : 0.0)).Prepend((0.0, 0.0)).ToArray();
        // To watch: a dip on a ringing note (time to reach for the bar), a dip on every picked note (held while the
        // pick plays on), a dive (reached for again).
        var watch = c.Chart(80);
        watch.Note(0, s, 7, 4, -1, Stroke.Down).Bar((1, 0), (1.5, -1), (2, 0));
        for (var k = 0; k < 8; k++)
            watch.Note(4 + k * 0.5, s, k % 2 == 0 ? 7 : 9, 0.5, -1, k % 2 == 0 ? Stroke.Down : Stroke.Up).Bar((0, 0), (0.15, -1), (0.35, 0));
        watch.Note(10, s, 5, 4, -1, Stroke.Down).Bar((0.5, 0), (2, -12), (3.5, 0));
        return
        [
            b.Read("what", "If your guitar has a bar",
                "A whammy bar (tremolo arm) tilts the bridge: pushing it slackens every string at once and the pitch falls, pulling " +
                "it (on a floating bridge) raises it. Unlike a bend it moves the whole chord, down as far as the strings go slack.\n\n" +
                "Guitar Pro tabs write it as \"w/bar\" with how far it goes; Rocksmith charts don't mark it. On a {instrument} " +
                "without a bar, skip this lesson."),
            b.Read("moves", "What it does",
                "A dip: a quick push and back, on the beat, for a hiccup in a note. A dive: a long push down to slack strings and " +
                "a slow return, often from a harmonic. Bar vibrato: small, even pushes, wider and smoother than finger vibrato.\n\n" +
                "Hold the bar between the picking hand's fingers so the hand still picks, and come back to pitch: a guitar that " +
                "comes back flat has strings slipping, or a bridge that needs setting up."),
            b.Listen("hear", "Three moves", "A dip, a dive and bar vibrato.",
                [("dip", "A dip: down a half step and back", Bar((0.5, 0), (0.75, -1), (1, 0))), ("dive", "A dive: down an octave and slowly back", Bar((0.25, 0), (2, -12), (4.5, 0))), ("vibrato", "Bar vibrato: even pushes", Bar(shake))]),
            b.Watch("watch", "The hand on the bar",
                "The tail drops with the pitch, and the mark over the note says how far. First a dip on a ringing note: the " +
                "picking hand has time, so it leaves the strings and takes the bar. Then a dip on every picked note: there is " +
                "no time to let go, so the ring and little finger hold the bar while the pick plays on. Last a dive down an " +
                "octave, reached for again.",
                b.Exercise(watch, View)),
        ];
    }
}
