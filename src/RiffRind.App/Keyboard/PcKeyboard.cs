using RiffRind.AppCore;
using RiffRind.Music;
using RiffRind.Render;

namespace RiffRind.App.Keyboard;

/// <summary>
/// The computer's keyboard as a note device: two rows of it laid out as piano keys, the way trackers do it, for
/// trying the keyboard out before there is a real one (docs/keyboard.md). The bottom letter row is an octave of white
/// keys from C with the row above it as its black keys; the top letter row with the digits is the octave above.
/// The keys are taken by their place, not by what the layout prints on them. It is the only thing that knows about
/// computer keys: what it sends are <see cref="NoteEvent"/>s like any device's. The UI thread.
/// </summary>
internal sealed class PcKeyboard : INoteDevice
{
    /// <summary>The key the bottom row starts on, as started (C3, MIDI), and how far the rows can be moved.</summary>
    public const int DefaultBase = 48, LowestBase = 12, HighestBase = 84;
    /// <summary>How hard a key is struck: plain, and with Shift held (softer).</summary>
    public const int Velocity = 96, SoftVelocity = 48;

    /// <summary>Each key of the rows and how many half steps above the base it plays.</summary>
    public static readonly (Scan Key, int Steps)[] Rows =
    [
        (Scan.Z, 0), (Scan.S, 1), (Scan.X, 2), (Scan.D, 3), (Scan.C, 4), (Scan.V, 5), (Scan.G, 6), (Scan.B, 7), (Scan.H, 8), (Scan.N, 9),
        (Scan.J, 10), (Scan.M, 11), (Scan.Comma, 12), (Scan.L, 13), (Scan.Period, 14), (Scan.Semicolon, 15), (Scan.Slash, 16),
        (Scan.Q, 12), (Scan.D2, 13), (Scan.W, 14), (Scan.D3, 15), (Scan.E, 16), (Scan.R, 17), (Scan.D5, 18), (Scan.T, 19), (Scan.D6, 20),
        (Scan.Y, 21), (Scan.D7, 22), (Scan.U, 23), (Scan.I, 24), (Scan.D9, 25), (Scan.O, 26), (Scan.D0, 27), (Scan.P, 28),
    ];
    /// <summary>The keys that move the rows an octave down and up.</summary>
    public const Scan OctaveDown = Scan.LeftBracket, OctaveUp = Scan.RightBracket;
    /// <summary>The highest step of <see cref="Rows"/>.</summary>
    public const int Reach = 28;

    private static readonly int[] StepOf = BuildSteps();
    private readonly int[] _held = new int[StepOf.Length]; // the pitch each key holds down; −1: none
    private INoteSink? _sink;
    private bool _capture;

    public PcKeyboard() => Array.Fill(_held, -1);

    public string Id => NoteDevices.PcKeyboard;
    public string? Label => null;
    /// <summary>The key the bottom row starts on now.</summary>
    public int Base { get; private set; } = DefaultBase;
    /// <summary>A seat plays on it.</summary>
    public bool Started => _sink is not null;

    /// <summary>
    /// A screen where notes are played is in front: the rows' keys are notes, not letters or shortcuts. Asked for
    /// every frame it holds (the menus and text fields keep their keys otherwise).
    /// </summary>
    public bool Capture
    {
        get => _capture;
        set
        {
            if (_capture && !value) ReleaseAll(Monotonic());
            _capture = value;
        }
    }

    private static long Monotonic() => RiffRind.Audio.Engine.Monotonic.NowNs();

    public void Start(INoteSink sink) => _sink = sink;

    public void Stop()
    {
        ReleaseAll(Monotonic());
        _sink = null;
    }

    /// <summary>The pitch a key of the rows plays now; −1 for a key that isn't one.</summary>
    public int PitchOf(Scan key) => (uint)key < (uint)StepOf.Length && StepOf[(int)key] >= 0 ? Base + StepOf[(int)key] : -1;

    /// <summary>
    /// A window event, with the time it happened (monotonic). True: it was a note (or the rows' own key) and is used
    /// up; false: it is anyone's.
    /// </summary>
    public bool Handle(in InputEvent e, long timeNs)
    {
        if (e.Kind == InputKind.FocusLost) { ReleaseAll(timeNs); return false; }
        if (_sink is null || !_capture || e.Kind is not (InputKind.KeyDown or InputKind.KeyUp)) return false;
        var key = (int)e.Scan;
        if (e.Kind == InputKind.KeyUp)
        {
            // A key that held a note lets it go, whatever happened since (another octave, a modifier).
            if ((uint)key >= (uint)_held.Length || _held[key] < 0) return false;
            _sink.Send(NoteEvent.Up(_held[key], timeNs));
            _held[key] = -1;
            return true;
        }
        if ((e.Mods & (KeyMods.Ctrl | KeyMods.Alt | KeyMods.Super)) != 0) return false; // a shortcut, not a note
        if (e.Scan is OctaveDown or OctaveUp)
        {
            if (!e.Repeat) Shift(e.Scan == OctaveUp ? 12 : -12, timeNs);
            return true;
        }
        if (PitchOf(e.Scan) is not (>= 0 and var pitch)) return false;
        if (e.Repeat || _held[key] >= 0) return true;
        if (pitch >= RiffRind.Play.Keyboard.KeyState.Keys) return true;
        _held[key] = pitch;
        _sink.Send(NoteEvent.Down(pitch, (e.Mods & KeyMods.Shift) != 0 ? SoftVelocity : Velocity, timeNs));
        return true;
    }

    /// <summary>Moves the rows by <paramref name="steps"/> half steps (octaves); what is held is let go first.</summary>
    public void Shift(int steps, long timeNs)
    {
        var moved = Math.Clamp(Base + steps, LowestBase, HighestBase);
        if (moved == Base) return;
        ReleaseAll(timeNs);
        Base = moved;
    }

    private void ReleaseAll(long timeNs)
    {
        for (var key = 0; key < _held.Length; key++)
        {
            if (_held[key] < 0) continue;
            _sink?.Send(NoteEvent.Up(_held[key], timeNs));
            _held[key] = -1;
        }
    }

    private static int[] BuildSteps()
    {
        var steps = new int[Enum.GetValues<Scan>().Length];
        Array.Fill(steps, -1);
        foreach (var (key, step) in Rows) steps[(int)key] = step;
        return steps;
    }

    /// <summary>What a key of the rows is called on a US layout ("Z", "2", ","), for a picture of the rows.</summary>
    /// <summary>
    /// Fills <paramref name="into"/> (a word per pitch) with the key that plays each pitch from <see cref="Base"/>;
    /// where both rows reach a pitch, the upper row's key (it goes on from there).
    /// </summary>
    public void Letters(string?[] into)
    {
        Array.Clear(into);
        foreach (var (key, steps) in Rows)
            if (Base + steps is >= 0 and var pitch && pitch < into.Length) into[pitch] = NameOf(key);
    }

    public static string NameOf(Scan key) => key switch
    {
        >= Scan.A and <= Scan.Z => ((char)('A' + (key - Scan.A))).ToString(),
        >= Scan.D1 and <= Scan.D9 => ((char)('1' + (key - Scan.D1))).ToString(),
        Scan.D0 => "0",
        Scan.Comma => ",",
        Scan.Period => ".",
        Scan.Semicolon => ";",
        Scan.Slash => "/",
        Scan.LeftBracket => "[",
        Scan.RightBracket => "]",
        Scan.Minus => "-",
        Scan.Equals => "=",
        Scan.Apostrophe => "'",
        Scan.Backslash => "\\",
        Scan.Grave => "`",
        _ => "",
    };
}
