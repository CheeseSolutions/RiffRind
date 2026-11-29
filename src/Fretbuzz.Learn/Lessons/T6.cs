using Fretbuzz.Music;
using static Fretbuzz.Learn.LessonBuilder;
using static Fretbuzz.Learn.Lessons.Common;

namespace Fretbuzz.Learn.Lessons;

/// <summary>
/// Theory unit 6: harmony, the chords of a key (docs/learn.md §4, T6). Progressions are written as numerals and turned
/// into chords by <see cref="Harmony.FromNumeral"/>, so a lesson can move them to any key; on a bass they play roots.
/// </summary>
internal static class T6
{
    /// <summary>Progression exercises: chord names and their numerals on.</summary>
    internal static readonly LessonView Numerals = new() { Theory = true, Numerals = true, FretNumbers = true, GhostHands = true, FingerNumbers = true };

    internal static MusicalKey G => new(7, false);

    /// <summary>The chords of <paramref name="numerals"/> ("I V vi IV") in <paramref name="key"/>.</summary>
    internal static ChordSymbol[] Prog(MusicalKey key, string numerals) =>
        [.. numerals.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(n => Harmony.FromNumeral(key, n) ?? throw new ArgumentException(n))];

    /// <summary>A chord's name as the key spells it ("F♯dim" in G, "B♭" in F).</summary>
    internal static string Named(MusicalKey key, ChordSymbol chord) => Harmony.Spell(key, chord.Root) + chord.Quality.Suffix;

    internal static string Names(MusicalKey key, IEnumerable<ChordSymbol> chords, string separator = " ") => string.Join(separator, chords.Select(ch => Named(key, ch)));

    /// <summary>
    /// The chords one bar each (<paramref name="pattern"/> strummed in it), the whole <paramref name="times"/> round,
    /// key after key; on a bass, the roots.
    /// </summary>
    internal static ChartBuilder Changes(LessonBuilder b, double bpm, int times, IEnumerable<ChordSymbol[]> progressions, double[]? pattern = null)
    {
        var chart = b.Chart(bpm);
        var bar = 0;
        foreach (var chords in progressions)
            for (var k = 0; k < times; k++)
                foreach (var chord in chords)
                    Strum(chart, bar++, 1, chord, pattern ?? [0, 1, 2, 3]);
        return chart;
    }

    /// <summary>Chord boxes for <paramref name="chords"/> in <paramref name="key"/>, with their sound.</summary>
    internal static ChordFigure Figure(LessonBuilder b, MusicalKey key, IEnumerable<ChordSymbol> chords) =>
        Boxes(b, [.. chords.Select(ch => Named(key, ch))]);

    /// <summary>The chords of a progression, a bar each, for an ear question or a figure.</summary>
    internal static Songs.Song Sound(LessonBuilder b, IReadOnlyList<ChordSymbol> chords, double bpm = 100) => b.Sound(chords, bpm, 2);

    // T6.1 ---------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> KeyChords(LessonBuilder b)
    {
        var key = G;
        var chords = Harmony.ChordsOf(key);
        var chart = Changes(b, 70, 1, [[.. chords, chords[0]]]);
        int[] easy = [0, 7, 2, 9, 4];
        return
        [
            b.Read("stack", "A chord on every note",
                "Stack thirds on each note of a scale, using only the scale's notes, and you get the key's own chords. In a major " +
                "key they always come out the same way: major on 1, 4 and 5; minor on 2, 3 and 6; diminished on 7.\n\n" +
                "In G major: {chords}. On the circle of fifths they sit together, the key in the middle.",
                Reference.Key(b, key), Arg("chords", Names(key, chords))),
            b.Read("boxes", "The seven chords of G",
                "Every song in G draws most of its chords from these seven. The last one, F♯dim, is rare in rock and pop; the other " +
                "six are everywhere.",
                Figure(b, key, chords)),
            b.Watch("watch", "Through the key", "Each chord of G for a bar, up the scale and home.", b.Exercise(chart, Numerals)),
            b.Try("try", "Your turn", "The seven chords of G, a bar each.", b.Exercise(chart, Numerals)),
            b.Quiz("quiz", "Which chord?", "Count up the key's scale; major on 1, 4, 5, minor on 2, 3, 6, diminished on 7.", 8, (random, i) =>
            {
                var k = new MusicalKey(easy[random.Next(easy.Length)], false);
                var all = Harmony.ChordsOf(k);
                var d = random.Next(1, 7);
                var right = Text.Of(Named(k, all[d]));
                // Wrong: the same root with the other quality, and two other chords of the key.
                var other = new ChordSymbol(all[d].Root, all[d].Quality.IsMinor ? ChordQuality.Major : ChordQuality.All[1]);
                var wrong = new[] { Text.Of(Named(k, other)) }.Concat(all.Where((_, x) => x != d).OrderBy(_ => random.Next()).Take(2).Select(ch => Text.Of(Named(k, ch))));
                var (options, correct) = Shuffle(random, right, wrong);
                return new Question(b.Ask("which", "What is chord {n} in {key}?", Arg("n", d + 1), Arg("key", k.Name())), new Choose(options, correct));
            }),
        ];
    }

    // T6.2 ---------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> RomanNumerals(LessonBuilder b)
    {
        int[] easy = [0, 7, 2, 9, 4, 5];
        return
        [
            b.Read("what", "Numbers for chords",
                "Instead of naming the chords, number them by where they stand in the key, in Roman numerals: upper case for major " +
                "(I, IV, V), lower case for minor (ii, iii, vi), a small circle for diminished (vii°).\n\n" +
                "G–C–D in G and A–D–E in A are both I–IV–V: the same progression, the same feel, in another key.",
                Reference.Key(b, new MusicalKey(9, false))),
            b.Read("app", "In your songs",
                "With Profiles → Music theory set to show numerals, Fretbuzz writes each chord's numeral next to its name, in the key " +
                "of the section. Chords from outside the key get a ♭ or ♯: ♭VII is a major chord a whole step below the root."),
            b.Quiz("tonumeral", "Chord to numeral", "Which numeral is the chord in the key?", 8, (random, i) =>
            {
                var key = new MusicalKey(easy[random.Next(easy.Length)], false);
                var chords = Harmony.ChordsOf(key);
                var d = random.Next(6);
                var right = Text.Of(key.Numeral(chords[d]));
                var wrong = chords.Take(6).Where((_, x) => x != d).OrderBy(_ => random.Next()).Take(3).Select(ch => Text.Of(key.Numeral(ch)));
                var (options, correct) = Shuffle(random, right, wrong);
                return new Question(b.Ask("tonumeral", "In {key}, {chord} is…", Arg("key", key.Name()), Arg("chord", Named(key, chords[d]))), new Choose(options, correct));
            }),
            b.Quiz("tochord", "Numeral to chord", "Which chord does the numeral name in the key?", 8, (random, i) =>
            {
                var key = new MusicalKey(easy[random.Next(easy.Length)], false);
                var chords = Harmony.ChordsOf(key);
                var d = random.Next(6);
                var right = Text.Of(Named(key, chords[d]));
                var wrong = chords.Take(6).Where((_, x) => x != d).OrderBy(_ => random.Next()).Take(3).Select(ch => Text.Of(Named(key, ch)));
                var (options, correct) = Shuffle(random, right, wrong);
                return new Question(b.Ask("tochord", "In {key}, {numeral} is…", Arg("key", key.Name()), Arg("numeral", key.Numeral(chords[d]))), new Choose(options, correct));
            }),
        ];
    }

    // T6.3 ---------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> OneFourFive(LessonBuilder b)
    {
        MusicalKey[] keys = [G, new(9, false), new(4, false)];
        var chart = Changes(b, 80, 1, keys.Select(k => Prog(k, "I IV V I")));
        return
        [
            b.Read("what", "The three-chord song",
                "I, IV and V are the three major chords of a major key, and between them they hold every note of its scale. Thousands " +
                "of songs use nothing else: blues, rock and roll, folk, punk.\n\n" +
                "V pulls back to I; IV moves away from it more gently. In G: G, C, D.",
                Figure(b, G, Prog(G, "I IV V I"))),
            b.Read("keys", "In A and E",
                "In A: A, D, E. In E: E, A, B. The same pattern: the IV is a fourth up, the V a fifth up. Find the root, and the other " +
                "two are on the next string at the same fret and two frets higher (on a guitar in standard tuning).",
                Figure(b, new MusicalKey(9, false), Prog(new MusicalKey(9, false), "I IV V"))),
            b.Watch("watch", "Three keys", "I–IV–V–I in G, then A, then E.", b.Exercise(chart, Numerals)),
            b.Try("try", "Your turn", "I–IV–V–I in G, A and E, a bar each.", b.Exercise(chart, Numerals)),
            b.Quiz("quiz", "I, IV and V", "Which three chords are I, IV and V?", 6, (random, i) =>
            {
                int[] tonics = [0, 7, 2, 9, 4, 5, 10];
                var key = new MusicalKey(tonics[random.Next(tonics.Length)], false);
                var right = Text.Of(Names(key, Prog(key, "I IV V"), "  "));
                var wrong = new[] { "I ii V", "I IV vi", "I iii IV", "I V vi" }.OrderBy(_ => random.Next()).Take(3).Select(p => Text.Of(Names(key, Prog(key, p), "  ")));
                var (options, correct) = Shuffle(random, right, wrong);
                return new Question(b.Ask("which", "I, IV and V in {key}?", Arg("key", key.Name())), new Choose(options, correct));
            }),
        ];
    }

    // T6.4 ---------------------------------------------------------------------------------------------------------

    private static readonly string[] Twelve = ["I7", "IV7", "I7", "I7", "IV7", "IV7", "I7", "I7", "V7", "IV7", "I7", "V7"];

    public static IReadOnlyList<Step> TwelveBar(LessonBuilder b)
    {
        var key = new MusicalKey(9, false);
        var chords = Prog(key, string.Join(' ', Twelve));
        // The shuffle: down on the beat, up on its last third.
        double[] shuffle = [0, 2 / 3.0, 1, 1 + 2 / 3.0, 2, 2 + 2 / 3.0, 3, 3 + 2 / 3.0];
        var chart = Changes(b, 80, 1, [chords], shuffle);
        return
        [
            b.Read("form", "Twelve bars",
                "The 12-bar blues is a form: twelve bars that go round and round. With dominant sevenths (I7, IV7, V7):\n\n" +
                "| I7 | IV7 | I7 | I7 |\n| IV7 | IV7 | I7 | I7 |\n| V7 | IV7 | I7 | V7 |\n\n" +
                "The IV7 in bar 2 is the \"quick change\" (many play I7 there instead). The V7 in the last bar is the turnaround: it " +
                "pulls back to the top.",
                Figure(b, key, Prog(key, "I7 IV7 V7"))),
            b.Read("feel", "The shuffle",
                "The blues is usually played with a shuffle feel (T2.6): each beat split long-short, like a triplet with its middle " +
                "note left out. In A: A7, D7, E7."),
            b.Watch("watch", "A 12-bar in A", "Down on the beat, up on the shuffle's short note.", b.Exercise(chart, Numerals)),
            b.Try("try", "Your turn", "Count the bars: the change comes in bars 2, 5, 9 and 12.", b.Exercise(chart, Numerals)),
            b.Quiz("quiz", "Which bar?", "Which chord is in that bar of a 12-bar blues?", 6, (random, i) =>
            {
                int[] tonics = [9, 4, 7, 2, 0];
                var k = new MusicalKey(tonics[random.Next(tonics.Length)], false);
                var bar = 1 + random.Next(12);
                var options = Prog(k, "I7 IV7 V7").Select(ch => Text.Of(Named(k, ch))).ToArray();
                var correct = Twelve[bar - 1] switch { "I7" => 0, "IV7" => 1, _ => 2 };
                return new Question(b.Ask("bar", "Bar {bar} of a 12-bar blues in {key}?", Arg("bar", bar), Arg("key", k.Name())), new Choose(options, correct));
            }),
        ];
    }

    // T6.5 ---------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> MinorKeys(LessonBuilder b)
    {
        var em = new MusicalKey(4, true);
        var am = new MusicalKey(9, true);
        var rock = Prog(em, "i VI VII i");
        var classic = Prog(am, "i iv V i");
        var chart = Changes(b, 80, 2, [rock, classic]);
        return
        [
            b.Read("chords", "The chords of a minor key",
                "A minor key's own chords are the relative major's, counted from the 6th: i, ii°, III, iv, v, VI, VII. In E minor: " +
                "{chords}.\n\n" +
                "The minor i, iv and v are its three-chord song; it sounds darker and more inward than I–IV–V.",
                Reference.Key(b, em), Arg("chords", Names(em, Harmony.ChordsOf(em)))),
            b.Read("rock", "The rock minor",
                "i–VI–VII–i: Em–C–D–Em. Two major chords climbing back to the minor home: the sound of countless rock songs. Fretbuzz " +
                "numbers chords in a minor key from its own scale, so this is written i VI VII (some books say i ♭VI ♭VII).",
                Figure(b, em, rock)),
            b.Read("five", "The major V",
                "Minor keys often borrow a major V (from the harmonic minor scale, T9.6): E instead of Em in A minor. Its third is a " +
                "half step below the root and pulls hard toward home: Am–Dm–E–Am.",
                Figure(b, am, classic)),
            b.Watch("watch", "Two minor progressions", "i–VI–VII–i in E minor, then i–iv–V–i in A minor.", b.Exercise(chart, Numerals)),
            b.Try("try", "Your turn", "Listen for the pull of the major V in the second one.", b.Exercise(chart, Numerals)),
            b.Quiz("quiz", "Minor chords", "Which chord is it in the minor key?", 6, (random, i) =>
            {
                int[] tonics = [4, 9, 2, 7, 11];
                var key = new MusicalKey(tonics[random.Next(tonics.Length)], true);
                string[] numerals = ["iv", "v", "VI", "VII", "III"];
                var n = numerals[random.Next(numerals.Length)];
                var chord = Harmony.FromNumeral(key, n)!.Value;
                var right = Text.Of(Named(key, chord));
                var wrong = numerals.Where(x => x != n).OrderBy(_ => random.Next()).Take(3).Select(x => Text.Of(Named(key, Harmony.FromNumeral(key, x)!.Value)));
                var (options, correct) = Shuffle(random, right, wrong);
                return new Question(b.Ask("which", "In {key}, {numeral} is…", Arg("key", key.Name()), Arg("numeral", n)), new Choose(options, correct));
            }),
        ];
    }

    // T6.6 ---------------------------------------------------------------------------------------------------------

    internal static readonly string[] Pop = ["I V vi IV", "vi IV I V", "I vi IV V", "ii V I"];

    public static IReadOnlyList<Step> PopProgressions(LessonBuilder b)
    {
        var c = new MusicalKey(0, false);
        var chart = Changes(b, 90, 2, [Prog(G, Pop[0]), Prog(c, Pop[0])]);
        return
        [
            b.Read("axis", "I–V–vi–IV",
                "The most used progression in pop: G–D–Em–C in G. Hundreds of hits are built on it, often all the way through.",
                Figure(b, G, Prog(G, Pop[0]))),
            b.Read("sad", "vi–IV–I–V",
                "The same four chords started from the vi: Em–C–G–D. Starting on the minor chord makes it sound sadder, though nothing " +
                "else changed.",
                Figure(b, G, Prog(G, Pop[1]))),
            b.Read("fifties", "I–vi–IV–V",
                "The fifties progression, doo-wop and ballads: G–Em–C–D.",
                Figure(b, G, Prog(G, Pop[2]))),
            b.Read("jazz", "ii–V–I",
                "The backbone of jazz, and of many pop turnarounds: Am–D–G. With sevenths (T8.3) it's Am7–D7–Gmaj7.",
                Figure(b, G, Prog(G, Pop[3]))),
            b.Try("try", "I–V–vi–IV in two keys", "Twice in G, then twice in C: the same numerals, other chords.", b.Exercise(chart, Numerals)),
            b.Quiz("ear", "Which one?", "A progression is played. Which is it?", 8, (random, i) =>
            {
                int[] tonics = [7, 0, 2, 9];
                var key = new MusicalKey(tonics[random.Next(tonics.Length)], false);
                var k = random.Next(Pop.Length);
                Text[] options = [.. Pop.Select(p => Text.Of(p.Replace(' ', '–')))];
                return new Question(b.Ask("which", "Which progression is this?"), new Choose(options, k), Sound(b, Prog(key, Pop[k])), Ear: true);
            }),
        ];
    }

    // T6.7 ---------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> Borrowed(LessonBuilder b)
    {
        var d = new MusicalKey(2, false);
        var chart = Changes(b, 80, 2, [Prog(G, "I IV I ♭VII"), Prog(d, "I ♭VII IV I")]);
        return
        [
            b.Read("what", "From the parallel minor",
                "Many songs in a major key take a chord or two from the minor key on the same root: ♭VII, ♭VI and iv. In G major: F, " +
                "E♭ and Cm. They don't belong to the key, yet they sound natural: they come from G minor.\n\n" +
                "Rock is full of the ♭VII: G–F–C–G, D–C–G–D.",
                Figure(b, G, Prog(G, "I ♭VII IV I"))),
            b.Read("minorfour", "The minor iv",
                "The iv in a major key (C to Cm in G) sounds wistful, a moment of shade before home. It often follows the IV: G–C–Cm–G.",
                Figure(b, G, Prog(G, "I IV iv I"))),
            b.Try("try", "Add the ♭VII", "I–IV–I–♭VII in G, then I–♭VII–IV–I in D.", b.Exercise(chart, Numerals)),
            b.Quiz("quiz", "Which one is borrowed?", "One chord isn't from the key: which?", 6, (random, i) =>
            {
                int[] tonics = [7, 2, 9, 4, 0];
                var key = new MusicalKey(tonics[random.Next(tonics.Length)], false);
                string[] borrowed = ["♭VII", "♭VI", "iv"];
                var n = borrowed[random.Next(borrowed.Length)];
                var chords = Prog(key, "I IV V vi").Take(3).Append(Harmony.FromNumeral(key, n)!.Value).ToArray();
                var shown = chords.OrderBy(_ => random.Next()).ToArray();
                Text[] options = [.. shown.Select(ch => Text.Of(Named(key, ch)))];
                return new Question(b.Ask("which", "In {key}: {chords}. Which is borrowed?", Arg("key", key.Name()), Arg("chords", Names(key, shown, "  "))),
                    new Choose(options, Array.IndexOf(shown, chords[3])));
            }),
        ];
    }

    // T6.8 ---------------------------------------------------------------------------------------------------------

    private static readonly (string Name, string Numerals)[] CadenceKinds =
        [("Authentic (V–I)", "V I"), ("Plagal (IV–I)", "IV I"), ("Deceptive (V–vi)", "V vi"), ("Half (ends on V)", "I V")];

    public static IReadOnlyList<Step> Cadences(LessonBuilder b)
    {
        Songs.Song Ending(MusicalKey key, string numerals) => Sound(b, Prog(key, "I IV " + numerals), 100);
        return
        [
            b.Read("what", "How a phrase ends",
                "A cadence is the last two chords of a phrase: they decide whether it sounds finished, open or surprised.\n\n" +
                "Authentic, V–I: the strongest \"the end\". Hear it.",
                Figure(b, G, Prog(G, "I IV V I")) with { Sound = Ending(G, "V I") }),
            b.Read("plagal", "Plagal: IV–I", "Softer: the \"amen\" at the end of a hymn. Hear it.", Figure(b, G, Prog(G, "I IV IV I")) with { Sound = Ending(G, "IV I") }),
            b.Read("deceptive", "Deceptive: V–vi",
                "The V promises home, and the vi comes instead: a surprise, often used to keep a song going.",
                Figure(b, G, Prog(G, "I IV V vi")) with { Sound = Ending(G, "V vi") }),
            b.Read("half", "Half: ending on V", "A phrase that stops on the V sounds like a question, waiting for an answer.",
                Figure(b, G, Prog(G, "I IV I V")) with { Sound = Ending(G, "I V") }),
            b.Quiz("ear", "Which cadence?", "A phrase is played. How does it end?", 8, (random, i) =>
            {
                int[] tonics = [7, 0, 2, 9];
                var key = new MusicalKey(tonics[random.Next(tonics.Length)], false);
                var k = random.Next(CadenceKinds.Length);
                Text[] options = [.. CadenceKinds.Select((x, j) => b.T("kind" + j, x.Name))];
                return new Question(b.Ask("which", "Which cadence ends this phrase?"), new Choose(options, k), Ending(key, CadenceKinds[k].Numerals), Ear: true);
            }),
        ];
    }

    // T6.9 ---------------------------------------------------------------------------------------------------------

    internal static readonly string[] Heard = ["I IV V I", "I V vi IV", "vi IV I V", "I vi IV V", "I ♭VII IV I", "I IV I V"];

    /// <summary>An ear question: a progression in a named key; choose its numerals among four.</summary>
    internal static Question ByEar(LessonBuilder b, Random random, string[] progressions, bool sayKey)
    {
        int[] tonics = [7, 0, 2, 9, 4];
        var key = new MusicalKey(tonics[random.Next(tonics.Length)], false);
        var right = random.Next(progressions.Length);
        var others = Enumerable.Range(0, progressions.Length).Where(x => x != right).OrderBy(_ => random.Next()).Take(3);
        var shown = others.Append(right).OrderBy(_ => random.Next()).ToArray();
        Text[] options = [.. shown.Select(x => Text.Of(progressions[x].Replace(' ', '–')))];
        var prompt = sayKey ? b.Ask("inkey", "Which progression is this? It's in {key}.", Arg("key", key.Name())) : b.Ask("which", "Which progression is this?");
        return new Question(prompt, new Choose(options, Array.IndexOf(shown, right)), Sound(b, Prog(key, progressions[right])), Ear: true);
    }

    public static IReadOnlyList<Step> Hearing(LessonBuilder b) =>
    [
        b.Read("how", "Listening for numerals",
            "To hear a progression, find home first: the chord that feels like rest is I (or vi in a minor song). Then listen to each " +
            "change: does the bass climb a fourth (to IV) or a fifth (to V)? Is the chord dark (minor: ii, iii, vi) or bright?\n\n" +
            "Sing the bass notes along: they tell more than the chords' colours. Hear each question as often as you like."),
        b.Quiz("ear", "Name the progression", "A progression is played in the key named. Which is it?", 10, (random, i) => ByEar(b, random, Heard, true)),
    ];
}
