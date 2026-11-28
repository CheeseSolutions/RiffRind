using Fretbuzz.Game;
using Fretbuzz.Songs;

namespace Fretbuzz.Views;

/// <summary>
/// Fretted strings are pressed down to the board (<see cref="ViewOptions.StringPress"/>): at the ghost hands'
/// fingertips when they are there, else in the middle of the note's fret. What is only touched isn't pressed: open
/// strings, natural harmonics, dead notes. The shape of a pressed string is <see cref="StringPress"/>'s.
/// </summary>
public sealed partial class HighwayView
{
    /// <summary>The fingers that can press one string at a time (more are rare; the lightest is dropped).</summary>
    private const int PressesPerString = 3;
    /// <summary>Without hands: how long before its note a string is pressed down.</summary>
    private const double PressLead = 0.06;

    private StringPress[] _presses = new StringPress[8 * PressesPerString];
    private int[] _pressCount = new int[8];

    private void ClearPresses(int strings)
    {
        if (_pressCount.Length < strings)
        {
            _pressCount = new int[strings];
            _presses = new StringPress[strings * PressesPerString];
        }
        Array.Clear(_pressCount);
    }

    /// <summary>String <paramref name="s"/> is pressed <paramref name="along"/> the neck (from the nut) by <paramref name="amount"/>.</summary>
    private void AddPress(int s, float along, float amount)
    {
        if (!Options.StringPress || amount <= 0.01f || (uint)s >= (uint)_strings || along <= 0 || along >= FretScale.Wire(_frets + 1)) return;
        var press = new StringPress(along, MathF.Min(1, amount));
        var at = s * PressesPerString;
        if (_pressCount[s] < PressesPerString) { _presses[at + _pressCount[s]++] = press; return; }
        var lightest = 0;
        for (var k = 1; k < PressesPerString; k++)
            if (_presses[at + k].Amount < _presses[at + lightest].Amount) lightest = k;
        if (_presses[at + lightest].Amount < press.Amount) _presses[at + lightest] = press;
    }

    private ReadOnlySpan<StringPress> PressesOf(int s) =>
        (uint)s < (uint)_pressCount.Length ? _presses.AsSpan(s * PressesPerString, _pressCount[s]) : default;

    /// <summary>How far toward the board string <paramref name="s"/> is pressed at <paramref name="along"/> (from the nut).</summary>
    private float PressDepth(int s, float along)
    {
        var depth = 0f;
        foreach (ref readonly var press in PressesOf(s)) depth = MathF.Max(depth, press.Depth(along, s, _strings));
        return depth;
    }

    /// <summary>Whether a note's string is pressed down to the fret: not an open string, a natural harmonic (touched
    /// over the wire) or a dead note (the finger only lies on it).</summary>
    private static bool Pinches(in Note note) => note.Fret > 0 && !note.Has(Technique.Harmonic) && !note.Has(Technique.Mute);

    /// <summary>
    /// The presses without hands, from the chart: each string's latest note while it is held (as long as the fingering
    /// keeps a finger on it), in the middle of its fret and along with its slide, let go over <see cref="StringRelease"/>;
    /// and its next note from <see cref="PressLead"/> before it.
    /// </summary>
    private void ChartPresses(ChartData chart, double time)
    {
        if (!Options.StringPress) return;
        Span<int> latest = stackalloc int[chart.Strings];
        Span<int> coming = stackalloc int[chart.Strings];
        latest.Fill(-1);
        coming.Fill(-1);
        for (var i = chart.FirstNote(time - RingLookBack); i < chart.Notes.Length; i++)
        {
            ref readonly var note = ref chart.Notes[i];
            if (note.Time > time + PressLead) break;
            if ((uint)note.String >= (uint)latest.Length) continue;
            if (note.Time <= time) latest[note.String] = i;
            else if (coming[note.String] < 0) coming[note.String] = i;
        }
        var held = chart.Fingering.HeldUntil;
        for (var s = 0; s < chart.Strings; s++)
        {
            if (latest[s] >= 0)
            {
                ref readonly var note = ref chart.Notes[latest[s]];
                var sounds = note.Time + note.Sustain;
                var end = Math.Max(sounds, latest[s] < held.Length ? held[latest[s]] : sounds);
                var amount = time <= end ? 1 : 1 - Easing.Smooth((time - end) / StringRelease);
                if (Pinches(note) && amount > 0) AddPress(s, Mirror * TailX(note, FretX(note.Fret), Math.Min(time, sounds)), (float)amount);
            }
            if (coming[s] >= 0)
            {
                ref readonly var next = ref chart.Notes[coming[s]];
                if (Pinches(next)) AddPress(s, FretScale.Middle(next.Fret), (float)Easing.Smooth(1 - (next.Time - time) / PressLead));
            }
        }
    }
}
