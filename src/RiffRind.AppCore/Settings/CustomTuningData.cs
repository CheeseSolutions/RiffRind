using System.Text.Json;
using System.Text.Json.Serialization;
using RiffRind.Analysis.Detection;
using RiffRind.Audio.Engine;
using RiffRind.Music;
using RiffRind.Music.Guitar;

namespace RiffRind.AppCore;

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
