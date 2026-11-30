using Fretbuzz.Analysis.Guitar;
using Fretbuzz.Music.Guitar;
using System.Text.Json.Serialization;
using Fretbuzz.Analysis.Detection;
using Fretbuzz.Audio.Engine;
using Fretbuzz.Music;

namespace Fretbuzz.AppCore;

/// <summary>
/// An instrument on an audio input (docs/flows.md): which input it is plugged into, what it is and how it is tuned,
/// its tone outside songs and its calibration for note detection. Several gears may share an input (a guitar and a
/// bass on one cable); the one that isn't on <see cref="Standby"/> is in use. Kept in
/// <see cref="MachineSettings.Gears"/>. Settable for the JSON source generator.
/// </summary>
public sealed record Gear
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>The input device (the backend's stable id) and the channel of it.</summary>
    public string Device { get; set; } = "";
    public int Channel { get; set; }
    public float GainDb { get; set; }
    public Instrument Instrument { get; set; } = Instrument.Guitar;
    public string TuningId { get; set; } = TuningPresets.Default.Id;
    /// <summary>The tone it plays outside songs; empty: <see cref="MachineSettings.DefaultTone"/>.</summary>
    public string Tone { get; set; } = "";
    /// <summary>The profile that played it last (<see cref="Profile.Id"/>).</summary>
    public string Profile { get; set; } = "";
    /// <summary>Another gear is the one plugged into this input now.</summary>
    public bool Standby { get; set; }
    /// <summary>Created by the app for a device it recognized, not by hand.</summary>
    public bool Auto { get; set; }
    /// <summary>The detection calibration (noise floor, plucks), if one was made.</summary>
    public GuitarProfile? Calibration { get; set; }
    /// <summary>The open strings (MIDI, lowest first) and cent offset the tuner last found it in; null: never checked.</summary>
    public int[]? Tuned { get; set; }
    public double TunedCents { get; set; }
    /// <summary>How its neck looks on the highway.</summary>
    public NeckSettings Neck { get; set; } = new();

    /// <summary>
    /// The gear as another instrument: in that instrument's standard tuning, and no longer known to be tuned (a tuning
    /// of the other instrument doesn't fit it).
    /// </summary>
    public Gear WithInstrument(Instrument instrument) =>
        instrument == Instrument ? this : this with { Instrument = instrument, TuningId = StandardTuning(instrument).Id, Tuned = null };

    /// <summary>The gear in <paramref name="tuning"/>; a preset's instrument comes with it (a custom tuning keeps the gear's).</summary>
    public Gear WithTuning(Tuning tuning) =>
        this with { TuningId = tuning.Id, Instrument = tuning.IsCustom ? Instrument : tuning.Instrument };

    public static Tuning StandardTuning(Instrument instrument) =>
        TuningPresets.All.FirstOrDefault(t => t.Instrument == instrument) ?? TuningPresets.Default;

    /// <summary>Whether this is a device made for playing along (a Rocksmith Real Tone Cable): a gear is created for it unasked.</summary>
    public static bool IsKnownDevice(string id, string description) =>
        Mentions(id) || Mentions(description);

    private static bool Mentions(string text) =>
        text.Contains("rocksmith", StringComparison.OrdinalIgnoreCase) || text.Contains("real tone", StringComparison.OrdinalIgnoreCase)
        || text.Contains("realtone", StringComparison.OrdinalIgnoreCase);

    /// <summary>A new id that none of <paramref name="gears"/> has.</summary>
    public static string NewId(IReadOnlyList<Gear> gears)
    {
        for (var n = 1; ; n++)
        {
            var id = $"gear{n}";
            if (gears.All(g => g.Id != id)) return id;
        }
    }

    /// <summary>Repairs what a hand-edited file left null, empty or doubled.</summary>
    internal static IReadOnlyList<Gear> Normalized(IReadOnlyList<Gear>? gears)
    {
        var list = new List<Gear>();
        foreach (var g in gears ?? [])
        {
            if (g is null) continue;
            var id = string.IsNullOrWhiteSpace(g.Id) || list.Any(x => x.Id == g.Id) ? NewId(list) : g.Id;
            var calibration = g.Calibration is { } c
                ? c with { Tuning = c.Tuning ?? [], Plucks = c.Plucks?.Where(p => p is not null).Select(p => p with { Partials = p.Partials ?? [] }).ToList() ?? [] }
                : null;
            var instrument = g.Instrument ?? Instrument.Guitar; // a hand-edited file may say null
            list.Add(g with
            {
                Id = id,
                Name = string.IsNullOrWhiteSpace(g.Name) ? (instrument == Instrument.Bass ? "Bass" : "Guitar") : g.Name,
                Device = g.Device ?? "",
                Channel = Math.Max(0, g.Channel),
                Instrument = instrument,
                TuningId = string.IsNullOrEmpty(g.TuningId) ? StandardTuning(instrument).Id : g.TuningId,
                Tone = g.Tone ?? "",
                Profile = g.Profile ?? "",
                Calibration = calibration,
                Neck = (g.Neck ?? new()).Normalized(),
            });
        }
        return list;
    }
}

/// <summary>A gear that is plugged in and the profile playing it. Seat k is engine input k.</summary>
public sealed record Seat(int Index, Gear Gear, Profile Profile);
