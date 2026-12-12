using System.Text.Json.Nodes;
using RiffRind.Songs;

namespace RiffRind.Formats.Rocksmith;

/// <summary>
/// Translates the tones a Rocksmith arrangement carries (its manifest's "Tones": pedals, amp, cabinet and rack units
/// with their knob values) into RiffRind effect blocks. Rocksmith's gear is fictional or licensed look-alikes of real
/// gear; each piece maps to the built-in effect of the same kind, its knobs to that effect's parameters by rule of
/// thumb (the knob ranges were read off the values the songs use). A translation of the description, not a match by
/// ear: the result is in the right family, not identical.
/// </summary>
/// <remarks>
/// Signal order in Rocksmith: pre-pedals 1–4 → amp → post-pedals 1–4 (the effects loop) → cabinet → racks 1–4.
/// The effect type and parameter ids used here are checked against the effect catalog by a test.
/// </remarks>
public static class RocksmithTones
{
    private static readonly string[] Slots =
    [
        "PrePedal1", "PrePedal2", "PrePedal3", "PrePedal4", "Amp", "PostPedal1", "PostPedal2", "PostPedal3", "PostPedal4",
        "Cabinet", "Rack1", "Rack2", "Rack3", "Rack4",
    ];

    /// <summary>The tones of an arrangement's manifest attributes; empty when it has none.</summary>
    internal static List<SongTone> Read(JsonObject? attributes)
    {
        var result = new List<SongTone>();
        if (attributes?["Tones"] is not JsonArray tones) return result;
        foreach (var tone in tones)
        {
            if (tone is not JsonObject t || t["GearList"] is not JsonObject gear) continue;
            var name = Text(t["Key"]) ?? Text(t["Name"]);
            if (string.IsNullOrEmpty(name) || result.Exists(r => r.Name == name)) continue;
            var pieces = new List<(string Slot, string Key, Dictionary<string, float> Knobs)>();
            foreach (var slot in Slots)
            {
                if (gear[slot] is not JsonObject g) continue;
                var key = Text(g["PedalKey"]) ?? Text(g["Key"]);
                if (string.IsNullOrEmpty(key)) continue;
                var knobs = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
                if (g["KnobValues"] is JsonObject values)
                {
                    foreach (var (knob, value) in values)
                    {
                        if (value is JsonValue v && v.TryGetValue<double>(out var number))
                            knobs[knob.StartsWith(key + "_", StringComparison.OrdinalIgnoreCase) ? knob[(key.Length + 1)..] : knob] = (float)number;
                    }
                }

                pieces.Add((slot, key, knobs));
            }
            result.Add(Map(name, pieces));
        }
        return result;

        static string? Text(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
    }

    /// <summary>
    /// The blocks for a tone's gear, in signal order. <paramref name="gear"/>: each piece's slot, its Rocksmith key
    /// ("Pedal_SpringReverb", "Amp_CA85", ...) and its knobs by name without the key ("Mix", "Time").
    /// </summary>
    public static SongTone Map(string name, IEnumerable<(string Slot, string Key, Dictionary<string, float> Knobs)> gear)
    {
        var blocks = new List<SongToneBlock>();
        foreach (var (_, key, knobs) in gear.OrderBy(g => Array.IndexOf(Slots, g.Slot)))
            Piece(blocks, key, new Knobs(knobs));
        return new SongTone(name, blocks);
    }

    private readonly struct Knobs(Dictionary<string, float> values)
    {
        public bool Has(string name) => values.ContainsKey(name);
        public float this[string name, float fallback] => values.TryGetValue(name, out var v) ? v : fallback;
        /// <summary>A 0–100 knob as 0–1.</summary>
        public float Unit(string name, float fallback) => Math.Clamp(this[name, fallback] / 100, 0, 1);
        public IEnumerable<KeyValuePair<string, float>> All => values;
    }

    private static void Add(List<SongToneBlock> blocks, string source, string type, params (string Id, float Value)[] values) =>
        blocks.Add(new SongToneBlock(type, values.ToDictionary(v => v.Id, v => v.Value), source));

    private static void Piece(List<SongToneBlock> blocks, string key, Knobs k)
    {
        var bass = key.StartsWith("Bass_", StringComparison.OrdinalIgnoreCase);
        var name = key;
        foreach (var prefix in new[] { "Bass_Pedal_", "Bass_", "Pedal_", "Rack_" })
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) { name = name[prefix.Length..]; break; }
        void Block(string type, params (string Id, float Value)[] values) => Add(blocks, key, type, values);
        bool Is(params string[] names) => names.Contains(name, StringComparer.OrdinalIgnoreCase);

        if (name.StartsWith("Amp_", StringComparison.OrdinalIgnoreCase) || name.StartsWith("DI_Amp_", StringComparison.OrdinalIgnoreCase)) { Amp(blocks, key, name, k, bass); return; }
        if (name.StartsWith("Cab_", StringComparison.OrdinalIgnoreCase)) { Cabinet(blocks, key, name, bass); return; }

        // Dynamics
        if (Is("NoiseGate"))
        {
            Block("gate", ("threshold", Math.Clamp(k["Thresh", -60], -80, -40)));
        }
        else if (Is("Compression", "MBComp", "Limiter", "Swole"))
        {
            var amount = k.Unit(Is("MBComp") ? "Compress" : Is("Limiter") ? "Limit" : Is("Swole") ? "Smash" : "Comp", 40);
            Block("compressor", ("threshold", -10 - 30 * amount), ("ratio", Is("Limiter") ? 20 : 4),
                ("attack", Math.Clamp(k["Attack", 10], 0.5f, 100)), ("release", Math.Clamp(k["Release", 120], 20, 1000)), ("makeup", 12 * amount));
        }
        else if (Is("StudioCompressor"))
        {
            var threshold = Math.Clamp(k["Threshold", -20], -60, 0);
            var ratio = k["Ratio", 1] switch { <= 0 => 2f, <= 1 => 4, <= 2 => 8, _ => 20 };
            Block("compressor", ("threshold", threshold), ("ratio", ratio), ("attack", Math.Clamp(k["Attack", 10], 0.5f, 100)),
                ("release", Math.Clamp(k["Release", 100], 20, 1000)), ("makeup", -threshold * (1 - 1 / ratio) * 0.4f));
        }
        // Equalizers: all of them become the graphic EQ, their bands read off at its frequencies.
        else if (Is("EQ5", "EQ8", "BassEQ8"))
        {
            Graphic(blocks, key, [.. k.All.Where(b => float.TryParse(b.Key, System.Globalization.CultureInfo.InvariantCulture, out _)).Select(b => (float.Parse(b.Key, System.Globalization.CultureInfo.InvariantCulture), b.Value))]);
        }
        else if (Is("StudioEQ"))
        {
            Graphic(blocks, key, [(k["BassFreq", 120], k["Bass", 0]), (k["LoMidFreq", 400], k["LoMid", 0]),
                (1000 * k["HiMidFreq", 1.6f], k["HiMid", 0]), (1000 * k["TrebleFreq", 4], k["Treble", 0])]);
        }
        else if (Is("StudioGraphicEQ"))
        {
            Graphic(blocks, key, [(k["BassFreq", 125], k["Bass", 0]), (k["LoMidFreq", 220], k["LoMid", 0]), (1000 * k["MidFreq", 0.6f], k["Mid", 0]),
                (1000 * k["HiMidFreq", 1.8f], k["HiMid", 0]), (1000 * k["TrebleFreq", 3.6f], k["Treble", 0])]);
        }
        // Filters
        else if (Is("LoFiFilter"))
        {
            Block("lofi", ("mix", 100 * k.Unit("Mix", 70)));
        }
        else if (Is("AcousticEmulator"))
        {
            Block("acoustic", ("body", 100 * k.Unit("Body", 50)), ("top", 100 * k.Unit("Tone", 55)), ("mid", -10 + 0.2f * k["Mid", 20]));
        }
        else if (name.EndsWith("Wah", StringComparison.OrdinalIgnoreCase))
        {
            Block("wah", ("mode", k["Auto", 0] >= 0.5f ? 1 : 0), ("position", 100 * k.Unit("Pedal", 50)), ("sensitivity", 100 * k.Unit("Sens", 50)));
        }
        else if (Is("AutoFilter", "BobFilter", "BassAutoFilter"))
        {
            Block("wah", ("mode", 1), ("sensitivity", 100 * k.Unit("Sens", 50)), ("q", 2 + 8 * k.Unit("Res", 40)));
        }
        // Drives
        else if (Is("RangeBooster"))
        {
            Block("boost", ("voice", 1), ("gain", 6 + 20 * k.Unit("Boost", 20)));
        }
        else if (Is("GermaniumDrive", "CustomDrive", "LineDrive", "SuperDrive", "BassOverdrive"))
        {
            Block("overdrive", ("drive", 6 + 30 * k.Unit("Gain", 30)), ("tone", 100 * k.Unit("Tone", 50)));
        }
        else if (Is("Distortion", "VintageDistortion", "MetalDistortion", "ShredZone", "BassDistortion"))
        {
            Block("distortion", ("drive", 12 + 33 * k.Unit("Gain", 40)), ("tone", 100 * k.Unit("Tone", 55)));
        }
        else if (Is("CaptFuzzle", "BuzzOne", "BuzzToo", "FuzzWasHe", "BassFuzz"))
        {
            Block("fuzz", ("drive", 14 + 30 * k.Unit("Gain", 60)), ("tone", 100 * k.Unit("Tone", 45)));
        }
        // Pitch
        else if (Is("OctaveUp"))
        {
            Block("pitch", ("shift", 12), ("mix", 100 * k.Unit("Mix", 30)), ("tone", 2000 * MathF.Pow(8, k.Unit("Tone", 50))));
        }
        else if (Is("Octavius"))
        {
            Block("fuzz", ("drive", 30), ("tone", 100 * k.Unit("Tone", 50)));
            Block("pitch", ("shift", 12), ("mix", 60 * k.Unit("Mix", 50)));
        }
        else if (Is("MultiPitch"))
        {
            Block("pitch", ("shift", Math.Clamp(k["Pitch1", 7], -24, 24)), ("mix", 100 * k.Unit("Mix", 40)));
        }
        else if (Is("BassSubOctave"))
        {
            Block("pitch", ("shift", -12), ("mix", 60 * k.Unit("Mix", 60)));
        }
        // Modulation. Rates are in Hz on the studio units and the choruses, a 0–100 knob elsewhere.
        else if (name.Contains("Chorus", StringComparison.OrdinalIgnoreCase) || Is("Enbiggenator", "BassEnbig"))
        {
            Block("chorus", ("rate", Math.Clamp(Hertz(k["Rate", 0.6f], 0.05f, 5), 0.05f, 5)), ("depth", 0.5f + 6 * k.Unit("Depth", 50)),
                ("mix", Math.Min(60, 100 * k.Unit("Mix", 25))), ("width", 100 * k.Unit("Stereo", 100)));
        }
        else if (name.Contains("Flanger", StringComparison.OrdinalIgnoreCase))
        {
            Block("flanger", ("rate", Math.Clamp(Is("StudioFlanger") ? k["Rate", 0.5f] : 0.05f * MathF.Pow(100, k.Unit("Rate", 25)), 0.02f, 5)),
                ("depth", 100 * k.Unit("Depth", 50)), ("feedback", 95 * k.Unit("Regen", 40)), ("mix", Math.Clamp(120 * k.Unit("Mix", 25), 5, 50)));
        }
        else if (name.Contains("Phase", StringComparison.OrdinalIgnoreCase))
        {
            Block("phaser", ("rate", Math.Clamp(Is("StereoPhaser") ? k["Rate", 1] : 0.05f * MathF.Pow(160, k.Unit("Rate", 40)), 0.02f, 8)), ("depth", 40 + 60 * k.Unit("Depth", 70)));
        }
        else if (Is("BakedRotatoe", "RotaVibe"))
        {
            Block("rotary", ("rate", 0.8f * MathF.Pow(7.5f, k.Unit("Rate", 100))), ("depth", 100 * k.Unit("Depth", 60)),
                ("balance", 100 * k.Unit("Balance", 50)), ("mix", Math.Min(100, 160 * k.Unit("Mix", 40))));
        }
        else if (name.Contains("Vibe", StringComparison.OrdinalIgnoreCase) || Is("OmniMod"))
        {
            Block("vibe", ("rate", 0.5f * MathF.Pow(20, k.Unit(k.Has("Speed") ? "Speed" : "Rate", 40))), ("depth", 100 * k.Unit("Depth", 70)));
        }
        else if (name.Contains("Trem", StringComparison.OrdinalIgnoreCase))
        {
            Block("tremolo", ("rate", 1.5f * MathF.Pow(8, k.Unit("Speed", 50))), ("depth", Math.Min(100, 150 * k.Unit(k.Has("Depth") ? "Depth" : "Mix", 40))),
                ("shape", k["Waveform", 0] switch { >= 2 => 100f, >= 1 => 30, _ => 0 }));
        }
        // Delays: the tape, valve and oil-can echoes are the tape echo, the rest the plain delay.
        else if (Is("TapeEcho", "ValveEcho", "CosmicEcho", "NoFiEcho", "OilCanEcho"))
        {
            Block("tape", ("time", Math.Clamp(k["Time", 350], 40, 1500)), ("feedback", 95 * k.Unit("Feedback", 25)), ("mix", 100 * k.Unit("Mix", 25)),
                ("wobble", Is("NoFiEcho", "OilCanEcho") ? 60 : 30), ("tone", Is("NoFiEcho", "OilCanEcho") ? 2000 : 3200));
        }
        else if (name.Contains("Delay", StringComparison.OrdinalIgnoreCase))
        {
            Block("delay", ("time", Math.Clamp(k[k.Has("TimeL") ? "TimeL" : "Time", 350], 20, 2000)), ("feedback", 95 * k.Unit("Feedback", 25)),
                ("mix", 100 * k.Unit("Mix", 20)), ("tone", Is("AnalogueDelay", "NPNDelay") ? 3000 : 6000),
                ("modulation", Is("ModDelay") ? 100 * k.Unit("Depth", 20) : 10), ("pingpong", Is("StudioDelay") && MathF.Abs(k["TimeL", 0] - k["TimeR", 0]) > 5 ? 1 : 0));
        }
        // Reverbs
        else if (Is("SpringReverb", "TubeSpring"))
        {
            Block("spring", ("decay", 0.8f + 3.5f * k.Unit("Time", 60)), ("mix", Math.Min(100, 120 * k.Unit("Mix", 20))));
        }
        else if (Is("StudioPlate", "PlateVerb", "StudioChamber", "StudioVerb", "DigitalVerb"))
        {
            Block("reverb", ("decay", 0.4f * MathF.Pow(15, k.Unit("Time", 50))), ("size", Is("StudioChamber") ? 45 : Is("StudioVerb") ? 85 : Is("DigitalVerb") ? 70 : 60),
                ("damping", 2000 * MathF.Pow(8, k.Unit("Tone", 35))), ("predelay", 40 * k.Unit("Depth", 25)), ("mix", 100 * k.Unit("Mix", 15)));
        }
        // Not translated (no effect of the kind yet): ring modulator, bit crusher, the bass "filter delay".
    }

    /// <summary>A rate knob that is in Hz when small and a 0–100 knob otherwise.</summary>
    private static float Hertz(float value, float low, float high) => value <= 10 ? value : low * MathF.Pow(high / low, Math.Clamp(value / 100, 0, 1));

    /// <summary>A graphic EQ with the curve through <paramref name="points"/> (Hz, dB): flat beyond the ends, straight in between on a log frequency axis.</summary>
    private static void Graphic(List<SongToneBlock> blocks, string key, (float Hz, float Db)[] points)
    {
        Array.Sort(points, (a, b) => a.Hz.CompareTo(b.Hz));
        if (points.Length == 0 || points.All(p => MathF.Abs(p.Db) < 0.5f)) return;
        var values = new List<(string, float)>();
        foreach (var hz in new[] { 50f, 100, 200, 400, 800, 1600, 3200, 6400 })
        {
            float db;
            if (hz <= points[0].Hz)
            {
                db = points[0].Db;
            }
            else if (hz >= points[^1].Hz)
            {
                db = points[^1].Db;
            }
            else
            {
                var i = Array.FindIndex(points, p => p.Hz >= hz);
                var t = MathF.Log(hz / points[i - 1].Hz) / MathF.Log(points[i].Hz / points[i - 1].Hz);
                db = points[i - 1].Db + t * (points[i].Db - points[i - 1].Db);
            }
            values.Add(($"b{hz:0}", Math.Clamp(db, -15, 15)));
        }
        Add(blocks, key, "graphiceq", [.. values]);
    }

    private static void Amp(List<SongToneBlock> blocks, string key, string name, Knobs k, bool bass)
    {
        var model = name[(name.IndexOf("Amp_", StringComparison.OrdinalIgnoreCase) + 4)..];
        bool Starts(params string[] prefixes) => prefixes.Any(p => model.StartsWith(p, StringComparison.OrdinalIgnoreCase));
        // Preamps into the desk (acoustic and clean DI sounds): no amp, their tone controls as an EQ.
        if (name.StartsWith("DI_", StringComparison.OrdinalIgnoreCase) && !Starts("BassDriver"))
        {
            Add(blocks, key, "eq", ("lowgain", 0.16f * (k["Bass", 50] - 50)), ("midgain", 0.12f * (k["Mid", 50] - 50)), ("highgain", 0.16f * (k["Treble", 50] - 50)));
            return;
        }
        // 0 Clean, 1 Tweed, 2 Chime, 3 Crunch, 4 Lead, 5 High gain, 6 Bass (the amp block's voices).
        var voice = bass || Starts("BassDriver") ? 6
            : Starts("HG") ? 5
            : Starts("MarshallJCM800", "MarshallDSL", "MarshallJVM", "OrangeRockerverb", "GB100") ? 4
            : Starts("Marshall", "Orange", "GB", "AT", "BT") ? 3
            : Starts("EN") ? 2
            : Starts("TW") ? 1
            : 0; // CA (blackface), CS (solid state)
        // Rocksmith's gain knobs do a lot in their first third.
        var gain = MathF.Max(k["Gain", 0], MathF.Max(k["Loudness1", 0], k["Loudness2", 0]));
        float Knob(string id) => k.Has(id) && k[id, 50] is >= 0 and <= 100 && !Starts("CS75B") ? k[id, 50] / 10 : 5;
        Add(blocks, key, "ampsim", ("voice", voice), ("gain", 10 * MathF.Pow(Math.Clamp(gain / 100, 0, 1), 0.6f)),
            ("bass", Knob("Bass")), ("mid", Knob("Mid")), ("treble", Knob("Treble")), ("presence", k.Has("Pres") ? Knob("Pres") : 5));
    }

    private static void Cabinet(List<SongToneBlock> blocks, string key, string name, bool bass)
    {
        var model = name[4..];
        if (model.StartsWith("PA", StringComparison.OrdinalIgnoreCase)) return; // a PA speaker: full range, nothing to do
        // 0 1x12 open, 1 2x12 open, 2 4x12 vintage, 3 4x12 modern, 4 1x15 bass, 5 8x10 bass (the cabinet block's types).
        var digits = new string([.. model.SkipWhile(c => !char.IsDigit(c)).TakeWhile(char.IsDigit)]);
        var kind = bass ? digits.Contains("15", StringComparison.Ordinal) ? 4 : 5
            : model.StartsWith("HG", StringComparison.OrdinalIgnoreCase) || model.Contains("PPC412", StringComparison.OrdinalIgnoreCase) ? 3
            : digits.StartsWith("4", StringComparison.Ordinal) || model.StartsWith("Marshall19", StringComparison.OrdinalIgnoreCase) ? 2
            : digits.StartsWith("2", StringComparison.Ordinal) ? 1
            : 0;
        // The microphone: at the cone's middle bright, at its edge or off axis darker; a ribbon is darker than the rest.
        var mic = name.Contains("_Cone", StringComparison.OrdinalIgnoreCase) ? 65f : name.Contains("OffAxis", StringComparison.OrdinalIgnoreCase) ? 30 : 42;
        if (name.Contains("Ribbon", StringComparison.OrdinalIgnoreCase)) mic -= 15;
        if (name.Contains("Condenser", StringComparison.OrdinalIgnoreCase)) mic += 8;
        Add(blocks, key, "cabsim", ("type", kind), ("mic", mic));
    }
}
