namespace RiffRind.Songs;

/// <summary>The easing curves things move along (0 → 1 over 0 → 1, clamped): the chart's bends and slides, the hands' motion, the views' drawing.</summary>
public static class Easing
{
    /// <summary>Smoothstep: eases in and out, flat at both ends.</summary>
    public static double Smooth(double u)
    {
        u = Math.Clamp(u, 0, 1);
        return u * u * (3 - 2 * u);
    }

    /// <summary>Smootherstep: flat in speed and acceleration at both ends.</summary>
    public static double Smoother(double u)
    {
        u = Math.Clamp(u, 0, 1);
        return u * u * u * (u * (6 * u - 15) + 10);
    }

    /// <summary>A slide's progress over its sustain: a moment on the fret, a smooth glide, a moment on the target.</summary>
    public static double Slide(double u) => Smoother((u - 0.08) / 0.84);
}
