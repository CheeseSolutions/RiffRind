using Fretbuzz.Music;

namespace Fretbuzz.Play.Keyboard;

/// <summary>Which keys are down, and how hard each was struck: what the views draw. Changed on the UI thread only.</summary>
public sealed class KeyState
{
    public const int Keys = 128;
    private readonly byte[] _velocity = new byte[Keys];
    private readonly long[] _since = new long[Keys];

    public bool IsDown(int pitch) => (uint)pitch < Keys && _velocity[pitch] > 0;
    /// <summary>How hard a key that is down was struck (1–127); 0 for one that is up.</summary>
    public int Velocity(int pitch) => (uint)pitch < Keys ? _velocity[pitch] : 0;
    /// <summary>When the key last went down or up (monotonic ns; 0: never).</summary>
    public long Since(int pitch) => (uint)pitch < Keys ? _since[pitch] : 0;
    /// <summary>How many keys are down.</summary>
    public int Down { get; private set; }

    public void Take(in NoteEvent e)
    {
        if ((uint)e.Pitch >= Keys) return;
        var was = _velocity[e.Pitch] > 0;
        _velocity[e.Pitch] = (byte)Math.Clamp(e.Velocity, 0, NoteEvent.Full);
        _since[e.Pitch] = e.TimeNs;
        if (was != e.On) Down += e.On ? 1 : -1;
    }

    public void Clear()
    {
        Array.Clear(_velocity);
        Down = 0;
    }
}
