using Fretbuzz.Music.Guitar;
using Fretbuzz.Analysis;
using Fretbuzz.Audio.Engine;
using Fretbuzz.Music;

namespace Fretbuzz.AppCore;

/// <summary>
/// The tuner of one seat without a screen: listens to its gear's input (raw, before gain) while <see cref="Active"/>, and says
/// which string or note is being tuned and how far off it is. The analysis runs on <see cref="TunerAnalyzer"/>'s
/// thread; <see cref="Update"/> is called once per frame on the UI thread.
/// </summary>
public sealed class TunerSession(EngineSession engine, SettingsStore settings, int seat = 0) : IDisposable
{
    /// <summary>Within this many cents a string counts as in tune.</summary>
    public const double InTuneCents = 1;
    /// <summary>Before a song (<see cref="Checking"/>) a string passes within this many cents, held this long.</summary>
    public const double PassCents = 4, PassSeconds = 0.3;

    private double[] _held = [];
    private bool[] _passed = [];
    private Tuning? _checkedTuning;

    private readonly TunerAnalyzer _analyzer = new();
    private volatile int _sampleRate = 48000;
    private EngineTap? _tap;
    private int _tapInput = -1;
    private bool _active, _running;

    public int Seat => seat;
    /// <summary>Show the nearest note of any pitch instead of the tuning's strings.</summary>
    public bool Chromatic { get; set; }
    /// <summary>Tune to this instead of the gear's tuning (a song's), null: the gear's.</summary>
    public Tuning? Target { get; set; }
    /// <summary>How far from the reference pitch to tune, in cents (a song recorded off pitch).</summary>
    public double CentOffset { get; set; }
    /// <summary>The tuning being tuned to.</summary>
    public Tuning Tuning => Target ?? (seat < settings.Roster.Seats.Count ? settings.Machine.TuningOf(settings.Roster.Seats[seat].Gear) : TuningPresets.Default);

    /// <summary>The string to tune to (null: the nearest one).</summary>
    public int? LockedString { get; set; }

    public TunerReading Reading { get; private set; } = TunerReading.None;
    /// <summary>The note being tuned to (MIDI), or -1 without a pitch.</summary>
    public int TargetMidi { get; private set; } = -1;
    /// <summary>The string being tuned (0 = lowest), or null in chromatic mode or without a pitch.</summary>
    public int? String { get; private set; }
    /// <summary>How far the pitch is from the target.</summary>
    public double Cents { get; private set; }
    /// <summary>A pitch that is current (not held over from before the note died away).</summary>
    public bool Live => Reading.HasPitch && !Reading.Held;
    /// <summary>Tick the strings off as they are heard in tune (before a song): see <see cref="Check"/>.</summary>
    public bool Checking { get; set; }
    /// <summary>Per string (lowest first): heard in tune since checking began (or the tuning changed).</summary>
    public ReadOnlySpan<bool> StringsPassed => _passed;
    /// <summary>Every string was heard in tune.</summary>
    public bool Passed => Checking && _passed.Length > 0 && Array.TrueForAll(_passed, d => d);
    /// <summary>The lowest string not heard in tune yet, or null.</summary>
    public int? NextToPass => Array.IndexOf(_passed, false) is var next and >= 0 ? next : null;

    /// <summary>
    /// After <see cref="Update"/>, while <see cref="Checking"/>: the string heard now passes once it stays within
    /// <see cref="PassCents"/> for <see cref="PassSeconds"/>. <paramref name="dt"/>: seconds since the last call.
    /// </summary>
    public void Check(double dt)
    {
        var tuning = Tuning;
        if (!ReferenceEquals(tuning, _checkedTuning))
        {
            _checkedTuning = tuning;
            _held = new double[tuning.StringCount];
            _passed = new bool[tuning.StringCount];
        }
        if (!Checking || !Live || String is not { } heard || heard >= _held.Length) return;
        _held[heard] = Math.Abs(Cents) <= PassCents ? _held[heard] + dt : 0;
        if (_held[heard] >= PassSeconds) _passed[heard] = true;
    }

    /// <summary>Whether the engine could hand out a tap.</summary>
    public bool Listening => _tap is not null;

    /// <summary>Listening (and muting the output if the player wants that while tuning).</summary>
    public bool Active
    {
        get => _active;
        set
        {
            if (value == _active) return;
            _active = value;
            Listen();
            ApplyMute();
        }
    }

    /// <summary>The output's mute as it should be now: the player's mute, or the tuner's while it listens.</summary>
    public void ApplyMute() =>
        engine.Engine.SetParam(ParamId.Mute, 0, (_active && settings.Machine.TunerMutesOutput) || settings.Machine.Mute ? 1 : 0);

    private void Listen()
    {
        _analyzer.Stop();
        _tap?.Dispose();
        _tap = null;
        _tapInput = -1;
        Reading = TunerReading.None;
        TargetMidi = -1;
        String = null;
        if (!_active || !engine.IsRunning || seat >= settings.Roster.Seats.Count) return;
        _tapInput = seat;
        _tap = engine.Engine.OpenTap(TapSpec.Of(65536, TapSource.Input(_tapInput)));
        if (_tap is not null) _analyzer.Start(_tap.Ring, () => _sampleRate);
    }

    /// <summary>Every frame while the tuner shows.</summary>
    public void Update()
    {
        var rate = engine.Status.SampleRate;
        if (rate > 0) _sampleRate = rate;
        if (!_active) return;
        // The audio (re)started or another input was chosen: tap again, and mute again (a restart applies the levels).
        var running = engine.IsRunning;
        if (running != _running || (running && (_tap is null) != (seat >= settings.Roster.Seats.Count)))
        {
            _running = running;
            Listen();
            ApplyMute();
        }

        var reading = Reading = _tap is null ? TunerReading.None : _analyzer.Latest;
        if (!reading.HasPitch)
        {
            TargetMidi = -1;
            String = null;
            Cents = 0;
            return;
        }
        var a4 = settings.Machine.ReferenceA * Notes.Ratio(CentOffset);
        if (Chromatic)
        {
            TargetMidi = (int)Math.Round(Notes.Midi(reading.Frequency, a4));
            String = null;
        }
        else
        {
            var tuning = Tuning;
            var index = LockedString is { } locked && locked < tuning.StringCount ? locked : tuning.Nearest(reading.Frequency, a4).StringIndex;
            String = index;
            TargetMidi = tuning.Strings[index];
        }
        Cents = Notes.Cents(reading.Frequency, Notes.Frequency(TargetMidi, a4));
    }

    public void Dispose()
    {
        Active = false;
        _analyzer.Dispose();
    }
}
