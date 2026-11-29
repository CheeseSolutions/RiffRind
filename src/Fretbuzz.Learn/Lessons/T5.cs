using Fretbuzz.Music;
using Fretbuzz.Songs;
using static Fretbuzz.Learn.LessonBuilder;
using static Fretbuzz.Learn.Lessons.Common;

namespace Fretbuzz.Learn.Lessons;

/// <summary>
/// Theory unit 5: scales and keys (docs/learn.md §4, T5). Scales are placed by <see cref="ScaleShapes"/> for the
/// player's tuning, rooted where the lowest string has the root low on the neck, so the same lesson works on any
/// instrument.
/// </summary>
internal static class T5
{
    private static readonly int[] Major = [0, 2, 4, 5, 7, 9, 11];
    private static readonly int[] Minor = [0, 2, 3, 5, 7, 8, 10];
    private static readonly int[] MinorPenta = [0, 3, 5, 7, 10];
    private static readonly int[] MajorPenta = [0, 2, 4, 7, 9];
    private static readonly int[] Blues = [0, 3, 5, 6, 7, 10];

    /// <summary>Scale exercises: fret numbers, the scale's outlines on the highway, no chord names.</summary>
    internal static readonly LessonView ScaleView = new() { Theory = true, ScalePositions = true, ScaleDegrees = true, FretNumbers = true, GhostHands = true, FingerNumbers = true };

    /// <summary>The pitch class at fret <paramref name="fret"/> of the lowest string: a root that puts the shapes low on the neck.</summary>
    internal static int RootAt(LessonContext c, int fret) => (c.Tuning[0] + fret) % 12;

    internal static string Name(int pitchClass, bool flats = false) => Notes.PitchClass(pitchClass, flats, signs: true);

    /// <summary>
    /// A shape played up and back down in eighths from <paramref name="beat"/>, one finger per fret from its lowest
    /// fret (open strings unfingered); returns the beat after it.
    /// </summary>
    internal static double ShapeRun(ChartBuilder chart, double beat, ScaleShape shape, bool down = true, double step = 0.5)
    {
        var c = chart.Context;
        var low = Math.Max(1, shape.LowFret);
        chart.Hand(beat, low);
        var up = shape.Notes.OrderBy(n => c.Pitch(n.String, n.Fret)).ToList();
        var notes = down ? [.. up, .. Enumerable.Reverse(up).Skip(1)] : up;
        foreach (var n in notes)
        {
            chart.Note(beat, n.String, n.Fret, step, Finger(n.Fret, low));
            beat += step;
        }
        return beat;
    }

    private static int Finger(int fret, int low) => fret == 0 ? -1 : Math.Clamp(fret - low + 1, 1, 4);

    /// <summary>A shape's notes on the neck, labelled by degree (roots gold).</summary>
    internal static NeckFigure ShapeFigure(LessonBuilder b, ScaleShape shape, IReadOnlyList<int> scale, Song? sound = null, bool names = false)
    {
        var c = b.Context;
        var root = (c.Pitch(shape.Notes[0].String, shape.Notes[0].Fret) - shape.Notes[0].Interval + 120) % 12;
        var flats = new MusicalKey(root, scale.Contains(3)).PrefersFlats;
        return new NeckFigure(Math.Max(12, shape.HighFret + 2),
            [.. shape.Notes.Select(n => new FigureDot(n.String, n.Fret,
                names ? Notes.PitchClass(c.Pitch(n.String, n.Fret), flats, signs: true) : ScaleShapes.Degree(n.Interval, scale),
                n.Interval == 0 ? DotKind.Root : DotKind.Note))], Sound: sound);
    }

    /// <summary>The shape with only its roots named: the player works out the rest.</summary>
    private static NeckFigure Unlabelled(NeckFigure figure) => figure with { Dots = [.. figure.Dots.Select(d => d.Kind == DotKind.Root ? d : d with { Label = "" })] };

    /// <summary>A quiz: play degree X of a scale (any octave); the place in the shape is shown after a miss.</summary>
    private static QuizStep PlayDegrees(LessonBuilder b, string title, string body, int root, string scaleName, IReadOnlyList<int> scale, ScaleShape shape, int count = 8)
    {
        var c = b.Context;
        return b.Quiz("find", title, body, count, (random, i) =>
        {
            var interval = scale[1 + random.Next(scale.Count - 1)];
            var at = shape.Notes.First(n => n.Interval == interval);
            return new Question(b.Ask("degree", "Play the {degree} of {root} {scale}.", Arg("degree", ScaleShapes.Degree(interval, scale)), Arg("root", Name(root)), Arg("scale", scaleName)),
                new PlayNote(c.Pitch(at.String, at.Fret), true, (at.String, at.Fret)), Figure: Unlabelled(ShapeFigure(b, shape, scale)));
        });
    }

    // T5.1 ---------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> WhatIs(LessonBuilder b)
    {
        var c = b.Context;
        // C major along a string where C is within the first three frets.
        var s = Enumerable.Range(0, Math.Min(3, c.Strings)).First(x => c.FretOf(x, 0) <= 3);
        var f = c.FretOf(s, 0);
        var frets = Major.Append(12).Select(i => f + i).ToArray();
        var chart = b.Chart(70);
        chart.Hand(0, Math.Max(1, f));
        var beat = 0.0;
        foreach (var fret in frets) chart.Note(beat++, s, fret, 1);
        foreach (var fret in frets.Reverse().Skip(1)) chart.Note(beat++, s, fret, 1);
        var cMajor = Scale.All.First(x => x.Name == "major");
        var keys = new[] { 0, 7, 2, 9, 4, 5 };
        return
        [
            b.Read("scale", "A set of notes with a home",
                "A scale is a set of notes, in order, with one of them as home: the root. A melody in that scale keeps coming back " +
                "to it and sounds finished there.\n\n" +
                "The major scale is the one the others are measured against. From its root it goes up in whole and half steps: " +
                "W W H W W W H. From C that is C D E F G A B C, no sharps or flats at all.",
                Reference.ScaleStrip(b, 0, cMajor)),
            b.Read("string", "On one string",
                "On one string the steps are plain to see: a whole step is two frets, a half step one. C major on the {str} " +
                "string: {frets}.\n\n" +
                "Count it out: two, two, one, two, two, two, one.",
                new NeckFigure(Math.Max(13, frets[^1] + 1), [.. frets.Select((x, i) => new FigureDot(s, x, ScaleShapes.Degree(Major[i % 7]), i % 7 == 0 ? DotKind.Root : DotKind.Note))], Lit: [s],
                    Sound: b.Sound([.. frets.Select(x => (s, x))], 100, 1)),
                Arg("str", c.StringName(s)), Arg("frets", string.Join(" ", frets))),
            b.Watch("watch", "Up and back", "C major along the {str} string, up an octave and back.", b.Exercise(chart, Drill), Arg("str", c.StringName(s))),
            b.Try("try", "Your turn", "Count the steps as you go: whole, whole, half…", b.Exercise(chart, Drill)),
            b.Quiz("quiz", "Which note?", "Walk the steps from the root: W W H W W W H.", 6, (random, i) =>
            {
                var key = new MusicalKey(keys[random.Next(keys.Length)], false);
                var degree = 2 + random.Next(6);
                var spelled = Harmony.Spelled(key);
                var right = Text.Of(spelled[degree - 1]);
                var wrong = Enumerable.Range(0, 12).Select(pc => Notes.PitchClass((key.Tonic + pc) % 12, key.PrefersFlats, signs: true))
                    .Where(n => !spelled.Contains(n) || n != spelled[degree - 1]).Where(n => n != spelled[degree - 1]).OrderBy(_ => random.Next()).Take(3).Select(Text.Of);
                var (options, correct) = Shuffle(random, right, wrong);
                return new Question(b.Ask("which", "What is note {n} of {key}?", Arg("n", degree), Arg("key", key.Name())), new Choose(options, correct),
                    Figure: Reference.ScaleStrip(b, key.Tonic, cMajor) with { Notes = [.. spelled.Select((x, k) => k == 0 ? x : "?"), spelled[0]] });
            }),
        ];
    }

    // T5.2 ---------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> OnePosition(LessonBuilder b)
    {
        var c = b.Context;
        var root = RootAt(c, 3);
        var shape = ScaleShapes.For(c.Tuning, root, Major)[0];
        var chart = b.Chart(70);
        var beat = ShapeRun(chart, 0, shape);
        ShapeRun(chart, Math.Ceiling(beat) + 1, shape);
        var key = new MusicalKey(root, false);
        return
        [
            b.Read("degrees", "Degrees 1 to 7",
                "Each note of a scale has a number, its degree: the root is 1, then 2, 3, 4, 5, 6, 7 and 1 again an octave up. " +
                "Degrees don't care about the key: the 5 of any major scale is a fifth above its root.\n\n" +
                "Thinking in degrees is what lets you move everything to another key later.",
                Reference.ScaleStrip(b, root, Scale.All.First(x => x.Name == "major"))),
            b.Read("box", "One position",
                "Here is {key} in one position, the hand over frets {from}–{to}, one finger per fret: every note from the root on " +
                "the {s0} string up two octaves where the strings reach. The gold dots are the roots: start and end there.",
                ShapeFigure(b, shape, Major, b.Sound([.. shape.Notes.OrderBy(n => c.Pitch(n.String, n.Fret)).Select(n => (n.String, n.Fret))], 120, 0.5)),
                Arg("key", key.Name()), Arg("from", shape.LowFret), Arg("to", shape.HighFret)),
            b.Watch("watch", "Up and down", "The scale from the lowest root up and back, twice.", b.Exercise(chart, ScaleView)),
            b.Try("try", "Your turn", "Slowly, one finger per fret. Say the degrees as you play.", b.Exercise(chart, ScaleView)),
            PlayDegrees(b, "Find the degree", "Play the degree asked for, anywhere: the shape is shown to help.", root, "major", Major, shape),
        ];
    }

    // T5.3 ---------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> Keys(LessonBuilder b)
    {
        int[] simple = [0, 7, 2, 9, 4, 5, 10];
        return
        [
            b.Read("key", "A scale with a home",
                "A song in G major uses the notes of the G major scale, and G sounds like home: it often ends there. That is its key. " +
                "Other notes can come and go, but the key is where the music lives.\n\n" +
                "Each key has its own sharps or flats: G major has one sharp (F♯), D major two, F major one flat. Written music " +
                "puts them at the start of every line: the key signature.",
                Reference.Key(b, new MusicalKey(7, false))),
            b.Read("circle", "The circle of fifths",
                "Going round the circle clockwise, each key is a fifth above the last and has one more sharp: C, G, D, A, E… " +
                "Anticlockwise, one more flat: F, B♭, E♭…\n\n" +
                "Neighbours on the circle share all but one note, so songs move easily between them. The lit chords are the key's " +
                "own: the next lessons are about them.",
                Reference.Key(b, new MusicalKey(2, false))),
            b.Read("app", "Keys in your songs",
                "Fretbuzz works out the key of every song and section from its notes and shows it with the chord names (Profiles → " +
                "Music theory). When a song's key is shown, its scale is the first place to look for its notes."),
            b.Quiz("quiz", "In the key or not?", "Is the note in the key's scale?", 8, (random, i) =>
            {
                var key = new MusicalKey(simple[random.Next(simple.Length)], false);
                var inKey = random.Next(2) == 0;
                var notes = Harmony.NotesOf(key);
                var pc = inKey ? notes[1 + random.Next(6)] : Enumerable.Range(0, 12).Where(x => !notes.Contains(x)).ElementAt(random.Next(5));
                Text[] options = [b.Shared("yes", "Yes"), b.Shared("no", "No")];
                return new Question(b.Ask("inkey", "Is {note} in {key}?", Arg("note", Harmony.Spell(key, pc)), Arg("key", key.Name())), new Choose(options, inKey ? 0 : 1));
            }),
            b.Quiz("signature", "How many sharps or flats?", "Count round the circle of fifths from C.", 6, (random, i) =>
            {
                var key = new MusicalKey(simple[random.Next(simple.Length)], false);
                var n = Harmony.Signature(key);
                string Words(int x) => Reference.SignatureWords(new MusicalKey(Harmony.Fifths[(x + 12) % 12], false)).Split(" (")[0];
                var right = Text.Of(Words(n));
                var wrong = new[] { -2, -1, 0, 1, 2, 3, 4 }.Where(x => x != n).OrderBy(_ => random.Next()).Take(3).Select(x => Text.Of(Words(x)));
                var (options, correct) = Shuffle(random, right, wrong);
                return new Question(b.Ask("howmany", "How many sharps or flats has {key}?", Arg("key", key.Name())), new Choose(options, correct));
            }),
        ];
    }

    // T5.4 ---------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> MinorPentatonic(LessonBuilder b)
    {
        var c = b.Context;
        var root = RootAt(c, 5);
        var open = RootAt(c, 0);
        var shape = ScaleShapes.For(c.Tuning, root, MinorPenta)[0];
        var low = ScaleShapes.For(c.Tuning, open, MinorPenta)[0];
        var box = b.Chart(70);
        var beat = ShapeRun(box, 0, shape);
        ShapeRun(box, Math.Ceiling(beat) + 1, shape);
        var lowBox = b.Chart(70);
        beat = ShapeRun(lowBox, 0, low);
        ShapeRun(lowBox, Math.Ceiling(beat) + 1, low);
        // Call and response: a phrase up from the root, answered by one that falls back to it.
        var lick = b.Chart(80);
        var byPitch = shape.Notes.OrderBy(n => c.Pitch(n.String, n.Fret)).ToList();
        lick.Hand(0, shape.LowFret);
        for (var round = 0; round < 2; round++)
        {
            var at = round * 8.0;
            int[] call = [0, 1, 2, 1, 2, 3], answer = [4, 3, 2, 1, 0];
            for (var k = 0; k < call.Length; k++) lick.Note(at + k * 0.5, byPitch[call[k]].String, byPitch[call[k]].Fret, 0.5, Finger(byPitch[call[k]].Fret, shape.LowFret));
            for (var k = 0; k < answer.Length; k++) lick.Note(at + 4 + k * 0.5, byPitch[answer[k]].String, byPitch[answer[k]].Fret, k == answer.Length - 1 ? 1.5 : 0.5, Finger(byPitch[answer[k]].Fret, shape.LowFret));
        }
        var scale = Scale.All.First(x => x.Name == "minor pentatonic");
        return
        [
            b.Read("what", "The workhorse",
                "Five notes: 1 ♭3 4 5 ♭7. Leave out the two notes of the minor scale that clash most easily and what is left " +
                "can hardly sound wrong over a rock or blues song. Most riffs and solos you know live here.\n\n" +
                "Its degrees: the minor third (♭3) and minor seventh (♭7) give it its bluesy edge.",
                Reference.ScaleStrip(b, root, scale)),
            b.Read("box", "Box 1",
                "On the neck it falls into a box: two notes on every string, the hand over four frets. Box 1 starts on the root on " +
                "the {s0} string, here {root} at the 5th fret. The roots are gold; the same box at the nut is {open} minor pentatonic.",
                ShapeFigure(b, shape, MinorPenta, b.Sound([.. byPitch.Select(n => (n.String, n.Fret))], 120, 0.5)),
                Arg("root", Name(root)), Arg("open", Name(open))),
            b.Try("try", "Box 1", "Up and down, one finger per fret: first finger at fret 5, the third or fourth for the higher note.", b.Exercise(box, ScaleView)),
            b.Try("open", "At the nut", "The same box with the open strings: {open} minor pentatonic.", b.Exercise(lowBox, ScaleView), Arg("open", Name(open))),
            b.Try("lick", "Call and response", "A phrase that climbs, an answer that comes home to the root.", b.Exercise(lick, ScaleView)),
            PlayDegrees(b, "Find the degree", "Play the degree asked for, any octave.", root, "minor pentatonic", MinorPenta, shape, 6),
        ];
    }

    // T5.5 ---------------------------------------------------------------------------------------------------------

    /// <summary>A scale's notes from its home up an octave, ending on the home's chord: the ending decides where home is.</summary>
    private static Song HomeRun(LessonBuilder b, int home, bool minor, IReadOnlyList<(int String, int Fret)> notes)
    {
        var chart = b.Phrase(90);
        for (var i = 0; i < notes.Count; i++) chart.Note(i, notes[i].String, notes[i].Fret, 1);
        chart.Chord(notes.Count, new ChordSymbol(home, minor ? ChordQuality.All[1] : ChordQuality.Major), 3);
        return b.Sound(chart);
    }

    public static IReadOnlyList<Step> NaturalMinor(LessonBuilder b)
    {
        var c = b.Context;
        var major = RootAt(c, 3);
        var minor = (major + 9) % 12;
        var shape = ScaleShapes.For(c.Tuning, minor, Minor)[0];
        var chart = b.Chart(70);
        var beat = ShapeRun(chart, 0, shape);
        beat = ShapeRun(chart, Math.Ceiling(beat) + 1, shape);
        // Over a drone of the minor root: it is home.
        chart.Scale(minor, Minor, "natural minor").Drone(0, minor, Math.Ceiling(beat / 4) * 4);
        var key = new MusicalKey(major, false);
        // The same seven notes from each home, one octave, over a drone of that home.
        var majorRun = ScaleShapes.For(c.Tuning, major, Major)[0].Notes.OrderBy(n => c.Pitch(n.String, n.Fret)).Take(8).Select(n => (n.String, n.Fret)).ToList();
        var minorRun = shape.Notes.OrderBy(n => c.Pitch(n.String, n.Fret)).Take(8).Select(n => (n.String, n.Fret)).ToList();
        var droneMajor = HomeRun(b, major, false, majorRun);
        var droneMinor = HomeRun(b, minor, true, minorRun);
        return
        [
            b.Read("what", "The minor scale",
                "The natural minor scale is 1 2 ♭3 4 5 ♭6 ♭7: the minor pentatonic with the 2 and ♭6 filled in. Steps: W H W W H W W. " +
                "It sounds darker and more serious than the major scale.",
                Reference.ScaleStrip(b, minor, Scale.All.First(x => x.Name == "natural minor"))),
            b.Read("relative", "Same notes, another home",
                "{minor} minor has exactly the notes of {major} major, starting from the 6th. They are relative keys: the same " +
                "notes, a different home. The relative minor is three half steps below the major's root.\n\n" +
                "Hear the scale from {major} ending on its chord; on the next page the same notes from {minor}: where they end decides " +
                "where home is.",
                new KeyFigure(new MusicalKey(minor, true), null, droneMajor),
                Arg("minor", Name(minor)), Arg("major", Name(major))),
            b.Read("drone", "Home on {minor}", "The same notes from {minor}, ending on {minor}'s chord: now they sound minor.",
                ShapeFigure(b, shape, Minor, droneMinor) with { MarkTimes = At(90, Enumerable.Range(0, 8).Select(i => (double)i)) },
                Arg("minor", Name(minor))),
            b.Try("try", "{minor} minor", "The natural minor in one position, from the root up and back, over a drone of {minor}.", b.Exercise(chart, ScaleView), Arg("minor", Name(minor))),
            b.Quiz("quiz", "Relative keys", "Major to its relative minor and back: three half steps.", 8, (random, i) =>
            {
                var toMinor = random.Next(2) == 0;
                var k = new MusicalKey(random.Next(12), !toMinor);
                var answer = k.Relative;
                var right = Text.Of(answer.Name());
                var wrong = new[] { 2, 4, 5, 7, 10 }.OrderBy(_ => random.Next()).Take(3).Select(d => Text.Of(new MusicalKey((answer.Tonic + d) % 12, answer.Minor).Name()));
                var (options, correct) = Shuffle(random, right, wrong);
                return new Question(b.Ask("relative", "What is the relative {kind} of {key}?", Arg("kind", toMinor ? "minor" : "major"), Arg("key", k.Name())), new Choose(options, correct));
            }),
        ];
    }

    // T5.6 ---------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> MajorPentatonic(LessonBuilder b)
    {
        var c = b.Context;
        var minor = RootAt(c, 5);
        var major = (minor + 3) % 12;
        // The relative minor's box 1, its degrees counted from the major root.
        var box = ScaleShapes.For(c.Tuning, minor, MinorPenta)[0];
        var shape = box with { Notes = [.. box.Notes.Select(n => n with { Interval = (n.Interval + 9) % 12 })] };
        var byPitch = shape.Notes.OrderBy(n => c.Pitch(n.String, n.Fret)).ToList();
        var firstRoot = byPitch.FindIndex(n => n.Interval == 0);
        var chart = b.Chart(70);
        chart.Hand(0, shape.LowFret).Scale(major, MajorPenta, "major pentatonic");
        var beat = 0.0;
        // From the major root up to the top, back down to the root.
        var from = byPitch.Skip(firstRoot).ToList();
        foreach (var n in from.Concat(Enumerable.Reverse(from).Skip(1)))
        {
            chart.Note(beat, n.String, n.Fret, 0.5, Finger(n.Fret, shape.LowFret));
            beat += 0.5;
        }
        // A country-ish lick: 6 slid up to the root, 2 3, then 5 down to 3 and home.
        var lick = b.Chart(80);
        lick.Hand(0, shape.LowFret).Scale(major, MajorPenta, "major pentatonic");
        var six = byPitch.Skip(firstRoot).First(n => n.Interval == 9);
        var line = byPitch.Skip(firstRoot).Where(n => n.Interval is 0 or 2 or 4 or 7).Take(5).ToList();
        for (var round = 0; round < 2; round++)
        {
            var at = round * 8.0;
            var seq = new[] { line[1], line[2], line[3], line[2], line[1], line[0] };
            for (var k = 0; k < seq.Length; k++) lick.Note(at + k * 0.5, seq[k].String, seq[k].Fret, k == seq.Length - 1 ? 2 : 0.5, Finger(seq[k].Fret, shape.LowFret));
            // The 6 rises a third to the root above it.
            var home = byPitch.First(n => n.Interval == 0 && c.Pitch(n.String, n.Fret) > c.Pitch(six.String, six.Fret));
            lick.Note(at + 5, six.String, six.Fret, 1, Finger(six.Fret, shape.LowFret)).Note(at + 6, home.String, home.Fret, 1.5, Finger(home.Fret, shape.LowFret));
        }
        return
        [
            b.Read("what", "The other home",
                "The major pentatonic is 1 2 3 5 6: the major scale without its 4 and 7. It is bright and open: country, pop and " +
                "a lot of classic rock solos.\n\n" +
                "Its notes are the relative minor pentatonic's. {major} major pentatonic and {minor} minor pentatonic share every note.",
                Reference.ScaleStrip(b, major, Scale.All.First(x => x.Name == "major pentatonic")), Arg("major", Name(major)), Arg("minor", Name(minor))),
            b.Read("box", "The same box",
                "So the box you know from {minor} minor pentatonic is {major} major pentatonic too: only the home moves. Now the gold " +
                "roots are {major}: start and end there and the same notes sound bright.",
                ShapeFigure(b, shape, MajorPenta), Arg("major", Name(major)), Arg("minor", Name(minor))),
            b.Try("try", "From the major root", "Up from {major} and back to it: the box with a brighter home.", b.Exercise(chart, ScaleView), Arg("major", Name(major))),
            b.Try("lick", "A country-ish lick", "Round the major root, the 6 leading back home.", b.Exercise(lick, ScaleView)),
            b.Quiz("quiz", "Which major?", "Major and minor pentatonic with the same notes: the major's root is three half steps up.", 6, (random, i) =>
            {
                var m = random.Next(12);
                var answer = (m + 3) % 12;
                var right = Text.Of(Name(answer, new MusicalKey(answer, false).PrefersFlats) + " major pentatonic");
                var wrong = new[] { 9, 5, 7, 2 }.OrderBy(_ => random.Next()).Take(3).Select(d => Text.Of(Name((m + d) % 12, new MusicalKey((m + d) % 12, false).PrefersFlats) + " major pentatonic"));
                var (options, correct) = Shuffle(random, right, wrong);
                return new Question(b.Ask("which", "Which major pentatonic has the notes of {minor} minor pentatonic?", Arg("minor", Name(m, new MusicalKey(m, true).PrefersFlats))), new Choose(options, correct));
            }),
        ];
    }

    // T5.7 ---------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> BluesScale(LessonBuilder b)
    {
        var c = b.Context;
        var root = RootAt(c, 5);
        var shape = ScaleShapes.For(c.Tuning, root, MinorPenta)[0];
        var blues = ScaleShapes.For(c.Tuning, root, Blues)[0];
        var byPitch = shape.Notes.OrderBy(n => c.Pitch(n.String, n.Fret)).ToList();
        // The 4 on the third string up: bent a half step it is the blue note, then released and down to the root.
        var four = byPitch.Skip(4).First(n => n.Interval == 5);
        var lower = byPitch.Where(n => c.Pitch(n.String, n.Fret) < c.Pitch(four.String, four.Fret)).ToList();
        var lick = b.Chart(70);
        lick.Hand(0, shape.LowFret);
        for (var round = 0; round < 2; round++)
        {
            var at = round * 8.0;
            lick.Note(at, four.String, four.Fret, 2, 3).Bend((0, 0), (0.5, 1), (1.4, 1), (1.9, 0));
            // Down the box to the first root below.
            var down = Enumerable.Reverse(lower).ToList();
            down = down.Take(down.FindIndex(n => n.Interval == 0) + 1).ToList();
            for (var k = 0; k < down.Count; k++) lick.Note(at + 2 + k, down[k].String, down[k].Fret, k == down.Count - 1 ? 2 : 1, Finger(down[k].Fret, shape.LowFret));
        }
        var run = b.Chart(70);
        var beat = ShapeRun(run, 0, blues);
        var sound = b.Phrase(70).Note(0, four.String, four.Fret, 2).Bend((0, 0), (0.5, 1), (1.5, 1));
        return
        [
            b.Read("what", "The blue note",
                "Add one note to the minor pentatonic, the ♭5, and you have the blues scale: 1 ♭3 4 ♭5 5 ♭7. The ♭5 is the blue " +
                "note: it sounds wrong held, right passed through or bent into. Pass it on the way between 4 and 5.",
                Reference.ScaleStrip(b, root, Scale.All.First(x => x.Name == "blues"))),
            b.Read("box", "In box 1",
                "In box 1 the ♭5 ({blue}) sits between the 4 and the 5, a fret above the 4. Blues players often bend the 4 up a " +
                "half step instead: that is the blue note too. Hear it bent.",
                ShapeFigure(b, blues, Blues, b.Sound(sound)), Arg("blue", Name(root + 6, true))),
            b.Read("major", "Major blues",
                "The major blues scale is the major pentatonic with a ♭3 added: 1 2 ♭3 3 5 6. The ♭3 slides or hammers up into the " +
                "3, the sound of country and blues rock in a major key. Many solos move between the two."),
            b.Try("run", "The blues scale", "Box 1 with the blue notes, up and down.", b.Exercise(run, ScaleView)),
            b.Try("lick", "Into the blue note", "Bend the 4 up a half step, let it down, and walk down to the root.", b.Exercise(lick, ScaleView)),
            b.Quiz("quiz", "The blue note", "The blue note is a ♭5: six half steps above the root.", 6, (random, i) =>
            {
                var r = random.Next(12);
                var right = Text.Of(Name(r + 6, true));
                var wrong = new[] { 5, 7, 3, 10 }.OrderBy(_ => random.Next()).Take(3).Select(d => Text.Of(Name(r + d, true)));
                var (options, correct) = Shuffle(random, right, wrong);
                return new Question(b.Ask("blue", "What is the blue note in {root} blues?", Arg("root", Name(r, new MusicalKey(r, true).PrefersFlats))), new Choose(options, correct));
            }),
        ];
    }

    // T5.8 ---------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> FiveBoxes(LessonBuilder b)
    {
        var c = b.Context;
        var root = RootAt(c, 0);
        var shapes = ScaleShapes.For(c.Tuning, root, MinorPenta).Where(s => s.HighFret <= 15).ToList();
        var all = b.Chart(70);
        var beat = 0.0;
        foreach (var shape in shapes) beat = Math.Ceiling(ShapeRun(all, beat, shape, down: false)) + 1;
        // A backing loop under it: i, ♭VII, ♭VI, ♭VII, a bar each.
        all.Scale(root, MinorPenta, "minor pentatonic");
        ChordSymbol[] loop =
        [
            new(root, ChordQuality.Find("m")!), new((root + 10) % 12, ChordQuality.Major),
            new((root + 8) % 12, ChordQuality.Major), new((root + 10) % 12, ChordQuality.Major),
        ];
        for (var bar = 0; bar * 4 < beat; bar++) all.Backing(bar * 4, loop[bar % 4], 4);
        // Box 1 into box 2: up box 1, slide up the top string into box 2, down box 2.
        var join = b.Chart(70);
        beat = ShapeRun(join, 0, shapes[0], down: false);
        var two = shapes[1].Notes.OrderByDescending(n => c.Pitch(n.String, n.Fret)).ToList();
        join.Hand(beat, shapes[1].LowFret);
        foreach (var n in two)
        {
            join.Note(beat, n.String, n.Fret, 0.5, Finger(n.Fret, shapes[1].LowFret));
            beat += 0.5;
        }
        var everywhere = ScaleShapes.Everywhere(c.Tuning, root, MinorPenta, 15);
        return
        [
            b.Read("what", "Five boxes, one scale",
                "Box 1 is one of five. Each box starts on the next note of the scale on the {s0} string; box 5 leads into box 1 again " +
                "an octave up. Together they cover the neck, and the notes of each box's top half are the next one's bottom half.\n\n" +
                "Here is {root} minor pentatonic over the whole neck: box 1 at the nut, then up.",
                new NeckFigure(16, [.. everywhere.Select(n => new FigureDot(n.String, n.Fret, ScaleShapes.Degree(n.Interval), n.Interval == 0 ? DotKind.Root : DotKind.Note))]),
                Arg("root", Name(root))),
            b.Read("two", "Box 2",
                "Box 2 starts on the ♭3 on the {s0} string. Learn it from its roots: they are where box 1's top roots were, now under " +
                "the first finger.",
                ShapeFigure(b, shapes[1], MinorPenta)),
            b.Try("join", "Box 1 into box 2", "Up box 1, shift up, down box 2.", b.Exercise(join, ScaleView)),
            b.Watch("watch", "All five", "Each box up in turn, the hand moving up the neck, over a backing loop in {root} minor.", b.Exercise(all, ScaleView), Arg("root", Name(root))),
            b.Try("all", "Your turn", "All five boxes, one after another. Slow is fine.", b.Exercise(all, ScaleView)),
            b.Quiz("quiz", "Which box?", "Each box starts on the next note of the scale on the lowest string.", 5, (random, i) =>
            {
                var k = random.Next(5);
                string[] starts = ["1", "♭3", "4", "5", "♭7"];
                Text[] options = [.. Enumerable.Range(1, 5).Select(x => b.Shared("box" + x, "Box " + x))];
                return new Question(b.Ask("box", "Which box starts on the {degree} on the lowest string?", Arg("degree", starts[k])), new Choose(options, k));
            }),
        ];
    }

    // T5.9 ---------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> Caged(LessonBuilder b)
    {
        var c = b.Context;
        var root = RootAt(c, 3);
        var shapes = ScaleShapes.For(c.Tuning, root, Major).Where(s => s.HighFret <= 15).ToList();
        var standard = ScaleShapes.IsStandardSix(c.Tuning);
        var chart = b.Chart(70);
        var beat = ShapeRun(chart, 0, shapes[0], down: false);
        // Joined: the second shape down from its top.
        var top = shapes[1].Notes.OrderByDescending(n => c.Pitch(n.String, n.Fret)).ToList();
        chart.Hand(beat, shapes[1].LowFret);
        foreach (var n in top)
        {
            chart.Note(beat, n.String, n.Fret, 0.5, Finger(n.Fret, shapes[1].LowFret));
            beat += 0.5;
        }
        var each = b.Chart(70);
        beat = 0;
        foreach (var shape in shapes) beat = Math.Ceiling(ShapeRun(each, beat, shape, down: false)) + 1;
        var key = new MusicalKey(root, false);
        return
        [
            b.Read("what", "Five shapes",
                "Like the pentatonic, the major scale has five shapes that tile the neck. On a guitar they are named after the open " +
                "chords hiding in them: C, A, G, E and D, the CAGED system. Each shape holds a chord shape, and the scale is " +
                "built around it.\n\n" +
                "Here is the first: {key} around its {first} shape, the root on the {s0} string.",
                ShapeFigure(b, shapes[0], Major), Arg("key", key.Name()), Arg("first", standard ? "E" : "first")),
            b.Read("next", "The next shape up",
                "The next shape starts where the first one's upper notes are. Two or three notes on each string; the hand moves up a " +
                "few frets. The roots are the landmarks: find them first, the rest falls around them.",
                ShapeFigure(b, shapes[1], Major)),
            b.Try("join", "Two shapes joined", "Up the first shape, shift, down the next one.", b.Exercise(chart, ScaleView)),
            b.Watch("watch", "Up the neck", "Every shape of {key} in turn.", b.Exercise(each, ScaleView), Arg("key", key.Name())),
            PlayDegrees(b, "Find the degree", "Play the degree asked for, in any shape.", root, "major", Major, shapes[0]),
        ];
    }

    // T5.10 --------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> FindingKey(LessonBuilder b)
    {
        int[] tonics = [0, 7, 2, 9, 4, 5];
        return
        [
            b.Read("how", "Clues",
                "To find a song's key, look for the clues: the chord it ends on (and often starts on), the chord that feels like " +
                "rest, the lowest notes the bass keeps returning to, and which chords belong together. G, C, D and Em all live in " +
                "G major; if the song rests on Em, it's E minor.\n\n" +
                "Fretbuzz does the same: it weighs every note by how long it sounds and asks which key fits best. Its guess is shown " +
                "with the song; sometimes a song sits between two keys."),
            b.Quiz("chords", "Which key?", "The chords of a song. Which key holds all of them?", 6, (random, i) =>
            {
                var key = new MusicalKey(tonics[random.Next(tonics.Length)], false);
                var chords = Harmony.ChordsOf(key);
                int[] degrees = [0, 3, 4, 5];
                var names = string.Join("  ", degrees.OrderBy(_ => random.Next()).Select(d => Harmony.Spell(key, chords[d].Root) + chords[d].Quality.Suffix));
                var right = Text.Of(key.Name());
                var wrong = new[] { 5, 7, 2, 10 }.OrderBy(_ => random.Next()).Take(3).Select(d => Text.Of(new MusicalKey((key.Tonic + d) % 12, false).Name()));
                var (options, correct) = Shuffle(random, right, wrong);
                return new Question(b.Ask("chords", "{chords}: which key?", Arg("chords", names)), new Choose(options, correct));
            }),
            b.Quiz("ear", "Hear the key", "A progression is played. Where is home?", 6, (random, i) =>
            {
                var key = new MusicalKey(tonics[random.Next(tonics.Length)], random.Next(3) == 0);
                var chords = Harmony.ChordsOf(key);
                ChordSymbol[] played = key.Minor ? [chords[0], chords[5], chords[6], chords[0]] : [chords[0], chords[3], chords[4], chords[0]];
                var right = Text.Of(key.Name());
                var wrong = new List<Text> { Text.Of(key.Relative.Name()) };
                wrong.AddRange(new[] { 5, 7 }.Select(d => Text.Of(new MusicalKey((key.Tonic + d) % 12, key.Minor).Name())));
                var (options, correct) = Shuffle(random, right, wrong);
                return new Question(b.Ask("ear", "Which key is this in?"), new Choose(options, correct), b.Sound(played, 90, 2), Ear: true);
            }),
        ];
    }
}
