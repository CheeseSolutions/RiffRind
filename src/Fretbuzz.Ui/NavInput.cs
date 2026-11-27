using System.Numerics;
using Fretbuzz.Render;

namespace Fretbuzz.Ui;

/// <summary>What a player can do in a menu, whatever they do it with.</summary>
public enum NavAction
{
    Up, Down, Left, Right,
    /// <summary>The next / previous control in order (Tab; also for controllers without left and right).</summary>
    Next, Previous,
    Confirm, Back,
}

/// <summary>Where the last input came from; decides which hints are shown and whether the focus mark is.</summary>
public enum NavDevice { Keyboard, Pointer, Guitar }

/// <summary>
/// The input of a <see cref="Gui"/>: navigation actions, the pointer and typed text. The keyboard and mouse feed it
/// through <see cref="Handle"/>; anything else (the guitar) through <see cref="Push"/>. Events collect between
/// frames; <see cref="Gui.Begin"/> turns them into the frame's state.
/// </summary>
public sealed class NavInput : IWindowEvents
{
    private const int Actions = 8;
    private readonly (Key Key, KeyMods Mods, bool Repeat)[] _keys = new (Key, KeyMods, bool)[32];
    private readonly char[] _text = new char[64];
    private readonly int[] _queued = new int[Actions], _pending = new int[Actions];
    private int _keyCount, _textCount;
    private Vector2 _rawPointer;
    private bool _rawInside, _rawDown, _rawPressed, _rawReleased;
    private float _rawWheel;

    /// <summary>The device used last.</summary>
    public NavDevice Device { get; private set; } = NavDevice.Keyboard;

    // The frame's state.
    /// <summary>Pointer position in window units.</summary>
    public Vector2 Pointer { get; private set; }
    public bool PointerInside { get; private set; }
    public bool PointerDown { get; private set; }
    /// <summary>The main button went down / up since the last frame.</summary>
    public bool PointerPressed { get; private set; }
    public bool PointerReleased { get; private set; }
    /// <summary>Wheel steps since the last frame; positive scrolls up. A widget that scrolls sets it to 0.</summary>
    public float Wheel { get; set; }
    /// <summary>Characters typed since the last frame.</summary>
    public ReadOnlySpan<char> Text => _text.AsSpan(0, _textCount);

    public void Handle(in InputEvent e)
    {
        switch (e.Kind)
        {
            case InputKind.KeyDown:
                if (_keyCount < _keys.Length) _keys[_keyCount++] = (e.Key, e.Mods, e.Repeat);
                Device = NavDevice.Keyboard;
                break;
            case InputKind.Text:
                if (_textCount + 2 <= _text.Length && e.Char.IsBmp && !System.Text.Rune.IsControl(e.Char)) _textCount += e.Char.EncodeToUtf16(_text.AsSpan(_textCount));
                break;
            case InputKind.PointerMove:
                if (_rawInside && Vector2.DistanceSquared(_rawPointer, new Vector2(e.X, e.Y)) > 0) Device = NavDevice.Pointer;
                _rawPointer = new Vector2(e.X, e.Y);
                _rawInside = true;
                break;
            case InputKind.PointerDown when e.Button == PointerButton.Left:
                _rawPointer = new Vector2(e.X, e.Y);
                _rawInside = _rawDown = _rawPressed = true;
                Device = NavDevice.Pointer;
                break;
            case InputKind.PointerUp when e.Button == PointerButton.Left:
                _rawPointer = new Vector2(e.X, e.Y);
                _rawDown = false;
                _rawReleased = true;
                break;
            case InputKind.Wheel:
                _rawWheel += e.Y;
                Device = NavDevice.Pointer;
                break;
            case InputKind.PointerLeave:
                _rawInside = false;
                break;
        }
    }

    /// <summary>Queues an action for the next frame (a controller that isn't the keyboard).</summary>
    public void Push(NavAction action, NavDevice device = NavDevice.Guitar)
    {
        _queued[(int)action]++;
        Device = device;
    }

    /// <summary>True once per frame if <paramref name="action"/> is waiting; the caller has then used it up.</summary>
    public bool Take(NavAction action)
    {
        if (_pending[(int)action] == 0) return false;
        _pending[(int)action] = 0;
        return true;
    }

    /// <summary>Whether <paramref name="action"/> is waiting, without using it up.</summary>
    public bool Has(NavAction action) => _pending[(int)action] > 0;

    /// <summary>True if <paramref name="key"/> went down since the last frame (repeats included).</summary>
    public bool KeyPressed(Key key)
    {
        for (var i = 0; i < _keyCount; i++) if (_keys[i].Key == key) return true;
        return false;
    }

    /// <summary>True if <paramref name="key"/> went down with all of <paramref name="mods"/> held.</summary>
    public bool KeyPressed(Key key, KeyMods mods)
    {
        for (var i = 0; i < _keyCount; i++) if (_keys[i].Key == key && (_keys[i].Mods & mods) == mods) return true;
        return false;
    }

    /// <summary>
    /// Starts a frame: the collected events become the frame's state. With <paramref name="typing"/> (a text field
    /// is being edited) the keys that edit text aren't navigation.
    /// </summary>
    internal void BeginFrame(bool typing)
    {
        for (var a = 0; a < Actions; a++) { _pending[a] = _queued[a]; _queued[a] = 0; }
        for (var i = 0; i < _keyCount; i++)
        {
            var (key, mods, repeat) = _keys[i];
            NavAction? action = key switch
            {
                Key.Up => NavAction.Up, Key.Down => NavAction.Down,
                Key.Left when !typing => NavAction.Left, Key.Right when !typing => NavAction.Right,
                Key.Tab => (mods & KeyMods.Shift) != 0 ? NavAction.Previous : NavAction.Next,
                Key.Enter or Key.KeypadEnter or Key.Space when !typing && !repeat => NavAction.Confirm,
                Key.Escape or Key.Backspace when !typing && !repeat => NavAction.Back,
                _ => null,
            };
            if (action is { } a) _pending[(int)a]++;
        }
        Pointer = _rawPointer;
        PointerInside = _rawInside;
        PointerDown = _rawDown;
        PointerPressed = _rawPressed;
        PointerReleased = _rawReleased;
        Wheel = _rawWheel;
        _rawPressed = _rawReleased = false;
        _rawWheel = 0;
    }

    /// <summary>Ends a frame: keys and text of this frame are gone.</summary>
    internal void EndFrame() => _keyCount = _textCount = 0;
}
