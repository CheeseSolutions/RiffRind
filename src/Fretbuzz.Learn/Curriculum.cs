namespace Fretbuzz.Learn;

/// <summary>A lesson in the catalog. <see cref="Content"/> writes its steps; null while it isn't written yet (listed, not playable).</summary>
public sealed record Lesson(string Id, Text Title, Text Summary, int Minutes, Func<LessonBuilder, IReadOnlyList<Step>>? Content)
{
    public bool Ready => Content is not null;

    /// <summary>The lesson's steps for <paramref name="context"/>.</summary>
    public LessonPlan Build(LessonContext context) =>
        new(Id, Content is null ? [] : Content(new LessonBuilder(Id, context)));
}

public sealed record Unit(string Id, Text Title, IReadOnlyList<Lesson> Lessons);

public sealed record Course(string Id, Text Title, IReadOnlyList<Unit> Units);

/// <summary>
/// Every course, unit and lesson of docs/learn.md §4, in order, and the suggested path through them (§3). Lessons are
/// never locked; the path decides only what "Continue" offers.
/// </summary>
public static class Curriculum
{
    private static readonly Dictionary<string, string> CatalogTexts = [];

    private static Text Say(string key, string words)
    {
        CatalogTexts.TryAdd(key, words);
        return new Text(key);
    }

    private static Lesson L(string id, string title, string summary, int minutes = 8, Func<LessonBuilder, IReadOnlyList<Step>>? content = null) =>
        new(id, Say($"learn.{id}.title", title), Say($"learn.{id}.summary", summary), minutes, content);

    private static Unit U(string id, string title, params Lesson[] lessons) => new(id, Say($"learn.unit.{id}", title), lessons);

    public static IReadOnlyList<Course> Courses { get; } =
    [
        new("theory", Say("learn.course.theory", "Theory"),
        [
            U("T1", "The fretboard and notes",
                L("T1.1", "Strings, frets and tab", "String names, frets, and how tab and the highway show them.", 8, Lessons.T1.StringsFretsTab),
                L("T1.2", "The musical alphabet", "A to G, half and whole steps, sharps and flats.", 8, Lessons.T1.Alphabet),
                L("T1.3", "Notes on the two lowest strings", "The root strings and their landmarks.", 10, Lessons.T1.LowStrings),
                L("T1.4", "Octaves", "The octave shapes and the 12th fret."),
                L("T1.5", "Every note on the neck", "Finding any note from the root strings."),
                L("T1.6", "Why tuning works", "Unisons at the 5th fret, tuning by ear.")),
            U("T2", "Rhythm and time",
                L("T2.1", "Beat, tempo, bars", "Pulse, bpm, counting, bar lines."),
                L("T2.2", "Note values", "Whole, half, quarter and eighth notes and rests."),
                L("T2.3", "Strumming patterns", "Down on the beat, up on the \"and\"."),
                L("T2.4", "Sixteenths, dots and ties", "1-e-and-a, dotted notes, ties."),
                L("T2.5", "Syncopation", "Accents off the beat, pushes."),
                L("T2.6", "Triplets and swing", "Three in a beat, the shuffle feel."),
                L("T2.7", "Time signatures", "4/4, 3/4, 6/8, 12/8 and odd meters.")),
            U("T3", "Intervals",
                L("T3.1", "What an interval is", "Distance in half steps, naming by number."),
                L("T3.2", "Seconds and thirds", "m2, M2, m3, M3 on the neck."),
                L("T3.3", "Fourths, fifths and the octave", "P4, P5, P8; the power chord as root and fifth."),
                L("T3.4", "Sixths, sevenths and the tritone", "m6, M6, m7, M7 and the tritone."),
                L("T3.5", "Interval shapes on the neck", "Each interval's shape, the B-string shift."),
                L("T3.6", "Inversions and compound intervals", "3rd and 6th, 9 = 2, 11 = 4, 13 = 6.")),
            U("T4", "Chord basics",
                L("T4.1", "Triads", "Root, third and fifth: stacked thirds."),
                L("T4.2", "Major and minor", "One note apart: the third."),
                L("T4.3", "Reading chord names", "C, Cm, C5, C7, Cmaj7, Csus4, C/G."),
                L("T4.4", "Power chords", "Root and fifth, neither major nor minor."),
                L("T4.5", "Suspended chords", "sus2, sus4 and how they resolve."),
                L("T4.6", "Diminished and augmented", "dim, aug and their tension."),
                L("T4.7", "Inversions and slash chords", "The bass note, C/E, G/B."),
                L("T4.8", "Barre chords as moving shapes", "E and A shapes, named by their root.")),
            U("T5", "Scales and keys",
                L("T5.1", "What a scale is", "The major scale's steps, on one string."),
                L("T5.2", "The major scale in one position", "Degrees 1 to 7 in one box."),
                L("T5.3", "Keys", "A scale with a home; the key of a song."),
                L("T5.4", "Minor pentatonic, box 1", "The guitarist's workhorse: 1 ♭3 4 5 ♭7."),
                L("T5.5", "Natural minor and the relative key", "Same notes as a major, another home."),
                L("T5.6", "Major pentatonic", "The same box, the other home."),
                L("T5.7", "The blues scale", "The blue note; major blues."),
                L("T5.8", "All five pentatonic boxes", "Connecting the boxes up the neck."),
                L("T5.9", "The major scale everywhere", "The CAGED shapes and how they join."),
                L("T5.10", "Finding the key", "By the chords, the last chord, the bass.")),
            U("T6", "Harmony: chords in a key",
                L("T6.1", "The chords of a key", "I ii iii IV V vi vii°."),
                L("T6.2", "Roman numerals", "Numbers instead of names."),
                L("T6.3", "I–IV–V", "The three-chord song."),
                L("T6.4", "The 12-bar blues", "I7 IV7 V7, quick change, turnaround."),
                L("T6.5", "Minor keys", "i iv v, i ♭VI ♭VII, the major V."),
                L("T6.6", "The pop progressions", "I–V–vi–IV, vi–IV–I–V, ii–V–I."),
                L("T6.7", "Borrowed chords", "♭VII, ♭VI and iv in a major key."),
                L("T6.8", "Cadences", "Authentic, plagal, deceptive, half."),
                L("T6.9", "Hearing progressions", "Common progressions by ear.")),
            U("T7", "Thinking in relations",
                L("T7.1", "Same shape, other root", "A riff is a pattern of intervals."),
                L("T7.2", "Numbers, not names", "Key-free progressions, the Nashville numbers."),
                L("T7.3", "Transposing", "Moving melodies and chords to another key."),
                L("T7.4", "The capo", "Shapes and the sounding key."),
                L("T7.5", "Other tunings", "Half step down, drop D, open tunings."),
                L("T7.6", "Modulation", "Key changes.")),
            U("T8", "Seventh chords and beyond",
                L("T8.1", "Three sevenths", "7, maj7, m7: sound and job."),
                L("T8.2", "Half-diminished and diminished 7", "m7♭5 and dim7."),
                L("T8.3", "A key in sevenths", "Imaj7 ii7 iii7 IVmaj7 V7 vi7 viiø7."),
                L("T8.4", "Sixths, add9 and sus", "Colours on top of a triad."),
                L("T8.5", "Ninths and further", "9, 11, 13 and what to leave out."),
                L("T8.6", "Voicings", "Shells, triads on string sets, drop-2."),
                L("T8.7", "Altered chords", "7♯9, 7♭9 and their tension.")),
            U("T9", "Modes and more scales",
                L("T9.1", "What a mode is", "The major scale from another degree."),
                L("T9.2", "Dorian", "Minor with a natural 6."),
                L("T9.3", "Mixolydian", "Major with a ♭7."),
                L("T9.4", "Lydian and Phrygian", "♯4 dreamy, ♭2 dark."),
                L("T9.5", "Locrian", "Why it is rare."),
                L("T9.6", "Harmonic minor", "The raised 7th, phrygian dominant."),
                L("T9.7", "Melodic minor", "The idea and its jazz use.")),
            U("T10", "Playing over chords",
                L("T10.1", "Three notes per string", "For speed and range."),
                L("T10.2", "Arpeggios", "Triads and sevenths across the neck."),
                L("T10.3", "Chord tones", "Landing on the third of each chord."),
                L("T10.4", "One scale or the changes", "When a pentatonic covers it, when to follow."),
                L("T10.5", "Reading a whole song", "Form, key, progressions and scales.")),
        ]),
        new("technique", Say("learn.course.technique", "Technique"),
        [
            U("P1", "First steps",
                L("P1.1", "Holding the guitar and pick", "Posture, the pick, the thumb behind the neck.", 6, Lessons.P1.Holding),
                L("P1.2", "Tuning up", "The tuner, the strings' names, a quick re-tune.", 5, Lessons.P1.Tuning),
                L("P1.3", "Open strings", "Picking one string cleanly.", 6, Lessons.P1.OpenStrings),
                L("P1.4", "Fretting a note", "Just behind the fret; the finger numbers.", 8, Lessons.P1.Fretting),
                L("P1.5", "Alternate picking", "Down, up, down, up.", 8, Lessons.P1.Alternate),
                L("P1.6", "Your first riff", "Putting it together.", 8, Lessons.P1.FirstRiff)),
            U("P2", "Fretting hand and picking hand",
                L("P2.1", "One finger per fret", "The 1-2-3-4 chromatic."),
                L("P2.2", "String crossing", "Inside and outside picking."),
                L("P2.3", "Down-picking", "All downs for drive."),
                L("P2.4", "Position shifts", "Moving along the neck without a gap."),
                L("P2.5", "Economy and hybrid picking", "Downs across strings, pick and finger."),
                L("P2.6", "String skipping", "Skipping strings accurately.")),
            U("P3", "Chords",
                L("P3.1", "First chords: Em and Am", "Every string ringing."),
                L("P3.2", "E, A, D", "Three more open chords."),
                L("P3.3", "G and C", "And G–C–D."),
                L("P3.4", "Changing chords", "Pivot fingers, one-minute changes."),
                L("P3.5", "Strumming with chords", "Patterns on a progression."),
                L("P3.6", "Power chords", "Two and three fingers, the rest muted."),
                L("P3.7", "Muting unused strings", "Clean chords without noise."),
                L("P3.8", "Barre chords", "F and Bm."),
                L("P3.9", "Arpeggiating chords", "String by string, let ring.")),
            U("P4", "Legato",
                L("P4.1", "Hammer-ons", "Sounding a note with the fretting hand."),
                L("P4.2", "Pull-offs", "Flicking off, also to an open string."),
                L("P4.3", "Trills and legato runs", "Combining them evenly.")),
            U("P5", "Slides",
                L("P5.1", "Slides between notes", "Keeping pressure, arriving in time."),
                L("P5.2", "Slides in and out", "From and to nowhere.")),
            U("P6", "Bends and vibrato",
                L("P6.1", "Half-step bends", "Three fingers push."),
                L("P6.2", "Whole-step bends", "The standard bend, in tune."),
                L("P6.3", "Bend and release", "Coming back down in pitch."),
                L("P6.4", "Vibrato", "Width and speed."),
                L("P6.5", "Pre-bends", "Bending before picking."),
                L("P6.6", "Unison and double-stop bends", "Bending to a fretted note's pitch."),
                L("P6.7", "Bends with vibrato", "Holding the bend, adding vibrato.")),
            U("P7", "Muting",
                L("P7.1", "Palm mutes", "The heel at the bridge."),
                L("P7.2", "Dead notes", "Fret-hand mutes, percussive strums."),
                L("P7.3", "Chugs and accents", "Muted and open hits.")),
            U("P8", "Harmonics",
                L("P8.1", "Natural harmonics", "12th, 7th, 5th fret."),
                L("P8.2", "Pinch harmonics", "The thumb's edge after the pick."),
                L("P8.3", "Tapped harmonics", "12 frets above the fretted note.")),
            U("P9", "Speed and feel",
                L("P9.1", "Tremolo picking", "Fast, even picking."),
                L("P9.2", "Gallops", "Two rhythms of three."),
                L("P9.3", "Accents, staccato, let ring", "Dynamics and length."),
                L("P9.4", "Building speed", "Metronome, bursts, relaxing.")),
            U("P10", "Advanced techniques",
                L("P10.1", "Tapping", "The picking hand on the neck."),
                L("P10.2", "Fret-hand tapping", "Hammer-ons from nowhere."),
                L("P10.3", "Sweep picking", "One stroke across strings."),
                L("P10.4", "Whammy and dives", "If the guitar has a bar.")),
            U("P11", "Fingerstyle",
                L("P11.1", "Thumb and fingers", "p-i-m-a."),
                L("P11.2", "Travis picking", "Alternating thumb, melody on top."),
                L("P11.3", "Pinch and pluck", "Thumb and finger together.")),
        ]),
        new("ear", Say("learn.course.ear", "Ear"),
        [
            U("E1", "Pitch and intervals",
                L("E1.1", "Higher or lower", "Pitch direction."),
                L("E1.2", "Play it back", "Matching a heard note."),
                L("E1.3", "Intervals by ear: 3rds, 4ths, 5ths, octaves", "Each one's character."),
                L("E1.4", "Intervals by ear: all of them", "Seconds, sixths, sevenths, the tritone.")),
            U("E2", "Chords by ear",
                L("E2.1", "Major or minor", "The two colours."),
                L("E2.2", "Chord kinds", "5, sus, 7, maj7, m7, dim, aug."),
                L("E2.3", "Bass notes", "The lowest note of a chord.")),
            U("E3", "Keys and progressions by ear",
                L("E3.1", "The home note", "Hearing the tonic."),
                L("E3.2", "Progressions by ear", "I, IV, V, vi, ♭VII in a key."),
                L("E3.3", "Melodies by ear", "Short phrases played back.")),
            U("E4", "Transcribing",
                L("E4.1", "Transcribing a riff", "From a song's audio, slowed down.")),
        ]),
    ];

    /// <summary>
    /// The suggested order (docs/learn.md §3): the two courses interleaved so what is learned is played at once.
    /// Lessons not in it come after it in catalog order.
    /// </summary>
    public static IReadOnlyList<string> Path { get; } =
    [
        "P1.1", "P1.2", "T1.1", "P1.3", "T1.2", "P1.4", "T1.3", "P1.5", "P1.6", "T2.1", "T2.2",
        "P3.1", "P3.2", "T4.1", "T4.2", "P3.3", "T4.3", "P3.4", "T2.3", "P3.5", "E1.1", "E1.2", "T2.4", "T2.5", "P2.1", "P2.2", "P2.3",
        "P3.6", "P3.7", "T4.4", "P7.1", "P7.2", "P7.3", "T1.4", "T1.5", "T1.6", "T3.1", "T3.2", "T3.3", "T3.4", "E1.3", "E2.1",
        "P3.8", "T4.8", "T5.1", "T5.2", "T5.3", "T6.1", "T6.2", "T6.3",
        "T5.4", "P4.1", "P4.2", "P4.3", "P5.1", "P5.2", "P6.1", "P6.2", "P6.3", "P6.4", "T5.5", "T5.6", "T5.7", "T6.4", "T6.5", "E3.1", "E3.2",
        "T5.8", "T5.9", "T5.10", "T6.6", "T6.7", "T6.8", "T6.9", "T7.1", "T7.2", "T7.3", "T7.4", "T7.5", "T7.6", "T8.1", "T8.2", "T8.3",
        "P6.5", "P6.6", "P6.7", "P8.1", "P8.2", "P8.3", "P9.1", "P9.2", "P9.3", "P9.4", "P3.9", "E1.4", "E2.2", "E2.3", "E3.3",
    ];

    /// <summary>Every lesson in catalog order.</summary>
    public static IEnumerable<Lesson> All => Courses.SelectMany(c => c.Units).SelectMany(u => u.Lessons);

    public static Lesson? Find(string id) => All.FirstOrDefault(l => l.Id == id);

    /// <summary>The unit a lesson is in.</summary>
    public static Unit UnitOf(string lessonId) => Courses.SelectMany(c => c.Units).First(u => u.Lessons.Any(l => l.Id == lessonId));

    /// <summary>Every lesson in the order "Continue" walks: the path, then the rest.</summary>
    public static IEnumerable<Lesson> InPathOrder()
    {
        var byId = All.ToDictionary(l => l.Id);
        foreach (var id in Path) if (byId.Remove(id, out var lesson)) yield return lesson;
        foreach (var lesson in All) if (byId.ContainsKey(lesson.Id)) yield return lesson;
    }

    /// <summary>The first lesson along the path that is written and not done yet, or null when all are.</summary>
    public static Lesson? Next(Func<string, bool> done) => InPathOrder().FirstOrDefault(l => l.Ready && !done(l.Id));

    private static Dictionary<string, string>? _english;

    /// <summary>
    /// Every lesson text in English by key, for the string table: the catalog's, and each written lesson's (built
    /// once for a guitar and once for a bass, so the texts of either branch are in).
    /// </summary>
    public static IReadOnlyDictionary<string, string> English
    {
        get
        {
            if (_english is not null) return _english;
            var texts = new Dictionary<string, string>(CatalogTexts);
            foreach (var lesson in All)
            {
                if (lesson.Content is not { } content) continue;
                foreach (var context in Contexts) content(new LessonBuilder(lesson.Id, context, texts));
            }
            return _english = texts;
        }
    }

    /// <summary>Instruments every lesson must build for: 6, 7 and 8 strings, drop D, a 4- and a 5-string bass, left-handed.</summary>
    public static IReadOnlyList<LessonContext> Contexts { get; } =
    [
        LessonContext.Standard,
        new(Music.Instrument.Guitar, [35, 40, 45, 50, 55, 59, 64]),
        new(Music.Instrument.Guitar, [30, 35, 40, 45, 50, 55, 59, 64]),
        new(Music.Instrument.Guitar, [38, 45, 50, 55, 59, 64]),
        new(Music.Instrument.Bass, [28, 33, 38, 43]),
        new(Music.Instrument.Bass, [23, 28, 33, 38, 43]),
        new(Music.Instrument.Guitar, [40, 45, 50, 55, 59, 64], LeftHanded: true),
    ];
}
