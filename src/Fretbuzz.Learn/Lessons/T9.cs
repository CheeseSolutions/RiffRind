using Fretbuzz.Music;
using Fretbuzz.Songs;
using static Fretbuzz.Learn.LessonBuilder;
using static Fretbuzz.Learn.Lessons.Common;

namespace Fretbuzz.Learn.Lessons;

/// <summary>
/// Theory unit 9: modes and more scales (docs/learn.md §4, T9). Each mode is played in a three-notes-per-string shape
/// from its root (<see cref="T10.ThreePerString"/>), over a drone or the chords that bring out its colour.
/// </summary>
internal static class T9
{
    internal static readonly int[] Ionian = [0, 2, 4, 5, 7, 9, 11];
    internal static readonly int[] Dorian = [0, 2, 3, 5, 7, 9, 10];
    internal static readonly int[] Phrygian = [0, 1, 3, 5, 7, 8, 10];
    internal static readonly int[] Lydian = [0, 2, 4, 6, 7, 9, 11];
    internal static readonly int[] Mixolydian = [0, 2, 4, 5, 7, 9, 10];
    internal static readonly int[] Aeolian = [0, 2, 3, 5, 7, 8, 10];
    internal static readonly int[] Locrian = [0, 1, 3, 5, 6, 8, 10];
    internal static readonly int[] HarmonicMinor = [0, 2, 3, 5, 7, 8, 11];
    internal static readonly int[] MelodicMinor = [0, 2, 3, 5, 7, 9, 11];
    internal static readonly int[] PhrygianDominant = [0, 1, 4, 5, 7, 8, 10];

    /// <summary>The seven modes of the major scale, from its 1st note to its 7th.</summary>
    private static readonly (string Name, int[] Intervals)[] Modes =
    [
        ("ionian", Ionian), ("dorian", Dorian), ("phrygian", Phrygian), ("lydian", Lydian),
        ("mixolydian", Mixolydian), ("aeolian", Aeolian), ("locrian", Locrian),
    ];

    private static readonly string[] Ordinals = ["1st", "2nd", "3rd", "4th", "5th", "6th", "7th"];

    /// <summary>A mode's or scale's name as a text every lesson shares.</summary>
    private static Text ModeName(LessonBuilder b, string name) => name switch
    {
        "ionian" => b.Shared("mode.ionian", "Ionian (major)"),
        "aeolian" => b.Shared("mode.aeolian", "Aeolian (natural minor)"),
        _ => b.Shared("mode." + name.Replace(' ', '-'), Reference.Title(name)),
    };

    private static Scale ScaleNamed(string name) => Scale.All.First(s => s.Name == name);

    /// <summary>Whether a scale on <paramref name="root"/> is spelled with flats (as the key it sounds like).</summary>
    private static string Name(int root, IReadOnlyList<int> intervals, int pitchClass) =>
        T5.Name(pitchClass, new MusicalKey(root, intervals.Contains(3)).PrefersFlats);

    /// <summary>The mode's shape from its root at fret <paramref name="fret"/> of the lowest string, up to two octaves above the root.</summary>
    private static List<ShapeNote> Shape(LessonContext c, int root, int[] intervals, int fret)
    {
        var all = T10.ThreePerString(c, root, intervals, 0, fret);
        var top = c.Pitch(all[0].String, all[0].Fret) + 24;
        return [.. all.Where(n => c.Pitch(n.String, n.Fret) <= top)];
    }

    /// <summary>The shape up and back down in eighths from beat 0; returns the beat after it.</summary>
    private static double UpAndDown(ChartBuilder chart, List<ShapeNote> shape)
    {
        var beat = T10.Run(chart, 0, shape, shape);
        beat = T10.Run(chart, beat, shape, Enumerable.Reverse(shape).Skip(1).SkipLast(1));
        var root = shape[0];
        chart.Note(beat, root.String, root.Fret, 2, T10.Finger(shape, root));
        return beat + 2;
    }

    /// <summary>A mode's run over a drone of its root.</summary>
    private static ChartBuilder OverDrone(LessonBuilder b, int root, int[] intervals, string name, int fret, double bpm = 80)
    {
        var chart = b.Chart(bpm).Scale(root, intervals, name);
        var end = UpAndDown(chart, Shape(b.Context, root, intervals, fret));
        chart.Drone(0, root, Math.Ceiling(end / 4) * 4);
        return chart;
    }

    /// <summary>Notes of <paramref name="shape"/> by their place in it (0 the root), each with its length, from beat <paramref name="at"/>.</summary>
    private static double Line(ChartBuilder chart, double at, List<ShapeNote> shape, params (int Index, double Beats)[] notes)
    {
        chart.Hand(at, Math.Max(1, shape.Where(n => n.Fret > 0).Min(n => n.Fret)));
        foreach (var (index, beats) in notes)
        {
            var n = shape[Math.Min(index, shape.Count - 1)];
            chart.Note(at, n.String, n.Fret, beats, T10.Finger(shape, n));
            at += beats;
        }
        return at;
    }

    /// <summary>
    /// The mode's sound for an ear question: its notes up an octave and back, from the root above the lowest string,
    /// over a drone of the root on the lowest string.
    /// </summary>
    internal static Song ModeSound(LessonBuilder b, int root, int[] intervals)
    {
        var c = b.Context;
        var chart = b.Phrase(150);
        var drone = c.FretOf(0, root);
        var start = c.Tuning[1];
        while (((start - root) % 12 + 12) % 12 != 0) start++;
        var pitches = intervals.Append(12).Concat(intervals.Reverse()).Select(i => start + i).ToArray();
        chart.Note(0, 0, drone, pitches.Length * 0.5 + 1);
        for (var k = 0; k < pitches.Length; k++)
        {
            // The highest string that can play it: the lowest fret.
            var s = c.Highest;
            while (s > 1 && pitches[k] < c.Tuning[s]) s--;
            chart.Note(k * 0.5, s, pitches[k] - c.Tuning[s], k == pitches.Length - 1 ? 2 : 0.5);
        }
        return b.Sound(chart);
    }

    /// <summary>An ear question: which of <paramref name="modes"/> is played, on a random root.</summary>
    private static Question ByEar(LessonBuilder b, Random random, (string Name, int[] Intervals)[] modes)
    {
        var k = random.Next(modes.Length);
        var root = (b.Context.Tuning[0] + random.Next(8)) % 12;
        var options = modes.Select(m => ModeName(b, m.Name)).ToArray();
        // The order of the options stays the same: the answer moves, not the list.
        return new Question(b.Ask("ear", "Which is it?"), new Choose(options, k), ModeSound(b, root, modes[k].Intervals), Ear: true);
    }

    /// <summary>A quiz: play degree X of a scale (any octave); the shape is shown with only its roots named.</summary>
    private static QuizStep Degrees(LessonBuilder b, string title, string body, int root, string scaleName, int[] scale, List<ShapeNote> shape, int count = 6)
    {
        var c = b.Context;
        var figure = new NeckFigure(Math.Max(12, shape.Max(n => n.Fret) + 2),
            [.. shape.Select(n => new FigureDot(n.String, n.Fret, n.Interval == 0 ? "1" : "", n.Interval == 0 ? DotKind.Root : DotKind.Note))]);
        return b.Quiz("find", title, body, count, (random, i) =>
        {
            var interval = scale[1 + random.Next(scale.Length - 1)];
            var at = shape.First(n => n.Interval == interval);
            return new Question(b.Ask("degree", "Play the {degree} of {root} {scale}.", Arg("degree", ScaleShapes.Degree(interval, scale)), Arg("root", Name(root, scale, root)), Arg("scale", scaleName)),
                new PlayNote(c.Pitch(at.String, at.Fret), true, (at.String, at.Fret)), Figure: figure);
        });
    }

    // T9.1 ---------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> WhatIs(LessonBuilder b)
    {
        var c = b.Context;
        var parent = T5.RootAt(c, 3);
        var key = new MusicalKey(parent, false);
        var spelled = Harmony.Spelled(key);
        var d = (parent + 2) % 12;
        var chart = OverDrone(b, d, Dorian, "dorian", 5);
        var list = string.Join(", ", Modes.Select((m, i) => $"{spelled[i]} {m.Name}"));
        int[] easy = [0, 7, 2, 9, 4, 5, 10];
        return
        [
            b.Read("same", "Same notes, another home",
                "Play {parent} major from its 2nd note, {d}, up to the next {d}: the same seven notes, but now {d} is home and " +
                "the scale sounds minor. That is a mode: the major scale's notes with another of them as home.\n\n" +
                "Hear {d} dorian, up one octave.",
                Reference.ScaleStrip(b, d, ScaleNamed("dorian")), Arg("parent", spelled[0]), Arg("d", spelled[1])),
            b.Read("seven", "Seven modes",
                "Each note of the major scale gives a mode:\n\n" +
                "1st ionian (the major scale itself)\n2nd dorian\n3rd phrygian\n4th lydian\n5th mixolydian\n" +
                "6th aeolian (the natural minor)\n7th locrian\n\n" +
                "In {parent} major: {list}.",
                null, Arg("parent", spelled[0]), Arg("list", list)),
            b.Read("parallel", "Its own colour",
                "The major scale from another note tells you where a mode's notes are. To hear its colour, compare it with the " +
                "major or minor scale on the same root: dorian is natural minor with a raised 6; phrygian is natural minor with a " +
                "♭2; lydian is major with a ♯4; mixolydian is major with a ♭7; locrian has a ♭2 and a ♭5. That one note is the " +
                "mode's character, and the one to lean on."),
            b.Watch("watch", "Over a drone", "{d} dorian over a drone of {d}: the notes of {parent} major, but home is {d}.", b.Exercise(chart, T5.ScaleView),
                Arg("d", spelled[1]), Arg("parent", spelled[0])),
            b.Try("try", "Your turn", "Up and down over the drone. Lean on the 6, the note that makes it dorian.", b.Exercise(chart, T5.ScaleView)),
            b.Quiz("which", "Which mode?", "The major scale from each of its notes.", 7, (random, i) =>
            {
                var k = random.Next(7);
                var right = ModeName(b, Modes[k].Name);
                var wrong = Enumerable.Range(0, 7).Where(x => x != k).OrderBy(_ => random.Next()).Take(3).Select(x => ModeName(b, Modes[x].Name));
                var (options, correct) = Shuffle(random, right, wrong);
                return new Question(b.Ask("which", "The major scale from its {n} note is…", Arg("n", Ordinals[k])), new Choose(options, correct));
            }),
            b.Quiz("parent", "Whose notes?", "A mode has the notes of the major scale it comes from.", 8, (random, i) =>
            {
                var home = new MusicalKey(easy[random.Next(easy.Length)], false);
                var k = 1 + random.Next(6);
                var root = Harmony.Spell(home, (home.Tonic + Ionian[k]) % 12);
                var right = Text.Of(home.Name());
                var wrong = easy.Where(x => x != home.Tonic).OrderBy(_ => random.Next()).Take(3).Select(x => Text.Of(new MusicalKey(x, false).Name()));
                var (options, correct) = Shuffle(random, right, wrong);
                return new Question(b.Ask("parent", "{root} {mode} has the notes of…", Arg("root", root), Arg("mode", Modes[k].Name)), new Choose(options, correct));
            }),
        ];
    }

    // T9.2 ---------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> DorianMode(LessonBuilder b)
    {
        var c = b.Context;
        var root = T5.RootAt(c, 5);
        var minor = new MusicalKey(root, true);
        var i = new ChordSymbol(root, ChordQuality.Find("m")!);
        var iv = new ChordSymbol((root + 5) % 12, ChordQuality.Major);
        var shape = Shape(c, root, Dorian, 5);
        var loop = b.Chart(80).Scale(root, Dorian, "dorian");
        var end = UpAndDown(loop, shape);
        for (var bar = 0; bar * 4 < end; bar++) loop.Backing(bar * 4, bar % 2 == 0 ? i : iv, 4);
        // A lick over the two chords that leans on the 6 (index 5), the 3rd of the IV.
        var lick = b.Chart(80).Scale(root, Dorian, "dorian");
        for (var round = 0; round < 2; round++)
        {
            var at = round * 16.0;
            at = Line(lick, at, shape, (0, 1), (2, 1), (4, 1), (2, 1));
            at = Line(lick, at, shape, (3, 1), (4, 1), (5, 2));
            at = Line(lick, at, shape, (6, 1), (4, 1), (2, 1), (0, 1));
            Line(lick, at, shape, (5, 4));
            for (var bar = 0; bar < 4; bar++) lick.Backing(round * 16 + bar * 4, bar % 2 == 0 ? i : iv, 4);
        }
        var name = T5.Name(root, minor.PrefersFlats);
        return
        [
            b.Read("what", "Minor with a lift",
                "Dorian is 1 2 ♭3 4 5 6 ♭7: the natural minor with its 6 raised. That one note lifts it: still minor, but warmer " +
                "and less sad. Funk, soul, Santana, a lot of rock and jazz.\n\n" +
                "Hear {r} dorian up one octave.",
                Reference.ScaleStrip(b, root, ScaleNamed("dorian")), Arg("r", name)),
            b.Read("chords", "Its two chords",
                "Its sound lives in two chords: {i} on the root and {iv} a fourth up. A major IV in a minor key holds the dorian 6 " +
                "({six} is its 3rd), so the two together say dorian.\n\n" +
                "Hear {i}, then {iv}.",
                T6.Figure(b, minor, [i, iv]), Arg("i", T6.Named(minor, i)), Arg("iv", T6.Named(minor, iv)), Arg("six", Harmony.Spell(minor, (root + 9) % 12))),
            b.Watch("watch", "Over the chords", "{r} dorian up and down over {i} and {iv}, a bar each.", b.Exercise(loop, T5.ScaleView),
                Arg("r", name), Arg("i", T6.Named(minor, i)), Arg("iv", T6.Named(minor, iv))),
            b.Try("try", "Your turn", "Up and down over the chords.", b.Exercise(loop, T5.ScaleView)),
            b.Try("lick", "A dorian lick", "Up the {i} chord's notes, then up to the 6 over {iv}: it's that chord's 3rd. Down to the root, and end on the 6.", b.Exercise(lick, T5.ScaleView),
                Arg("i", T6.Named(minor, i)), Arg("iv", T6.Named(minor, iv))),
            Degrees(b, "Find the degree", "Play the degree asked for, any octave. The 6 is the one that makes it dorian.", root, "dorian", Dorian, shape),
        ];
    }

    // T9.3 ---------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> MixolydianMode(LessonBuilder b)
    {
        var c = b.Context;
        var root = T5.RootAt(c, 5);
        var key = new MusicalKey(root, false);
        var chords = T6.Prog(key, "I ♭VII IV I");
        var shape = Shape(c, root, Mixolydian, 5);
        var loop = b.Chart(80).Scale(root, Mixolydian, "mixolydian");
        var end = UpAndDown(loop, shape);
        for (var bar = 0; bar * 4 < end; bar++) loop.Backing(bar * 4, chords[bar % 4], 4);
        // A line through the changes: 1 3 5 ♭7 over I, the ♭7 over ♭VII, the 4 and 6 over IV, home.
        var riff = b.Chart(80).Scale(root, Mixolydian, "mixolydian");
        for (var round = 0; round < 2; round++)
        {
            var at = round * 16.0;
            at = Line(riff, at, shape, (0, 1), (2, 1), (4, 1), (6, 1));
            at = Line(riff, at, shape, (6, 2), (4, 2));
            at = Line(riff, at, shape, (3, 2), (5, 2));
            Line(riff, at, shape, (0, 4));
            for (var bar = 0; bar < 4; bar++) riff.Backing(round * 16 + bar * 4, chords[bar], 4);
        }
        var name = T5.Name(root, key.PrefersFlats);
        var names = T6.Names(key, chords, "–");
        return
        [
            b.Read("what", "Major with a ♭7",
                "Mixolydian is 1 2 3 4 5 6 ♭7: the major scale with its 7 lowered. Bright like major, but bluesy and never quite " +
                "settled: rock riffs, jam bands, folk tunes.\n\n" +
                "Hear {r} mixolydian up one octave.",
                Reference.ScaleStrip(b, root, ScaleNamed("mixolydian")), Arg("r", name)),
            b.Read("chords", "The ♭VII",
                "The ♭7 makes the chord a whole step below the root a major one: {chords}, the classic mixolydian rock move.\n\n" +
                "Hear it.",
                T6.Figure(b, key, chords), Arg("chords", names)),
            b.Watch("watch", "Over the chords", "{r} mixolydian up and down over {chords}.", b.Exercise(loop, T5.ScaleView), Arg("r", name), Arg("chords", names)),
            b.Try("try", "Your turn", "Up and down over the chords.", b.Exercise(loop, T5.ScaleView)),
            b.Try("riff", "Through the changes", "Up to the ♭7, held over {bvii}, the 4 and 6 over {iv}, home on {r}.", b.Exercise(riff, T5.ScaleView),
                Arg("bvii", T6.Named(key, chords[1])), Arg("iv", T6.Named(key, chords[2])), Arg("r", name)),
            b.Quiz("ear", "Major or mixolydian?", "A scale is played over a drone of its root. Listen for the 7: a half step under the top, or a whole step?", 8,
                (random, k) => ByEar(b, random, [Modes[0], Modes[4]])),
            Degrees(b, "Find the degree", "Play the degree asked for, any octave.", root, "mixolydian", Mixolydian, shape),
        ];
    }

    // T9.4 ---------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> LydianPhrygian(LessonBuilder b)
    {
        var c = b.Context;
        var lyd = T5.RootAt(c, 3);
        var phr = T5.RootAt(c, 0);
        var lydian = OverDrone(b, lyd, Lydian, "lydian", 3);
        var shape = Shape(c, phr, Phrygian, 0);
        // A phrygian riff on the low strings: the root, the ♭2 above it, the ♭3, back.
        var riff = b.Chart(90).Scale(phr, Phrygian, "phrygian");
        var at = 0.0;
        for (var bar = 0; bar < 3; bar++) at = Line(riff, at, shape, (0, .5), (0, .5), (1, 1), (0, .5), (0, .5), (2, .5), (1, .5));
        Line(riff, at, shape, (0, 4));
        riff.Drone(0, phr, 16);
        string L = T5.Name(lyd), P = T5.Name(phr);
        return
        [
            b.Read("lydian", "Lydian: the ♯4",
                "Lydian is 1 2 3 ♯4 5 6 7: the major scale with its 4 raised. The ♯4 floats instead of resting: dreamy, open, " +
                "film music and Steve Vai.\n\n" +
                "Hear {l} lydian up one octave.",
                Reference.ScaleStrip(b, lyd, ScaleNamed("lydian")), Arg("l", L)),
            b.Read("phrygian", "Phrygian: the ♭2",
                "Phrygian is 1 ♭2 ♭3 4 5 ♭6 ♭7: the natural minor with its 2 lowered. The ♭2 a half step above the root is dark " +
                "and tense: flamenco, and countless metal riffs.\n\n" +
                "Hear {p} phrygian up one octave.",
                Reference.ScaleStrip(b, phr, ScaleNamed("phrygian")), Arg("p", P)),
            b.Watch("lydian.watch", "Lydian over a drone", "{l} lydian over a drone of {l}: listen for the ♯4.", b.Exercise(lydian, T5.ScaleView), Arg("l", L)),
            b.Try("lydian.try", "Your turn", "{l} lydian up and down over the drone.", b.Exercise(lydian, T5.ScaleView), Arg("l", L)),
            b.Try("phrygian.try", "A phrygian riff", "Over a drone of {p}: the root, the ♭2 just above it, now and then the ♭3, always back to the root; the last bar rests on it.", b.Exercise(riff, T5.ScaleView), Arg("p", P)),
            b.Quiz("ear", "Which mode?", "A scale is played over a drone of its root: major, minor, lydian or phrygian?", 8,
                (random, k) => ByEar(b, random, [Modes[0], Modes[5], Modes[3], Modes[2]])),
        ];
    }

    // T9.5 ---------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> LocrianMode(LessonBuilder b)
    {
        var c = b.Context;
        var parent = T5.RootAt(c, 3);
        var key = new MusicalKey(parent, false);
        var root = (parent + 11) % 12;
        var name = Harmony.Spell(key, root);
        var chart = OverDrone(b, root, Locrian, "locrian", 2, 70);
        int[] easy = [0, 7, 2, 9, 4, 5, 10];
        return
        [
            b.Read("what", "The mode without a home",
                "Locrian, the major scale from its 7th, is 1 ♭2 ♭3 4 ♭5 ♭6 ♭7. Its 5th is flat, so the chord on its root is " +
                "diminished: there is no stable home to come back to. That is why whole songs in locrian are rare; it turns up " +
                "in short metal riffs over a ♭5.\n\n" +
                "Hear {r} locrian up one octave.",
                Reference.ScaleStrip(b, root, ScaleNamed("locrian")), Arg("r", name)),
            b.Watch("watch", "Over a drone", "{r} locrian over a drone of {r}: listen for the ♭5 and how the run never settles.", b.Exercise(chart, T5.ScaleView), Arg("r", name)),
            b.Quiz("quiz", "Locrian", "What makes it what it is.", 3, (random, i) =>
            {
                switch (i)
                {
                    case 0:
                    {
                        var (options, correct) = Shuffle(random, b.T("why.right", "Its 5th is flat: the root's chord is diminished"),
                            [b.T("why.0", "It has no 3rd"), b.T("why.1", "It has a raised 4th"), b.T("why.2", "It has a major 3rd")]);
                        return new Question(b.Ask("why", "What makes locrian unstable?"), new Choose(options, correct));
                    }
                    case 1:
                    {
                        var (options, correct) = Shuffle(random, Text.Of(Ordinals[6]), [Text.Of(Ordinals[1]), Text.Of(Ordinals[3]), Text.Of(Ordinals[4])]);
                        return new Question(b.Ask("from", "Locrian is the major scale from its…"), new Choose(options, correct));
                    }
                    default:
                    {
                        var home = new MusicalKey(easy[random.Next(easy.Length)], false);
                        var right = Text.Of(home.Name());
                        var wrong = easy.Where(x => x != home.Tonic).OrderBy(_ => random.Next()).Take(3).Select(x => Text.Of(new MusicalKey(x, false).Name()));
                        var (options, correct) = Shuffle(random, right, wrong);
                        return new Question(b.Ask("parent", "{root} locrian has the notes of…", Arg("root", Harmony.Spell(home, (home.Tonic + 11) % 12))), new Choose(options, correct));
                    }
                }
            }),
        ];
    }

    // T9.6 ---------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> HarmonicMinorScale(LessonBuilder b)
    {
        var c = b.Context;
        var root = T5.RootAt(c, 5);
        var minor = new MusicalKey(root, true);
        var i = new ChordSymbol(root, ChordQuality.Find("m")!);
        var five = new ChordSymbol((root + 7) % 12, ChordQuality.Major);
        var fiveMinor = new ChordSymbol((root + 7) % 12, ChordQuality.Find("m")!);
        // The shape from the 7 below the root, so the lick can end 7 → 1.
        var shape = T10.ThreePerString(c, root, HarmonicMinor, 6, 4);
        var lick = b.Chart(70).Scale(root, HarmonicMinor, "harmonic minor");
        for (var round = 0; round < 2; round++)
        {
            var at = round * 12.0;
            lick.Hand(at, Math.Max(1, shape.Where(n => n.Fret > 0).Min(n => n.Fret)));
            // Down in threes from the upper root (index 8), then the 7 (index 0) up to the root (index 1).
            for (var g = 8; g >= 3; g--)
                for (var k = 0; k < 3; k++)
                {
                    var n = shape[g - k];
                    lick.Note(at, n.String, n.Fret, 1 / 3.0, T10.Finger(shape, n));
                    at += 1 / 3.0;
                }
            lick.Note(round * 12 + 6, shape[0].String, shape[0].Fret, 2, T10.Finger(shape, shape[0]));
            lick.Note(round * 12 + 8, shape[1].String, shape[1].Fret, 3, T10.Finger(shape, shape[1]));
            lick.Backing(round * 12, i, 4).Backing(round * 12 + 4, five, 4).Backing(round * 12 + 8, i, 4);
        }
        var r = T5.Name(root, minor.PrefersFlats);
        var fifth = Harmony.Spell(minor, (root + 7) % 12);
        return
        [
            b.Read("what", "The raised 7th",
                "Harmonic minor is 1 2 ♭3 4 5 ♭6 7: the natural minor with its 7 raised. Between the ♭6 and the 7 is a step " +
                "and a half, the exotic gap of classical and neo-classical metal.\n\n" +
                "Hear {r} harmonic minor up one octave.",
                Reference.ScaleStrip(b, root, ScaleNamed("harmonic minor")), Arg("r", r)),
            b.Read("five", "A major V",
                "Why raise the 7: it makes the V chord major. In {r} minor the V becomes {v} instead of {vm}, and its 3rd, " +
                "{seven}, is a half step below the root, pulling hard to {i}.\n\n" +
                "Hear {v}, then {i}.",
                T6.Figure(b, minor, [five, i]), Arg("r", r), Arg("v", T6.Named(minor, five)), Arg("vm", T6.Named(minor, fiveMinor)),
                Arg("seven", Harmony.Spell(minor, (root + 11) % 12)), Arg("i", T6.Named(minor, i))),
            b.Read("pd", "Phrygian dominant",
                "Play harmonic minor from its 5th and you get phrygian dominant: 1 ♭2 3 4 5 ♭6 ♭7. It's the sound of flamenco, " +
                "Middle Eastern melodies and many metal riffs, usually over a major chord on its root ({v}).\n\n" +
                "Hear {five} phrygian dominant up one octave.",
                Reference.ScaleStrip(b, (root + 7) % 12, ScaleNamed("phrygian dominant")), Arg("v", T6.Named(minor, five)), Arg("five", fifth)),
            b.Watch("watch", "A neo-classical lick", "Down {r} harmonic minor in threes over {i} and {v}, then the raised 7 up to the root.", b.Exercise(lick, T5.ScaleView),
                Arg("r", r), Arg("i", T6.Named(minor, i)), Arg("v", T6.Named(minor, five))),
            b.Try("try", "Your turn", "Slowly first: three notes to a beat, the hand still.", b.Exercise(lick, T5.ScaleView)),
            Degrees(b, "Find the degree", "Play the degree asked for, any octave. The 7 is the one that makes it harmonic minor.", root, "harmonic minor", HarmonicMinor,
                Shape(c, root, HarmonicMinor, 5)),
        ];
    }

    // T9.7 ---------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> MelodicMinorScale(LessonBuilder b)
    {
        var c = b.Context;
        var root = T5.RootAt(c, 5);
        var chart = OverDrone(b, root, MelodicMinor, "melodic minor", 5);
        var r = Name(root, MelodicMinor, root);
        (string Name, int[] Intervals)[] scales =
        [
            ("natural minor", Aeolian), ("harmonic minor", HarmonicMinor), ("melodic minor", MelodicMinor), ("dorian", Dorian),
            ("phrygian", Phrygian), ("mixolydian", Mixolydian), ("lydian", Lydian), ("phrygian dominant", PhrygianDominant),
        ];
        return
        [
            b.Read("what", "Both raised",
                "Melodic minor is 1 2 ♭3 4 5 6 7: the major scale with a ♭3, or the natural minor with both its 6 and 7 raised. " +
                "Classical melodies raise them going up and use the natural minor coming down. Jazz uses it both ways, and its " +
                "modes give the sounds played over altered dominant chords.\n\n" +
                "Hear {r} melodic minor up one octave.",
                Reference.ScaleStrip(b, root, ScaleNamed("melodic minor")), Arg("r", r)),
            b.Read("three", "Three minors",
                "From the same root: natural minor has ♭6 and ♭7; harmonic minor ♭6 and 7; melodic minor 6 and 7. The bottom of " +
                "the scale stays; only the top changes."),
            b.Try("try", "Once through", "{r} melodic minor up and down once, over a drone of {r}.", b.Exercise(chart, T5.ScaleView), Arg("r", r)),
            b.Quiz("quiz", "Which scale?", "Name the scale from its degrees.", 8, (random, i) =>
            {
                var k = random.Next(scales.Length);
                var formula = string.Join(" ", scales[k].Intervals.Select(x => ScaleShapes.Degree(x, scales[k].Intervals)));
                var right = ModeName(b, scales[k].Name);
                var wrong = Enumerable.Range(0, scales.Length).Where(x => x != k).OrderBy(_ => random.Next()).Take(3).Select(x => ModeName(b, scales[x].Name));
                var (options, correct) = Shuffle(random, right, wrong);
                return new Question(b.Ask("formula", "Which scale is {formula}?", Arg("formula", formula)), new Choose(options, correct));
            }),
        ];
    }
}
