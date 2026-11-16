using SDL;
using static SDL.SDL3;

namespace Fretbuzz.Render;

/// <summary>
/// Passes window events on to <paramref name="inner"/> and keeps the time of recent key presses on the app's
/// CLOCK_MONOTONIC timeline (<paramref name="monotonicNowNs"/>) (SDL's event timestamp, so a press is timed when it happened, not when the next
/// frame saw it). Used where timing matters: latency calibration, later gameplay. UI thread.
/// </summary>
public sealed class KeyTimes(IWindowEvents inner, Func<long> monotonicNowNs) : IWindowEvents
{
    private readonly (SDL_Keycode Key, long Ns)[] _ring = new (SDL_Keycode, long)[64];
    private int _head, _count;

    public void Handle(in SDL_Event e)
    {
        if ((SDL_EventType)e.type == SDL_EventType.SDL_EVENT_KEY_DOWN && !e.key.repeat)
        {
            // SDL timestamps count from SDL's own start; shift them onto CLOCK_MONOTONIC.
            var offset = monotonicNowNs() - (long)SDL_GetTicksNS();
            var ns = e.key.timestamp > 0 ? (long)e.key.timestamp + offset : monotonicNowNs();
            _ring[(_head + _count) % _ring.Length] = (e.key.key, ns);
            if (_count < _ring.Length) _count++; else _head = (_head + 1) % _ring.Length;
        }
        inner.Handle(e);
    }

    /// <summary>Takes the oldest unread key press.</summary>
    public bool TryTake(out SDL_Keycode key, out long monotonicNs)
    {
        if (_count == 0) { key = default; monotonicNs = 0; return false; }
        (key, monotonicNs) = _ring[_head];
        _head = (_head + 1) % _ring.Length;
        _count--;
        return true;
    }

    public void Clear() => _head = _count = 0;
}
