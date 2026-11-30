namespace Fretbuzz.Songs.Guitar;

/// <summary>A chord shape: fret (-1 not played) and finger per string, lowest string first.</summary>
public sealed record ChordShape(string Name, int[] Frets, int[] Fingers, bool IsArpeggio = false);

[Flags]
public enum ChordStyle { None = 0, StrumUp = 1, StrumDown = 2, Arpeggio = 4, HighDensity = 8, PalmMute = 16, Mute = 32, Accent = 64, LinkNext = 128, Ignore = 256 }

/// <summary>Notes struck together as <see cref="Shape"/> (index into <see cref="GuitarPart.Shapes"/>).</summary>
public readonly record struct Chord(double Time, int Shape, ChordStyle Style, double Sustain);

/// <summary>The fretting hand covers <see cref="Width"/> frets starting at <see cref="Fret"/>, from <see cref="Time"/>.</summary>
public readonly record struct HandPosition(double Time, int Fret, int Width);

public readonly record struct ShapeSpan(double Start, double End, int Shape, bool IsArpeggio);
