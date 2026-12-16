using System.Numerics;
using RiffRind.Render;

namespace RiffRind.Ui;

/// <summary>What a player can do in a menu, whatever they do it with.</summary>
public enum NavAction
{
    Up, Down, Left, Right,
    /// <summary>The next / previous control in order (Tab; also for controllers without left and right).</summary>
    Next, Previous,
    Confirm, Back,
}

/// <summary>A key that went down, with the modifiers held then.</summary>
public readonly record struct KeyPress(Key Key, KeyMods Mods, bool Repeat)
{
    /// <summary>The modifier of shortcuts (copy, paste, undo): Ctrl, or Command on a Mac.</summary>
    public static KeyMods Command { get; } = OperatingSystem.IsMacOS() ? KeyMods.Super : KeyMods.Ctrl;
    /// <summary>The modifier that makes an arrow or an erasing key go by a word: Ctrl, or Option on a Mac.</summary>
    public static KeyMods ByWord { get; } = OperatingSystem.IsMacOS() ? KeyMods.Alt : KeyMods.Ctrl;

    public bool Has(KeyMods mods) => (Mods & mods) == mods;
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
    /// <summary>Two presses this close in time (ns) and place (window units) are a double-click.</summary>
    private const long DoubleClickNs = 400_000_000;
    private const float DoubleClickReach = 5;
    private readonly KeyPress[] _keys = new KeyPress[32];
    private readonly char[] _text = new char[64], _composition = new char[64];
    private readonly int[] _queued = new int[Actions], _pending = new int[Actions];
    private int _keyCount, _textCount, _compositionCount, _rawPresses;
    private long _lastPressNs;
    private Vector2 _lastPress;
    private Vector2 _rawPointer;
    private bool _rawInside, _rawDown, _rawPressed, _rawReleased;
    private float _rawWheel;
    private bool _rawFocusLost;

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
    /// <summary>The window stopped being the one the keyboard types into since the last frame (another window was chosen).</summary>
    public bool FocusLost { get; private set; }
    /// <summary>Wheel steps since the last frame; positive scrolls up. A widget that scrolls sets it to 0.</summary>
    public float Wheel { get; set; }
    /// <summary>Shift is held: a dragged or wheeled value moves a quarter as far, for the last bit of a setting.</summary>
    public bool Fine { get; private set; }
    /// <summary>How much of a pointer's move a value takes while <see cref="Fine"/>.</summary>
    public const float FineShare = 0.25f;
    /// <summary>Which press in a row <see cref="PointerPressed"/> was: 1, 2 for a double-click, 3 for a triple-click.</summary>
    public int PressCount { get; private set; }
    /// <summary>Characters typed since the last frame.</summary>
    public ReadOnlySpan<char> Text => _text.AsSpan(0, _textCount);
    /// <summary>The keys that went down since the last frame, in order (repeats included).</summary>
    public ReadOnlySpan<KeyPress> Keys => _keys.AsSpan(0, _keyCount);
    /// <summary>What an input method is composing: text shown at the caret that isn't typed yet (empty: nothing).</summary>
    public ReadOnlySpan<char> Composition => _composition.AsSpan(0, _compositionCount);

    public void Handle(in InputEvent e)
    {
        switch (e.Kind)
        {
            case InputKind.KeyDown when e.Key is Key.LeftShift or Key.RightShift:
                Fine = true; // (a modifier alone is no key press: the pointer stays the device)
                break;
            case InputKind.KeyUp when e.Key is Key.LeftShift or Key.RightShift:
                Fine = false;
                break;
            case InputKind.KeyDown:
                if (_keyCount < _keys.Length) _keys[_keyCount++] = new KeyPress(e.Key, e.Mods, e.Repeat);
                Device = NavDevice.Keyboard;
                break;
            case InputKind.Text:
                if (_textCount + 2 <= _text.Length && !System.Text.Rune.IsControl(e.Char)) _textCount += e.Char.EncodeToUtf16(_text.AsSpan(_textCount));
                _compositionCount = 0;
                break;
            case InputKind.Composition:
                _compositionCount = Math.Min(e.Text?.Length ?? 0, _composition.Length);
                e.Text.AsSpan(0, _compositionCount).CopyTo(_composition);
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
                // (An event without a time, a scripted one, is never part of a double-click.)
                var again = e.TimeNs != 0 && e.TimeNs - _lastPressNs <= DoubleClickNs && Vector2.Distance(_lastPress, _rawPointer) <= DoubleClickReach;
                _rawPresses = again ? _rawPresses % 3 + 1 : 1;
                _lastPressNs = e.TimeNs;
                _lastPress = _rawPointer;
                break;
            case InputKind.PointerDown when e.Button == PointerButton.X1:
                // A mouse's own Back button, as in a browser or a file manager.
                _queued[(int)NavAction.Back]++;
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
            case InputKind.FocusLost:
                Fine = false;
                _rawFocusLost = true;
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

    /// <summary>True if <paramref name="key"/> went down with exactly <paramref name="mods"/> held (Ctrl+V is not Ctrl+Shift+V).</summary>
    public bool KeyPressed(Key key, KeyMods mods)
    {
        for (var i = 0; i < _keyCount; i++) if (_keys[i].Key == key && _keys[i].Mods == mods) return true;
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
            // (A shortcut is nobody's navigation: Ctrl+Left is not Left.)
            if ((mods & (KeyMods.Ctrl | KeyMods.Alt | KeyMods.Super)) != 0) continue;
            NavAction? action = key switch
            {
                Key.Up => NavAction.Up,
                Key.Down => NavAction.Down,
                Key.Left when !typing => NavAction.Left,
                Key.Right when !typing => NavAction.Right,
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
        PressCount = _rawPressed ? _rawPresses : 0;
        Wheel = _rawWheel;
        FocusLost = _rawFocusLost;
        _rawPressed = _rawReleased = _rawFocusLost = false;
        _rawWheel = 0;
    }

    /// <summary>Ends a frame: keys and text of this frame are gone.</summary>
    internal void EndFrame() => _keyCount = _textCount = 0;
}
