namespace RiffRind.Views.Body;

/// <summary>
/// What every hand's place is fitted with, whatever it plays (the guitar's <c>FrettingFit</c>, the keyboard's
/// <c>KeyFit</c>): the terms both solve weigh alike. What differs between instruments (how far a finger curls, the
/// pulls home) stays with each fit.
/// </summary>
internal static class HandFit
{
    /// <summary>A hand's turn is solved as the way a point this far from its middle moves (millimetres): a turn and
    /// a shift then weigh alike.</summary>
    public const float TurnArm = 50f;
    /// <summary>A playing fingertip a millimetre off its place weighs this much (the unit the other weights are
    /// against); being comfortably within reach weighs this much.</summary>
    public const float MustReach = 2f, Comfort = 0.4f;
    /// <summary>The wrist's range, and the pull of the turn back home. [EST]</summary>
    public const float WristHolds = 0.8f, HomeTurn = 0.2f;
    /// <summary>
    /// The palm's catch-up, for every hand: how far short of its place a pressing finger may be because the palm is
    /// still on its planned path (millimetres of hand), counted from how far short it is with the palm at this
    /// moment's own place. A finger that doesn't reach even then isn't helped by the palm leaping there, and the leap
    /// is a jerk; further short than this, the palm is brought as far toward its own place as the fingers need,
    /// found in <see cref="CatchUpSteps"/> halvings.
    /// </summary>
    public const float PalmShort = 1.5f;
    public const int CatchUpSteps = 9;

    /// <summary>A thumb reaches this share of its length from its base (as <see cref="RiffRind.Body.HandSolver.Oppose"/> finds).</summary>
    public const float ThumbReach = 0.97f;
}
