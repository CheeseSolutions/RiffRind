namespace RiffRind.AppCore;

/// <summary>What went wrong, for a screen to put into words (the app's string table: <c>problem.</c> + the kind).</summary>
public enum ProblemKind
{
    /// <summary>A settings file couldn't be read and was ignored (<see cref="Problem.File"/>).</summary>
    SettingsUnreadable,
    SettingsNotSaved,
    ProgressUnreadable,
    ProgressNotSaved,
    /// <summary>A tone file couldn't be read and was skipped (<see cref="Problem.File"/>).</summary>
    ToneSkipped,
    ToneNotSaved,
    ToneNotDeleted,
    /// <summary>A chain couldn't be built as it is: plugins missing or failing (the detail lists them).</summary>
    ChainIncomplete,
    /// <summary>A plugin's own window couldn't open, or a plugin couldn't start again.</summary>
    PluginFailed,
    AudioOff,
    /// <summary>The engine has no tap left to record from.</summary>
    NoFreeTap,
    RecordingNotStarted,
    /// <summary>A take stopped writing (the files hold what was written before).</summary>
    RecordingFailed,
    /// <summary>The take ended because the audio stopped (<see cref="Problem.Seconds"/> were saved).</summary>
    RecordingStopped,
    /// <summary>The music file attached to a chart is gone (<see cref="Problem.File"/>).</summary>
    MusicNotFound,
    MusicUnreadable,
    /// <summary>The engine has no song stream left for the music.</summary>
    NoRoomForMusic,
    MusicSyncFailed,
}

/// <summary>
/// A problem a service ran into, without words: its kind, the technical detail (an exception's message, in the
/// system's language, shown as it is), the file it concerns and a length where one matters.
/// </summary>
public sealed record Problem(ProblemKind Kind, string Detail = "", string File = "", double Seconds = 0)
{
    /// <summary>The string-table key of the kind's words.</summary>
    public string Key => KindKeys[(int)Kind];

    private static readonly string[] KindKeys = [.. Enum.GetNames<ProblemKind>().Select(n => "problem." + n.ToLowerInvariant())];
}
