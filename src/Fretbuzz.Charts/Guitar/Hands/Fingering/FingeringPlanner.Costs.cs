namespace Fretbuzz.Charts.Guitar.Hands;

/// <summary>
/// What the planner's choices cost, in one place (docs/fingering.md, section 2, for the sources). The unit: a shift
/// of the hand at leisure costs about 2. What a finger costs to use, to bend or to lay across strings is the
/// style's (<see cref="Music.Guitar.FingeringStyle"/>); how far fingers reach is the hand's
/// (<see cref="Music.Guitar.HandReach"/>). Everything here is [EST] in its size: the sources give the rules and their
/// order (moving the hand weighs most, then the span), the sizes are set against the measures of
/// <see cref="FingeringReport"/> (<c>tools/Fretbuzz.Takes --fingering --sample</c>). Change one, measure again.
/// </summary>
public static partial class FingeringPlanner
{
    // The hand.

    /// <summary>Four fingers: what a hand holds at once at most (struck and still held together).</summary>
    private const int Fingers = 4;
    /// <summary>Fretted notes struck together that are a chord (fingered as a shape, not note by note).</summary>
    private const int ChordNotes = 3;
    /// <summary>A pair of fingers stretched to the most it reaches (in between by the share; Heijink and Meulenbroek:
    /// the span is the second thing players avoid). Pairs without the index weigh <see cref="WeakPair"/> times that.</summary>
    private const float Stretch = 1.4f, WeakPair = 1.25f;
    /// <summary>Fingers crowded onto fewer frets than they have room for.</summary>
    private const float Crowd = 0.15f;
    /// <summary>On one fret, the higher string under the lower finger: possible, not the usual way.</summary>
    private const float OneFretOrder = 0.8f;
    /// <summary>The index reaching a fret back from where the hand is, without the hand moving.</summary>
    private const float IndexBack = 0.9f;
    /// <summary>Fingers held together: per fret the index is from a finger per fret under them, and with it tucked in
    /// at their lowest fret.</summary>
    private const float Lean = 0.1f, TuckedShape = 0.3f;
    /// <summary>A single note under the little finger a fret past the hand's frame (a stretch instead of a shift).</summary>
    private const float LittlePast = 0.8f;
    /// <summary>A plain note under the ring finger on the little finger's fret: at a full stretch (nothing where it reaches
    /// without one; around a bend there the fret keeps its finger: <see cref="Restruck"/>).</summary>
    private const float RingPast = 0.8f;
    /// <summary>A single note under the finger before its own in the frame, reaching up a fret.</summary>
    private const float ReachUp = 1.4f;
    /// <summary>A single note under a finger a fret below its own in the frame, per fret.</summary>
    private const float Tucked = 0.7f;
    /// <summary>A finger that has a fret in the hand's frame playing another fret, the hand staying: the fingers keep
    /// their frets (the ring finger that bends the 14th fret doesn't go to the 15th and back; the little finger has it).</summary>
    private const float TwoFrets = 0.5f;
    /// <summary>Per finger (index 0 unused): one of two strings bent together at a fret. The index and middle finger
    /// push hardest together. [EST: from one player filmed on Hurricane's solo (index and middle with time to get
    /// there); the order of the other fingers is the hand's strength.]</summary>
    private static readonly float[] BendTogether = [0, 0.1f, 0.1f, 0.7f, 1.4f];
    /// <summary>A hold wider than a hand (the planner's last resort): spread over the fingers.</summary>
    private const float WiderThanAHand = 4f;
    /// <summary>A chart's own fingers are trusted this much further than a hand stretches (a big hand's).</summary>
    private const double ChartSlack = 1.3;

    // Barres.

    /// <summary>A finger lying across strings: per string more than two.</summary>
    private const float BarreString = 0.15f;
    /// <summary>A finger lying across strings with another finger's note on a string between them.</summary>
    private const float BarreOverNote = 0.6f;
    /// <summary>A finger other than the index lying down to keep a note ringing under the next one (it goes over instead).</summary>
    private const float LaidLater = 0.3f;
    /// <summary>A finger that bends one string holding another still.</summary>
    private const float BendBarre = 4f;

    // Techniques.

    /// <summary>The sideways force (newtons) at which the style's bending habit counts in full: a whole step on a
    /// plain G of a 10-46 set at the twelfth fret. A heavier bend counts for more, up to <see cref="HeavyBend"/> times.</summary>
    private const double OrdinaryBend = 7, HeavyBend = 1.5;
    /// <summary>What an effort beyond an easy one costs (<see cref="Music.Guitar.HandStrength.Cost"/>): all a hand
    /// has (an effort of 1) is as much as two shifts.</summary>
    private const float Effort = 5f;
    /// <summary>A hammer-on or pull-off without what it needs (Bontempi 2024): a finger below it on the string for a
    /// hammer-on, the lower finger for a pull-off, the hand staying where it is.</summary>
    private const float BrokenLegato = 6f;
    /// <summary>The end of a slide or a tie under another finger than its start.</summary>
    private const float BrokenSlide = 8f;

    // The chart, the chord book and what comes again.

    /// <summary>Per fret away from the chart's hand position (a Rocksmith anchor).</summary>
    private const float AnchorPull = 2.5f;
    /// <summary>Per note where the chart fingers some of an event's notes and a hold has another finger for it.</summary>
    private const float AgainstChart = 2f;
    /// <summary>A chord as the chord book fingers it is this much cheaper than another way: the shape hands know.
    /// With notes held under it, that much.</summary>
    private const float Book = 2f, BookOverHeld = 1f;
    /// <summary>A note fingered otherwise than its figure is elsewhere in the part.</summary>
    private const float Unlike = 0.6f;
    /// <summary>A figure is this many events in a row, none further from the one before than <see cref="FigureGap"/> (seconds).</summary>
    private const int FigureEvents = 3;
    private const double FigureGap = 0.6;
    /// <summary>A held shape's start and end are taken this loosely, seconds.</summary>
    private const double ShapeSlack = 0.005;

    // Moving the hand.

    /// <summary>A shift of the hand: lifting it at all, and per millimetre along the neck (a fret is 36 mm at the
    /// nut, 19 at the twelfth). Heijink and Meulenbroek: what players avoid first.</summary>
    private const float ShiftBase = 1.5f, ShiftMm = 0.008f;
    /// <summary>A move of the hand shorter than this (millimetres) costs the share of lifting it.</summary>
    private const float ShiftFull = 50f;
    /// <summary>A shift costs as above with this long to make it (seconds); in less time more, up to
    /// <see cref="HurriedShift"/> times; with more time less, down to <see cref="RestedShift"/> times (Hori 2013:
    /// the hand's move is likelier the more time there is).</summary>
    private const double ShiftTime = 0.3, HurriedShift = 4, RestedShift = 0.15;
    /// <summary>Events closer than this (seconds) are taken as this far apart.</summary>
    private const double Instant = 0.02;
    /// <summary>A shift with a finger that stays on its string (a guide finger: Niedt) costs this share; one made
    /// while an open string sounds or after a pause that share (Grozman and Norman). Both together, both.</summary>
    private const float GuidedShift = 0.4f, FreeShift = 0.5f;
    /// <summary>Nothing fretted sounding for this long is a pause (seconds).</summary>
    private const double Pause = 0.4;
    /// <summary>A chord a fret further along is formed by the fingers: the shift costs this share.</summary>
    private const float NearChord = 0.25f;
    /// <summary>A string that doesn't keep its finger as the hand moves along it in a quick change (within <see cref="GuideTime"/>).</summary>
    private const float Guide = 0.4f;
    private const double GuideTime = 0.5;

    // Moving the fingers.

    /// <summary>Notes closer than this (seconds) are one passage: fingers keep their order and their notes.</summary>
    private const double InPassage = 1;
    /// <summary>A finger travelling as fast as <see cref="FingerSpeed"/> (millimetres a second, relative to the hand)
    /// from its last note to its next; slower by the share.</summary>
    private const float Travel = 0.5f;
    private const double FingerSpeed = 250;
    /// <summary>The distance between neighbouring strings (millimetres).</summary>
    private const double StringGap = 10.5;
    /// <summary>Fingers crossing from one note to the next in a passage; on one fret, the lower string not under the
    /// lower finger. Against a note before the last one, <see cref="Earlier"/> times that.</summary>
    private const float Crossed = 2f, Order = 0.5f, Earlier = 0.5f;
    /// <summary>A fret that another finger just played on another string, the hand staying: the frame gives a fret
    /// one finger (more than a roll onto the next string costs the rock hand, less than one costs the classical).</summary>
    private const float SameFret = 0.6f;
    /// <summary>Two fingers stretched apart one after the other in a passage cost this share of the stretch held
    /// together; a stretch counts up to <see cref="MostStrain"/> times what the pair reaches.</summary>
    private const float InTurn = 0.4f;
    /// <summary>Ring and little finger stretched apart from one note to the next weigh this much instead of <see cref="WeakPair"/>: a
    /// whole step between them is what a hand spreads its first two fingers to avoid (three notes a string: 1-2-4).</summary>
    private const float RingLittle = 3f;
    private const double MostStrain = 2;
    /// <summary>The same note struck again under another finger (per note the shape keeps).</summary>
    private const float Restruck = 1f;
    /// <summary>A shape moved along the neck (the same strings, each by the same frets) fingered anew.</summary>
    private const float Reshaped = 1.2f;
    /// <summary>One finger hopping to another string within <see cref="Hurry"/> (Grozman and Norman: the same finger
    /// on consecutive notes of different strings); a roll to the neighbouring string at its fret costs the style's share.</summary>
    private const float Hop = 1.2f;
    private const double Hurry = 0.25;
    /// <summary>One finger playing two frets of a string in a row (within twice <see cref="Hurry"/>).</summary>
    private const float Slip = 1f;
    /// <summary>The finger that bent a string going over to the next string at the same fret.</summary>
    private const float BendHop = 1.5f;
    /// <summary>A held note changing its finger, or coming back once let go: not what a hand does.</summary>
    private const float Impossible = 20f;
    /// <summary>Letting go of a note that still rings while the hand stays.</summary>
    private const float LetGo = 0.8f;

    // What rings.

    /// <summary>A note ending this soon after an event (written up to it) no longer rings at it, seconds.</summary>
    private const double EndsNow = 0.08;
    /// <summary>At most this many earlier notes are held under an event.</summary>
    private const int MostRinging = 3;
    /// <summary>A note left ringing is held at most this long; this long when the same note doesn't come back.</summary>
    private const double RingLongest = 4, RingOnce = 1;

    /// <summary>The cheapest ways to hold an event kept for the search.</summary>
    private const int Keep = 28;
}
