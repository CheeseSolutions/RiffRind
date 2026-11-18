using System.Numerics;
using Fretbuzz.Ui;

namespace Fretbuzz.Views;

/// <summary>Colors every view shares. The strings' colours come from the theme's <see cref="StringPalette"/>.</summary>
public static class ViewColors
{
    public static readonly Vector3 Background = new(0.045f, 0.045f, 0.06f);

    /// <summary>The standard colour of string <paramref name="s"/> (0 = lowest-pitched) of <paramref name="strings"/>.</summary>
    public static Vector4 String(int s, int strings) => StringPalette.Standard.Color(s, strings);
}
