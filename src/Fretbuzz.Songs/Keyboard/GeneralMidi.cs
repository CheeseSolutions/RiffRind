namespace Fretbuzz.Songs.Keyboard;

/// <summary>What General MIDI's program numbers (0–127) say of an instrument, as far as importers ask.</summary>
public static class GeneralMidi
{
    /// <summary>Programs played on keys: pianos and electric pianos, harpsichord and clavinet (0–7), organs (16–20).</summary>
    public static bool OnKeys(int program) => program is >= 0 and <= 7 or >= 16 and <= 20;
}
