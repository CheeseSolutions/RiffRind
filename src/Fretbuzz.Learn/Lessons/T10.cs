using Fretbuzz.Learn.Index;
using Fretbuzz.Music;
using Fretbuzz.Songs;
using static Fretbuzz.Learn.LessonBuilder;
using static Fretbuzz.Learn.Lessons.Common;

namespace Fretbuzz.Learn.Lessons;

/// <summary>
/// Theory unit 10: playing over chords (docs/learn.md §4, T10): three notes per string, arpeggios, chord tones, one
/// scale or the changes, reading a whole song. Shapes and chord tones are worked out for the player's tuning.
/// </summary>
internal static class T10
{
    private static readonly int[] Major = [0, 2, 4, 5, 7, 9, 11];
    private static readonly int[] MinorPenta = [0, 3, 5, 7, 10];

    /// <summary>
    /// A seven-note scale's three-notes-per-string shape: from the scale's <paramref name="degree"/>-th note (0 the
    /// root) at the first fret from <paramref name="fromFret"/> on the lowest string, then the scale upward, three notes
    /// a string. Notes in pitch order.
    /// </summary>
    internal static List<ShapeNote> ThreePerString(LessonContext c, int root, IReadOnlyList<int> scale, int degree, int fromFret)
    {
        int Interval(int p) => ((p - root) % 12 + 12) % 12;
        var p = c.Tuning[0] + fromFret;
        while (Interval(p) != scale[degree]) p++;
        var notes = new List<ShapeNote>();
        for (var s = 0; s < c.Strings; s++)
            for (var k = 0; k < 3; k++)
            {
                notes.Add(new ShapeNote(s, p - c.Tuning[s], Interval(p)));
                do p++; while (!scale.Contains(Interval(p)));
            }
        // A string tuned far down (drop tunings) can put a note below the nut: up an octave.
        if (notes.Min(n => n.Fret) < 0) notes = [.. notes.Select(n => n with { Fret = n.Fret + 12 })];
        return notes;
    }

    /// <summary>
    /// The fretting finger of each note of a shape: per string, one finger per fret from the string's first note
    /// (three notes a string: 1-2-4 for whole-whole and half-whole, 1-3-4 for whole-half); open strings none.
    /// </summary>
    internal static int Finger(IReadOnlyList<ShapeNote> shape, ShapeNote note)
    {
        if (note.Fret == 0) return -1;
        var frets = shape.Where(n => n.String == note.String).Select(n => n.Fret).Order().ToArray();
        if (frets[0] == 0) return Math.Clamp(note.Fret, 1, 4);
        var low = frets[0];
        if (frets.Length != 3) return Math.Clamp(note.Fret - low + 1, 1, 4);
        var span = frets[2] - low;
        if (note.Fret == low) return 1;
        if (note.Fret == frets[2]) return span >= 3 ? 4 : 3;
        return note.Fret - low == 1 ? 2 : span >= 4 ? 2 : 3;
    }

    /// <summary>Plays <paramref name="notes"/> (from <paramref name="shape"/>) one after another, each <paramref name="step"/> beats; returns the beat after.</summary>
    internal static double Run(ChartBuilder chart, double beat, IReadOnlyList<ShapeNote> shape, IEnumerable<ShapeNote> notes, double step = 0.5)
    {
        var list = notes.ToList();
        if (list.Count == 0) return beat;
        chart.Hand(beat, Math.Max(1, list.Where(n => n.Fret > 0).Select(n => n.Fret).DefaultIfEmpty(1).Min()));
        foreach (var n in list)
        {
            chart.Note(beat, n.String, n.Fret, step, Finger(shape, n));
            beat += step;
        }
        return beat;
    }

    /// <summary>A shape's notes on the neck, by degree, roots gold; with <paramref name="sound"/>.</summary>
    internal static NeckFigure Figure(IReadOnlyList<ShapeNote> shape, IReadOnlyList<int> scale, Song? sound) =>
        new(Math.Max(12, shape.Max(n => n.Fret) + 2),
            [.. shape.Select(n => new FigureDot(n.String, n.Fret, ScaleShapes.Degree(n.Interval, scale), n.Interval == 0 ? DotKind.Root : DotKind.Note))], Sound: sound);

    /// <summary>The notes of <paramref name="chord"/> between frets <paramref name="lo"/> and <paramref name="hi"/>, each pitch once, low to high.</summary>
    internal static List<(int String, int Fret)> InWindow(LessonContext c, ChordSymbol chord, int lo, int hi)
    {
        var seen = new HashSet<int>();
        var list = new List<(int String, int Fret)>();
        for (var s = 0; s < c.Strings; s++)
            for (var f = lo; f <= hi; f++)
                if (chord.Quality.Has(c.Pitch(s, f) - chord.Root) && seen.Add(c.Pitch(s, f))) list.Add((s, f));
        return [.. list.OrderBy(x => c.Pitch(x.String, x.Fret))];
    }

    /// <summary>The chord's arpeggio in the window: from its lowest root up (up to four notes), back down, a bar of eighths ending on the root.</summary>
    private static void Arpeggio(ChartBuilder chart, int bar, ChordSymbol chord, int lo, int hi, int count = 4)
    {
        var c = chart.Context;
        var tones = InWindow(c, chord, lo, hi);
        var first = tones.FindIndex(t => ((c.Pitch(t.String, t.Fret) - chord.Root) % 12 + 12) % 12 == 0);
        if (first < 0 || tones.Count - first < 3) first = 0;
        var up = tones.Skip(first).Take(count).ToList();
        var line = up.Concat(Enumerable.Reverse(up).Skip(1)).ToList();
        chart.Hand(bar * 4, lo);
        for (var k = 0; k < line.Count; k++)
        {
            var last = k == line.Count - 1;
            var beats = last ? 4 - k * 0.5 : 0.5;
            chart.Note(bar * 4 + k * 0.5, line[k].String, line[k].Fret, beats, Math.Clamp(line[k].Fret - lo + 1, 1, 4));
        }
    }

    /// <summary>A note's name as a chord or key on <paramref name="root"/> spells it.</summary>
    private static string NoteIn(int root, bool minor, int pitchClass) => T5.Name(pitchClass, new MusicalKey(root, minor).PrefersFlats);

    // T10.1 --------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> ThreeNotes(LessonBuilder b)
    {
        var c = b.Context;
        var root = T5.RootAt(c, 3);
        var key = new MusicalKey(root, false);
        var first = ThreePerString(c, root, Major, 0, 1);
        var second = ThreePerString(c, root, Major, 1, first[0].Fret + 1);
        var join = b.Chart(80).Scale(root, Major, "major");
        var beat = Run(join, 0, first, first);
        Run(join, beat, second, Enumerable.Reverse(second));
        // Groups of three up the first shape: 1 2 3, 2 3 4, …
        var groups = b.Chart(60).Scale(root, Major, "major");
        groups.Hand(0, Math.Max(1, first[0].Fret));
        beat = 0;
        for (var g = 0; g + 2 < first.Count; g++)
            for (var k = 0; k < 3; k++)
            {
                var n = first[g + k];
                groups.Note(beat, n.String, n.Fret, 1 / 3.0, Finger(first, n));
                beat += 1 / 3.0;
            }
        var last = first[^1];
        groups.Note(Math.Ceiling(beat), last.String, last.Fret, 2, Finger(first, last));
        var two = Harmony.Spell(key, (root + 2) % 12);
        return
        [
            b.Read("what", "Three notes on every string",
                "The CAGED shapes put two or three notes on a string. Three-notes-per-string shapes always put three: the hand " +
                "stretches a little more, but every string is played the same way and one position covers more than two octaves. " +
                "Fast runs, sequences and legato flow through them without stopping to think.\n\n" +
                "Here is {key} from its root on the {s0} string, up through the shape.",
                Figure(first, Major, b.Sound([.. first.Select(n => (n.String, n.Fret))], 140, 0.5)), Arg("key", key.Name())),
            b.Read("next", "The next shape",
                "The next shape starts on the 2nd, {two}, two frets higher. Each string's top two notes in the first shape are its " +
                "bottom two here: the shapes overlap, and seven of them, one from each note of the scale, cover the neck. It " +
                "sounds up from {two}.",
                Figure(second, Major, b.Sound([.. second.Select(n => (n.String, n.Fret))], 140, 0.5)), Arg("two", two)),
            b.Watch("watch", "Two shapes joined", "Up the first shape, shift up at the top, down the second.", b.Exercise(join, T5.ScaleView)),
            b.Try("try", "Your turn", "Up the first, down the second. Keep the picking even: three notes, cross, three notes.", b.Exercise(join, T5.ScaleView)),
            b.Try("groups", "Groups of three", "1 2 3, 2 3 4, 3 4 5… up the first shape in triplets: the classic speed sequence.", b.Exercise(groups, T5.ScaleView)),
        ];
    }

    // T10.2 --------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> Arpeggios(LessonBuilder b)
    {
        var c = b.Context;
        var key = new MusicalKey(T5.RootAt(c, 3), false);
        var chords = T6.Prog(key, "I vi IV V");
        const int Lo = 2, Hi = 6;
        var chart = b.Chart(70);
        for (var bar = 0; bar < 8; bar++)
        {
            var chord = chords[bar % 4];
            Arpeggio(chart, bar, chord, Lo, Hi);
            chart.Backing(bar * 4, chord, 4, 4);
        }
        var one = chords[0];
        var oneTones = InWindow(c, one, Lo, Hi);
        var five7 = new ChordSymbol(chords[3].Root, ChordQuality.Find("7")!);
        var fiveTones = InWindow(c, five7, Lo, Hi);
        NeckFigure Tones(ChordSymbol chord, List<(int String, int Fret)> tones) => new(12,
            [.. tones.Select(t => new FigureDot(t.String, t.Fret, ScaleShapes.Degree(c.Pitch(t.String, t.Fret) - chord.Root), ((c.Pitch(t.String, t.Fret) - chord.Root) % 12 + 12) % 12 == 0 ? DotKind.Root : DotKind.Note))],
            Sound: b.Sound([.. tones], 120, 0.5));
        return
        [
            b.Read("what", "A chord, one note at a time",
                "An arpeggio is a chord's notes played one after another. Over that chord it is the safest line there is: every " +
                "note belongs. A triad has three notes, 1 3 5 (♭3 in a minor chord); a seventh chord adds its 7.\n\n" +
                "Here are {chord}'s notes between frets 2 and 6, its roots gold, played from the lowest up.",
                Tones(one, oneTones), Arg("chord", T6.Named(key, one))),
            b.Read("seventh", "With a seventh",
                "Add the 7 and the arpeggio takes the chord's colour: {five7}'s ♭7 sits a whole step below its root and pulls " +
                "the line on to {one}. Here are its notes in the same place, from the lowest up.",
                Tones(five7, fiveTones), Arg("five7", T6.Named(key, five7)), Arg("one", T6.Named(key, one))),
            b.Watch("watch", "Through the changes", "Each chord of I–vi–IV–V in {key}, its notes up and back, a bar each, over the chords.", b.Exercise(chart, T6.Numerals), Arg("key", key.Name())),
            b.Try("try", "Your turn", "Stay between frets 2 and 6: every chord's notes are there.", b.Exercise(chart, T6.Numerals)),
            b.Quiz("quiz", "Chord tones", "Play the note of the chord asked for, any octave.", 8, (random, i) =>
            {
                string[] kinds = ["", "m", "7", "m7", "maj7"];
                var quality = ChordQuality.Find(kinds[random.Next(kinds.Length)])!;
                var chord = new ChordSymbol(random.Next(12), quality);
                var tones = quality.Tones.Order().ToArray();
                var k = random.Next(tones.Length);
                string[] names = ["root", "3rd", "5th", "7th"];
                var pc = (chord.Root + tones[k]) % 12;
                var where = c.Lowest(pc, 7);
                return new Question(b.Ask("tone", "Play the {tone} of {chord}.", Arg("tone", names[k]), Arg("chord", chord.Name(new MusicalKey(chord.Root, quality.IsMinor).PrefersFlats))),
                    new PlayNote(c.Pitch(where.String, where.Fret), true, where));
            }),
        ];
    }

    // T10.3 --------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> ChordTones(LessonBuilder b)
    {
        var c = b.Context;
        var key = new MusicalKey(T5.RootAt(c, 3), false);
        var chords = T6.Prog(key, "I vi IV V");
        const int Lo = 2, Hi = 6;
        var scale = Harmony.ScaleOf(key);
        (int String, int Fret)? Place(int pitch)
        {
            for (var s = c.Strings - 1; s >= 0; s--)
                if (pitch - c.Tuning[s] is var f && f >= Lo && f <= Hi) return (s, f);
            return null;
        }
        // The 3rd of each chord in the window, each nearest the one before.
        var thirds = new List<(int String, int Fret)>();
        var previous = c.Pitch(c.Strings / 2, Lo + 2);
        foreach (var chord in chords)
        {
            var third = (chord.Root + (chord.Quality.IsMinor ? 3 : 4)) % 12;
            var places = Enumerable.Range(0, c.Strings).SelectMany(s => Enumerable.Range(Lo, Hi - Lo + 1).Select(f => (String: s, Fret: f)))
                .Where(x => c.Pitch(x.String, x.Fret) % 12 == third);
            var best = places.MinBy(t => Math.Abs(c.Pitch(t.String, t.Fret) - previous));
            thirds.Add(best);
            previous = c.Pitch(best.String, best.Fret);
        }
        var chart = b.Chart(70);
        chart.Hand(0, Lo);
        for (var bar = 0; bar < 8; bar++)
        {
            var t = thirds[bar % 4];
            var lastBar = bar == 7;
            chart.Backing(bar * 4, chords[bar % 4], 4);
            // The 3rd on the downbeat; on beat 4 the scale note above the next 3rd leads into it.
            var next = thirds[(bar + 1) % 4];
            var nextPitch = c.Pitch(next.String, next.Fret);
            var lead = Enumerable.Range(nextPitch + 1, 3).FirstOrDefault(p => scale.Contains(((p - key.Tonic) % 12 + 12) % 12));
            var leadAt = lead > 0 ? Place(lead) : null;
            chart.Note(bar * 4, t.String, t.Fret, lastBar || leadAt is null ? 4 : 3, Math.Clamp(t.Fret - Lo + 1, 1, 4));
            if (!lastBar && leadAt is { } l) chart.Note(bar * 4 + 3, l.String, l.Fret, 1, Math.Clamp(l.Fret - Lo + 1, 1, 4));
        }
        var names = string.Join(" ", thirds.Select(t => Harmony.Spell(key, c.Pitch(t.String, t.Fret) % 12)));
        return
        [
            b.Read("what", "Land on the chord",
                "Over changing chords, a line sounds as if it knows them when it lands on one of each chord's notes on the strong " +
                "beats. The 3rd is the strongest target: it is what makes the chord major or minor. Between targets anything " +
                "goes; the target is what the ear hears.\n\n" +
                "The 3rds of {chords} in {key}, close together between frets 2 and 6: {thirds}. Played one after another they " +
                "already trace the progression.",
                new NeckFigure(12, [.. thirds.Select((t, i) => new FigureDot(t.String, t.Fret, T6.Named(key, chords[i]), DotKind.Note))], Sound: b.Sound([.. thirds], 80, 2)),
                Arg("chords", T6.Names(key, chords, "–")), Arg("key", key.Name()), Arg("thirds", names)),
            b.Watch("watch", "Targets", "The 3rd of each chord on its downbeat; on beat 4 the note above the next 3rd leads into it.", b.Exercise(chart, T6.Numerals)),
            b.Try("try", "Your turn", "Over the chords: the 3rd on each downbeat, the note before it leading in.", b.Exercise(chart, T6.Numerals)),
            b.Quiz("quiz", "Hear the 3rd", "A chord is played. Play its 3rd (any octave).", 8, (random, i) =>
            {
                var minor = random.Next(2) == 0;
                var chord = new ChordSymbol(random.Next(12), minor ? ChordQuality.Find("m")! : ChordQuality.Major);
                var where = c.Lowest((chord.Root + (minor ? 3 : 4)) % 12, 7);
                return new Question(b.Ask("third", "Play the 3rd of this chord."), new PlayNote(c.Pitch(where.String, where.Fret), true, where), b.Sound([chord], 70, 3), Ear: true);
            }),
        ];
    }

    // T10.4 --------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> OneScale(LessonBuilder b)
    {
        var c = b.Context;
        var root = T5.RootAt(c, 5);
        var minorKey = new MusicalKey(root, true);
        var loop = T6.Prog(minorKey, "i VI VII i");
        var box = ScaleShapes.For(c.Tuning, root, MinorPenta)[0];
        var byPitch = box.Notes.OrderBy(n => c.Pitch(n.String, n.Fret)).ToList();
        var low = Math.Max(1, box.LowFret);
        int Fing(int fret) => fret == 0 ? -1 : Math.Clamp(fret - low + 1, 1, 4);
        (int Index, double Beats)[][] bars =
        [
            [(0, .5), (1, .5), (2, .5), (3, .5), (4, 1), (3, 1)],
            [(4, .5), (5, .5), (4, .5), (3, .5), (2, 2)],
            [(2, .5), (3, .5), (4, .5), (5, .5), (6, 1), (5, 1)],
            [(4, .5), (3, .5), (2, .5), (1, .5), (0, 2)],
        ];
        var one = b.Chart(80).Scale(root, MinorPenta, "minor pentatonic");
        one.Hand(0, low);
        for (var bar = 0; bar < 8; bar++)
        {
            one.Backing(bar * 4, loop[bar % 4], 4);
            var at = bar * 4.0;
            foreach (var (index, beats) in bars[bar % 4])
            {
                var n = byPitch[index];
                one.Note(at, n.String, n.Fret, beats, Fing(n.Fret));
                at += beats;
            }
        }
        var i7 = new ChordSymbol(root, ChordQuality.Find("7")!);
        var iv7 = new ChordSymbol((root + 5) % 12, ChordQuality.Find("7")!);
        var changes = b.Chart(70);
        for (var bar = 0; bar < 8; bar++)
        {
            var chord = bar % 2 == 0 ? i7 : iv7;
            Arpeggio(changes, bar, chord, low, low + 4);
            changes.Backing(bar * 4, chord, 4);
        }
        var major = new MusicalKey(root, false);
        string Third(ChordSymbol ch) => Harmony.Spell(major, (ch.Root + 4) % 12);
        return
        [
            b.Read("one", "One scale for the whole song",
                "When the chords stay in one key, one scale covers them all. Over {loop} in {key}, {root} minor pentatonic fits " +
                "every chord: none of its notes clashes with any of them. Most rock solos are played this way, and the scale " +
                "outlines on the highway show it.\n\n" +
                "The box, up and back.",
                T5.ShapeFigure(b, box, MinorPenta, b.Sound([.. byPitch.Concat(Enumerable.Reverse(byPitch).Skip(1)).Select(n => (n.String, n.Fret))], 120, 0.5)),
                Arg("loop", T6.Names(minorKey, loop, "–")), Arg("key", minorKey.Name()), Arg("root", T5.Name(root, minorKey.PrefersFlats))),
            b.Read("changes", "Following the changes",
                "When the chords leave the key, the notes that fit move with them. In a blues, {i7} and {iv7} each have their own " +
                "3rd: {third1} in {i7}, {third2} in {iv7}. One pentatonic can't hold both; following the changes means playing " +
                "each chord's own notes while it sounds, landing on its 3rd. Many players mix the two: the pentatonic for the " +
                "feel, the chord tones on the changes.\n\n" +
                "Hear {i7}, then {iv7}.",
                T6.Figure(b, major, [i7, iv7]),
                Arg("i7", T6.Named(major, i7)), Arg("iv7", T6.Named(major, iv7)), Arg("third1", Third(i7)), Arg("third2", Third(iv7))),
            b.Watch("one.watch", "One box, every chord", "Minor pentatonic over {loop}: the same box over every chord.", b.Exercise(one, T5.ScaleView), Arg("loop", T6.Names(minorKey, loop, "–"))),
            b.Try("one.try", "Your turn", "One box over the whole loop.", b.Exercise(one, T5.ScaleView)),
            b.Watch("changes.watch", "Each chord its notes", "Over {i7} its own notes, over {iv7} its own: the line moves with the chords.", b.Exercise(changes, T6.Numerals),
                Arg("i7", T6.Named(major, i7)), Arg("iv7", T6.Named(major, iv7))),
            b.Try("changes.try", "Your turn", "Follow the changes: each chord's notes, up and back.", b.Exercise(changes, T6.Numerals)),
            b.Quiz("quiz", "Which is the 3rd?", "The 3rd is the note to land on. Which is it?", 8, (random, i) =>
            {
                string[] kinds = ["", "m", "7", "m7"];
                var quality = ChordQuality.Find(kinds[random.Next(kinds.Length)])!;
                var chord = new ChordSymbol(random.Next(12), quality);
                var minor = quality.IsMinor;
                string N(int interval) => NoteIn(chord.Root, minor, (chord.Root + interval) % 12);
                var right = Text.Of(N(minor ? 3 : 4));
                var (options, correct) = Shuffle(random, right, [Text.Of(N(0)), Text.Of(N(7)), Text.Of(N(minor ? 4 : 3))]);
                return new Question(b.Ask("third", "Which note is the 3rd of {chord}?", Arg("chord", chord.Name(new MusicalKey(chord.Root, minor).PrefersFlats))), new Choose(options, correct));
            }),
        ];
    }

    // T10.5 --------------------------------------------------------------------------------------------------------

    public static IReadOnlyList<Step> WholeSong(LessonBuilder b)
    {
        (string Name, string Question, string Right, string[] Wrong)[] form =
        [
            ("chorus", "Which part usually comes back with the same words, often the song's title?", "Chorus", ["Verse", "Bridge", "Intro"]),
            ("verse", "Which part brings the same music with new words each time?", "Verse", ["Chorus", "Bridge", "Outro"]),
            ("bridge", "Which part comes once, late in the song, somewhere new?", "Bridge", ["Verse", "Chorus", "Intro"]),
            ("home", "Where does a song's key show most clearly?", "The chord it rests on at the end", ["Its fastest passage", "Its highest note", "The first chord of the bridge"]),
        ];
        var link = b.T("link", "{n} different chords");
        var anySong = new LinkQuery("wholesong", s => s.Notes >= 40 && s.ChordNames.Length >= 3 && s.Key.Length > 0 ? 1 : 0,
            s => link with { Args = [Arg("n", s.ChordNames.Length)] }, true);
        return
        [
            b.Read("form", "Form",
                "A song is built from sections: an intro, verses (the same music, new words), a chorus (the same music and words, " +
                "the hook), often a bridge (once, somewhere new), a solo, an outro. The section strip above the play bar names them " +
                "from the chart, and practice repeats any of them.\n\n" +
                "Knowing the form is half of learning a song: a verse learned is every verse learned."),
            b.Read("details", "What the song details tell",
                "Songs → a song → Details lists what the theory code found: the song's key, each section's key when it changes, " +
                "the chords of each section as names and numerals (I–V–vi–IV), and the scales of its single-note passages with " +
                "where they lie on the neck. With Profiles → Music theory on, the highway and the tab show the same as you play."),
            b.Read("plan", "Reading it yourself",
                "Pick a song you know and, before looking at the details, work it out: where does it rest (the key)? Which chords " +
                "come round, and what are their numbers? Which scale does the riff or the solo use, and where on the neck? Which " +
                "section repeats?\n\n" +
                "On the next step, songs open with the labels off, so the work is yours."),
            b.Quiz("quiz", "Parts of a song", "What each part of a song does.", form.Length, (random, i) =>
            {
                var q = form[i];
                var right = b.T("opt." + q.Name + ".right", q.Right);
                var wrong = q.Wrong.Select((w, k) => b.T($"opt.{q.Name}.{k}", w));
                var (options, correct) = Shuffle(random, right, wrong);
                return new Question(b.Ask(q.Name, q.Question), new Choose(options, correct));
            }),
            b.CheckOut(new LessonView { Theory = false }, 0.4, anySong),
            b.Read("compare", "Compare",
                "Then open the song's details and compare: the key, the progressions, the scales. Where you differ, play the " +
                "passage again and listen for why: a chord that borrows from another key, a solo that starts on another note than " +
                "home. Every song read this way makes the next one quicker."),
        ];
    }
}
