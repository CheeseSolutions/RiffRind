using Fretbuzz.Analysis.Guitar;
using Fretbuzz.Music.Guitar;
using System.Text.Json.Serialization;
using Fretbuzz.Analysis.Detection;
using Fretbuzz.Audio.Engine;
using Fretbuzz.Music;

namespace Fretbuzz.AppCore;

/// <summary>How a gear reaches the computer through an audio input: the device (the backend's stable id), the channel of it and the gain.</summary>
public sealed record AudioInput
{
    public string Device { get; set; } = "";
    public int Channel { get; set; }
    public float GainDb { get; set; }
}

/// <summary>
/// How a gear that reports its notes reaches the computer: the note device it is (<see cref="INoteDevice.Id"/>; the
/// computer's own keys, later a MIDI port). Empty: none, the gear is listened to through <see cref="AudioInput"/>.
/// </summary>
public sealed record KeysInput
{
    public string Device { get; set; } = "";
}

/// <summary>What is set up on a keyboard: which keys it has.</summary>
public sealed record KeyboardSetup
{
    /// <summary>Its lowest key (MIDI) and how many keys it has: 61 from C2 unless said otherwise.</summary>
    public int Lowest { get; set; } = DefaultLowest;
    public int Count { get; set; } = DefaultCount;

    public const int DefaultLowest = 36, DefaultCount = 61;
    public int Highest => Lowest + Count - 1;
}

/// <summary>
/// What is set up on a guitar or a bass: its tuning, the tuning the tuner last found it in, its calibration for note
/// detection and how its neck looks.
/// </summary>
public sealed record GuitarSetup
{
    public string TuningId { get; set; } = TuningPresets.Default.Id;
    /// <summary>The open strings (MIDI, lowest first) and cent offset the tuner last found it in; null: never checked.</summary>
    public int[]? Tuned { get; set; }
    public double TunedCents { get; set; }
    /// <summary>The detection calibration (noise floor, plucks), if one was made.</summary>
    public GuitarProfile? Calibration { get; set; }
    /// <summary>How its neck looks on the highway.</summary>
    public NeckSettings Neck { get; set; } = new();
    /// <summary>The string set it is strung with (<see cref="StringSet.Id"/>); empty, or one that doesn't fit its
    /// strings: the instrument's usual set (<see cref="StringSet.Find"/>).</summary>
    public string Strings { get; set; } = "";
}

/// <summary>
/// An instrument someone plays here (docs/flows.md), in three parts: what it is (name, instrument, its tone outside
/// songs, who played it last), how it reaches the computer (<see cref="Audio"/>: an audio input; several gears may
/// share one, a guitar and a bass on one cable, and the one that isn't on <see cref="Standby"/> is in use; or
/// <see cref="Keys"/>: a device that reports its notes) and what is set up on the instrument itself
/// (<see cref="Guitar"/> for the guitar kind, <see cref="Keyboard"/> for a keyboard). Kept in
/// <see cref="MachineSettings.Gears"/>. Settable for the JSON source generator.
/// </summary>
public sealed record Gear
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public Instrument Instrument { get; set; } = Instrument.Guitar;
    /// <summary>The tone it plays outside songs; empty: <see cref="MachineSettings.DefaultTone"/>.</summary>
    public string Tone { get; set; } = "";
    /// <summary>The profile that played it last (<see cref="Profile.Id"/>).</summary>
    public string Profile { get; set; } = "";
    /// <summary>Another gear is the one plugged into this input now.</summary>
    public bool Standby { get; set; }
    /// <summary>Created by the app for a device it recognized, not by hand.</summary>
    public bool Auto { get; set; }
    /// <summary>The audio input it is plugged into.</summary>
    public AudioInput Audio { get; set; } = new();
    /// <summary>The note device it is, for an instrument that reports its notes.</summary>
    public KeysInput Keys { get; set; } = new();
    /// <summary>The guitar's (or bass's) own setup.</summary>
    public GuitarSetup Guitar { get; set; } = new();
    /// <summary>The keyboard's own setup.</summary>
    public KeyboardSetup Keyboard { get; set; } = new();

    /// <summary>It reports its notes (through <see cref="Keys"/>) instead of being listened to: what kind of
    /// instrument it is says so (<see cref="InstrumentSupport.ListenedTo"/>), not whether a device was chosen yet.</summary>
    [JsonIgnore] public bool ReportsNotes => !Instruments.Of(this).ListenedTo;
    /// <summary>It has a way into the computer chosen: its note device, or its audio input.</summary>
    [JsonIgnore] public bool HasConnection => (ReportsNotes ? Keys.Device : Audio.Device).Length > 0;
    public Gear OnDevice(string noteDevice) => this with { Keys = Keys with { Device = noteDevice } };

    /// <summary>The gear on another input (its gain stays).</summary>
    public Gear OnInput(string device, int channel) => this with { Audio = Audio with { Device = device, Channel = channel } };
    public Gear WithGain(float gainDb) => this with { Audio = Audio with { GainDb = gainDb } };
    public Gear WithCalibration(GuitarProfile? calibration) => this with { Guitar = Guitar with { Calibration = calibration } };
    public Gear WithNeck(NeckSettings neck) => this with { Guitar = Guitar with { Neck = neck } };
    public Gear WithStrings(string set) => this with { Guitar = Guitar with { Strings = set } };
    /// <summary>Whether both are plugged into the same input (or are the same note device).</summary>
    public bool SharesInputWith(Gear other) => ReportsNotes != other.ReportsNotes ? false
        : ReportsNotes ? Keys.Device == other.Keys.Device
        : Audio.Device == other.Audio.Device && Audio.Channel == other.Audio.Channel;

    /// <summary>
    /// The gear as another instrument. Of the same kind (a guitar as a bass): in that instrument's standard tuning, and
    /// no longer known to be tuned (a tuning of the other instrument doesn't fit it); a custom neck's scale length
    /// grows or shrinks with the instrument's. Of another kind (a guitar as a keyboard): that kind's new gear with this
    /// one's identity; how it was connected and set up is the other kind's and is gone.
    /// </summary>
    public Gear WithInstrument(Instrument instrument)
    {
        if (instrument == Instrument) return this;
        if (instrument.Kind != Instrument.Kind)
            return Instruments.Of(instrument).NewGear(instrument) with
            {
                Id = Id, Name = Name == DefaultName(Instrument) ? DefaultName(instrument) : Name, Tone = Tone, Profile = Profile, Standby = Standby,
            };
        return this with
        {
            Instrument = instrument,
            Guitar = Guitar with { TuningId = StandardTuning(instrument).Id, Tuned = null, Neck = Guitar.Neck with { ScaleLengthMm = Guitar.Neck.ScaleLengthMm * StandardScale(instrument) / StandardScale(Instrument) } },
        };
    }

    /// <summary>What a gear of <paramref name="instrument"/> is called until it is given a name (also its file's fallback).</summary>
    public static string DefaultName(Instrument instrument) =>
        instrument == Instrument.Bass ? "Bass" : instrument.Kind == InstrumentKind.Keyboard ? "Keyboard" : "Guitar";

    /// <summary>
    /// The gear with the neck shape <paramref name="preset"/>, which measures <paramref name="guitarScaleMm"/> from nut
    /// to bridge on a guitar: neck presets are described as a guitar's, and a bass's neck of the same make is longer by
    /// as much as basses are (a Fender's 25.5" becomes 34").
    /// </summary>
    public Gear WithNeckPreset(string preset, float guitarScaleMm) =>
        WithNeck(Guitar.Neck with { Preset = preset, ScaleLengthMm = guitarScaleMm * StandardScale(Instrument) / StandardScale(Instrument.Guitar) });

    /// <summary>The usual scale length of <paramref name="instrument"/> in mm.</summary>
    public static float StandardScale(Instrument instrument) => (float)Music.Guitar.HandReach.UsualScale(instrument);

    /// <summary>The gear in <paramref name="tuning"/>; a preset's instrument comes with it (a custom tuning keeps the gear's).</summary>
    public Gear WithTuning(Tuning tuning) =>
        this with { Guitar = Guitar with { TuningId = tuning.Id }, Instrument = tuning.IsCustom ? Instrument : tuning.Instrument };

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

    /// <summary>A keyboard within what MIDI can name, at least an octave of it.</summary>
    private static KeyboardSetup Normalized(KeyboardSetup? keyboard)
    {
        keyboard ??= new();
        var lowest = Math.Clamp(keyboard.Lowest, 0, Play.Keyboard.KeyState.Keys - 13);
        return keyboard with { Lowest = lowest, Count = Math.Clamp(keyboard.Count, 13, Play.Keyboard.KeyState.Keys - lowest) };
    }

    /// <summary>Repairs what a hand-edited file left null, empty or doubled.</summary>
    internal static IReadOnlyList<Gear> Normalized(IReadOnlyList<Gear>? gears)
    {
        var list = new List<Gear>();
        foreach (var g in gears ?? [])
        {
            if (g is null) continue;
            var id = string.IsNullOrWhiteSpace(g.Id) || list.Any(x => x.Id == g.Id) ? NewId(list) : g.Id;
            var audio = g.Audio ?? new();
            var guitar = g.Guitar ?? new();
            var calibration = guitar.Calibration is { } c
                ? c with { Tuning = c.Tuning ?? [], Plucks = c.Plucks?.Where(p => p is not null).Select(p => p with { Partials = p.Partials ?? [] }).ToList() ?? [] }
                : null;
            var instrument = g.Instrument ?? Instrument.Guitar; // a hand-edited file may say null
            list.Add(g with
            {
                Id = id,
                Name = string.IsNullOrWhiteSpace(g.Name) ? DefaultName(instrument) : g.Name,
                Instrument = instrument,
                Tone = g.Tone ?? "",
                Profile = g.Profile ?? "",
                Audio = audio with { Device = audio.Device ?? "", Channel = Math.Max(0, audio.Channel) },
                Keys = (g.Keys ?? new()) with { Device = g.Keys?.Device ?? "" },
                Keyboard = Normalized(g.Keyboard),
                Guitar = guitar with
                {
                    TuningId = string.IsNullOrEmpty(guitar.TuningId) ? StandardTuning(instrument).Id : guitar.TuningId,
                    Calibration = calibration,
                    Neck = (guitar.Neck ?? new()).Normalized(),
                },
            });
        }
        return list;
    }
}

/// <summary>
/// A gear that is plugged in and the profile playing it. <see cref="Index"/>: which player it is (the order the
/// seats are shown in), and the engine input the gear is heard on: seat k is engine input k (a gear that reports
/// its notes has that input to itself, nothing plugged into it, where its sound is made).
/// </summary>
public sealed record Seat(int Index, Gear Gear, Profile Profile);
