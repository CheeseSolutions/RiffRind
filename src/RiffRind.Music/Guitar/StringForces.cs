namespace RiffRind.Music.Guitar;

/// <summary>
/// The forces a strung neck asks of the hands, in newtons (docs/string-forces.md, section 2): every string's tension
/// from its weight, pitch and length, and from that what it takes to bend it, to press it onto a fret and to pluck
/// it. Lengths are millimetres. Strings count from the lowest, as everywhere.
/// </summary>
public sealed class StringForces
{
    private readonly double[] _tension;

    public StringSet Set { get; }
    /// <summary>Nut to bridge, millimetres.</summary>
    public double ScaleLength { get; }
    public int Strings => _tension.Length;

    /// <param name="pitches">The open strings' MIDI pitches, lowest string first (a capo's or a cent offset's shift included by the caller).</param>
    public StringForces(StringSet set, ReadOnlySpan<int> pitches, double scaleLength)
    {
        Set = set.Count == pitches.Length ? set : StringSet.Usual(set.Instrument, pitches.Length);
        ScaleLength = scaleLength;
        _tension = new double[pitches.Length];
        for (var s = 0; s < pitches.Length; s++)
        {
            var wave = 2 * scaleLength / 1000 * Notes.Frequency(pitches[s]);
            _tension[s] = Set.Strings[s].UnitWeight * wave * wave;
        }
    }

    /// <summary>The usual set on the usual neck, tuned to <paramref name="pitches"/>.</summary>
    public static StringForces Usual(Instrument instrument, ReadOnlySpan<int> pitches) =>
        new(StringSet.Usual(instrument, pitches.Length), pitches, HandReach.UsualScale(instrument));

    /// <summary>The pull along the string at rest.</summary>
    public double Tension(int @string) => _tension[Math.Clamp(@string, 0, _tension.Length - 1)];

    /// <summary>The whole set's pull on the neck.</summary>
    public double TotalTension => _tension.Sum();

    // A finger at a fret divides the string in two: from the nut to the finger, and the sounding part to the bridge.
    private (double Nut, double Bridge) Parts(double fret)
    {
        var nut = Math.Max(HandReach.Wire(ScaleLength, Math.Max(fret, 0)), OpenFromNut);
        return (nut, ScaleLength - nut);
    }

    /// <summary>An open string bent (behind the nut it can't be, but a rule shouldn't divide by zero): the finger counts as this far from the nut.</summary>
    private const double OpenFromNut = 10;

    /// <summary>
    /// How far the string is pushed sideways at <paramref name="fret"/> to sound <paramref name="semitones"/> higher,
    /// millimetres. The pitch rises with the root of the tension; the tension rises as the string is stretched along
    /// the two sides of the triangle the finger makes of it (the string slides over the fret under the finger, so
    /// both sides stretch as one). A thin plain string, stiff for its tension, needs less travel than a wound one of
    /// the same pull would; a stiff thick plain G needs least.
    /// </summary>
    public double BendTravel(int @string, double fret, double semitones)
    {
        if (semitones <= 0) return 0;
        var (nut, bridge) = Parts(fret);
        var wire = Set.Strings[Math.Clamp(@string, 0, Strings - 1)];
        var longer = Tension(@string) * (Math.Pow(2, semitones / 6) - 1) / wire.Stiffness * ScaleLength;
        double low = 0, high = ScaleLength / 4;
        for (var i = 0; i < 40; i++)
        {
            var d = (low + high) / 2;
            if (Math.Sqrt(nut * nut + d * d) - nut + Math.Sqrt(bridge * bridge + d * d) - bridge < longer) low = d; else high = d;
        }
        return (low + high) / 2;
    }

    /// <summary>
    /// The sideways force on the fingertip that holds the string bent by <paramref name="semitones"/> at
    /// <paramref name="fret"/>: the raised tension pulling back along both sides of the triangle. It grows toward the
    /// nut (the short side pulls back steeply) and with the string's tension.
    /// </summary>
    public double BendForce(int @string, double fret, double semitones)
    {
        if (semitones <= 0) return 0;
        var (nut, bridge) = Parts(fret);
        var d = BendTravel(@string, fret, semitones);
        return Tension(@string) * Math.Pow(2, semitones / 6) * (d / Math.Sqrt(nut * nut + d * d) + d / Math.Sqrt(bridge * bridge + d * d));
    }

    /// <summary>How high the string lies over the fret it is pressed onto, millimetres: a usual setup, lowest at the
    /// nut and rising to the twelfth fret (Fender's and Gibson's factory figures are 1.6 to 2 mm there). [EST]</summary>
    public static double Action(double scaleLength, double fret) =>
        ActionAtNut + (ActionAtTwelfth - ActionAtNut) * Math.Min(1, HandReach.Wire(scaleLength, fret) / (scaleLength / 2));

    private const double ActionAtNut = 0.5, ActionAtTwelfth = 1.8;
    /// <summary>How many times the force that just lays the string on the wire a finger presses with, so that the
    /// note doesn't buzz or slip. No measurement of a guitarist's fingertip was found. [EST]</summary>
    private const double Firmly = 2.5;

    /// <summary>
    /// What a fingertip presses with to hold the string on <paramref name="fret"/>'s wire: the string's tension
    /// through the small angles the pressed string makes, times a firm grip. Grimes: the action has the greatest
    /// influence, and the shorter sounding length of the high frets asks more.
    /// </summary>
    public double PressForce(int @string, double fret)
    {
        if (fret <= 0) return 0;
        var (nut, bridge) = Parts(fret);
        var down = Action(ScaleLength, fret);
        return Firmly * Tension(@string) * (down / nut + down / bridge);
    }

    /// <summary>Where along the string a picking hand plays, from the bridge: about where an electric guitar's
    /// pickups are, a fifth of a bass's or a guitar's string. [EST]</summary>
    public double PluckedAt => ScaleLength * 0.19;

    /// <summary>
    /// The force with which a string fretted at <paramref name="fret"/> pushes back on a pick or a fingertip that
    /// has pulled it <paramref name="aside"/> millimetres, just before it lets go.
    /// </summary>
    public double PluckForce(int @string, double fret, double aside)
    {
        var sounding = Parts(fret).Bridge;
        var at = Math.Min(PluckedAt, sounding / 2);
        return Tension(@string) * aside * (1 / at + 1 / (sounding - at));
    }

    /// <summary>How far a string is pulled aside by an ordinary stroke, millimetres: plucks of up to 4 mm gave up to
    /// 3 N on a classical guitar in the one measurement found (a search snippet only). [EST]</summary>
    public const double OrdinaryPluck = 2;

    /// <summary>The force of an ordinary stroke on the string, open.</summary>
    public double PluckForce(int @string) => PluckForce(@string, 0, OrdinaryPluck);
}
