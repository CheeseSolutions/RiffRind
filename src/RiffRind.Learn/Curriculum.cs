namespace RiffRind.Learn;

/// <summary>
/// A lesson in the catalog. <see cref="Content"/> writes its steps; null while it isn't written yet (listed, not
/// playable). <see cref="Links"/> writes its "In your songs" step, the last (docs/learn.md §7), when it has one.
/// <see cref="For"/>: the kind of instrument it is written for; null: any (its words, sounds and exercises use only
/// what every <see cref="LessonContext"/> has).
/// </summary>
public sealed record Lesson(string Id, Text Title, Text Summary, int Minutes, Func<LessonBuilder, IReadOnlyList<Step>>? Content,
    Func<LessonBuilder, CheckOutStep>? Links = null, Music.InstrumentKind? For = Music.InstrumentKind.Guitar)
{
    public bool Ready => Content is not null;
    /// <summary>Whether the lesson can be taken on <paramref name="context"/>'s instrument.</summary>
    public bool Fits(LessonContext context) => Fits(context.Kind);
    public bool Fits(Music.InstrumentKind kind) => For is null || For == kind;

    /// <summary>The lesson's steps for <paramref name="context"/> (none when it is written for another kind of instrument).</summary>
    public LessonPlan Build(LessonContext context) => new(Id, Content is null || !Fits(context) ? [] : context.Build(Steps));

    /// <summary>The lesson's song links for <paramref name="context"/> without building its steps (the lesson card's preview).</summary>
    public CheckOutStep? SongLinks(LessonContext context) => Fits(context) ? Links?.Invoke(new LessonBuilder(Id, context)) : null;

    private IReadOnlyList<Step> Steps(LessonContext context)
    {
        var b = new LessonBuilder(Id, context);
        var steps = Content!(b);
        return Links is null ? steps : [.. steps, Links(b)];
    }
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

    /// <summary>A lesson for the guitar (and bass): it speaks of strings and frets.</summary>
    private static Lesson L(string id, string title, string summary, int minutes = 8, Func<LessonBuilder, IReadOnlyList<Step>>? content = null) =>
        new(id, Say($"learn.{id}.title", title), Say($"learn.{id}.summary", summary), minutes, content, content is null ? null : Lessons.Links.Of(id));

    /// <summary>A lesson for any instrument.</summary>
    private static Lesson Any(string id, string title, string summary, int minutes, Func<LessonBuilder, IReadOnlyList<Step>> content) =>
        L(id, title, summary, minutes, content) with { For = null };

    private static Unit U(string id, string title, params Lesson[] lessons) => new(id, Say($"learn.unit.{id}", title), lessons);

    public static IReadOnlyList<Course> Courses { get; } = WithReviews(
    [
        new("theory", Say("learn.course.theory", "Theory"),
        [
            U("T1", "The fretboard and notes",
                L("T1.1", "Strings, frets and tab", "String names, frets, and how tab and the highway show them.", 8, Lessons.T1.StringsFretsTab),
                L("T1.2", "The musical alphabet", "A to G, half and whole steps, sharps and flats.", 8, Lessons.T1.Alphabet),
                L("T1.3", "Notes on the two lowest strings", "The root strings and their landmarks.", 10, Lessons.T1.LowStrings),
                L("T1.4", "Octaves", "The octave shapes and the 12th fret.", 8, Lessons.T1.Octaves),
                L("T1.5", "Every note on the neck", "Finding any note from the root strings.", 8, Lessons.T1.EveryNote),
                L("T1.6", "Why tuning works", "Unisons at the 5th fret, tuning by ear.", 8, Lessons.T1.WhyTuning)),
            U("T2", "Rhythm and time",
                L("T2.1", "Beat, tempo, bars", "Pulse, bpm, counting, bar lines.", 8, Lessons.T2.Beat),
                L("T2.2", "Note values", "Whole, half, quarter and eighth notes and rests.", 8, Lessons.T2.Values),
                L("T2.3", "Strumming patterns", "Down on the beat, up on the \"and\".", 8, Lessons.T2.Strumming),
                L("T2.4", "Sixteenths, dots and ties", "1-e-and-a, dotted notes, ties.", 8, Lessons.T2.Sixteenths),
                L("T2.5", "Syncopation", "Accents off the beat, pushes.", 8, Lessons.T2.Syncopation),
                L("T2.6", "Triplets and swing", "Three in a beat, the shuffle feel.", 8, Lessons.T2.Triplets),
                L("T2.7", "Time signatures", "4/4, 3/4, 6/8, 12/8 and odd meters.", 8, Lessons.T2.Signatures)),
            U("T3", "Intervals",
                L("T3.1", "What an interval is", "Distance in half steps, naming by number.", 8, Lessons.T3.WhatIs),
                L("T3.2", "Seconds and thirds", "m2, M2, m3, M3 on the neck.", 8, Lessons.T3.Seconds),
                L("T3.3", "Fourths, fifths and the octave", "P4, P5, P8; the power chord as root and fifth.", 8, Lessons.T3.Fifths),
                L("T3.4", "Sixths, sevenths and the tritone", "m6, M6, m7, M7 and the tritone.", 8, Lessons.T3.Sixths),
                L("T3.5", "Interval shapes on the neck", "Each interval's shape, the B-string shift.", 8, Lessons.T3.Shapes),
                L("T3.6", "Inversions and compound intervals", "3rd and 6th, 9 = 2, 11 = 4, 13 = 6.", 8, Lessons.T3.Inversions)),
            U("T4", "Chord basics",
                L("T4.1", "Triads", "Root, third and fifth: stacked thirds.", 8, Lessons.T4.Triads),
                L("T4.2", "Major and minor", "One note apart: the third.", 8, Lessons.T4.MajorMinor),
                L("T4.3", "Reading chord names", "C, Cm, C5, C7, Cmaj7, Csus4, C/G.", 8, Lessons.T4.ChordNames),
                L("T4.4", "Power chords", "Root and fifth, neither major nor minor.", 8, Lessons.T4.PowerChords),
                L("T4.5", "Suspended chords", "sus2, sus4 and how they resolve.", 8, Lessons.T4.Suspended),
                L("T4.6", "Diminished and augmented", "dim, aug and their tension.", 8, Lessons.T4.DimAug),
                L("T4.7", "Inversions and slash chords", "The bass note, C/E, G/B.", 8, Lessons.T4.SlashChords),
                L("T4.8", "Barre chords as moving shapes", "E and A shapes, named by their root.", 8, Lessons.T4.Barres)),
            U("T5", "Scales and keys",
                L("T5.1", "What a scale is", "The major scale's steps, on one string.", 8, Lessons.T5.WhatIs),
                L("T5.2", "The major scale in one position", "Degrees 1 to 7 in one box.", 8, Lessons.T5.OnePosition),
                L("T5.3", "Keys", "A scale with a home; the key of a song.", 8, Lessons.T5.Keys),
                L("T5.4", "Minor pentatonic, box 1", "The guitarist's workhorse: 1 ♭3 4 5 ♭7.", 10, Lessons.T5.MinorPentatonic),
                L("T5.5", "Natural minor and the relative key", "Same notes as a major, another home.", 8, Lessons.T5.NaturalMinor),
                L("T5.6", "Major pentatonic", "The same box, the other home.", 8, Lessons.T5.MajorPentatonic),
                L("T5.7", "The blues scale", "The blue note; major blues.", 8, Lessons.T5.BluesScale),
                L("T5.8", "All five pentatonic boxes", "Connecting the boxes up the neck.", 12, Lessons.T5.FiveBoxes),
                L("T5.9", "The major scale everywhere", "The CAGED shapes and how they join.", 12, Lessons.T5.Caged),
                L("T5.10", "Finding the key", "By the chords, the last chord, the bass.", 6, Lessons.T5.FindingKey)),
            U("T6", "Harmony: chords in a key",
                L("T6.1", "The chords of a key", "I ii iii IV V vi vii°.", 8, Lessons.T6.KeyChords),
                L("T6.2", "Roman numerals", "Numbers instead of names.", 8, Lessons.T6.RomanNumerals),
                L("T6.3", "I–IV–V", "The three-chord song.", 8, Lessons.T6.OneFourFive),
                L("T6.4", "The 12-bar blues", "I7 IV7 V7, quick change, turnaround.", 10, Lessons.T6.TwelveBar),
                L("T6.5", "Minor keys", "i iv v, i ♭VI ♭VII, the major V.", 8, Lessons.T6.MinorKeys),
                L("T6.6", "The pop progressions", "I–V–vi–IV, vi–IV–I–V, ii–V–I.", 10, Lessons.T6.PopProgressions),
                L("T6.7", "Borrowed chords", "♭VII, ♭VI and iv in a major key.", 8, Lessons.T6.Borrowed),
                L("T6.8", "Cadences", "Authentic, plagal, deceptive, half.", 8, Lessons.T6.Cadences),
                L("T6.9", "Hearing progressions", "Common progressions by ear.", 8, Lessons.T6.Hearing)),
            U("T7", "Thinking in relations",
                L("T7.1", "Same shape, other root", "A riff is a pattern of intervals.", 8, Lessons.T7.SameShape),
                L("T7.2", "Numbers, not names", "Key-free progressions, the Nashville numbers.", 8, Lessons.T7.Numbers),
                L("T7.3", "Transposing", "Moving melodies and chords to another key.", 8, Lessons.T7.Transposing),
                L("T7.4", "The capo", "Shapes and the sounding key.", 6, Lessons.T7.Capo),
                L("T7.5", "Other tunings", "Half step down, drop D, open tunings.", 6, Lessons.T7.Tunings),
                L("T7.6", "Modulation", "Key changes.", 6, Lessons.T7.Modulation)),
            U("T8", "Seventh chords and beyond",
                L("T8.1", "Three sevenths", "7, maj7, m7: sound and job.", 8, Lessons.T8.ThreeSevenths),
                L("T8.2", "Half-diminished and diminished 7", "m7♭5 and dim7.", 8, Lessons.T8.HalfDiminished),
                L("T8.3", "A key in sevenths", "Imaj7 ii7 iii7 IVmaj7 V7 vi7 viiø7.", 8, Lessons.T8.KeyInSevenths),
                L("T8.4", "Sixths, add9 and sus", "Colours on top of a triad.", 8, Lessons.T8.Colours),
                L("T8.5", "Ninths and further", "9, 11, 13 and what to leave out.", 8, Lessons.T8.Ninths),
                L("T8.6", "Voicings", "Shells, triads on string sets, drop-2.", 10, Lessons.T8.Voicings),
                L("T8.7", "Altered chords", "7♯9, 7♭9 and their tension.", 7, Lessons.T8.Altered)),
            U("T9", "Modes and more scales",
                L("T9.1", "What a mode is", "The major scale from another degree.", 10, Lessons.T9.WhatIs),
                L("T9.2", "Dorian", "Minor with a natural 6.", 8, Lessons.T9.DorianMode),
                L("T9.3", "Mixolydian", "Major with a ♭7.", 8, Lessons.T9.MixolydianMode),
                L("T9.4", "Lydian and Phrygian", "♯4 dreamy, ♭2 dark.", 8, Lessons.T9.LydianPhrygian),
                L("T9.5", "Locrian", "Why it is rare.", 5, Lessons.T9.LocrianMode),
                L("T9.6", "Harmonic minor", "The raised 7th, phrygian dominant.", 10, Lessons.T9.HarmonicMinorScale),
                L("T9.7", "Melodic minor", "The idea and its jazz use.", 6, Lessons.T9.MelodicMinorScale)),
            U("T10", "Playing over chords",
                L("T10.1", "Three notes per string", "For speed and range.", 10, Lessons.T10.ThreeNotes),
                L("T10.2", "Arpeggios", "Triads and sevenths across the neck.", 10, Lessons.T10.Arpeggios),
                L("T10.3", "Chord tones", "Landing on the third of each chord.", 8, Lessons.T10.ChordTones),
                L("T10.4", "One scale or the changes", "When a pentatonic covers it, when to follow.", 10, Lessons.T10.OneScale),
                L("T10.5", "Reading a whole song", "Form, key, progressions and scales.", 12, Lessons.T10.WholeSong)),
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
                L("P2.1", "One finger per fret", "The 1-2-3-4 chromatic.", 8, Lessons.P2.OneFinger),
                L("P2.2", "String crossing", "Inside and outside picking.", 8, Lessons.P2.Crossing),
                L("P2.3", "Down-picking", "All downs for drive.", 8, Lessons.P2.DownPicking),
                L("P2.4", "Position shifts", "Moving along the neck without a gap.", 8, Lessons.P2.Shifts),
                L("P2.5", "Economy and hybrid picking", "Downs across strings, pick and finger.", 8, Lessons.P2.Economy),
                L("P2.6", "String skipping", "Skipping strings accurately.", 8, Lessons.P2.Skipping)),
            U("P3", "Chords",
                L("P3.1", "First chords: Em and Am", "Every string ringing.", 8, Lessons.P3.EmAm),
                L("P3.2", "E, A, D", "Three more open chords.", 8, Lessons.P3.EAD),
                L("P3.3", "G and C", "And G–C–D.", 8, Lessons.P3.GC),
                L("P3.4", "Changing chords", "Pivot fingers, one-minute changes.", 8, Lessons.P3.Changing),
                L("P3.5", "Strumming with chords", "Patterns on a progression.", 8, Lessons.P3.Strumming),
                L("P3.6", "Power chords", "Two and three fingers, the rest muted.", 8, Lessons.P3.Power),
                L("P3.7", "Muting unused strings", "Clean chords without noise.", 8, Lessons.P3.Muting),
                L("P3.8", "Barre chords", "F and Bm.", 8, Lessons.P3.Barre),
                L("P3.9", "Arpeggiating chords", "String by string, let ring.", 8, Lessons.P3.Arpeggio)),
            U("P4", "Legato",
                L("P4.1", "Hammer-ons", "Sounding a note with the fretting hand.", 8, Lessons.P4.Hammer),
                L("P4.2", "Pull-offs", "Flicking off, also to an open string.", 8, Lessons.P4.Pull),
                L("P4.3", "Trills and legato runs", "Combining them evenly.", 8, Lessons.P4.Trills)),
            U("P5", "Slides",
                L("P5.1", "Slides between notes", "Keeping pressure, arriving in time.", 8, Lessons.P5.Slides),
                L("P5.2", "Slides in and out", "From and to nowhere.", 5, Lessons.P5.InOut)),
            U("P6", "Bends and vibrato",
                L("P6.1", "Half-step bends", "Three fingers push.", 6, Lessons.P6.HalfStep),
                L("P6.2", "Whole-step bends", "The standard bend, in tune.", 6, Lessons.P6.WholeStep),
                L("P6.3", "Bend and release", "Coming back down in pitch.", 6, Lessons.P6.Release),
                L("P6.4", "Vibrato", "Width and speed.", 6, Lessons.P6.Vibrato),
                L("P6.5", "Pre-bends", "Bending before picking.", 5, Lessons.P6.PreBend),
                L("P6.6", "Unison and double-stop bends", "Bending to a fretted note's pitch.", 6, Lessons.P6.Unison),
                L("P6.7", "Bends with vibrato", "Holding the bend, adding vibrato.", 6, Lessons.P6.BentVibrato)),
            U("P7", "Muting",
                L("P7.1", "Palm mutes", "The heel at the bridge.", 8, Lessons.P7.PalmMute),
                L("P7.2", "Dead notes", "Fret-hand mutes, percussive strums.", 6, Lessons.P7.DeadNotes),
                L("P7.3", "Chugs and accents", "Muted and open hits.", 6, Lessons.P7.Chugs)),
            U("P8", "Harmonics",
                L("P8.1", "Natural harmonics", "12th, 7th, 5th fret.", 6, Lessons.P7.Natural),
                L("P8.2", "Pinch harmonics", "The thumb's edge after the pick.", 6, Lessons.P7.Pinch),
                L("P8.3", "Tapped harmonics", "12 frets above the fretted note.", 3, Lessons.P7.Tapped)),
            U("P9", "Speed and feel",
                L("P9.1", "Tremolo picking", "Fast, even picking.", 6, Lessons.P9.Tremolo),
                L("P9.2", "Gallops", "Two rhythms of three.", 6, Lessons.P9.Gallops),
                L("P9.3", "Accents, staccato, let ring", "Dynamics and length.", 6, Lessons.P9.Dynamics),
                L("P9.4", "Building speed", "Metronome, bursts, relaxing.", 8, Lessons.P9.Speed)),
            U("P10", "Advanced techniques",
                L("P10.1", "Tapping", "The picking hand on the neck.", 8, Lessons.P10.Tapping),
                L("P10.2", "Fret-hand tapping", "Hammer-ons from nowhere.", 6, Lessons.P10.FretHand),
                L("P10.3", "Sweep picking", "One stroke across strings.", 8, Lessons.P10.Sweeps),
                L("P10.4", "Whammy and dives", "If the guitar has a bar.", 3, Lessons.P10.Whammy)),
            U("P11", "Fingerstyle",
                L("P11.1", "Thumb and fingers", "p-i-m-a.", 6, Lessons.P11.Fingers),
                L("P11.2", "Travis picking", "Alternating thumb, melody on top.", 8, Lessons.P11.TravisPicking),
                L("P11.3", "Pinch and pluck", "Thumb and finger together.", 6, Lessons.P11.Pinch)),
        ]),
        new("ear", Say("learn.course.ear", "Ear"),
        [
            U("E1", "Pitch and intervals",
                Any("E1.1", "Higher or lower", "Pitch direction.", 5, Lessons.E1.HigherLower),
                L("E1.2", "Play it back", "Matching a heard note.", 6, Lessons.E1.PlayBack),
                L("E1.3", "Intervals by ear: 3rds, 4ths, 5ths, octaves", "Each one's character.", 8, Lessons.E1.Common4),
                L("E1.4", "Intervals by ear: all of them", "Seconds, sixths, sevenths, the tritone.", 8, Lessons.E1.All)),
            U("E2", "Chords by ear",
                L("E2.1", "Major or minor", "The two colours.", 5, Lessons.E1.MajorMinor),
                L("E2.2", "Chord kinds", "5, sus, 7, maj7, m7, dim, aug.", 8, Lessons.E2.ChordKinds),
                L("E2.3", "Bass notes", "The lowest note of a chord.", 6, Lessons.E2.BassNotes)),
            U("E3", "Keys and progressions by ear",
                L("E3.1", "The home note", "Hearing the tonic.", 6, Lessons.E2.HomeNote),
                L("E3.2", "Progressions by ear", "I, IV, V, vi, ♭VII in a key.", 8, Lessons.E2.Progressions),
                L("E3.3", "Melodies by ear", "Short phrases played back.", 8, Lessons.E2.Melodies)),
            U("E4", "Transcribing",
                L("E4.1", "Transcribing a riff", "From a song's audio, slowed down.", 15, Lessons.E4.Transcribe)),
        ]),
    ]);

    /// <summary>
    /// Every theory unit ends with a review (docs/learn.md §4): a quiz mixing its lessons' quizzes, more of the kinds the
    /// player missed (<see cref="Lessons.Review"/>). Not on the path: it can be taken any time.
    /// </summary>
    private static IReadOnlyList<Course> WithReviews(IReadOnlyList<Course> courses) =>
    [
        .. courses.Select(course => course.Id != "theory" ? course : course with
        {
            Units = [.. course.Units.Select(unit => unit with
            {
                Lessons = [.. unit.Lessons, new Lesson(unit.Id + ".R",
                    Say($"learn.{unit.Id}.R.title", "Review"),
                    Say($"learn.{unit.Id}.R.summary", "Questions from the whole unit, more of what you missed."), 8,
                    b => Lessons.Review.Of(b, unit.Lessons, Lessons.Review.ExtraFor(unit.Id)))],
            })],
        }),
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
        // Stage 6: advanced.
        "T8.4", "T8.5", "T8.6", "T9.1", "T9.2", "T9.3", "P10.1", "P10.2", "T9.4", "T9.5", "T9.6", "T9.7", "T10.1", "P10.3",
        "T10.2", "T10.3", "T10.4", "T8.7", "P10.4", "P11.1", "P11.2", "P11.3", "E4.1", "T10.5",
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
    /// <param name="kind">Only lessons that can be taken on this kind of instrument (null: any lesson).</param>
    public static Lesson? Next(Func<string, bool> done, Music.InstrumentKind? kind = null) =>
        InPathOrder().FirstOrDefault(l => l.Ready && (kind is not { } k || l.Fits(k)) && !done(l.Id));

    private static readonly Lazy<IReadOnlyDictionary<string, string>> AllEnglish = new(CollectEnglish);

    /// <summary>Every lesson text a <see cref="LessonBuilder"/> has written so far in this process, by key.</summary>
    internal static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> Written = new();

    /// <summary>
    /// The English words of a lesson text (null: not a lesson text, or its lesson hasn't been built yet): the app's
    /// string table asks this (<c>Strings.Fallback</c>) instead of taking <see cref="English"/>, which builds every
    /// lesson for every instrument and takes seconds. A lesson's words are written when it is built and a question's
    /// when it is asked, both before they are shown.
    /// </summary>
    public static string? Words(string key) =>
        CatalogTexts.TryGetValue(key, out var words) || Written.TryGetValue(key, out words) ? words : null;

    /// <summary>
    /// Every lesson text in English by key, for the string table: the catalog's, and each written lesson's (built
    /// once for a guitar and once for a bass, so the texts of either branch are in).
    /// </summary>
    public static IReadOnlyDictionary<string, string> English => AllEnglish.Value;

    private static IReadOnlyDictionary<string, string> CollectEnglish()
    {
        var texts = new Dictionary<string, string>(CatalogTexts);
        foreach (var lesson in All)
        {
            if (lesson.Content is not { } content) continue;
            foreach (var context in Contexts)
            {
                foreach (var step in content(new LessonBuilder(lesson.Id, context, texts)))
                {
                    if (step is QuizStep quiz)
                    {
                        // Questions are made when they are asked: ask a few rounds so their words are in.
                        for (var seed = 0; seed < 12; seed++)
                            for (var i = 0; i < quiz.Quiz.Count; i++) quiz.Quiz.Ask(new Random(seed), i);
                    }
                }
            }

            foreach (var context in Contexts) lesson.Links?.Invoke(new LessonBuilder(lesson.Id, context, texts));
        }
        return texts;
    }

    /// <summary>Instruments every lesson must build for: 6, 7 and 8 strings, drop D, a 4- and a 5-string bass, left-handed.</summary>
    public static IReadOnlyList<Guitar.GuitarContext> Contexts { get; } =
    [
        Guitar.GuitarContext.Standard,
        new Guitar.GuitarContext(Music.Instrument.Guitar, Music.Guitar.TuningPresets.StandardPitches(Music.Instrument.Guitar, 7)),
        new Guitar.GuitarContext(Music.Instrument.Guitar, Music.Guitar.TuningPresets.StandardPitches(Music.Instrument.Guitar, 8)),
        new Guitar.GuitarContext(Music.Instrument.Guitar, [.. Music.Guitar.TuningPresets.Named(Music.Instrument.Guitar, "Drop D").Strings]),
        new Guitar.GuitarContext(Music.Instrument.Bass, Music.Guitar.TuningPresets.StandardPitches(Music.Instrument.Bass, 4)),
        new Guitar.GuitarContext(Music.Instrument.Bass, Music.Guitar.TuningPresets.StandardPitches(Music.Instrument.Bass, 5)),
        new Guitar.GuitarContext(Music.Instrument.Guitar, Music.Guitar.TuningPresets.StandardPitches(Music.Instrument.Guitar, 6), LeftHanded: true),
    ];
}
