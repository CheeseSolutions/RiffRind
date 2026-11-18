namespace Fretbuzz.Render;

/// <summary>
/// Passes window events on to <paramref name="inner"/> and keeps the time of recent key presses on the app's
/// CLOCK_MONOTONIC timeline (<paramref name="monotonicNowNs"/>) (the event's own timestamp, so a press is timed when it happened, not when the next
/// frame saw it). Used where timing matters: latency calibration, later gameplay. UI thread.
/// </summary>
public sealed class KeyTimes(IWindowEvents inner, Func<long> monotonicNowNs) : IWindowEvents
{
    private readonly (Key Key, long Ns)[] _ring = new (Key, long)[64];
    private int _head, _count;

    public void Handle(in InputEvent e)
    {
        if (e.Kind == InputKind.KeyDown && !e.Repeat)
        {
            // Event timestamps count from the window library's own start; shift them onto CLOCK_MONOTONIC.
            var offset = monotonicNowNs() - GameWindow.TicksNs;
            var ns = e.TimeNs > 0 ? e.TimeNs + offset : monotonicNowNs();
            _ring[(_head + _count) % _ring.Length] = (e.Key, ns);
            if (_count < _ring.Length) _count++; else _head = (_head + 1) % _ring.Length;
        }
        inner.Handle(e);
    }

    /// <summary>Takes the oldest unread key press.</summary>
    public bool TryTake(out Key key, out long monotonicNs)
    {
        if (_count == 0) { key = default; monotonicNs = 0; return false; }
        (key, monotonicNs) = _ring[_head];
        _head = (_head + 1) % _ring.Length;
        _count--;
        return true;
    }

    public void Clear() => _head = _count = 0;
}
