using RiffRind.Audio.Engine;
using RiffRind.Music;
using RiffRind.Play.Keyboard;

namespace RiffRind.AppCore;

/// <summary>
/// Something that reports the notes played on it: a MIDI keyboard's port, or (until there is one, for trying things
/// out) the computer's own keys. The one thing that differs between them: everything after it sees
/// <see cref="NoteEvent"/>s (docs/keyboard.md).
/// </summary>
public interface INoteDevice
{
    /// <summary>What a gear keeps to find it again (<see cref="KeysInput.Device"/>).</summary>
    string Id { get; }
    /// <summary>The device's own name (a port's); null: the screens have a word for it.</summary>
    string? Label { get; }
    /// <summary>From now on every key goes to <paramref name="sink"/>, from one thread of the device's choosing.</summary>
    void Start(INoteSink sink);
    void Stop();
}

/// <summary>The note devices every machine has.</summary>
public static class NoteDevices
{
    /// <summary>The computer's keyboard, two rows of it as piano keys.</summary>
    public const string PcKeyboard = "pc-keyboard";
}

/// <summary>
/// The notes of one seat's instrument on their way in. The device sends them here from its thread
/// (<see cref="Send"/>): they go on to the sound at once (<see cref="Sound"/>, no frame to wait for) and wait in a
/// ring for the UI thread, which hands them to whatever follows the player (<see cref="INoteFeed"/>: the judge) and
/// keeps <see cref="Keys"/> for the views. One device thread, one UI thread; nothing locks.
/// </summary>
public sealed class NoteInput : INoteSink, INoteFeed
{
    private const int Size = 512; // a power of two; a frame's worth of the fastest playing many times over
    private readonly NoteEvent[] _ring = new NoteEvent[Size];
    private int _write, _read; // written by the device's thread / the UI's
    private readonly List<INoteSink> _sinks = [];
    private volatile INoteSink? _sound;

    /// <summary>Which keys are down, as of the last frame.</summary>
    public KeyState Keys { get; } = new();
    /// <summary>A device is attached.</summary>
    public bool Connected { get; internal set; }
    /// <summary>What makes the keys heard (the engine's note source); null: nothing.</summary>
    public INoteSink? Sound { get => _sound; set => _sound = value; }

    public void Send(in NoteEvent e)
    {
        _sound?.Send(e);
        var write = _write;
        if (write - Volatile.Read(ref _read) >= Size) return; // nobody draws: the sound went out, the rest is dropped
        _ring[write & (Size - 1)] = e;
        Volatile.Write(ref _write, write + 1);
    }

    public void Add(INoteSink sink) { if (!_sinks.Contains(sink)) _sinks.Add(sink); }
    public void Remove(INoteSink sink) => _sinks.Remove(sink);

    /// <summary>The UI thread, once a frame before anything is drawn: what came in since goes to the keys and the followers.</summary>
    internal void Drain()
    {
        var write = Volatile.Read(ref _write);
        for (var read = _read; read != write; read++)
        {
            var e = _ring[read & (Size - 1)];
            Volatile.Write(ref _read, read + 1);
            Keys.Take(e);
            for (var i = 0; i < _sinks.Count; i++) _sinks[i].Send(e);
        }
    }

    /// <summary>The device is gone: no key is down any more (the sound is told too).</summary>
    internal void Release(long nowNs)
    {
        Drain();
        for (var pitch = 0; pitch < KeyState.Keys; pitch++)
        {
            if (!Keys.IsDown(pitch)) continue;
            var up = NoteEvent.Up(pitch, nowNs);
            _sound?.Send(up);
            Keys.Take(up);
            for (var i = 0; i < _sinks.Count; i++) _sinks[i].Send(up);
        }
    }
}

/// <summary>
/// The note devices there are and which seat each plays into: a seat whose gear names a device
/// (<see cref="KeysInput.Device"/>) has that device attached to its <see cref="NoteInput"/> for as long as it sits.
/// The UI thread; <see cref="Update"/> every frame, before the screens.
/// </summary>
public sealed class NoteInputs : IDisposable
{
    /// <summary>A seat's notes on their way into the engine's voice (from the device's thread, or the UI's when a device goes).</summary>
    private sealed class EngineSound(EngineNotes notes, int input) : INoteSink, IDisposable
    {
        private readonly Lock _lock = new(); // never the audio thread: the ring has one writer at a time
        public int Input => input;
        public void Send(in NoteEvent e)
        {
            lock (_lock) notes.Send(e.Pitch, e.On ? Math.Max(1, e.Velocity) : 0, e.TimeNs);
        }
        public void Dispose()
        {
            lock (_lock) notes.Dispose();
        }
    }

    private readonly IEngineNotes? _engine;
    private readonly EngineSound?[] _sounds = new EngineSound?[EngineAbi.MaxInputs];
    private readonly SettingsStore _settings;
    private readonly List<INoteDevice> _devices = [];
    private readonly NoteInput[] _inputs = new NoteInput[EngineAbi.MaxInputs];
    private readonly INoteDevice?[] _attached = new INoteDevice?[EngineAbi.MaxInputs];
    private IReadOnlyList<Seat>? _seats;

    /// <param name="engine">Where the notes sound (a note source per seat with a device, on the seat's input); null: nowhere.</param>
    public NoteInputs(SettingsStore settings, IEngineNotes? engine = null)
    {
        _settings = settings;
        _engine = engine;
        for (var k = 0; k < _inputs.Length; k++) _inputs[k] = new NoteInput();
        settings.Roster.SetNoteDevices([]); // none yet: a gear sits once its device is added
    }

    /// <summary>Every device there is, in the order a choice lists them.</summary>
    public IReadOnlyList<INoteDevice> Devices => _devices;

    /// <summary>A device appeared (the computer's keyboard at start-up; later a MIDI port plugged in).</summary>
    public void Add(INoteDevice device)
    {
        if (_devices.Any(d => d.Id == device.Id)) return;
        _devices.Add(device);
        Changed();
    }

    public void Remove(string id)
    {
        if (_devices.RemoveAll(d => d.Id == id) > 0) Changed();
    }

    private void Changed()
    {
        _seats = null;
        _settings.Roster.SetNoteDevices(_devices.Select(d => d.Id));
    }

    /// <summary>The notes of seat <paramref name="seat"/>'s instrument (not connected when it has no note device).</summary>
    public NoteInput Of(int seat) => _inputs[Math.Clamp(seat, 0, _inputs.Length - 1)];

    /// <summary>The seat a device plays into; −1: none.</summary>
    public int SeatOf(string deviceId)
    {
        for (var k = 0; k < _attached.Length; k++) if (_attached[k]?.Id == deviceId) return k;
        return -1;
    }

    public void Update()
    {
        var seats = _settings.Roster.Seats;
        if (!ReferenceEquals(seats, _seats))
        {
            _seats = seats;
            for (var k = 0; k < _inputs.Length; k++)
            {
                var wanted = k < seats.Count && seats[k].Gear.Keys.Device is { Length: > 0 } id ? _devices.FirstOrDefault(d => d.Id == id) : null;
                // (One device plays into one seat: the first that names it.)
                if (wanted is not null && Array.IndexOf(_attached, wanted, 0, k) >= 0) wanted = null;
                var input = wanted is null ? -1 : seats[k].Index;
                if (ReferenceEquals(wanted, _attached[k]) && (_sounds[k]?.Input ?? input) == input) continue;
                if (_attached[k] is { } old)
                {
                    old.Stop();
                    _inputs[k].Release(Monotonic.NowNs());
                }
                _inputs[k].Sound = null;
                _sounds[k]?.Dispose();
                _sounds[k] = null;
                _attached[k] = wanted;
                _inputs[k].Connected = wanted is not null;
                if (wanted is null) continue;
                // The sound first: the first key pressed is heard.
                if (_engine?.OpenNotes(input) is { } notes) _inputs[k].Sound = _sounds[k] = new EngineSound(notes, input);
                wanted.Start(_inputs[k]);
            }
        }
        foreach (var input in _inputs) input.Drain();
    }

    /// <summary>The devices stop and the engine's note sources are given back.</summary>
    public void Dispose()
    {
        for (var k = 0; k < _inputs.Length; k++)
        {
            _attached[k]?.Stop();
            _attached[k] = null;
            _inputs[k].Release(Monotonic.NowNs());
            _inputs[k].Sound = null;
            _sounds[k]?.Dispose();
            _sounds[k] = null;
        }
    }
}
