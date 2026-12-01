namespace Fretbuzz.Music;

/// <summary>
/// A key going down or up on an instrument that reports its notes (a MIDI keyboard; for now the computer's keys).
/// </summary>
/// <param name="Pitch">MIDI note number.</param>
/// <param name="Velocity">How hard it was struck, 1–127; 0 for a key going up.</param>
/// <param name="TimeNs">When, on the monotonic clock (the one notes are judged on).</param>
public readonly record struct NoteEvent(int Pitch, int Velocity, long TimeNs)
{
    /// <summary>The hardest a key can be struck.</summary>
    public const int Full = 127;

    public bool On => Velocity > 0;

    public static NoteEvent Down(int pitch, int velocity, long timeNs) => new(pitch, Math.Clamp(velocity, 1, Full), timeNs);
    public static NoteEvent Up(int pitch, long timeNs) => new(pitch, 0, timeNs);
}

/// <summary>
/// Takes note events as they happen: the sound, the judge, the keys drawn. A device calls it from one thread of its
/// own (a MIDI port's, the window's), so an implementation is ready for a thread that isn't the UI's.
/// </summary>
public interface INoteSink
{
    void Send(in NoteEvent e);
}
