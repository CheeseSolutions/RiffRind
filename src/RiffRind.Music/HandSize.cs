namespace RiffRind.Music;

/// <summary>How big the player's hands are: what a plan lets them reach on any instrument, and how big they are drawn.</summary>
public enum HandSize { Small, Medium, Large }

public static class HandSizes
{
    /// <summary>From the index fingertip to the little finger's at full stretch (millimetres): a medium hand spans
    /// frets 3 to 7 of a guitar. [EST] from Radicioni and Lombardo's four frets for that pair and what players say of
    /// small and large hands; no measurement was found.</summary>
    public static double Stretch(this HandSize size) => size switch { HandSize.Small => 100, HandSize.Large => 126, _ => 112 };

    /// <summary>The hand's size against a medium hand's: what every length of a hand is scaled by.</summary>
    public static double Scale(this HandSize size) => size.Stretch() / HandSize.Medium.Stretch();
}
