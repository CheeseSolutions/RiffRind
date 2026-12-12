using RiffRind.Learn.Guitar;
using RiffRind.Music.Guitar;
using RiffRind.Music;
using RiffRind.Songs;
using static RiffRind.Learn.LessonBuilder;
using static RiffRind.Learn.Lessons.Common;

namespace RiffRind.Learn.Lessons;

/// <summary>
/// Ear course, E2.2 to E3.3 (docs/learn.md §4): chord kinds, bass notes, the home note, progressions and melodies by ear.
/// Sounds from the synthesized guitar through the seat's tone; answers chosen or played back.
/// </summary>
internal static class E2
{
    public static IReadOnlyList<Step> ChordKinds(LessonBuilder b) =>
    [
        b.Read("triads", "More colours",
            "Beyond major and minor: the power chord (5) is hollow and strong; sus4 hangs, wanting to fall back to the third; " +
            "diminished is tense and dark; augmented floats, unresolved.\n\n" +
            "C5, Csus4, Cdim, Caug.",
            Boxes(b, "C5", "Csus4", "Cdim", "Caug")),
        b.Read("sevenths", "Sevenths",
            "A seventh on top adds colour. The 7 (dominant) is bluesy and restless, it wants to move; maj7 is soft and dreamy; m7 " +
            "is mellow, minor without the sadness.\n\n" +
            "C7, Cmaj7, Cm7.",
            Boxes(b, "C7", "Cmaj7", "Cm7")),
        b.Quiz("triads.quiz", "Name the triad", "A chord is played on a random root. What kind is it?", 10,
            (random, i) => T4.KindByEar(b, random, ["", "m", "5", "sus4", "dim", "aug"], ["Major", "Minor", "Power chord", "Sus4", "Diminished", "Augmented"])),
        b.Quiz("sevenths.quiz", "Name the seventh", "Which seventh chord is it?", 8,
            (random, i) => T4.KindByEar(b, random, ["7", "maj7", "m7"], ["Dominant 7", "Major 7", "Minor 7"])),
    ];

    public static IReadOnlyList<Step> BassNotes(LessonBuilder b) =>
    [
        b.Read("what", "The lowest note",
            "Under every chord, the lowest note colours it. Usually it's the root; with another chord tone in the bass the chord " +
            "is an inversion (C/E: C with E lowest), lighter and moving.\n\n" +
            "To hear the bass note, listen past the chord to the bottom, and hum it. Then find it on your {instrument}.",
            Boxes(b, "C", "C/E", "C/G")),
        b.Quiz("quiz", "Play the bass note", "A chord is played. Play its lowest note (any octave).", 8, (random, i) =>
        {
            var c = b.Guitar;
            var root = random.Next(12);
            var quality = random.Next(2) == 0 ? ChordQuality.Major : ChordQuality.Minor;
            // Root position at first, inversions later.
            var bass = i < 3 ? root : (root + quality.Tones[random.Next(3)]) % 12;
            var chord = new ChordSymbol(root, quality, bass);
            var where = c.Lowest(bass, 7);
            return new Question(b.Ask("bass", "Play the lowest note of this chord."), new PlayNote(c.Pitch(where.String, where.Fret), true, where), b.Sound([chord], 70, 3), Ear: true);
        }),
    ];

    public static IReadOnlyList<Step> HomeNote(LessonBuilder b) =>
    [
        b.Read("what", "Where it rests",
            "Every key has a home, the tonic: the note a melody wants to end on, the chord that feels like arriving. Play a " +
            "progression and stop before its end, and you can hear where it wants to go.\n\n" +
            "Hum the note that would end it; then find it on the {instrument}."),
        b.Quiz("quiz", "Play the home note", "A progression plays. Play the note that sounds like home (any octave).", 8, (random, i) =>
        {
            var c = b.Guitar;
            var minor = i >= 4 && random.Next(2) == 0;
            var key = new MusicalKey(random.Next(12), minor);
            var progression = minor ? T6.Prog(key, "i iv VII III") : T6.Prog(key, "I IV V IV");
            var where = c.Lowest(key.Tonic, 7);
            return new Question(b.Ask("home", "Play the note that sounds like home."), new PlayNote(c.Pitch(where.String, where.Fret), true, where), T6.Sound(b, progression), Ear: true);
        }),
    ];

    public static IReadOnlyList<Step> Progressions(LessonBuilder b) =>
    [
        b.Read("what", "Chords by number",
            "In a key you know, the chords have characters: I is home, IV a step away and open, V tense and pulling back, vi " +
            "the dark twin of I, ♭VII the rock chord from outside the key.\n\n" +
            "Listen for the bass moving and for bright against dark. Theory lesson T6.9 asks the same questions with progressions " +
            "you play."),
        b.Quiz("quiz", "Name the progression", "Which numerals does it play? The key is named.", 10,
            (random, i) => T6.ByEar(b, random, ["I IV V I", "I V vi IV", "I vi IV V", "I ♭VII IV I", "vi IV I V", "I IV vi V"], true)),
    ];

    /// <summary>A short phrase in a major key: <paramref name="length"/> notes from its scale near the root, starting on it.</summary>
    private static (int String, int Fret)[] Phrase(GuitarContext c, Random random, int length)
    {
        var root = T5.RootAt(c, 3);
        var shape = ScaleShapes.For(c.Tuning, root, Scale.Major.Intervals)[0];
        var byPitch = shape.Notes.OrderBy(n => c.Pitch(n.String, n.Fret)).ToList();
        var at = byPitch.FindIndex(n => n.Interval == 0);
        // Steps of a second or third, mostly; stays within the first octave and a half.
        var notes = new List<(int, int)> { (byPitch[at].String, byPitch[at].Fret) };
        for (var k = 1; k < length; k++)
        {
            var step = random.Next(5) switch { 0 => -2, 1 => -1, 2 => 1, 3 => 1, _ => 2 };
            var top = Math.Min(byPitch.Count - 1, 10);
            // Turned back at the ends, so a note is never simply repeated.
            if (at + step < 0 || at + step > top) step = -step;
            at += step;
            notes.Add((byPitch[at].String, byPitch[at].Fret));
        }
        return [.. notes];
    }

    public static IReadOnlyList<Step> Melodies(LessonBuilder b)
    {
        var c = b.Guitar;
        (int String, int Fret)[] phrase = [];
        var length = 3;
        return
        [
            b.Read("what", "Note by note",
                "A melody played back is a chain of small steps: the first note (here always the key's root, shown), then up or down, " +
                "a little or more. Sing it, find the first note, and follow it step by step.\n\n" +
                "Each phrase is played; then you play it back one note at a time."),
            b.Quiz("quiz", "Play it back", "Play the phrase back, one note at a time. Hear it again as often as you like.", 17, (random, i) =>
            {
                // Phrases of three notes, then four; each note is a question.
                length = i < 9 ? 3 : 4;
                var first = i < 9 ? 0 : 9;
                var index = (i - first) % length;
                if (index == 0) phrase = Phrase(c, random, length);
                if (phrase.Length != length) phrase = Phrase(c, random, length);
                var sound = b.Sound(phrase, 90, 1);
                var (s, f) = phrase[index];
                var prompt = b.Ask("note", "Note {n} of {count}: play it.", Arg("n", index + 1), Arg("count", length));
                return new Question(prompt, new PlayNote(c.Pitch(s, f), false, (s, f)), sound,
                    new NeckFigure(12, [new FigureDot(phrase[0].String, phrase[0].Fret, c.NoteName(phrase[0].String, phrase[0].Fret), DotKind.Root)]), Ear: index == 0);
            }),
        ];
    }
}
