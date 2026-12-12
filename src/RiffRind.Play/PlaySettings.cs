namespace RiffRind.Play;

/// <summary>The settings playing a song depends on for everyone playing (the app's settings implement it). Read every frame: no allocation.</summary>
public interface ISessionSettings
{
    float SongVolumeDb { get; }
    /// <summary>Calibrated output latency on top of what the backend reports, for the current output (ms).</summary>
    double AudioOffsetMs { get; }
    /// <summary>Calibrated display lag for the current output (ms).</summary>
    double VideoOffsetMs { get; }
}

/// <summary>The settings of one player of a song. Read every frame: no allocation.</summary>
public interface IPlayerSettings
{
    /// <summary>Whether to judge the notes the player plays.</summary>
    bool Detection { get; }
}
