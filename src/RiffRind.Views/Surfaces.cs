using RiffRind.Render;

namespace RiffRind.Views;

/// <summary>
/// What the things in the lane views are made of (<see cref="Surface"/>), named once: a string's steel is the same
/// steel on every string, a key's lacquer the headstock's. Colours are <see cref="ViewPalette"/>'s; this is how they
/// take the light. The instrument is glossy and detailed, the notes are plain and bright: they are what is read.
/// </summary>
internal static class Surfaces
{
    /// <summary>As round as the thing's thinnest side allows (a rod, a bead).</summary>
    private const float Round = 1000;

    /// <summary>Bare metal: fret wires, plain strings, tuner posts.</summary>
    public static readonly Surface Steel = new(Gloss: 0.8f, Radius: Round);
    /// <summary>A wound string: <paramref name="turns"/> windings per unit along it.</summary>
    public static Surface Wound(float turns) => new(Material.Wound, Gloss: 0.6f, Radius: Round, A: turns);
    /// <summary>The fretboard's wood, oiled rather than varnished.</summary>
    public static readonly Surface Board = new(Material.Wood, Gloss: 0.3f, A: 1);
    /// <summary>Bone and its like: the nut, the board's binding.</summary>
    public static readonly Surface Bone = new(Gloss: 0.4f, Radius: 0.012f);
    /// <summary>Mother of pearl inlays.</summary>
    public static readonly Surface Pearl = new(Material.Pearl, Gloss: 0.6f);
    /// <summary>Glossy varnish: the headstock's face, a piano's black keys and its case.</summary>
    public static Surface Lacquer(float radius = 0) => new(Gloss: 0.9f, Radius: radius);
    /// <summary>A white key: polished, a little rounded at its edges.</summary>
    public static Surface Ivory(float radius) => new(Gloss: 0.55f, Radius: radius, A: 0.5f);
    /// <summary>Felt (the strip behind a piano's keys).</summary>
    public static readonly Surface Felt = new(Material.Felt);
    /// <summary>A note: a bead of its colour, its edges rounded by <paramref name="radius"/>.</summary>
    public static Surface Note(float radius) => new(Gloss: 0.45f, Radius: radius);

    /// <summary>A sustained note's tail: a round ribbon of the note's colour.</summary>
    public static readonly Surface Tail = new(Gloss: 0.3f, Radius: Round);

    /// <summary>A soft patch of shadow or light (<see cref="BoxShape.Soft"/>, <see cref="BoxShape.FloorSoft"/>), in shares
    /// of its shorter half side: its fading edge is <paramref name="feather"/> wide, its corners <paramref name="round"/>
    /// (1: a pill's ends); with <paramref name="ring"/> only a ring that wide of it. A <see cref="BoxShape.FloorStrip"/>
    /// has only the feather, as a share of its half width.</summary>
    public static Surface Soft(float feather = 1, float round = 1, float ring = 0) => new(Radius: feather, A: round, B: ring);
}
