using RiffRind.Music;
using RiffRind.Music.Guitar;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;

namespace RiffRind.Charts.Guitar;

/// <summary>
/// Where a passage lies on the neck: the frets the hand stays on (<see cref="HandStays"/>; open strings don't move
/// it), the scale's frets over that part of the neck (<see cref="Positions"/>; the highway shows them on the
/// strings), and whether the passage moves along the neck, more than a hand spans (<see cref="Wanders"/>), so only
/// the frets around the hand are worth showing at any time.
/// </summary>
public sealed record PhraseNeck(int LowFret, int HighFret, bool HandStays, bool Wanders, ScalePosition[] Positions);

/// <summary>A fret of the passage's scale on one string; <see cref="Root"/>: the scale's root note; <see cref="Degree"/>: "1", "♭3".</summary>
public readonly record struct ScalePosition(int String, int Fret, bool Root, string Degree = "");

/// <summary>
/// A guitar part's theory: what every part's has (<see cref="ChartTheory"/>), and what the neck adds: where each
/// passage's scale lies on the strings, and the chords held as arpeggios.
/// </summary>
public sealed class GuitarTheory : ChartTheory
{
    /// <summary>A scale shape spans at least this many frets (a box); a passage wider than a hand spans wanders.</summary>
    private const int BoxFrets = 4, HandSpan = 5;

    /// <summary>Per passage of <see cref="ChartTheory.Phrases"/>: where it lies on the neck.</summary>
    public PhraseNeck[] Necks { get; }
    /// <summary>
    /// Chords picked string by string, held as a whole (<see cref="Arpeggios.Find"/>: the chart's, or found in its
    /// notes), in time order. The fingering plan holds them; the highway shows their notes like a scale's.
    /// </summary>
    public HeldChord[] Arpeggios { get; }
    /// <summary>Per arpeggio: its notes on the strings, the root marked and each note's degree in the chord ("1", "♭3", "5").</summary>
    public ScalePosition[][] ArpeggioPositions { get; }
    /// <summary>Per arpeggio: its chord's name as shown (spelt in the key), "" when no chord kind holds its notes.</summary>
    public string[] ArpeggioNames { get; }

    public GuitarTheory(Song song, GuitarPart track) : this(song, track, null) { }

    /// <param name="keys">The song's keys (<see cref="SongKeys.Find"/>), when they are already known.</param>
    public GuitarTheory(Song song, GuitarPart track, (MusicalKey? Song, MusicalKey?[] Sections)? keys) : base(song, track, keys, track.PitchNotes())
    {
        var notes = track.Sorted();
        Necks = new PhraseNeck[Phrases.Length];
        for (var p = 0; p < Phrases.Length; p++)
        {
            var phrase = Phrases[p];
            int lowFret = int.MaxValue, highFret = int.MinValue;
            var open = false;
            foreach (var index in phrase.Notes)
            {
                var n = notes[index];
                if (n.Fret <= track.Capo) { open = true; continue; }
                lowFret = Math.Min(lowFret, n.Fret);
                highFret = Math.Max(highFret, n.Fret);
            }
            var wanders = lowFret <= highFret && highFret - lowFret > HandSpan;
            Necks[p] = new PhraseNeck(lowFret, highFret, HandStays: lowFret <= highFret && !wanders, wanders,
                Positions(track, phrase.Root, phrase.Scale, lowFret, highFret, open));
        }

        Arpeggios = Guitar.Arpeggios.Find(notes, track.Tuning, track.Shapes, track.ShapeSpans,
            look: track.Instrument != Instrument.Bass, chords: track.Chords);
        ArpeggioNames = new string[Arpeggios.Length];
        ArpeggioPositions = new ScalePosition[Arpeggios.Length][];
        for (var a = 0; a < Arpeggios.Length; a++)
        {
            var held = Arpeggios[a];
            ArpeggioNames[a] = held.Chord is { } chord ? (KeyAt(held.Start) is { } k ? chord.Name(k) : chord.Name()) : "";
            var positions = new List<ScalePosition>();
            for (var s = 0; s < held.Shape.Frets.Length && s < track.Tuning.Length; s++)
            {
                if (held.Shape.Frets[s] < 0) continue;
                var interval = held.Chord is { } c ? track.Tuning[s] + held.Shape.Frets[s] - c.Root : 0;
                positions.Add(new ScalePosition(s, held.Shape.Frets[s], held.Chord is not null && (interval % 12 + 12) % 12 == 0,
                    held.Chord is { } c2 ? c2.Quality.Degree(interval) : ""));
            }
            ArpeggioPositions[a] = [.. positions];
        }
    }

    /// <summary>The arpeggio held at <paramref name="time"/> or starting within <paramref name="ahead"/> seconds (the
    /// latest to start, when one still rings into the next), or -1.</summary>
    public int ArpeggioAt(double time, double ahead = 0)
    {
        var at = -1;
        for (var i = 0; i < Arpeggios.Length; i++)
        {
            if (Arpeggios[i].Start > time + ahead) break;
            if (Arpeggios[i].End >= time) at = i;
        }
        return at;
    }

    /// <summary>
    /// The scale's frets on every string where the passage is played: its frets, widened to a box of at least
    /// <see cref="BoxFrets"/>; the open strings when it plays them.
    /// </summary>
    private static ScalePosition[] Positions(GuitarPart track, int root, Scale scale, int lowFret, int highFret, bool open)
    {
        var capo = track.Capo;
        if (lowFret > highFret) (lowFret, highFret) = (capo + 1, capo + BoxFrets);   // open strings only
        highFret = Math.Max(highFret, lowFret + BoxFrets - 1);
        var positions = new List<ScalePosition>();
        for (var s = 0; s < track.Tuning.Length; s++)
        {
            for (var f = open ? capo : lowFret; f <= highFret; f++)
            {
                if (f > capo && f < lowFret) continue;
                var interval = track.Tuning[s] + f - root;
                if (scale.Has(interval)) positions.Add(new ScalePosition(s, f, (interval % 12 + 12) % 12 == 0, ScaleShapes.Degree(interval, scale.Intervals)));
            }
        }

        return [.. positions];
    }
}
