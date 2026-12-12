using RiffRind.Analysis;
using RiffRind.Audio.Engine;
using RiffRind.Music;

namespace RiffRind.AppCore;

/// <summary>
/// Listens to one seat's input for the chord being strummed (the tuner shows it). It has its own tap and looks at
/// the last 170 ms a few times a second on the UI thread (an 8192-point transform: well under a millisecond). A
/// chord is shown once two looks in a row agree, and stays for a moment after the strings fall silent.
/// </summary>
public sealed class ChordListener(EngineSession engine, SettingsStore settings, int seat) : IDisposable
{
    private const double LookEvery = 0.12, KeepSeconds = 1.5;
    private readonly ChordGuesser _guesser = new();
    private readonly float[] _recent = new float[ChordGuesser.Size], _chunk = new float[4096];
    private EngineTap? _tap;
    private int _rate;
    private double _nextLook, _heardAt;
    private string _candidate = "";
    private bool _subscribed;

    /// <summary>The chord heard, or "" when none.</summary>
    public string Chord { get; private set; } = "";
    /// <summary>The chord heard, for what needs more than its name (fingerings), or null.</summary>
    public ChordSymbol? Heard { get; private set; }
    /// <summary>Spell with flats (a tuning that is named that way).</summary>
    public bool Flats { get; set; }

    /// <summary>Every frame while the chord is wanted.</summary>
    public void Update()
    {
        if (!_subscribed)
        {
            _subscribed = true;
            engine.Stopping += OnStopping; // the tap goes with the stream
        }
        var rate = engine.Status.SampleRate;
        if (!engine.IsRunning || rate <= 0 || seat >= settings.Roster.Seats.Count) { Close(); return; }
        if (_tap is null || rate != _rate)
        {
            Close();
            _tap = engine.Engine.OpenTap(TapSpec.Listening(seat));
            _rate = rate;
            if (_tap is null) return;
        }
        int n;
        while ((n = _tap.Ring.Read(_chunk)) > 0)
        {
            // The newest samples at the end.
            _recent.AsSpan(n).CopyTo(_recent);
            _chunk.AsSpan(0, n).CopyTo(_recent.AsSpan(_recent.Length - n));
        }
        var now = Environment.TickCount64 / 1000.0;
        if (now < _nextLook) return;
        _nextLook = now + LookEvery;
        var found = _guesser.Guess(_recent, rate, settings.Machine.ReferenceA, Flats);
        var guess = found?.Name ?? "";
        if (found is { } heard && guess == _candidate)
        {
            Chord = guess;
            Heard = heard.Chord;
            _heardAt = now;
        }
        else if (now - _heardAt > KeepSeconds)
        {
            (Chord, Heard) = ("", null);
        }

        _candidate = guess;
    }

    private void OnStopping(bool restarting) => Close();

    private void Close()
    {
        _tap?.Dispose();
        _tap = null;
        Chord = "";
        Heard = null;
        _candidate = "";
    }

    public void Dispose()
    {
        if (_subscribed) engine.Stopping -= OnStopping;
        Close();
    }
}
