namespace RiffRind.Music.Guitar;

/// <summary>
/// What a fretting hand has to give against the strings (docs/string-forces.md, section 3): what each finger presses
/// and holds sideways with, what fingers behind it add, and what a thumb hooked over the neck adds by giving the
/// wrist something to turn against. Forces are newtons; an effort is a force against what the hand has for it:
/// up to <see cref="Easy"/> it costs nothing, at 1 the hand gives all it has. Fingers are 1 to 4, index to little.
/// </summary>
public sealed record HandStrength
{
    public HandSize Size { get; private init; } = HandSize.Medium;

    /// <summary>A medium hand.</summary>
    public static HandStrength Medium { get; } = new();
    public static HandStrength Of(HandSize? size) => size is null or HandSize.Medium ? Medium : new() { Size = size.Value };

    // The most each fingertip presses with: Li et al. 2002's 114.9 N of a whole hand's grip, shared 32.2, 32.6, 23.5
    // and 11.7 % among the fingers (nine subjects; the newtons per finger are that arithmetic, not their table).
    private static readonly double[] Most = [0, 37.0, 37.5, 27.0, 13.4];
    /// <summary>What a fingertip locked on a string holds sideways, as a share of what it presses with: no
    /// measurement of a sideways fingertip force was found. [EST]</summary>
    private const double Sideways = 0.5;
    /// <summary>What a finger standing behind the bending one adds of its own strength: it pushes the same string
    /// further from the fret, where the string gives more easily. [EST]</summary>
    private const double Behind = 0.7;
    /// <summary>How much more the hand holds with the thumb hooked over the neck: the push then comes from the
    /// wrist turning about the neck's edge instead of from the fingers alone. [EST]</summary>
    private const double Hooked = 1.6;
    /// <summary>A small and a large hand against a medium one. [EST]</summary>
    private double Sized => Size switch { HandSize.Small => 0.85, HandSize.Large => 1.15, _ => 1 };

    /// <summary>An effort up to this is held without thinking, and a finger asked for more wants another behind it;
    /// work physiology's figure for what a muscle holds for long is 15 to 30 % of its most. [EST]</summary>
    public const double Easy = 0.25;
    /// <summary>The sideways force (a medium hand's, newtons) up to which the thumb stays behind the neck, and from
    /// which it is hooked right over: a quarter tone on a plain G is under the first, a whole step on the top string
    /// or two strings bent together over the second. [EST]</summary>
    private const double HookFrom = 3, HookFully = 8;

    /// <summary>The most <paramref name="finger"/> presses a string down with.</summary>
    public double Press(int finger) => Most[Math.Clamp(finger, 1, 4)] * Sized;

    /// <summary>The most <paramref name="finger"/> holds a string sideways with, alone and with the thumb behind the neck.</summary>
    public double Push(int finger) => Press(finger) * Sideways;

    /// <summary>
    /// What the hand has for a bend on <paramref name="finger"/> with <paramref name="helpers"/> fingers behind it
    /// (the next lower ones) and the thumb <paramref name="hooked"/> by that much (0 behind the neck, 1 over it).
    /// </summary>
    public double BendCapacity(int finger, int helpers, double hooked = 0)
    {
        var has = Push(finger);
        for (var f = finger - 1; f >= Math.Max(1, finger - helpers); f--) has += Push(f) * Behind;
        return has * (1 + (Hooked - 1) * Math.Clamp(hooked, 0, 1));
    }

    /// <summary>How hard a sideways <paramref name="force"/> is for that hand.</summary>
    public double BendEffort(double force, int finger, int helpers, double hooked = 0) => force / BendCapacity(finger, helpers, hooked);

    /// <summary>How hard pressing down with <paramref name="force"/> is for <paramref name="finger"/> (a barre's summed strings included by the caller).</summary>
    public double PressEffort(double force, int finger) => force / Press(finger);

    /// <summary>
    /// How many fingers stand behind <paramref name="finger"/> for a bend of <paramref name="force"/>: as many of
    /// the <paramref name="free"/> lower ones as it takes to make it <see cref="Easy"/>.
    /// </summary>
    public int HelpersFor(double force, int finger, int free)
    {
        var helpers = 0;
        free = Math.Min(free, finger - 1);
        while (helpers < free && BendEffort(force, finger, helpers) > Easy) helpers++;
        return helpers;
    }

    /// <summary>
    /// How far the thumb hooks over the neck against a sideways <paramref name="force"/> (0 behind the neck, 1 right
    /// over it): the heavier the push, the more of it comes from the wrist turning about the neck, and the wrist
    /// needs the thumb to turn against.
    /// </summary>
    public double Hook(double force) => Math.Clamp((force / Sized - HookFrom) / (HookFully - HookFrom), 0, 1);

    /// <summary>What an effort costs a plan: nothing while it is easy, then rising, steeply past what the hand has.</summary>
    public static double Cost(double effort)
    {
        var over = Math.Max(0, effort - Easy);
        return over + Math.Max(0, effort - 1) * Beyond;
    }

    /// <summary>What every further share of effort beyond all the hand has costs on top. [EST]</summary>
    private const double Beyond = 4;
}
