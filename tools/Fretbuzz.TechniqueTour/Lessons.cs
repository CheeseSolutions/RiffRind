namespace Fretbuzz.TechniqueTour;

/// <summary>
/// One note of a lesson. Times and lengths are in beats from the start of the lesson's part; strings count from the
/// low E (0) to the high e (5).
/// </summary>
sealed record N(double Beat, int String, int Fret)
{
    public double Len { get; init; }
    public bool HammerOn { get; init; }
    public bool PullOff { get; init; }
    public bool PalmMute { get; init; }
    public bool Mute { get; init; }
    public bool Harmonic { get; init; }
    public bool Pinch { get; init; }
    public bool Tremolo { get; init; }
    public bool Tap { get; init; }
    public bool Vibrato { get; init; }
    public bool Accent { get; init; }
    /// <summary>Tied into the next note on the string (a slide into its target): that note is not picked.</summary>
    public bool Link { get; init; }
    public int SlideTo { get; init; } = -1;
    public int SlideOut { get; init; } = -1;
    /// <summary>Bend points: (beats from the note's start, semitones).</summary>
    public (double Beat, double Step)[]? Bend { get; init; }
}

/// <summary>A chord: a template from <see cref="Lessons.Chords"/>, strummed down.</summary>
sealed record C(double Beat, string Shape, double Len)
{
    public bool PalmMute { get; init; }
    /// <summary>Fret-hand muted: the shape is held lightly, every string a dead note.</summary>
    public bool Mute { get; init; }
    public bool Accent { get; init; }
}

/// <summary>A lesson: two bars shown and played for you, then the same two bars for you to play.</summary>
sealed record Lesson(string Name, string HowItLooks, string HowToPlay, int AnchorFret, int AnchorWidth, object[] Events);

static class Lessons
{
    /// <summary>Chord templates: fret per string (low E first, −1 not played) and finger.</summary>
    public static readonly Dictionary<string, (int[] Frets, int[] Fingers)> Chords = new()
    {
        ["E5"] = ([0, 2, 2, -1, -1, -1], [-1, 1, 1, -1, -1, -1]),
        ["A5"] = ([-1, 0, 2, 2, -1, -1], [-1, -1, 1, 1, -1, -1]),
        ["G5"] = ([3, 5, 5, -1, -1, -1], [1, 3, 4, -1, -1, -1]),
        ["G"] = ([3, 2, 0, 0, 0, 3], [2, 1, -1, -1, -1, 3]),
        ["D"] = ([-1, -1, 0, 2, 3, 2], [-1, -1, -1, 1, 3, 2]),
        ["Em"] = ([0, 2, 2, 0, 0, 0], [-1, 2, 3, -1, -1, -1]),
    };

    static (double, double)[] Bend(params (double, double)[] points) => points;

    public static readonly Lesson[] All =
    [
        new("Open strings",
            "A gem per note, in its string's colour; the open string is a wide bar across the hand's frets. In the tab: 0 on the line.",
            "Pick each open string as its note reaches the line, low E to high e.",
            1, 4, [new N(0, 0, 0), new N(1, 1, 0), new N(2, 2, 0), new N(3, 3, 0), new N(4, 4, 0), new N(5, 5, 0), new N(6, 3, 0) { Len = 2 }]),
        new("Fretted notes",
            "The gem sits on its fret; the fret numbers under the highway light up where your hand is (the anchor). Tab: the fret number on the string.",
            "Fret just behind the fret wire. One finger per fret: index on 5.",
            5, 4, [new N(0, 0, 5), new N(1, 0, 8), new N(2, 1, 5), new N(3, 1, 7), new N(4, 2, 5), new N(5, 2, 7), new N(6, 3, 5), new N(7, 3, 7)]),
        new("Power chords",
            "Gems on several strings at once, framed by a chord box with its name above it. Tab: the frets stacked in one column.",
            "Two or three low strings, strummed down together. Mute the rest with your fretting fingers.",
            1, 4, [new C(0, "E5", 2), new C(2, "A5", 2), new C(4, "E5", 1), new C(5, "E5", 1), new C(6, "A5", 2)]),
        new("Open chords",
            "A full chord box; the name tells you the shape. A held chord leaves tails behind its gems.",
            "Let every string ring until the next chord.",
            1, 4, [new C(0, "G", 4), new C(4, "D", 4)]),
        new("Sustain",
            "A tail behind the gem: hold the note until the tail passes the line. Tab: a bar after the number.",
            "Keep the string pressed; don't let it die early. Detection checks the pitch is still there late in the note.",
            5, 4, [new N(0, 3, 7) { Len = 4 }, new N(4, 2, 7) { Len = 4 }]),
        new("Hammer-ons and pull-offs",
            "\"h\" over a gem: hammer on, \"p\": pull off; no new pick. Tab: an arc between the notes.",
            "Hammer: pick the first note, slam a finger onto the higher fret. Pull: pluck the string sideways with the lifting finger.",
            5, 4, [new N(0, 3, 5), new N(0.5, 3, 7) { HammerOn = true }, new N(2, 3, 7), new N(2.5, 3, 5) { PullOff = true },
                   new N(4, 3, 5), new N(4.5, 3, 7) { HammerOn = true }, new N(5, 3, 5) { PullOff = true },
                   new N(6, 4, 5), new N(6.5, 4, 8) { HammerOn = true, Len = 1.5 }]),
        new("Slides",
            "\"/\" up or \"\\\" down: the tail moves to the target fret, where a tied note continues without a pick. A slide out drifts off with no target.",
            "Keep the pressure on as you move; pick only once. Detection checks you arrive at the target fret.",
            5, 5, [new N(0, 3, 5) { Len = 1, SlideTo = 7, Link = true }, new N(1, 3, 7) { Len = 1 },
                   new N(2, 3, 7) { Len = 1, SlideTo = 5, Link = true }, new N(3, 3, 5) { Len = 1 },
                   new N(4, 2, 7) { Len = 1, SlideTo = 9, Link = true }, new N(5, 2, 9) { Len = 1 },
                   new N(6, 4, 8) { Len = 1.5, SlideOut = 3 }]),
        new("Bends",
            "\"↑full\" (a whole step, two frets' worth) or \"↑½\" (one fret): the tail bends toward the target. Tab: an arrow up.",
            "Push the string up with two or three fingers until it sounds like the note two (or one) frets higher. Detection checks you reach it.",
            7, 4, [new N(0, 3, 7) { Len = 2, Bend = Bend((0, 0), (0.5, 2), (2, 2)) },
                   new N(2, 4, 8) { Len = 2, Bend = Bend((0, 0), (0.5, 1), (2, 1)) },
                   new N(4, 3, 7) { Len = 3, Bend = Bend((0, 0), (0.5, 2), (1.5, 2), (2.25, 0), (3, 0)) },
                   new N(7, 4, 5) { Len = 1 }]),
        new("Pre-bend and release",
            "The note starts already bent (\"↑full\" from the start) and the tail comes back down: release.",
            "Bend the string before you pick, pick, then let it down slowly to the fretted pitch.",
            7, 4, [new N(0, 3, 7) { Len = 3, Bend = Bend((0, 2), (1, 2), (2, 0), (3, 0)) },
                   new N(4, 4, 8) { Len = 3, Bend = Bend((0, 1), (1, 1), (2, 0), (3, 0)) }]),
        new("Vibrato",
            "A wavy tail on the highway, a wavy line after the number in the tab: shake the note.",
            "Small, even bends back and forth while the note rings.",
            7, 4, [new N(0, 3, 7) { Len = 4, Vibrato = true }, new N(4, 2, 7) { Len = 4, Vibrato = true }]),
        new("Palm mutes",
            "\"PM\" over the gems (\"P.M.\" over the tab): a dull, chugging sound.",
            "Rest the side of your picking hand on the strings right by the bridge, and pick through it.",
            1, 4, [.. Enumerable.Range(0, 8).Select(i => (object)new N(i * 0.5, 0, 0) { PalmMute = true }),
                   .. Enumerable.Range(0, 8).Select(i => (object)new C(4 + i * 0.5, "E5", 0.5) { PalmMute = true })]),
        new("Dead notes",
            "Grey gems marked \"X\" (an X in the tab): a percussive click, no pitch.",
            "Lay your fretting fingers on the strings without pressing them down and strum: only the attack sounds.",
            1, 4, [new C(0, "E5", 1), new C(1, "E5", 0.5) { Mute = true }, new C(1.5, "E5", 0.5) { Mute = true },
                   new C(2, "A5", 1), new C(3, "A5", 0.5) { Mute = true }, new C(3.5, "A5", 0.5) { Mute = true },
                   new C(4, "G5", 1), new C(5, "G5", 0.5) { Mute = true }, new C(5.5, "G5", 0.5) { Mute = true }, new C(6, "E5", 2)]),
        new("Natural harmonics",
            "Taller gems marked \"<>\" (the fret in <> in the tab): a bell-like tone over the 12th, 7th or 5th fret.",
            "Touch the string lightly right over the fret wire, don't press it down, pick, then lift the finger.",
            5, 8, [new N(0, 5, 12) { Harmonic = true, Len = 1 }, new N(1, 4, 12) { Harmonic = true, Len = 1 }, new N(2, 3, 12) { Harmonic = true, Len = 2 },
                   new N(4, 3, 7) { Harmonic = true, Len = 2 }, new N(6, 2, 5) { Harmonic = true, Len = 2 }]),
        new("Pinch harmonics",
            "\"PH\" over the gem: a squeal above the fretted note.",
            "Hold the pick so the side of your thumb brushes the string right after the pick hits it. Detection only needs the attack.",
            5, 4, [new N(0, 2, 7) { Pinch = true, Len = 4, Vibrato = true }, new N(4, 3, 9) { Pinch = true, Len = 4, Vibrato = true }]),
        new("Tremolo picking",
            "A dashed tail on the highway, slashes after the number in the tab: pick as fast as you can for the whole tail.",
            "Small, fast down-up strokes from the wrist.",
            5, 4, [new N(0, 4, 5) { Tremolo = true, Len = 4 }, new N(4, 4, 8) { Tremolo = true, Len = 4 }]),
        new("Tapping",
            "\"T\" over the gem: tap with your picking hand; then \"p\" and \"h\" without picking.",
            "Hammer the 12th fret with a picking-hand finger, pull it off to the 5th (held), hammer the 8th.",
            5, 8, [new N(0, 5, 12) { Tap = true }, new N(0.5, 5, 5) { PullOff = true }, new N(1, 5, 8) { HammerOn = true },
                   new N(2, 5, 12) { Tap = true }, new N(2.5, 5, 5) { PullOff = true }, new N(3, 5, 8) { HammerOn = true },
                   new N(4, 4, 12) { Tap = true }, new N(4.5, 4, 5) { PullOff = true }, new N(5, 4, 8) { HammerOn = true },
                   new N(6, 4, 12) { Tap = true, Len = 2 }]),
        new("Accents",
            "\">\" over the gem: play it louder than the rest.",
            "Dig in with the pick on the accented chords, keep the others light.",
            1, 4, [new C(0, "Em", 1) { Accent = true }, new C(1, "Em", 1), new C(2, "Em", 1) { Accent = true }, new C(3, "Em", 1),
                   new C(4, "E5", 0.5) { Accent = true }, new C(4.5, "E5", 0.5), new C(5, "E5", 0.5), new C(5.5, "E5", 0.5) { Accent = true }, new C(6, "E5", 2) { Accent = true }]),
    ];
}
