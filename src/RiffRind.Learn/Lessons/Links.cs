using RiffRind.Learn.Index;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;
using static RiffRind.Learn.Index.SongFacts;
using static RiffRind.Learn.Lessons.Common;

namespace RiffRind.Learn.Lessons;

/// <summary>
/// The "In your songs" step of each lesson that has one (docs/learn.md §4's Links column, §7): what it looks for in the
/// player's songs and how the section is shown. Lessons without something a chart can show (tuning, intervals by ear)
/// have none. Not yet: down-picking (Rocksmith charts mark only up strokes) and alternate picking.
/// </summary>
internal static class Links
{
    /// <summary>Technique sections: the hands and the finger numbers, as in the technique lessons.</summary>
    private static readonly LessonView View = Hands with { FingerNumbers = true };


    /// <summary>
    /// How plain a link must be: the first units want the concept on its own (a power chord riff without palm muting,
    /// an easy riff without slides); later units accept more around it.
    /// </summary>
    private static double Plain(string id) => id[..2] switch
    {
        "P1" or "P2" or "P3" or "T1" or "T2" or "T3" or "E1" => 1,
        "T4" or "P4" or "E2" => 0.7,
        _ => 0.4,
    };

    /// <summary>Sweeps: arpeggio notes that come fast (charts mark no sweep as such).</summary>
    private static LinkQuery Sweeps(LessonBuilder b)
    {
        var q = Find.Counted(b, "fastarpeggios", Count.Arpeggio, 12, "{n} arpeggio notes, fast");
        // (Any arpeggio isn't a sweep: a song finds the arpeggio lessons, not this one.)
        return q with { Weight = s => s.NotesPerSecond >= 6 ? q.Weight(s) : 0, Subjects = [] };
    }

    public static Func<LessonBuilder, CheckOutStep>? Of(string id) => id switch
    {
        "P1.6" => b => b.CheckOut(Drill, Plain(id), Find.EasyRiff(b)),
        "T1.4" => b => b.CheckOut(Drill, Plain(id), Find.Counted(b, "octaves", Count.Octave, 6, "{n} octaves")),
        "T2.3" => b => b.CheckOut(Chords, Plain(id), Find.Counted(b, "strummed", Count.Strum, 24, "{n} strums", chords: true)),
        "T2.4" => b => b.CheckOut(Drill, Plain(id), Find.Counted(b, "gallops", Count.Gallop, 6, "{n} gallops"), Find.Counted(b, "sixteenths", Count.Sixteenth, 16, "{n} sixteenth notes")),
        "T2.5" => b => b.CheckOut(Drill, Plain(id), Find.Counted(b, "offbeats", Count.Offbeat, 24, "{n} notes off the beat")),
        "T2.6" => b => b.CheckOut(Drill, Plain(id), Find.Counted(b, "triplets", Count.Triplet, 12, "{n} triplet notes")),
        "T2.7" => b => b.CheckOut(Drill, Plain(id), Find.Meter(b, "threefour", 3, "three beats to the bar"), Find.Meter(b, "sixeight", 6, "six beats to the bar")),
        "T3.3" or "T4.4" or "P3.6" => b => b.CheckOut(Chords, Plain(id), Find.Kind(b, "power", ["5"], 8, "{n} power chords")),
        "T4.2" => b => b.CheckOut(Chords, Plain(id), Find.Kind(b, "minor", ["m"], 4, "{n} minor chords among major ones")),
        "T4.3" => b => b.CheckOut(Chords, Plain(id), Find.Kind(b, "sevenths", ["7", "maj7", "m7"], 4, "{n} seventh chords")),
        "T4.5" => b => b.CheckOut(Chords, Plain(id), Find.Kind(b, "sus", ["sus2", "sus4", "7sus4"], 2, "{n} suspended chords")),
        "T4.6" => b => b.CheckOut(Chords, Plain(id), Find.Kind(b, "dimaug", ["dim", "aug", "dim7", "m7b5"], 1, "{n} diminished or augmented chords")),
        "T4.7" => b => b.CheckOut(Chords, Plain(id), Find.Counted(b, "slash", Count.Slash, 4, "{n} slash chords", chords: true)),
        "T4.8" or "P3.8" => b => b.CheckOut(Chords, Plain(id), Find.Counted(b, "barre", Count.Barre, 6, "{n} barre chords", chords: true)),
        "P2.4" => b => b.CheckOut(Hands, Plain(id), Find.Counted(b, "shifts", Count.Shift, 6, "{n} position shifts")),
        "P3.1" => b => b.CheckOut(Chords, Plain(id), Find.Chords(b, "emam", "Em", "Am")),
        "P3.2" => b => b.CheckOut(Chords, Plain(id), Find.Chords(b, "ead", "E", "A", "D")),
        "P3.3" => b => b.CheckOut(Chords, Plain(id), Find.Chords(b, "gcd", "G", "C", "D"), Find.Progression(b, "one-four-five", "I IV V") with { Subjects = [] }), // (about the chords)
        "P3.4" or "P3.5" => b => b.CheckOut(Chords, Plain(id), Find.Counted(b, "openstrums", Count.OpenChord, 16, "{n} open chords", chords: true)),
        "P3.9" => b => b.CheckOut(Chords, Plain(id), Find.Counted(b, "arpeggio", Count.Arpeggio, 8, "{n} arpeggiated notes", chords: true)),
        "P4.1" => b => b.CheckOut(View, Plain(id), Find.Counted(b, "hammers", nameof(Technique.HammerOn), 4, "{n} hammer-ons")),
        "P4.2" => b => b.CheckOut(View, Plain(id), Find.Counted(b, "pulls", nameof(Technique.PullOff), 4, "{n} pull-offs")),
        "P4.3" => b => b.CheckOut(View, Plain(id), Find.Counted(b, "hammers", nameof(Technique.HammerOn), 4, "{n} hammer-ons"), Find.Counted(b, "pulls", nameof(Technique.PullOff), 4, "{n} pull-offs")),
        "P5.1" => b => b.CheckOut(View, Plain(id), Find.Counted(b, "slides", Count.Slide, 3, "{n} slides")),
        "P5.2" => b => b.CheckOut(View, Plain(id), Find.Counted(b, "slidesout", Count.UnpitchedSlide, 2, "{n} slides in or out")),
        "P6.1" or "P6.2" or "P6.3" or "P6.5" or "P6.6" => b => b.CheckOut(View, Plain(id), Find.Counted(b, "bends", Count.Bend, 3, "{n} bends")),
        "P6.4" or "P6.7" => b => b.CheckOut(View, Plain(id), Find.Counted(b, "vibrato", nameof(Technique.Vibrato), 3, "{n} notes with vibrato")),
        "P7.1" => b => b.CheckOut(View, Plain(id), Find.Counted(b, "palmmutes", nameof(Technique.PalmMute), 12, "{n} palm mutes", chords: false)),
        "P7.2" => b => b.CheckOut(View, Plain(id), Find.Counted(b, "deadnotes", nameof(Technique.Mute), 8, "{n} dead notes")),
        "P7.3" => b => b.CheckOut(View, Plain(id), Find.Counted(b, "palmmutes", nameof(Technique.PalmMute), 12, "{n} palm mutes") with { Topic = [nameof(Technique.PalmMute), nameof(Technique.Accent)] }),
        "P8.1" => b => b.CheckOut(View, Plain(id), Find.Counted(b, "harmonics", nameof(Technique.Harmonic), 3, "{n} harmonics")),
        "P8.2" => b => b.CheckOut(View, Plain(id), Find.Counted(b, "pinches", nameof(Technique.PinchHarmonic), 2, "{n} pinch harmonics")),
        "P9.1" => b => b.CheckOut(View, Plain(id), Find.Counted(b, "tremolo", nameof(Technique.Tremolo), 2, "{n} tremolo-picked notes")),
        "P9.2" => b => b.CheckOut(Drill, Plain(id), Find.Counted(b, "gallops", Count.Gallop, 6, "{n} gallops")),
        // (The lesson teaches let ring too; it looks for accents alone in the songs.)
        "P9.3" => b => b.CheckOut(Drill, Plain(id), Find.Counted(b, "accents", nameof(Technique.Accent), 8, "{n} accents") with { Subjects = [new(SubjectKind.Technique, nameof(Technique.Accent)), new(SubjectKind.Technique, nameof(Technique.LetRing))] }),
        // Fret-hand taps are counted with the others (the index has no count of their own).
        "P10.1" or "P10.2" => b => b.CheckOut(View, Plain(id), Find.Counted(b, "taps", nameof(Technique.Tap), 6, "{n} tapped notes")),
        "P10.3" => b => b.CheckOut(View, Plain(id), Sweeps(b)),
        "P10.4" => b => b.CheckOut(View, Plain(id), Find.Counted(b, "bar", SongFacts.Count.Bar, 2, "{n} uses of the bar")),
        "T5.2" or "T5.9" => b => b.CheckOut(T5.ScaleView, Plain(id), Find.Scale(b, "major", "major")),
        "T5.4" => b => b.CheckOut(T5.ScaleView, Plain(id), Find.Scale(b, "minorpenta", "minor pentatonic")),
        "T5.5" => b => b.CheckOut(T5.ScaleView, Plain(id), Find.Scale(b, "naturalminor", "natural minor")),
        "T5.6" => b => b.CheckOut(T5.ScaleView, Plain(id), Find.Scale(b, "majorpenta", "major pentatonic")),
        "T5.7" => b => b.CheckOut(T5.ScaleView, Plain(id), Find.Scale(b, "blues", "blues"), Find.Scale(b, "majorblues", "major blues")),
        "T5.8" => b => b.CheckOut(T5.ScaleView, Plain(id), Find.Scale(b, "minorpenta.long", "minor pentatonic", 20)),
        "T5.10" or "T7.6" => b => b.CheckOut(T6.Numerals, Plain(id), Find.KeyChange(b)),
        "T6.2" => b => b.CheckOut(T6.Numerals, Plain(id), Find.Progression(b, "one-five", "I V"), Find.Progression(b, "one-four", "I IV")),
        "T6.3" => b => b.CheckOut(T6.Numerals, Plain(id), Find.Progression(b, "one-four-five", "I IV V"), Find.Progression(b, "one-five-four", "I V IV")),
        "T6.4" => b => b.CheckOut(T6.Numerals, Plain(id), Find.Progression(b, "blues7", "V7 IV7 I7"), Find.Progression(b, "blues", "V IV I")),
        "T6.5" => b => b.CheckOut(T6.Numerals, Plain(id), Find.Progression(b, "rockminor", "i VI VII"), Find.Progression(b, "minorfour", "i iv")),
        "T6.6" => b => b.CheckOut(T6.Numerals, Plain(id), [.. T6.Pop.Select((x, i) => Find.Progression(b, "pop" + i, x))]),
        "T6.7" => b => b.CheckOut(T6.Numerals, Plain(id), Find.Progression(b, "flatseven", "♭VII IV I"), Find.Progression(b, "flatseven.up", "I ♭VII"), Find.Progression(b, "minoriv", "IV iv")),
        "T5.3" => b => b.CheckOut(T6.Numerals, Plain(id), Find.Key(b, false), Find.Key(b, true)),
        "T6.8" => b => b.CheckOut(T6.Numerals, Plain(id), Find.Progression(b, "authentic", "V I"), Find.Progression(b, "plagal", "IV I"), Find.Progression(b, "deceptive", "V vi")),
        "T6.9" => b => b.CheckOut(T6.Numerals, Plain(id), [.. T6.Pop.Concat(["I IV V", "i VI VII", "I ♭VII IV"]).Select((x, i) => Find.Progression(b, "heard" + i, x))]),
        "E4.1" => b => b.CheckOut(new LessonView { HideNotes = true, Theory = false }, 0.7, Find.EasyRiff(b)) with
        {
            Body = b.T("checkout.body", "Riffs from your songs that have their own audio. Choose one: it opens slowed down, the notes hidden."),
            Audio = true,
        },
        "T8.1" => b => b.CheckOut(Chords, Plain(id), Find.Kind(b, "sevenths", ["7", "maj7", "m7"], 4, "{n} seventh chords")),
        "T8.2" => b => b.CheckOut(Chords, Plain(id), Find.Kind(b, "diminished7", ["m7b5", "dim7"], 1, "{n} half-diminished or diminished 7 chords")),
        "T8.3" => b => b.CheckOut(T6.Numerals, Plain(id), Find.Progression(b, "twofive7", "ii7 V7 Imaj7"), Find.Progression(b, "twofive", "ii V I")),
        "T8.4" => b => b.CheckOut(Chords, Plain(id), Find.Kind(b, "colours", ["6", "m6", "add9", "madd9", "sus2", "sus4", "7sus4"], 2, "{n} sixth, add9 or sus chords")),
        "T8.5" => b => b.CheckOut(Chords, Plain(id), Find.Kind(b, "ninths", ["9", "m9", "maj9", "11", "13"], 1, "{n} ninth chords and beyond")),
        "T8.7" => b => b.CheckOut(Chords, Plain(id), Find.Kind(b, "altered", ["7#9", "7b9"], 1, "{n} altered chords")),
        "T7.2" => b => b.CheckOut(T6.Numerals, Plain(id), Find.Progression(b, "fifties", "I vi IV V"), Find.Progression(b, "pop0", T6.Pop[0])),
        "T7.4" => b => b.CheckOut(Chords, Plain(id), Find.Capo(b)),
        "T7.5" => b => b.CheckOut(Drill, Plain(id), Find.Tuning(b)),
        "T9.2" => b => b.CheckOut(T5.ScaleView, Plain(id), Find.Scale(b, "dorian", "dorian")),
        "T9.3" => b => b.CheckOut(T5.ScaleView, Plain(id), Find.Scale(b, "mixolydian", "mixolydian")),
        "T9.4" => b => b.CheckOut(T5.ScaleView, Plain(id), Find.Scale(b, "lydian", "lydian"), Find.Scale(b, "phrygian", "phrygian")),
        "T9.6" => b => b.CheckOut(T5.ScaleView, Plain(id), Find.Scale(b, "harmonicminor", "harmonic minor"), Find.Scale(b, "phrygiandominant", "phrygian dominant")),
        "T9.7" => b => b.CheckOut(T5.ScaleView, Plain(id), Find.Scale(b, "melodicminor", "melodic minor")),
        "T10.1" => b => b.CheckOut(T5.ScaleView, Plain(id), Find.Scale(b, "major.long", "major", 20), Find.Scale(b, "naturalminor.long", "natural minor", 20)),
        "T10.2" => b => b.CheckOut(Chords, Plain(id), Find.Counted(b, "arpeggio", Count.Arpeggio, 8, "{n} arpeggiated notes", chords: true)),
        "T10.4" => b => b.CheckOut(T6.Numerals, Plain(id), Find.Progression(b, "dominants", "I7 IV7"), Find.Progression(b, "dominants.back", "IV7 I7")),
        _ => null,
    };
}
