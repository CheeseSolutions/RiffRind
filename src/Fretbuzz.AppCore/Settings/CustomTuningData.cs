using Fretbuzz.Music.Guitar;
using System.Text.Json;
using System.Text.Json.Serialization;
using Fretbuzz.Analysis.Detection;
using Fretbuzz.Audio.Engine;
using Fretbuzz.Music;

namespace Fretbuzz.AppCore;

/// <summary>A user-defined tuning as stored in the settings: notes low to high, e.g. "D2 A2 D3 G3 B3 E4".</summary>
public sealed record CustomTuningData(string Name, Instrument Instrument, string Notes)
{
    /// <summary>Null if the stored notes don't parse (hand-edited file).</summary>
    public Tuning? ToTuning()
    {
        try { return Tuning.Parse(Name, Instrument, Notes, isCustom: true); }
        catch (FormatException) { return null; }
    }
}
