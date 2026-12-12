using RiffRind.Learn.Guitar;
using RiffRind.Music;
using RiffRind.Music.Guitar;
using static RiffRind.Learn.LessonBuilder;
using static RiffRind.Learn.Lessons.Common;
using static RiffRind.Learn.Lessons.T6;

namespace RiffRind.Learn.Lessons;

/// <summary>
/// Theory unit 7: thinking in relations, transposition (docs/learn.md §4, T7). Riffs and tunes are written as intervals
/// or degrees and placed from a root, so moving them is changing one number.
/// </summary>
internal static class T7
{
    /// <summary>A riff as half steps above its root (the root on the lowest string), eighths.</summary>
    private static readonly int[] Riff = [0, 0, 3, 5, 0, 7, 5, 3];

    /// <summary>The riff from (string 0, <paramref name="fret"/>): each note on the lowest string or the next one, wherever it lies nearer the root's fret.</summary>
    private static void PlaceRiff(GuitarChartBuilder chart, double beat, int fret, int times = 2)
    {
        var c = chart.Context;
        chart.Hand(beat, Math.Max(1, fret));
        for (var t = 0; t < times; t++)
        {
            for (var k = 0; k < Riff.Length; k++)
            {
                var pitch = c.Pitch(0, fret) + Riff[k];
                var on1 = pitch - c.Tuning[1];
                var (s, f) = Riff[k] >= 5 && on1 >= 0 ? (1, on1) : (0, fret + Riff[k]);
                chart.Note(beat + t * 4 + k * 0.5, s, f, 0.5, Math.Clamp(f - fret + 1, 1, 4));
            }
        }
    }

    public static IReadOnlyList<Step> SameShape(LessonBuilder b)
    {
        var c = b.Guitar;
        int[] frets = [5, 8, 10];
        var chart = b.Guitar.Chart(90);
        for (var i = 0; i < frets.Length; i++) PlaceRiff(chart, i * 8, frets[i]);
        var one = b.Guitar.Phrase(90);
        PlaceRiff(one, 0, 5, 1);
        return
        [
            b.Read("what", "A riff is a pattern",
                "Underneath, a riff is not \"these frets\" but \"these distances\": the root, a minor third up, a fourth, back down. " +
                "On a {instrument} distances are shapes, so the same shape played from another fret is the same riff in another key.\n\n" +
                "Next: the riff from {a}; then it moves to {c} and {d}.",
                null, Arg("a", c.NoteName(0, 5)), Arg("c", c.NoteName(0, 8)), Arg("d", c.NoteName(0, 10))),
            b.Read("shape", "The shape",
                "The riff from {a} at the 5th fret: the root twice, ♭3, 4, the root again, 5, 4, ♭3. Every dot keeps its place relative to the root.",
                new NeckFigure(12, [new FigureDot(0, 5, "1", DotKind.Root), new FigureDot(0, 8, "♭3"), new FigureDot(1, c.Pitch(0, 5) + 5 - c.Tuning[1], "4"), new FigureDot(1, c.Pitch(0, 5) + 7 - c.Tuning[1], "5")],
                    Lit: [0, 1], Sound: b.Sound(one)), Arg("a", c.NoteName(0, 5))),
            b.Try("try", "Three roots", "The riff from fret 5, 8 and 10: same shape, three keys.", b.Exercise(chart, Common.Drill)),
            b.Quiz("quiz", "Moving it", "How far must the shape move?", 6, (random, i) =>
            {
                var from = 3 + random.Next(5);
                var to = from + 1 + random.Next(6);
                var moved = to - from;
                var target = c.NoteName(0, to);
                var right = Text.Of($"{to}");
                var wrong = new[] { to - 1, to + 1, to + 2, to - 2 }.Where(x => x > 0).Shuffled(random).Take(3).Select(x => Text.Of($"{x}"));
                var (options, correct) = Shuffle(random, right, wrong);
                return new Question(b.Ask("move", "A riff starts at fret {from} on the {s0} string ({note}). Which fret starts it from {target}?",
                    Arg("from", from), Arg("note", c.NoteName(0, from)), Arg("target", target)), new Choose(options, correct), Figure: Dot(c, 0, from, 12));
            }),
        ];
    }

    public static IReadOnlyList<Step> Numbers(LessonBuilder b)
    {
        var c = b.Guitar;
        var key = new MusicalKey(2, false);
        var chart = Changes(b, 90, 2, [Prog(key, "I vi IV V")]);
        int[] tonics = [7, 0, 2, 9, 4];
        string[] numerals = ["I", "IV", "V", "vi", "ii"];
        return
        [
            b.Read("what", "Key-free",
                "Write a progression as numerals and it no longer has a key: I–vi–IV–V is the same song in G (G–Em–C–D) or in D " +
                "(D–Bm–G–A). Session players in Nashville write charts this way, in plain numbers: 1–6–4–5. The singer picks the key " +
                "on the day, and everyone plays from the same chart.\n\n" +
                "To play one in any key, you only need the key's chords in order (T6.1).",
                Figure(b, key, Prog(key, "I vi IV V"))),
            b.Try("try", "I–vi–IV–V in D", "The numbers, in D today: D, Bm, G, A.", b.Exercise(chart, Numerals)),
            b.Quiz("play", "Play the numeral", "A key and a numeral: play the chord, any voicing.", 8, (random, i) =>
            {
                var k = new MusicalKey(tonics[random.Next(tonics.Length)], false);
                var n = numerals[random.Next(numerals.Length)];
                var chord = Harmony.FromNumeral(k, n)!.Value;
                return new Question(b.Ask("play", "In {key}, play the {numeral}.", Arg("key", k.Name()), Arg("numeral", n)), new PlayChord(chord, Shape(c, chord)));
            }),
        ];
    }

    /// <summary>A short tune as major-scale degrees (1 = root, 8 = its octave) and lengths in beats.</summary>
    private static readonly (int Degree, double Beats)[] Tune =
        [(1, 1), (2, 1), (3, 1), (1, 1), (3, 1), (4, 1), (5, 2), (5, 0.5), (6, 0.5), (5, 0.5), (4, 0.5), (3, 1), (1, 1), (2, 1), (5, 1), (1, 2)];

    private static double PlaceTune(GuitarChartBuilder chart, double beat, int root)
    {
        var c = chart.Context;
        var shape = ScaleShapes.For(c.Tuning, root, Scale.Major.Intervals)[0];
        var byPitch = shape.Notes.OrderBy(n => c.Pitch(n.String, n.Fret)).ToList();
        var start = byPitch.FindIndex(n => n.Interval == 0);
        chart.Hand(beat, Math.Max(1, shape.LowFret));
        foreach (var (degree, beats) in Tune)
        {
            var n = byPitch[Math.Min(byPitch.Count - 1, start + degree - 1)];
            chart.Note(beat, n.String, n.Fret, beats, Math.Clamp(n.Fret - shape.LowFret + 1, 1, 4));
            beat += beats;
        }
        return beat;
    }

    public static IReadOnlyList<Step> Transposing(LessonBuilder b)
    {
        var c = b.Guitar;
        var root = T5.RootAt(c, 3);
        var up = (root + 5) % 12;
        var chart = b.Guitar.Chart(80);
        var beat = PlaceTune(chart, 0, root);
        PlaceTune(chart, Math.Ceiling(beat / 4) * 4 + 4, up);
        int[] tonics = [7, 0, 2, 9, 4, 5];
        return
        [
            b.Read("what", "Moving music",
                "Transposing moves a piece to another key. By numbers: write the melody as degrees and the chords as numerals, then " +
                "read them back in the new key. By shape: on a {instrument}, move everything by the same number of frets.\n\n" +
                "Up a fourth is five half steps: {from} to {to}.",
                null, Arg("from", T5.Name(root)), Arg("to", T5.Name(up))),
            b.Try("try", "A tune, then up a fourth", "Four bars in {from}, then the same tune in {to}: the shape moves up five frets.", b.Exercise(chart, T5.ScaleView),
                Arg("from", T5.Name(root)), Arg("to", T5.Name(up))),
            b.Quiz("quiz", "Transpose the chords", "Same numerals, new key.", 6, (random, i) =>
            {
                var from = new MusicalKey(tonics[random.Next(tonics.Length)], false);
                var to = new MusicalKey(tonics.Where(t => t != from.Tonic).ElementAt(random.Next(tonics.Length - 1)), false);
                string[] progressions = ["I IV V", "I vi IV V", "ii V I", "I V vi IV"];
                var p = progressions[random.Next(progressions.Length)];
                var right = Text.Of(Names(to, Prog(to, p), "  "));
                var wrong = new[] { 2, 5, 7, 10, 9 }.Select(d => new MusicalKey((to.Tonic + d) % 12, false)).Where(k => k.Tonic != from.Tonic)
                    .Shuffled(random).Take(3).Select(k => Text.Of(Names(k, Prog(k, p), "  ")));
                var (options, correct) = Shuffle(random, right, wrong);
                return new Question(b.Ask("move", "{chords} in {from}: what is it in {to}?", Arg("chords", Names(from, Prog(from, p), "  ")), Arg("from", from.Name()), Arg("to", to.Name())),
                    new Choose(options, correct));
            }),
        ];
    }

    public static IReadOnlyList<Step> Capo(LessonBuilder b)
    {
        string[] shapes = ["G", "C", "D", "A", "E", "Em", "Am"];
        var c = b.Guitar;
        // G, C and D shapes with the capo at 2: they sound A, D and E. A guitar only, with the shapes fingered from the capo.
        const int At = 2;
        GuitarChartBuilder? withCapo = null;
        var played = new[] { "G", "C", "D", "G" }.Select(n => (Shape: n, Fingering: c.IsBass ? null : c.Fingering(Chord(n)))).ToList();
        if (played.All(p => p.Fingering is { } f && f.Frets.Max() + At <= 15))
        {
            withCapo = b.Guitar.Chart(70).Capo(At).Hand(0, At + 1);
            for (var bar = 0; bar < 8; bar++)
            {
                var (shape, fingering) = played[bar / 2 % played.Count];
                var frets = fingering!.Frets.Select(f => f < 0 ? -1 : f + At).ToArray();
                var sounds = Harmony.Transpose(Chord(shape), At).Name();
                for (var beat = 0; beat < 4; beat += 2) withCapo.Chord(bar * 4 + beat, sounds, frets, fingering.Fingers, 2);
            }
        }
        var steps = new List<Step>
        {
            b.Read("what", "A movable nut",
                "A capo clamps all the strings at one fret: it becomes the new nut. Everything you play sounds that many half steps " +
                "higher, while your fingers make the same shapes. Capo at 2, a G shape sounds A.\n\n" +
                "Why: to play a song in a singer's key with easy open shapes, or for the bright ring of open strings higher up.",
                null),
            b.Read("maths", "Capo maths",
                "Shape + capo = what sounds. Count up the half steps: G shape, capo 3 → G, G♯, A, A♯: B♭ sounds. Going the other " +
                "way: to sound in B♭ with G shapes, put the capo at 3.\n\n" +
                "Tabs with a capo usually write the frets from the capo: 0 is the capo's fret. RiffRind's highway counts from the nut " +
                "instead: with the capo at 2, an open string is played at fret 2.",
                null),
            b.Quiz("quiz", "What sounds?", "A shape, a capo: name the chord that sounds.", 8, (random, i) =>
            {
                var name = shapes[random.Next(shapes.Length)];
                var capo = 1 + random.Next(5);
                var chord = Chord(name);
                var sounding = Harmony.Transpose(chord, capo);
                var flats = new MusicalKey(sounding.Root, sounding.Quality.IsMinor).PrefersFlats;
                var right = Text.Of(sounding.Name(flats));
                var wrong = new[] { capo - 1, capo + 1, capo + 2, -capo }.Where(x => x != capo && x != 0).Select(x => Harmony.Transpose(chord, x))
                    .Select(x => x.Name(new MusicalKey(x.Root, x.Quality.IsMinor).PrefersFlats)).Distinct().Where(x => x != right.Literal).Take(3).Select(Text.Of);
                var (options, correct) = Shuffle(random, right, wrong);
                return new Question(b.Ask("sounds", "A {shape} shape with the capo at {capo}: which chord sounds?", Arg("shape", name), Arg("capo", capo)), new Choose(options, correct));
            }),
        };
        if (withCapo is not null)
        {
            steps.Insert(2, b.Try("try", "Capo at 2", "G, C and D shapes with the capo at fret 2: your fingers play G, C and D; you hear A, D and E. The highway counts frets from the nut, so the shapes sit two frets up.",
                b.Exercise(withCapo, Chords)));
        }

        return steps;
    }

    public static IReadOnlyList<Step> Tunings(LessonBuilder b)
    {
        var c = b.Guitar;
        var drop = c.Tuning[1] - c.Tuning[0] == 7;
        var steps = new List<Step>
        {
            b.Read("what", "Retuning the strings",
                "Many songs use another tuning. What changes is where the notes are; what stays is everything about intervals within " +
                "the strings you didn't retune.\n\n" +
                "Half step down (E♭ standard): every string a half step lower; shapes the same, everything sounds a half step lower. " +
                "Drop D: only the lowest string down a whole step to D; power chords on the two lowest strings become one finger " +
                "across them. D standard: everything a whole step down. Open G and open D: the open strings make a chord, so one " +
                "finger across all strings plays a major chord.",
                null),
            b.Read("drop", "Drop D",
                "In drop D the lowest string is a fifth below the next one (D to A), so the root and fifth lie at the same fret: one " +
                "finger flat across the two (or three) lowest strings is a power chord. The fret names it: fret 0 D5, fret 2 E5, " +
                "fret 5 G5.",
                null),
        };
        if (drop)
        {
            var chart = b.Guitar.Chart(90);
            int[] frets = [0, 3, 5, 3, 0, 7, 5, 3];
            for (var k = 0; k < frets.Length * 2; k++)
            {
                var f = frets[k % frets.Length];
                chart.Chord(k * 0.5 + (k / 8) * 0, $"{c.NoteName(0, f)}5", [f, f, f, .. Enumerable.Repeat(-1, c.Strings - 3)], [f == 0 ? -1 : 1, f == 0 ? -1 : 1, f == 0 ? -1 : 1, .. Enumerable.Repeat(-1, c.Strings - 3)], 0.5);
            }
            steps.Add(b.Try("try.drop", "One finger", "Your {instrument} is in a drop tuning: power chords with one finger flat across the three lowest strings.", b.Exercise(chart, Common.Hands)));
        }
        steps.Add(b.Quiz("quiz", "Which chord?", "Work it out from the tuning.", 6, (random, i) =>
        {
            var fret = random.Next(8);
            var name = Notes.PitchClass(2 + fret, (2 + fret) % 12 is 3 or 8 or 10, signs: true) + "5";
            var right = Text.Of(name);
            var wrong = new[] { 1, 2, -1, 5, 7 }.Select(d => Notes.PitchClass(2 + fret + d, (2 + fret + d) % 12 is 3 or 8 or 10, signs: true) + "5").Distinct().Where(x => x != name).Shuffled(random).Take(3).Select(Text.Of);
            var (options, correct) = Shuffle(random, right, wrong);
            return new Question(b.Ask("drop", "In drop D, one finger across the three lowest strings at fret {fret} plays…", Arg("fret", fret)), new Choose(options, correct));
        }));
        return steps;
    }

    public static IReadOnlyList<Step> Modulation(LessonBuilder b)
    {
        (string Name, int Shift, bool ToMinor)[] kinds =
            [("No change", 0, false), ("Up a half step", 1, false), ("Up a whole step", 2, false), ("To the relative minor", 9, true)];
        return
        [
            b.Read("what", "Changing key",
                "A modulation moves a song to another key partway through. The classic pop lift: the last chorus up a half or whole " +
                "step, everything the same but brighter. A softer move: to the relative minor (same notes, another home) for a " +
                "verse, or to the parallel minor (same root) for a darker turn.\n\n" +
                "RiffRind finds the key of each section; when a section's key differs from the song's, that's a key change."),
            b.Quiz("ear", "Did it change?", "A progression plays twice. Did the second time move?", 8, (random, i) =>
            {
                int[] tonics = [7, 0, 2, 9];
                var key = new MusicalKey(tonics[random.Next(tonics.Length)], false);
                var k = random.Next(kinds.Length);
                var second = kinds[k].ToMinor ? key.Relative : new MusicalKey((key.Tonic + kinds[k].Shift) % 12, false);
                var chords = Prog(key, "I IV V I").Concat(second.Minor ? Prog(second, "i iv v i") : Prog(second, "I IV V I")).ToArray();
                Text[] options = [.. kinds.Select((x, j) => b.T("kind" + j, x.Name))];
                return new Question(b.Ask("which", "What happened the second time?"), new Choose(options, k), Sound(b, chords, 120), Ear: true);
            }),
        ];
    }
}
