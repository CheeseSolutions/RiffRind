using Fretbuzz.Analysis.Detection;

namespace Fretbuzz.Game;

/// <summary>The settings playing a song depends on for everyone playing (the app's settings implement it). Read every frame: no allocation.</summary>
public interface ISessionSettings
{
    float SongVolumeDb { get; }
    /// <summary>Calibrated output latency on top of what the backend reports, for the current output (ms).</summary>
    double AudioOffsetMs { get; }
    /// <summary>Calibrated display lag for the current output (ms).</summary>
    double VideoOffsetMs { get; }
    /// <summary>Where takes go (a "Takes" folder inside it).</summary>
    string RecordingFolder { get; }
}

/// <summary>The settings of one player of a song. Read every frame: no allocation.</summary>
public interface IPlayerSettings
{
    /// <summary>The engine input the player's instrument is on; −1 when they have none (they watch).</summary>
    int Input { get; }
    /// <summary>Whether to listen to the instrument and judge the notes.</summary>
    bool Detection { get; }
    Strictness Strictness { get; }
    /// <summary>The instrument's calibration, if any.</summary>
    GuitarProfile? Guitar { get; }
}
