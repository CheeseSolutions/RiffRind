using Fretbuzz.Analysis.Guitar;
using Fretbuzz.Analysis.Detection;
using Fretbuzz.Audio.Engine;

namespace Fretbuzz.AppCore;

/// <summary>
/// The guitar as a controller (ADR 0013): listens to one seat's input and reports which open string was
/// plucked, for the screens to turn into button presses. It taps the engine only while <see cref="Enabled"/>, the
/// player wants it and the audio runs. One thread (the UI's): a pluck is looked at in the frame its audio arrives.
/// </summary>
public sealed class GuitarNavigator : IDisposable
{
    private readonly EngineSession _engine;
    private readonly SettingsStore _settings;
    private readonly float[] _buffer = new float[4096];
    private EngineTap? _tap;
    private OpenStringDetector? _detector;
    private int _input = -1, _rate;
    private int[] _strings = [];
    private double _retryAt;

    private readonly int _seat;

    public GuitarNavigator(EngineSession engine, SettingsStore settings, int seat = 0)
    {
        _seat = seat;
        _engine = engine;
        _settings = settings;
        engine.Stopping += _ => Close(); // the tap goes with the stream
    }

    /// <summary>Set by the app: false while plucks are not buttons (a song plays, text is typed, other tools show).</summary>
    public bool Enabled { get; set; } = true;
    /// <summary>Listening right now.</summary>
    public bool Listening => _tap is not null;
    /// <summary>The open strings being listened for (MIDI notes, lowest first): the seat's gear's tuning.</summary>
    public IReadOnlyList<int> Strings => _strings;
    /// <summary>What the detector made of the last pluck (for tuning it).</summary>
    public OpenStringReading Last => _detector?.Last ?? default;

    /// <summary>Every frame: adds the strings plucked since the last call (0 = lowest) to <paramref name="plucked"/>.</summary>
    public void Update(List<int> plucked)
    {
        var input = _seat;
        ref readonly var status = ref _engine.Status;
        var rate = (int)status.SampleRate;
        if (!Enabled || _seat >= _settings.Roster.Seats.Count || !_settings.Roster.Seats[_seat].Profile.Guitar.Navigation || !_engine.IsRunning || rate <= 0) { Close(); return; }

        var gear = _settings.Roster.Seats[_seat].Gear;
        var tuning = _settings.Machine.TuningOf(gear).Strings;
        if (_tap is null || input != _input || rate != _rate || !tuning.AsSpan().SequenceEqual(_strings))
        {
            Close();
            var now = Environment.TickCount64 / 1000.0;
            if (now < _retryAt) return;
            _tap = _engine.Engine.OpenTap(TapSpec.Of(65536, TapSource.Input(input)));
            if (_tap is null) { _retryAt = now + 1; return; } // every tap is in use: try again in a moment
            _input = input;
            _rate = rate;
            _strings = [.. tuning];
            // The calibrated guitar says how far the instrument sits from the tuning.
            var guitar = gear.Guitar.Calibration;
            _detector = new OpenStringDetector(rate, _strings) { Cents = guitar?.TuningOffsetCents ?? 0 };
        }
        int n;
        while ((n = _tap.Ring.Read(_buffer)) > 0) _detector!.Process(_buffer.AsSpan(0, n), plucked);
    }

    private void Close()
    {
        _tap?.Dispose();
        _tap = null;
    }

    public void Dispose() => Close();
}
