using RiffRind.Analysis;
using RiffRind.Audio.Engine;
using RiffRind.Music;

namespace RiffRind.AppCore;

/// <summary>
/// Listens to one seat's input for the note being played (a lesson's question answered on the guitar), with the
/// tuner's analysis on its own tap. Unlike <see cref="TunerSession"/> it never mutes the output. A note counts once it
/// has held its pitch for <see cref="StableSeconds"/>. UI thread (the analysis runs on its own thread).
/// </summary>
public sealed class NoteListener(EngineSession engine, SettingsStore settings, int seat) : IDisposable
{
    public const double StableSeconds = 0.12, SilentSeconds = 0.08;

    private readonly TunerAnalyzer _analyzer = new();
    private volatile int _rate = 48000;
    private EngineTap? _tap;
    private int _last = -1;
    private double _held, _quiet;

    /// <summary>The note (MIDI) held long enough to count, or null.</summary>
    public int? Note { get; private set; }
    /// <summary>The pitch sounding now as a fractional MIDI note (a bend's cents), or null when nothing is pitched.</summary>
    public double? Midi { get; private set; }
    /// <summary>Nothing has sounded for a moment.</summary>
    public bool Silent => _quiet >= SilentSeconds;
    /// <summary>The seat can be heard (audio on, a gear on it).</summary>
    public bool Listening => _tap is not null;

    /// <summary>Every frame; <paramref name="dt"/>: seconds since the last call.</summary>
    public void Update(double dt)
    {
        var rate = engine.Status.SampleRate;
        if (rate > 0) _rate = rate;
        var can = engine.IsRunning && seat < settings.Roster.Seats.Count;
        if (!can) { Close(); return; }
        if (_tap is null)
        {
            _tap = engine.Engine.OpenTap(TapSpec.Listening(seat));
            if (_tap is null) return;
            _analyzer.Start(_tap.Ring, () => _rate);
            engine.Stopping += OnStopping;
        }
        var reading = _analyzer.Latest;
        if (!reading.HasPitch || reading.Held)
        {
            Midi = null;
            _quiet += dt;
            _last = -1;
            _held = 0;
            Note = null;
            return;
        }
        _quiet = 0;
        Midi = Notes.Midi(reading.Frequency, settings.Machine.ReferenceA);
        var midi = (int)Math.Round(Midi.Value);
        if (midi == _last)
        {
            _held += dt;
        }
        else
        {
            _last = midi;
            _held = 0;
        }
        Note = _held >= StableSeconds ? midi : null;
    }

    private void OnStopping(bool restarting) => Close();

    private void Close()
    {
        if (_tap is null) return;
        engine.Stopping -= OnStopping;
        _analyzer.Stop();
        _tap.Dispose();
        _tap = null;
        Note = null;
        Midi = null;
        _last = -1;
    }

    public void Dispose()
    {
        Close();
        _analyzer.Dispose();
    }
}
