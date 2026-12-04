using Fretbuzz.Formats.Wav;
using Fretbuzz.Analysis.Recording;
using Fretbuzz.Audio.Engine;

namespace Fretbuzz.AppCore;

/// <summary>
/// Recording what the player plays (M5b): the DI and/or the processed output into sample-aligned WAV files in
/// <see cref="MachineSettings.RecordingFolder"/>. One take at a time; it keeps running whatever screen shows. The
/// files are written by <see cref="TakeRecorder"/>'s thread from an engine tap. UI thread.
/// </summary>
public sealed class TakeRecording : IDisposable
{
    private readonly EngineSession _engine;
    private readonly SettingsStore _settings;
    private TakeRecorder? _recorder;
    private EngineTap? _tap;

    public TakeRecording(EngineSession engine, SettingsStore settings)
    {
        _engine = engine;
        _settings = settings;
        engine.Stopping += restarting => Stop(audioStopped: restarting); // the tap goes with the engine's stream
    }

    public bool IsRecording => _recorder is not null;
    /// <summary>The running take's length.</summary>
    public double Seconds => _recorder?.Seconds ?? 0;
    /// <summary>Frames the running take lost because the disk was too slow.</summary>
    public long DroppedFrames => _recorder?.DroppedFrames ?? 0;
    /// <summary>Why the running take stopped writing, or null.</summary>
    public string? WriteError => _recorder?.Error;
    /// <summary>The take that ended last.</summary>
    public TakeResult? Last { get; private set; }
    /// <summary>What went wrong starting or ending a take, or null.</summary>
    public Problem? Problem { get; private set; }

    /// <summary>Starts a take; false (with a <see cref="Problem"/>) if it couldn't.</summary>
    public bool Start()
    {
        if (IsRecording) return true;
        ref readonly var status = ref _engine.Status;
        if (!_engine.IsRunning || status.SampleRate <= 0)
        {
            Problem = new Problem(ProblemKind.AudioOff);
            return false;
        }
        var m = _settings.Machine;
        var plan = TakePlan.Create(m.RecordMode, Math.Max(1, Math.Min(_settings.Roster.Seats.Count, EngineAbi.MaxInputs)), status.SampleRate);
        Problem = null;
        Last = null;
        var tap = _engine.Engine.OpenTap(plan.Tap);
        if (tap is null)
        {
            Problem = new Problem(ProblemKind.NoFreeTap);
            return false;
        }
        try
        {
            // "2026-11-16 14-03-22 DI.wav", "... Processed.wav": one take, its tracks side by side.
            var files = WavWriter.InFolder(m.RecordingFolder, $"{DateTime.Now:yyyy-MM-dd HH-mm-ss} ", status.SampleRate);
            _recorder = new TakeRecorder(tap.Ring, plan, files, status.SampleRate);
            _tap = tap;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            tap.Dispose();
            Problem = new Problem(ProblemKind.RecordingNotStarted, e.Message);
            return false;
        }
    }

    /// <summary>
    /// Ends the take (if any): the files are closed and stay usable. <paramref name="audioStopped"/>: it ends because
    /// the audio did (a <see cref="ProblemKind.RecordingStopped"/>), not because the player stopped it.
    /// </summary>
    public void Stop(bool audioStopped = false)
    {
        if (_recorder is null) return;
        Last = _recorder.Stop();
        _recorder = null;
        _tap?.Dispose();
        _tap = null;
        if (Last.Error is not null) Problem = new Problem(ProblemKind.RecordingFailed, Last.Error);
        else if (audioStopped) Problem = new Problem(ProblemKind.RecordingStopped, Seconds: Last.Seconds);
    }

    /// <summary>Every frame: a take ends when the audio does.</summary>
    public void Update()
    {
        if (IsRecording && !_engine.IsRunning) Stop(audioStopped: true);
    }

    public void Dispose() => Stop();
}
