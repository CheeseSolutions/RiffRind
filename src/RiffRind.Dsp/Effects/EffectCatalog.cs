
namespace RiffRind.Dsp.Effects;

/// <summary>The built-in effect types: what each is (<see cref="EffectInfo"/>) and how to make one.</summary>
public static class EffectCatalog
{
    // One line per effect, in the order the UI offers them.
    private static readonly (EffectInfo Info, Func<Effect> Create)[] Types =
    [
        (Gate.Type, () => new Gate()),
        (Compressor.Type, () => new Compressor()),
        (Wah.Type, () => new Wah()),
        (Boost.Type, () => new Boost()),
        (Drive.OverdriveType, () => new Drive(DriveKind.Overdrive)),
        (Drive.DistortionType, () => new Drive(DriveKind.Distortion)),
        (Drive.FuzzType, () => new Drive(DriveKind.Fuzz)),
        (PitchShifter.Type, () => new PitchShifter()),
        (AmpSim.Type, () => new AmpSim()),
        (Amp.Type, () => new Amp()),
        (CabSim.Type, () => new CabSim()),
        (Cab.Type, () => new Cab()),
        (Equalizer.Type, () => new Equalizer()),
        (GraphicEq.Type, () => new GraphicEq()),
        (AcousticSim.Type, () => new AcousticSim()),
        (LoFi.Type, () => new LoFi()),
        (Chorus.Type, () => new Chorus()),
        (Flanger.Type, () => new Flanger()),
        (Phaser.Type, () => new Phaser()),
        (Vibe.Type, () => new Vibe()),
        (Tremolo.Type, () => new Tremolo()),
        (Rotary.Type, () => new Rotary()),
        (Delay.Type, () => new Delay()),
        (TapeEcho.Type, () => new TapeEcho()),
        (SpringReverb.Type, () => new SpringReverb()),
        (Reverb.Type, () => new Reverb()),
        (Volume.Type, () => new Volume()),
    ];

    public static readonly IReadOnlyList<EffectInfo> All = [.. Types.Select(t => t.Info)];

    /// <summary>The effect with this type id (<see cref="EffectInfo.Type"/>, as presets store it), or null.</summary>
    public static EffectInfo? Find(string type)
    {
        foreach (var (info, _) in Types)
            if (info.Type == type) return info;
        return null;
    }

    /// <summary>A new instance of the effect with this type id, or null if there is none. Control thread.</summary>
    public static Effect? Create(string type)
    {
        foreach (var (info, create) in Types)
            if (info.Type == type) return create();
        return null;
    }
}
