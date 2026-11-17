using Fretbuzz.Analysis.Detection;

namespace Fretbuzz.Game;

/// <summary>The user's settings that playing a song depends on (the app's settings implement it). Read every frame: no allocation.</summary>
public interface IPlaySettings
{
    float SongVolumeDb { get; }
    /// <summary>Calibrated output latency on top of what the backend reports, for the current output (ms).</summary>
    double AudioOffsetMs { get; }
    /// <summary>Calibrated display lag for the current output (ms).</summary>
    double VideoOffsetMs { get; }
    /// <summary>Whether to listen to the guitar and judge the notes.</summary>
    bool Detection { get; }
    /// <summary>The engine input detection listens to; −1 when there is none.</summary>
    int DetectionInput { get; }
    Strictness Strictness { get; }
    /// <summary>The calibrated guitar, if any (it applies to <see cref="GuitarProfile.Input"/> only).</summary>
    GuitarProfile? Guitar { get; }
    /// <summary>Where takes go (a "Takes" folder inside it).</summary>
    string RecordingFolder { get; }
}
