namespace Fretbuzz.Charts.Guitar.Hands;

/// <summary>
/// What the planner's choices cost: the weights of its dynamic programme, in one place. A hold's own cost
/// (<see cref="Candidates"/>, <see cref="Enumerate"/>) is what holding the event's notes that way asks of the hand; a
/// move's (<see cref="Move"/>) what going there from the hold before asks. Measured against charts that have fingers
/// (docs/ghost-hands.md: <c>tools/Fretbuzz.Takes --fingering --score</c>); change one, measure again.
/// </summary>
public static partial class FingeringPlanner
{
    // The hand and its fingers.

    /// <summary>Four fingers: what a hand holds at once at most (struck and still held together).</summary>
    private const int Fingers = 4;
    /// <summary>Fretted notes struck together that are a chord (fingered as a shape, not note by note).</summary>
    private const int ChordNotes = 3;
    /// <summary>A note on a later finger costs this much more per finger (index first, other things equal).</summary>
    private const float FingerOrder = 0.02f;
    /// <summary>The little finger, the weakest: used when it is worth it.</summary>
    private const float PinkyUse = 0.25f;
    /// <summary>A finger a fret further than a finger per fret: the index reaching back, the little finger reaching up.</summary>
    private const float IndexStretch = 1.2f, PinkyStretch = 1.5f;
    /// <summary>Fingers on fewer frets than they span squeeze together: per fret squeezed.</summary>
    private const float Squeeze = 0.05f;
    /// <summary>On one fret, the higher string under the lower finger: possible, not the usual way.</summary>
    private const float OneFretOrder = 0.8f;
    /// <summary>No index finger down: the hand a fret further up, its lowest finger tucked in toward the index's fret.</summary>
    private const float Tucked = 0.3f;
    /// <summary>A hold wider than a hand (the planner's last resort): spread over the fingers.</summary>
    private const float WiderThanAHand = 4f;

    // Barres.

    /// <summary>One finger lying across neighbouring strings, or across strings further apart.</summary>
    private const float BarreNeighbours = 0.3f, BarreWide = 0.6f;
    /// <summary>A barre by a finger other than the index (which lies flat by nature), by the little finger (hardly ever).</summary>
    private const float FingerBarre = 0.35f, PinkyBarre = 1.5f;
    /// <summary>A finger lying across strings with another finger's note on a string between them.</summary>
    private const float BarreOverNote = 0.6f;
    /// <summary>A finger other than the index lying down to keep a note ringing under the next one (it goes over instead).</summary>
    private const float LaidLater = 0.3f;
    /// <summary>A finger that bends one string holding another still.</summary>
    private const float BendBarre = 4f;

    // Techniques.

    /// <summary>A bend wider than this (semitones) weighs <see cref="WideBendWeight"/> on a finger, a vibrato <see cref="VibratoWeight"/>.</summary>
    private const double WideBend = 1.2;
    private const float WideBendWeight = 1.5f, VibratoWeight = 0.4f;
    /// <summary>A hammer-on or pull-off that leaves its position, or stays on its finger for another fret.</summary>
    private const float BrokenLegato = 6f;
    /// <summary>The end of a slide or a tie under another finger than its start.</summary>
    private const float BrokenSlide = 8f;

    // The chart and the song's habits.

    /// <summary>Per fret away from the chart's hand position (a Rocksmith anchor).</summary>
    private const float AnchorPull = 2.5f;
    /// <summary>Per note where the chart fingers some of an event's notes and a hold has another finger for it.</summary>
    private const float AgainstChart = 2f;
    /// <summary>A chart's own fingers are trusted a fret further than a hand stretches (a big hand's).</summary>
    private const int ChartSlack = 1;
    /// <summary>The shape a chord book gives the notes (with what rings): the one hands know.</summary>
    private const float KnownShape = 1f;
    /// <summary>A chord fingered otherwise than the chord book (offered for a hand that keeps most of its fingers).</summary>
    private const float OtherWay = 2f;
    /// <summary>A note fingered otherwise than the song's chords usually finger it.</summary>
    private const float Habit = 0.6f;
    /// <summary>A chord's fingers are the habit for its notes picked alone this long before and after it, seconds.</summary>
    private const double HabitNear = 8;
    /// <summary>A held shape's start and end are taken this loosely, seconds.</summary>
    private const double ShapeSlack = 0.005;

    // Moving.

    /// <summary>A shift of the hand: lifting it at all, and per fret.</summary>
    private const float ShiftBase = 1.5f, ShiftFret = 0.5f;
    /// <summary>A shift costs as above with this long to make it (seconds); in less time more, up to
    /// <see cref="HurriedShift"/> times; after a rest less, down to <see cref="RestedShift"/> times.</summary>
    private const double ShiftTime = 0.5, HurriedShift = 4, RestedShift = 0.15;
    /// <summary>Events closer than this (seconds) are taken as this far apart.</summary>
    private const double Instant = 0.02;
    /// <summary>A shift guided by fingers that stay on their strings costs this share.</summary>
    private const float GuidedShift = 0.3f;
    /// <summary>A chord a fret further along is formed by the fingers: the shift costs this share.</summary>
    private const float NearChord = 0.25f;
    /// <summary>A string that doesn't keep its finger as the hand moves along it in a quick change (within <see cref="GuideTime"/>).</summary>
    private const float Guide = 0.4f;
    private const double GuideTime = 0.5;
    /// <summary>Notes closer than this (seconds) are one passage: fingers keep their order and their notes.</summary>
    private const double InPassage = 1;
    /// <summary>Fingers crossing from one note to the next in a passage; on one fret, the lower string not under the lower finger.</summary>
    private const float Crossed = 2f, Order = 0.5f;
    /// <summary>The same note struck again under another finger (per note the shape keeps).</summary>
    private const float Restruck = 1f;
    /// <summary>A shape left ringing fingered anew as it moves.</summary>
    private const float Reshaped = 1.2f;
    /// <summary>One finger hopping to another string within <see cref="Hurry"/>; a roll to the neighbouring string at its fret costs <see cref="Roll"/> of it.</summary>
    private const float Hop = 1.2f, Roll = 0.4f;
    private const double Hurry = 0.25;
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
