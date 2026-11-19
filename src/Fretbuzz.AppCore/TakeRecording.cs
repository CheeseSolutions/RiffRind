using Fretbuzz.Analysis.Recording;
using Fretbuzz.Engine;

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
        engine.Stopping += Stop; // the tap goes with the engine's stream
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
    public string? Message { get; set; }

    public static string Time(double seconds) => $"{(int)seconds / 60}:{seconds % 60:00.0}";

    /// <summary>Starts a take; false (with a <see cref="Message"/>) if it couldn't.</summary>
    public bool Start()
    {
        if (IsRecording) return true;
        ref readonly var status = ref _engine.Status;
        if (!_engine.IsRunning || status.SampleRate <= 0)
        {
            Message = "The audio is off.";
            return false;
        }
        var m = _settings.Machine;
        var plan = TakePlan.Create(m.RecordingFolder, m.RecordMode, Math.Max(1, Math.Min(_settings.Seats.Count, EngineAbi.MaxInputs)), status.SampleRate, DateTime.Now);
        Message = null;
        Last = null;
        var tap = _engine.Engine.OpenTap(plan.Tap);
        if (tap is null)
        {
            Message = "Could not start recording: too many taps are in use.";
            return false;
        }
        try
        {
            _recorder = new TakeRecorder(tap.Ring, plan.TapChannels, plan.Files, status.SampleRate);
            _tap = tap;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            tap.Dispose();
            Message = $"Could not start recording: {e.Message}";
            return false;
        }
    }

    /// <summary>Ends the take (if any): the files are closed and stay usable. <paramref name="reason"/> goes into the <see cref="Message"/>.</summary>
    public void Stop(string? reason = null)
    {
        if (_recorder is null) return;
        Last = _recorder.Stop();
        _recorder = null;
        _tap?.Dispose();
        _tap = null;
        if (Last.Error is not null) Message = $"Recording failed: {Last.Error}. The files hold what was written before.";
        else if (reason is not null) Message = $"Recording stopped: {reason}. Saved {Time(Last.Seconds)}.";
    }

    /// <summary>Every frame: a take ends when the audio does.</summary>
    public void Update()
    {
        if (IsRecording && !_engine.IsRunning) Stop("the audio stopped");
    }

    public void Dispose() => Stop();
}
