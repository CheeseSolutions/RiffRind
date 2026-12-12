namespace RiffRind.Views;

/// <summary>For tools that shoot stills: what would move by the wall clock stands, so a still is the same every time.</summary>
public static class ViewStills
{
    /// <summary>The place (0..1) of the ring that leaves a waited-for note, in every picture; null: it moves.</summary>
    public static float? RingPhase { get; set; }
}
