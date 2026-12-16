using System.Text.Json;
using System.Text.Json.Serialization;
using RiffRind.Analysis.Recording;
using RiffRind.Audio.Engine;
using RiffRind.Music;
using RiffRind.Music.Guitar;

namespace RiffRind.AppCore;

/// <summary>How A/V offsets were found: not at all yet, by strumming the guitar, by pressing a key in time, or set by hand.</summary>
public enum OffsetSource { NotMeasured, Guitar, KeyPress, ByHand }

/// <summary>
/// Measured A/V offsets for one output. <see cref="AudioMs"/>: how much later the song is heard than the backend
/// reports (added to its output latency). <see cref="VideoMs"/>: how much later a frame is seen than drawn (views
/// draw that far ahead). Settable properties: the source generator would zero missing init-only ones.
/// </summary>
public sealed record AvOffsets
{
    public float AudioMs { get; set; }
    public float VideoMs { get; set; }
    public OffsetSource MeasuredBy { get; set; }
}

/// <summary>
/// What belongs to this computer rather than to a player: audio devices, buffer size, output level, latency offsets,
/// folders. Persisted as JSON (<see cref="AppPaths.MachineFile"/>). Treated as immutable (changed with <c>with</c>
/// through <see cref="SettingsStore"/>); the setters are public only because the JSON source generator would otherwise
/// assign defaults to init-only members missing from an older file.
/// </summary>
public sealed record MachineSettings
{
    /// <summary>
    /// 5: a gear is what it is, its connection and its setup (work/milestones/cleanup-4.md). Nothing is migrated before the
    /// first stable release: an older file keeps what still has its shape (devices, folders, offsets) and loses its
    /// gears, which are set up again (a Real Tone Cable's by itself).
    /// </summary>
    public int Version { get; set; } = 5;
    /// <summary>The suite updater's state: checks on or off, a skipped version, nightly builds, What's new
    /// (CheeseHub updater.md). Changed in place by the updater, saved through <see cref="SettingsStore.UpdatesChanged"/>.</summary>
    public CheeseSolutions.Updater.UpdateSettings Updates { get; set; } = new();
    public BackendKind Backend { get; set; } = BackendKind.PipeWire;
    /// <summary>Every instrument set up on this computer, plugged in or not (see <see cref="Gear"/>).</summary>
    public IReadOnlyList<Gear> Gears { get; set; } = [];
    public string OutputDevice { get; set; } = "";
    /// <summary>64 frames by default: ≈ 7 ms guitar → wired output on the reference machine (S6).</summary>
    public int Frames { get; set; } = 64;
    public float OutputVolumeDb { get; set; } = -12f;
    public bool Mute { get; set; }
    /// <summary>WASAPI: use shared mode (higher latency) when a device refuses exclusive mode.</summary>
    public bool AllowSharedMode { get; set; }
    /// <summary>Start the engine on launch when devices are configured.</summary>
    public bool AutoStart { get; set; } = true;

    /// <summary>
    /// The profiles' ids in the order the user gave them (<see cref="SettingsStore.MoveProfile"/>); a profile that
    /// isn't named here comes after those that are, by its number.
    /// </summary>
    public List<string> ProfileOrder { get; set; } = [];

    /// <summary>The tone (<see cref="ToneLibrary"/>) a gear plays outside songs unless it names its own.</summary>
    public string DefaultTone { get; set; } = "Clean";
    /// <summary>
    /// What was chosen for parts of songs, by <see cref="PartKey"/>: the tones that play for the tones the chart
    /// names (ADR 0014) and whether it is played with the fingers. A part nothing was chosen for has no entry.
    /// </summary>
    public Dictionary<string, SongPartSettings> SongParts { get; set; } = new();
    /// <summary>Names the user gave amp models and IRs, by file path (see <see cref="ResourceNames"/>).</summary>
    public Dictionary<string, string> ResourceNames { get; set; } = new();
    /// <summary>Song backing audio level relative to the guitars (mixed in the engine before the master volume).</summary>
    public float SongVolumeDb { get; set; } = -6f;
    /// <summary>The library key of the song played last.</summary>
    public string LastSong { get; set; } = "";

    // Tuner
    public float ReferenceA { get; set; } = 440f;
    public bool TunerMutesOutput { get; set; } = true;
    /// <summary>Show the tuner before a song when a gear last passed another tuning than its part needs.</summary>
    public bool TunerBeforeSongs { get; set; } = true;
    public IReadOnlyList<CustomTuningData> CustomTunings { get; set; } = [];
    /// <summary>The built-in tunings plus the user's own.</summary>
    [JsonIgnore]
    public IReadOnlyList<Tuning> Tunings
    {
        get
        {
            // Settings change through `with` (which copies this cache), so it is checked against its source.
            if (_tunings is null || !ReferenceEquals(_tuningsOf, CustomTunings))
            {
                _tuningsOf = CustomTunings;
                _tunings = [.. TuningPresets.All, .. CustomTunings.Select(c => c.ToTuning()).OfType<Tuning>()];
            }
            return _tunings;
        }
    }
    private IReadOnlyList<Tuning>? _tunings;
    private IReadOnlyList<CustomTuningData>? _tuningsOf;
    /// <summary>The tuning a gear is in (standard for its instrument if the tuning is gone).</summary>
    public Tuning TuningOf(Gear gear)
    {
        foreach (var t in Tunings) if (t.Id == gear.Guitar.TuningId) return t;
        return Gear.StandardTuning(gear.Instrument);
    }
    /// <summary>Whether <paramref name="gear"/> can play a part for <paramref name="instrument"/> in <paramref name="strings"/> as it is tuned now.</summary>
    public bool PlaysAsTuned(Gear gear, Instrument instrument, ReadOnlySpan<int> strings) =>
        gear.Instrument == instrument && strings.SequenceEqual(TuningOf(gear).Strings);

    /// <summary>Whether a custom tuning other than <paramref name="original"/> (the one being changed) is already called <paramref name="name"/>.</summary>
    public bool TuningNameTaken(string name, string? original = null) => name != original && CustomTunings.Any(c => c.Name == name);

    /// <summary>
    /// Keeps a custom tuning, in place of <paramref name="original"/> when that one was changed, and puts gear
    /// <paramref name="forGear"/> (the one it was made for) in it.
    /// </summary>
    public MachineSettings WithCustomTuning(CustomTuningData tuning, string? original = null, string? forGear = null)
    {
        var next = this with { CustomTunings = [.. CustomTunings.Where(c => c.Name != tuning.Name && c.Name != original), tuning] };
        return forGear is not null && next.FindGear(forGear) is { } gear && tuning.ToTuning() is { } made ? next.WithGear(gear.WithTuning(made) with { Instrument = tuning.Instrument }) : next;
    }

    /// <summary>Without the custom tuning <paramref name="name"/>; gears in it are back in their standard tuning (<see cref="TuningOf"/>).</summary>
    public MachineSettings WithoutCustomTuning(string name) => this with { CustomTunings = [.. CustomTunings.Where(c => c.Name != name)] };

    /// <summary>Calibrate latency by strumming the guitar (exact timing) rather than pressing Space.</summary>
    public bool CalibrateWithGuitar { get; set; } = true;

    /// <summary>The UI scale of the app's screens: 1 is the designed size.</summary>
    public float UiScale { get; set; } = 1f;
    /// <summary>The theme's file name in <see cref="AppPaths.ThemesDirectory"/>, without ".json"; empty is the built-in look.</summary>
    public string Theme { get; set; } = "";
    /// <summary>The colours the built-in look (and a theme file read over it) starts from.</summary>
    public ColorScheme ColorScheme { get; set; } = ColorScheme.System;
    public bool Fullscreen { get; set; }
    /// <summary>A song that plays is paused when another window comes to the front.</summary>
    public bool PauseOnFocusLoss { get; set; } = true;
    /// <summary>The window's size when it was closed last, in the desktop's units, and whether it was maximized (the
    /// size is then the one it goes back to); 0: never closed yet, the size it is designed at.</summary>
    public int WindowWidth { get; set; }
    public int WindowHeight { get; set; }
    public bool WindowMaximized { get; set; }
    /// <summary>Tools for developing the app are offered (Settings, Details): the detection take, a C# plugin's timing and thread.</summary>
    public bool DeveloperTools { get; set; }
    /// <summary>The first-run setup was shown (it also shows itself only while no devices are chosen).</summary>
    public bool SetupDone { get; set; }

    public RecordMode RecordMode { get; set; } = RecordMode.Both;
    /// <summary>Where takes go; empty means <see cref="AppPaths.MusicFolder"/>.</summary>
    public string RecordFolder { get; set; } = "";
    [JsonIgnore] public string RecordingFolder => string.IsNullOrWhiteSpace(RecordFolder) ? AppPaths.MusicFolder : RecordFolder;

    /// <summary>Extra song folders besides <see cref="AppPaths.DefaultSongsFolder"/> and what the app finds itself.</summary>
    public IReadOnlyList<string> SongFolders { get; set; } = [];

    /// <summary>A/V latency offsets measured per output (<see cref="OutputKey"/>): a wireless speaker and a wired one differ.</summary>
    public Dictionary<string, AvOffsets> AvOffsets { get; set; } = new();

    [JsonIgnore] public string OutputKey => $"{Backend}/{OutputDevice}";

    /// <summary>The offsets of the current output (none measured: zeros). Read every frame, so it doesn't allocate once looked up.</summary>
    [JsonIgnore]
    public AvOffsets CurrentAv
    {
        get
        {
            // Settings change through `with` (which copies this cache), so the lookup's inputs are checked by reference.
            if (_av is { } c && c.Backend == Backend && ReferenceEquals(c.Output, OutputDevice) && ReferenceEquals(c.Map, AvOffsets)) return c.Av;
            var av = AvOffsets.TryGetValue(OutputKey, out var found) ? found : NoAv;
            _av = (Backend, OutputDevice, AvOffsets, av);
            return av;
        }
    }

    private (BackendKind Backend, string Output, Dictionary<string, AvOffsets> Map, AvOffsets Av)? _av;
    private static readonly AvOffsets NoAv = new();

    public MachineSettings WithAv(AvOffsets av) => this with { AvOffsets = new Dictionary<string, AvOffsets>(AvOffsets) { [OutputKey] = av } };

    /// <summary>Replaces the gear with <paramref name="gear"/>'s id, or adds it.</summary>
    public MachineSettings WithGear(Gear gear) =>
        this with { Gears = Gears.Any(g => g.Id == gear.Id) ? [.. Gears.Select(g => g.Id == gear.Id ? gear : g)] : [.. Gears, gear] };

    public Gear? FindGear(string id)
    {
        foreach (var g in Gears) if (g.Id == id) return g;
        return null;
    }

    /// <summary>An output is chosen: enough to start the engine (it runs without inputs too).</summary>
    [JsonIgnore] public bool IsConfigured => OutputDevice.Length > 0;

    /// <summary>The engine's configuration with the seats' gears as inputs, in seat order.</summary>
    public EngineConfig ToEngineConfig(IReadOnlyList<Seat> seats)
    {
        var config = new EngineConfig
        {
            Backend = Backend,
            Frames = Frames,
            InputCount = Math.Min(seats.Count, EngineAbi.MaxInputs),
            Flags = AllowSharedMode ? EngineFlags.AllowSharedMode : EngineFlags.None,
            OutputDevice = OutputDevice,
        };
        for (var k = 0; k < config.InputCount; k++)
        {
            // (An instrument that reports its notes has no audio input: its sound is made in the engine.)
            if (seats[k].Gear.ReportsNotes) { config.Inputs[seats[k].Index].Source = InputSource.Generated; continue; }
            config.Inputs[seats[k].Index].Device = seats[k].Gear.Audio.Device;
            config.Inputs[seats[k].Index].Channel = seats[k].Gear.Audio.Channel;
        }
        return config;
    }

    // Records compare lists by reference; settings compare by content (the serialized form).
    public bool Equals(MachineSettings? other) => other is not null && ToJson() == other.ToJson();
    public override int GetHashCode() => ToJson().GetHashCode(StringComparison.Ordinal);
    /// <summary>What was chosen for the part with <paramref name="partKey"/> (<see cref="PartKey"/>); the defaults when nothing was.</summary>
    public SongPartSettings SongPart(string partKey) => SongParts.TryGetValue(partKey, out var part) ? part : SongPartSettings.Default;

    /// <summary>These settings with <paramref name="part"/> for that part (an entry that says nothing is dropped).</summary>
    public MachineSettings WithSongPart(string partKey, SongPartSettings part)
    {
        var all = new Dictionary<string, SongPartSettings>(SongParts);
        if (part.SaysNothing) all.Remove(partKey); else all[partKey] = part;
        return this with { SongParts = all };
    }

    /// <summary>Whether that part is played with the fingers, not a pick. Every other part is played with a pick: nothing is guessed.</summary>
    public bool PlaysFingerstyle(string partKey) => SongPart(partKey).Fingerstyle;

    /// <summary>These settings with that part played with the fingers (or, by default, a pick).</summary>
    public MachineSettings WithFingerstyle(string partKey, bool fingers) =>
        PlaysFingerstyle(partKey) == fingers ? this : WithSongPart(partKey, SongPart(partKey) with { Fingerstyle = fingers });

    internal string ToJson() => JsonSerializer.Serialize(this, AppCoreJson.Default.MachineSettings);

    /// <summary>
    /// Repairs what a hand-edited file set to null or out of range, so the rest of the app can rely on sane values.
    /// </summary>
    internal MachineSettings Normalized()
    {
        var defaults = new MachineSettings();
        return this with
        {
            Version = defaults.Version,
            Gears = Version < defaults.Version ? [] : Gear.Normalized(Gears),
            DefaultTone = string.IsNullOrWhiteSpace(DefaultTone) ? defaults.DefaultTone : DefaultTone,
            SongParts = SongParts?.Where(e => e.Value is not null).ToDictionary(e => e.Key, e => e.Value.Normalized()) ?? new(),
            LastSong = LastSong ?? "",
            ProfileOrder = ProfileOrder ?? [],
            ResourceNames = ResourceNames?.Where(e => e.Value is not null).ToDictionary(e => e.Key, e => e.Value) ?? new(),
            ReferenceA = ReferenceA is >= 400 and <= 480 ? ReferenceA : defaults.ReferenceA,
            CustomTunings = CustomTunings?.Where(c => c is not null && !string.IsNullOrWhiteSpace(c.Name)).ToList() ?? [],
            OutputDevice = OutputDevice ?? "",
            Theme = Theme ?? "",
            RecordMode = Enum.IsDefined(RecordMode) ? RecordMode : RecordMode.Both,
            ColorScheme = Enum.IsDefined(ColorScheme) ? ColorScheme : ColorScheme.System,
            RecordFolder = RecordFolder ?? "",
            SongFolders = SongFolders?.Where(f => !string.IsNullOrWhiteSpace(f)).Distinct().ToList() ?? [],
            AvOffsets = AvOffsets ?? new(),
            Updates = Updates ?? new(),
            Frames = Frames is >= 16 and <= 8192 ? Frames : defaults.Frames,
            UiScale = UiScale is >= 0.5f and <= 3f ? UiScale : defaults.UiScale,
        };
    }
}
