namespace RiffRind.Render;

/// <summary>
/// Passes window events on to <paramref name="inner"/> and keeps the time of recent key presses on the app's
/// CLOCK_MONOTONIC timeline (<paramref name="monotonicNowNs"/>) (the event's own timestamp, so a press is timed when it happened, not when the next
/// frame saw it). Used where timing matters: latency calibration, later gameplay. UI thread.
/// </summary>
public sealed class KeyTimes(IWindowEvents inner, Func<long> monotonicNowNs) : IWindowEvents
{
    private readonly (Key Key, long Ns)[] _ring = new (Key, long)[64];
    private const long MaxAgeNs = 50_000_000;
    private int _head, _count;

    public void Handle(in InputEvent e)
    {
        if (e.Kind == InputKind.KeyDown && !e.Repeat)
        {
            var ns = TimeOf(e);
            _ring[(_head + _count) % _ring.Length] = (e.Key, ns);
            if (_count < _ring.Length) _count++; else _head = (_head + 1) % _ring.Length;
        }
        inner.Handle(e);
    }

    /// <summary>When an event happened, on the app's CLOCK_MONOTONIC timeline (key presses and releases alike).</summary>
    public long TimeOf(in InputEvent e)
    {
        // Event timestamps count from the window library's own start; shift them onto CLOCK_MONOTONIC.
        var now = monotonicNowNs();
        var ns = e.TimeNs + now - GameWindow.TicksNs;
        // An event is handled within a frame of when it happened. A timestamp that says otherwise is not to be
        // trusted (seen on Wayland with KWin: presses seconds apart carried the same, old time): use now.
        return e.TimeNs <= 0 || ns > now || now - ns > MaxAgeNs ? now : ns;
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
