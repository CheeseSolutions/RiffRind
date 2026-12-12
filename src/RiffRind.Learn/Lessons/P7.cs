using RiffRind.Learn.Guitar;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;
using static RiffRind.Learn.LessonBuilder;
using static RiffRind.Learn.Lessons.Common;

namespace RiffRind.Learn.Lessons;

/// <summary>
/// Technique units 7 and 8: muting and harmonics (docs/learn.md §4, P7, P8). Palm mutes are measured against the
/// try's open hits, pinch harmonics by whether the partial rose over the note.
/// </summary>
internal static class P7
{
    private static readonly LessonView View = Hands with { FingerNumbers = true };

    /// <summary>The chord riffs are played on: E5, or the lowest string's power chord in another tuning.</summary>
    private static Music.ChordSymbol Power(GuitarContext c) => Chord(Music.Notes.PitchClass(c.Tuning[0], false, signs: false) + "5");

    private static Song Chugs(LessonBuilder b, Technique how, int count = 4, double bpm = 100)
    {
        var p = b.Guitar.Phrase(bpm);
        for (var k = 0; k < count; k++) p.Chord(k * 0.5, Power(b.Guitar), 0.5, Stroke.Down, techniques: how);
        return b.Sound(p);
    }

    public static IReadOnlyList<Step> PalmMute(LessonBuilder b)
    {
        var c = b.Guitar;
        var power = Power(c);
        // Quarters at 80, so each hit has time to show how long it rings (the try measures it against the open hits).
        var chart = b.Guitar.Chart(80);
        for (var bar = 0; bar < 4; bar++)
        {
            chart.Chord(bar * 4, power, 2, Stroke.Down);
            chart.Chord(bar * 4 + 2, power, 1, Stroke.Down, techniques: Technique.PalmMute);
            chart.Chord(bar * 4 + 3, power, 1, Stroke.Down, techniques: Technique.PalmMute);
        }
        var eighths = b.Guitar.Chart(100);
        for (var k = 0; k < 24; k++) eighths.Chord(k * 0.5, power, 0.5, Stroke.Down, techniques: Technique.PalmMute);
        (string Name, string Words, Technique How)[] kinds =
        [
            ("right", "Right: the heel just at the bridge", Technique.PalmMute),
            ("in", "Too far in: the pitch is choked away", Technique.PalmMute | Technique.Mute),
            ("out", "Too far out: not muted", Technique.None),
        ];
        return
        [
            b.Read("what", "The heel at the bridge",
                "Rest the edge of your picking hand's palm (the heel) on the strings right where they leave the bridge, and pick. " +
                "The notes still have their pitch but die quickly, with a thick, tight \"chug\". Written P.M. under the tab.\n\n" +
                "Where the heel sits is everything: a few millimetres onto the strings is right. Further in, the pitch disappears; " +
                "on the bridge itself, nothing is muted."),
            b.Listen("hear", "Right, too far in, too far out", "The same chugs with the heel in three places.",
                [.. kinds.Select(k => (k.Name, k.Words, Chugs(b, k.How)))]),
            b.Quiz("ear", "Where was the heel?", "Four chugs are played. Was the palm mute right, too far in, or not there?", 6, (random, i) =>
            {
                var k = random.Next(kinds.Length);
                Text[] options = [.. kinds.Select(x => b.T("hear." + x.Name, x.Words))];
                return new Question(b.Ask("where", "Where was the heel?"), new Choose(options, k), Chugs(b, kinds[k].How), Ear: true);
            }),
            b.Try("try", "Open, then muted", "A {power} left to ring, then two palm-muted. After the try: how much sooner your mutes died than the open hits.",
                b.Exercise(chart, View), Arg("power", power.Name())),
            b.Try("eighths", "Chugs", "Palm-muted eighths: the heel stays put, the pick moves.", b.Exercise(eighths, View)),
        ];
    }

    public static IReadOnlyList<Step> DeadNotes(LessonBuilder b)
    {
        var c = b.Guitar;
        var chord = c.IsBass ? Power(c) : Chord("Em");
        var chart = b.Guitar.Chart(80);
        for (var bar = 0; bar < 4; bar++)
        {
            foreach (var beat in new[] { 0.0, 1, 2, 3 })
                chart.Chord(bar * 4 + beat, chord, 1, Stroke.Down, techniques: beat % 2 == 1 ? Technique.Mute : Technique.None);
        }

        var p = b.Guitar.Phrase(80);
        foreach (var beat in new[] { 0.0, 1, 2, 3 })
            p.Chord(beat, chord, 1, Stroke.Down, techniques: beat % 2 == 1 ? Technique.Mute : Technique.None);
        var plain = b.Guitar.Phrase(80);
        foreach (var beat in new[] { 0.0, 1, 2, 3 }) plain.Chord(beat, chord, 1, Stroke.Down);
        return
        [
            b.Read("what", "No pitch at all",
                "A dead note (x in tab) is a string struck while the fretting hand only touches it: no pitch, just a click. Strum " +
                "across strings all touched and it's a scratch, the percussive \"chk\" of funk and rock rhythm.\n\n" +
                "To scratch from a chord, keep the fingers on the strings but let off the pressure. Lay the other fingers across " +
                "too, so no open string rings."),
            b.Listen("hear", "With and without", "{chord} with a scratch on beats 2 and 4, then without.",
                [("with", "Scratches on 2 and 4", b.Sound(p)), ("without", "Without: four strums", b.Sound(plain))], args: Arg("chord", chord.Name())),
            b.Try("try", "Your turn", "Strum {chord} on 1 and 3, scratch on 2 and 4: let off the pressure, keep the fingers down.",
                b.Exercise(chart, Chords), Arg("chord", chord.Name())),
        ];
    }

    public static IReadOnlyList<Step> Chugs(LessonBuilder b)
    {
        var c = b.Guitar;
        var power = Power(c);
        var chart = b.Guitar.Chart(100);
        // Two bars of chugs, the open accents on the bar's 1 and the "and" of 3.
        for (var bar = 0; bar < 4; bar++)
        {
            for (var k = 0; k < 8; k++)
            {
                var accent = k == 0 || k == 5;
                chart.Chord(bar * 4 + k * 0.5, power, accent ? 1 : 0.5, Stroke.Down, techniques: accent ? Technique.Accent : Technique.PalmMute);
            }
        }

        var p = b.Guitar.Phrase(100);
        for (var k = 0; k < 8; k++)
        {
            var accent = k == 0 || k == 5;
            p.Chord(k * 0.5, power, accent ? 1 : 0.5, Stroke.Down, techniques: accent ? Technique.Accent : Technique.PalmMute);
        }
        return
        [
            b.Read("what", "Muted and open",
                "Most metal and hard rock riffs mix palm-muted chugs with open hits: lift the heel for the accent and hit harder, " +
                "then put it back. The contrast is what makes the riff push.\n\n" +
                "The heel moves only a little: off the strings for the open hit, straight back down."),
            b.Listen("hear", "The riff", "Chugs, with open accents on 1 and the \"and\" of 3.",
                [("riff", "Chugs and accents", b.Sound(p)), ("flat", "All muted: no push", Chugs(b, Technique.PalmMute, 8))]),
            b.Try("try", "Your turn", "Lift the heel and dig in for the accents.", b.Exercise(chart, View)),
        ];
    }

    public static IReadOnlyList<Step> Natural(LessonBuilder b)
    {
        var c = b.Guitar;
        var top = Math.Min(4, c.Highest);
        var chart = b.Guitar.Chart(70);
        chart.Hand(0, 5, 8);
        var beat = 0.0;
        foreach (var fret in new[] { 12, 7, 5 })
        {
            for (var s = Math.Max(0, top - 2); s <= top; s++, beat += 1.5)
                chart.Note(beat, s, fret, 1.5, 4, Stroke.Down, Technique.Harmonic);
        }

        Song At(Technique how)
        {
            var p = b.Guitar.Phrase(80);
            for (var s = Math.Max(0, top - 2); s <= top; s++) p.Note((s - top + 2) * 1.5, s, 12, 1.5, 4, Stroke.Down, how);
            return b.Sound(p);
        }
        return
        [
            b.Read("what", "Touching, not pressing",
                "Lay a finger on a string right over the 12th fret wire, touching it without pressing it down, and pick: a pure, " +
                "bell-like note an octave over the open string. That's a natural harmonic: the touch stops the string in the " +
                "middle, and only its halves sound.\n\n" +
                "Over the 7th fret wire it sounds an octave and a fifth up, over the 5th two octaves. Take the finger away just " +
                "after picking and they ring longer.",
                new NeckFigure(13, [.. new[] { 12, 7, 5 }.Select(f => new FigureDot(top, f, f.ToString()))], Lit: [top])),
            b.Listen("hear", "A harmonic and its mistakes", "Harmonics at the 12th fret on three strings, then the usual mistakes.",
                [
                    ("right", "Right: touched over the wire", At(Technique.Harmonic)),
                    ("pressed", "Pressed down: a plain note", At(Technique.None)),
                    ("off", "Touched off the wire: a dull thud", At(Technique.Mute)),
                ]),
            b.Try("try", "Chimes", "Three strings at the 12th, then the 7th, then the 5th fret.", b.Exercise(chart, View)),
        ];
    }

    public static IReadOnlyList<Step> Pinch(LessonBuilder b)
    {
        var c = b.Guitar;
        var s = Math.Min(2, c.Highest);
        var chart = b.Guitar.Chart(70);
        chart.Hand(0, 5);
        for (var k = 0; k < 8; k++) chart.Note(k * 2, s, k % 2 == 0 ? 7 : 5, 2, k % 2 == 0 ? 3 : 1, Stroke.Down, Technique.PinchHarmonic);
        Song Two(Technique how)
        {
            var p = b.Guitar.Phrase(80);
            p.Note(0, s, 7, 2, 3, Stroke.Down, how);
            p.Note(2.5, s, 5, 2, 1, Stroke.Down, how);
            return b.Sound(p);
        }
        return
        [
            b.Read("what", "The squeal",
                "Hold the pick so only its tip sticks out past your thumb. Pick the note and let the edge of the thumb brush the " +
                "string right after the pick: it touches a node, and a high harmonic squeals out over the note.\n\n" +
                "Where along the string you pick decides which harmonic: move the hand a little toward the neck or the bridge " +
                "to find them. Gain helps a lot: try it with a distorted tone."),
            b.Listen("hear", "Pinched and missed", "Two pinch harmonics, then the same notes without.",
                [("right", "Pinched: the harmonic squeals", Two(Technique.PinchHarmonic)), ("missed", "Missed: a plain note", Two(Technique.None))]),
            b.Try("try", "Your turn", "Pinch harmonics on the {s" + s + "} string, frets 7 and 5. After the try: how many squealed.", b.Exercise(chart, View)),
        ];
    }

    public static IReadOnlyList<Step> Tapped(LessonBuilder b)
    {
        var c = b.Guitar;
        var s = Math.Min(3, c.Highest);
        var p = b.Guitar.Phrase(70);
        // Fretted at 5, tapped over 17: the harmonic an octave over the fretted note.
        p.Note(0, s, 5, 1.5, 1, Stroke.Down);
        p.Note(2, s, 17, 2, techniques: Technique.Harmonic | Technique.Tap);
        return
        [
            b.Read("what", "Twelve frets up",
                "Fret a note, then with a finger of the picking hand tap the string sharply right over the fret wire twelve frets " +
                "higher and bounce off: the harmonic an octave over the fretted note rings. It works on any fretted note, so whole " +
                "chords can chime.\n\n" +
                "Charts don't mark tapped harmonics, so there is no try here: play along with your songs where you hear them.",
                new NeckFigure(18, [new FigureDot(s, 5, "1"), new FigureDot(s, 17, "T")], Lit: [s])),
            b.Listen("hear", "The fretted note, then its tapped harmonic", "Fret 5 picked, then tapped over fret 17.",
                [("right", "Fretted, then tapped", b.Sound(p))]),
        ];
    }
}
