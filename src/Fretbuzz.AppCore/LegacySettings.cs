using Fretbuzz.Analysis.Detection;
using Fretbuzz.Analysis.Recording;
using Fretbuzz.Engine;
using Fretbuzz.Game;

namespace Fretbuzz.AppCore;

/// <summary>
/// The single settings.json of versions 1 (one input) and 2 (several inputs, each with its chain), read once to
/// make <see cref="MachineSettings"/> and the <see cref="PlayerProfile"/>s. Never written.
/// </summary>
internal sealed record LegacySettings
{
    public sealed record Input(string? Device = "", int Channel = 0, float GainDb = 0, ChainSpec? Chain = null);

    public int Version { get; set; } = 2;
    public BackendKind Backend { get; set; } = BackendKind.PipeWire;
    public List<Input?>? Inputs { get; set; }
    public string? OutputDevice { get; set; }
    public int Frames { get; set; } = 64;
    public float OutputVolumeDb { get; set; } = -12f;
    public bool Mute { get; set; }
    public bool AllowSharedMode { get; set; }
    public bool AutoStart { get; set; } = true;
    public string? TuningId { get; set; }
    public float ReferenceA { get; set; } = 440f;
    public bool Chromatic { get; set; }
    public bool TunerMutesOutput { get; set; } = true;
    public List<CustomTuningData>? CustomTunings { get; set; }
    public int TunerInput { get; set; }
    public RecordMode RecordMode { get; set; } = RecordMode.Both;
    public string? RecordFolder { get; set; }
    public List<string>? SongFolders { get; set; }
    public float SongVolumeDb { get; set; } = -6f;
    public string? PlaySong { get; set; }
    public string? PlayTrack { get; set; }
    public ViewSettings? View { get; set; }
    public bool Detection { get; set; } = true;
    public Strictness Strictness { get; set; } = Strictness.Lenient;
    public List<GuitarProfile>? Guitars { get; set; }
    public string? ActiveGuitar { get; set; }
    public Dictionary<string, AvOffsets>? AvOffsets { get; set; }
    public bool CalibrateWithGuitar { get; set; } = true;
    // Version 1: a single input.
    public string? InputDevice { get; set; }
    public int InputChannel { get; set; }
    public float InputGainDb { get; set; }

    /// <summary>
    /// The same settings in the current form. The old file had one tuner, view and detection setup for everyone: the
    /// player who had the tuner (<see cref="TunerInput"/>) keeps them; every player keeps their input's chain.
    /// </summary>
    public (MachineSettings Machine, List<PlayerProfile> Players) Convert()
    {
        var inputs = Inputs?.OfType<Input>().Take(EngineAbi.MaxInputs).ToList() ?? [];
        if (Version < 2 && InputDevice is not null) inputs = [new Input(InputDevice, InputChannel, InputGainDb)];
        if (inputs.Count == 0) inputs = [new Input()];
        var machine = new MachineSettings
        {
            Backend = Backend, Inputs = [.. inputs.Select(i => new InputDevice(i.Device ?? "", i.Channel, i.GainDb))],
            OutputDevice = OutputDevice!, Frames = Frames, OutputVolumeDb = OutputVolumeDb, Mute = Mute,
            AllowSharedMode = AllowSharedMode, AutoStart = AutoStart, ActivePlayer = TunerInput, RecordMode = RecordMode,
            RecordFolder = RecordFolder!, SongFolders = SongFolders!, AvOffsets = AvOffsets!,
        }.Normalized();
        var players = new List<PlayerProfile>();
        for (var k = 0; k < inputs.Count; k++)
        {
            var player = new PlayerProfile { Tone = inputs[k].Chain! };
            if (k == machine.ActivePlayer)
                player = player with
                {
                    TuningId = TuningId!, ReferenceA = ReferenceA, Chromatic = Chromatic, TunerMutesOutput = TunerMutesOutput,
                    CustomTunings = CustomTunings!, SongVolumeDb = SongVolumeDb, PlaySong = PlaySong!, PlayTrack = PlayTrack!,
                    View = View!, Detection = Detection, Strictness = Strictness, Guitars = Guitars!, ActiveGuitar = ActiveGuitar!,
                    CalibrateWithGuitar = CalibrateWithGuitar,
                };
            players.Add(player.Normalized(k));
        }
        return (machine, players);
    }
}
