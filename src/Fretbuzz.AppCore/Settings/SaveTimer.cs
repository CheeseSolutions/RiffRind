namespace Fretbuzz.AppCore;

/// <summary>
/// When something that changed is written: once changes have settled for half a second (a slider being dragged is
/// one write), and again some seconds after a write that failed. What keeps files (<see cref="SettingsStore"/>,
/// <see cref="ToneLibrary"/>) asks it every frame.
/// </summary>
internal struct SaveTimer
{
    public const double SettleSeconds = 0.5, RetrySeconds = 10;
    private double _at;

    public SaveTimer() => _at = double.PositiveInfinity;

    private static double Now => Environment.TickCount64 / 1000.0;

    /// <summary>Something changed: it is due once nothing changed for <see cref="SettleSeconds"/>.</summary>
    public void Changed() => _at = Now + SettleSeconds;
    /// <summary>Due at the next look (something made at start that must reach its file).</summary>
    public void AtOnce() => _at = 0;
    /// <summary>The write failed: due again after <see cref="RetrySeconds"/>.</summary>
    public void Retry() => _at = Now + RetrySeconds;
    /// <summary>Everything is written.</summary>
    public void Done() => _at = double.PositiveInfinity;
    public readonly bool Due => Now >= _at;
}
