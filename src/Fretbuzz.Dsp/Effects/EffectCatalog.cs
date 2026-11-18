
namespace Fretbuzz.Dsp.Effects;

/// <summary>The built-in effect types.</summary>
public static class EffectCatalog
{
    public static readonly IReadOnlyList<EffectInfo> All =
    [
        Gate.Type, Compressor.Type, Wah.Type, Drive.OverdriveType, Drive.DistortionType, Drive.FuzzType,
        Amp.Type, Cab.Type, Equalizer.Type, Chorus.Type, Flanger.Type, Phaser.Type, Delay.Type, Reverb.Type, Volume.Type,
    ];

    public static EffectInfo? Find(string type) => All.FirstOrDefault(i => i.Type == type);

    public static Effect? Create(string type) => type switch
    {
        "gate" => new Gate(),
        "compressor" => new Compressor(),
        "wah" => new Wah(),
        "overdrive" => new Drive(DriveKind.Overdrive),
        "distortion" => new Drive(DriveKind.Distortion),
        "fuzz" => new Drive(DriveKind.Fuzz),
        "amp" => new Amp(),
        "cab" => new Cab(),
        "eq" => new Equalizer(),
        "chorus" => new Chorus(),
        "flanger" => new Flanger(),
        "phaser" => new Phaser(),
        "delay" => new Delay(),
        "reverb" => new Reverb(),
        "volume" => new Volume(),
        _ => null,
    };
}
