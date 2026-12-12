using RiffRind.Charts.Guitar;
using RiffRind.Songs.Guitar;
using RiffRind.Charts;
using RiffRind.Songs;

namespace RiffRind.Views.Guitar;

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

    /// <summary>A palm mute's heel on the strings past the board: where along the neck (from the nut) and how firmly
    /// (0: not there). Set where the picking hand is drawn, so the strings show last frame's heel (the hand moves smoothly).</summary>
    private float _heelAlong, _heelPress;
    /// <summary>How far the heel pushes the strings toward the board, as a share of their height over the fret wires (it
    /// rests on them, it doesn't press them down: that is the fretting hand's), the half width of where it lies flat
    /// on them, and how far past that the strings rise back.</summary>
    private const float HeelShift = 0.45f, HeelFlat = 0.12f, HeelSlope = 0.3f;
    /// <summary>Where a string drawn under the heel bends, from the heel's middle.</summary>
    private static readonly float[] HeelCorners = [-HeelFlat - HeelSlope, -HeelFlat - HeelSlope / 2, -HeelFlat, HeelFlat, HeelFlat + HeelSlope / 2, HeelFlat + HeelSlope];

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
        if (!Options.StringPress || amount <= 0.01f || (uint)s >= (uint)_strings || along <= 0 || along >= _fretScale.Wire(_frets + 1)) return;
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
        foreach (ref readonly var press in PressesOf(s)) depth = MathF.Max(depth, press.Depth(_shape, along, s, _strings));
        return MathF.Max(depth, HeelDepth(s, along));
    }

    /// <summary>How far toward the board a palm mute's heel pushes string <paramref name="s"/> at <paramref name="along"/>:
    /// closer to the fret wires, never onto them.</summary>
    private float HeelDepth(int s, float along)
    {
        if (_heelPress <= 0) return 0;
        var off = MathF.Abs(along - _heelAlong) - HeelFlat;
        return HeelShift * _shape.CrownDepth(s, _strings, along) * _heelPress * (off <= 0 ? 1 : (float)Easing.Smooth(1 - off / HeelSlope));
    }

    /// <summary>Whether a note's string is pressed down to the fret: not an open string, a natural harmonic (touched
    /// over the wire) or a dead note (the finger only lies on it).</summary>
    private static bool Pinches(in GuitarNote note) => note.Fret > 0 && !note.Has(Technique.Harmonic) && !note.Has(Technique.Mute);

    /// <summary>
    /// The presses without hands, from the chart: each string's latest note while it is held (as long as the fingering
    /// keeps a finger on it), in the middle of its fret and along with its slide, let go over <see cref="StringRelease"/>;
    /// and its next note from <see cref="PressLead"/> before it.
    /// </summary>
    private void ChartPresses(GuitarChart chart, double time)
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
        for (var s = 0; s < chart.Strings; s++)
        {
            if (latest[s] >= 0)
            {
                ref readonly var note = ref chart.Notes[latest[s]];
                var amount = HeldDown(chart, latest[s], time);
                if (Pinches(note) && amount > 0) AddPress(s, Mirror * TailX(note, FretX(note.Fret), Math.Min(time, note.Time + note.Sustain)), amount);
            }
            if (coming[s] >= 0)
            {
                ref readonly var next = ref chart.Notes[coming[s]];
                if (Pinches(next)) AddPress(s, _fretScale.Middle(next.Fret), HeldDown(chart, coming[s], time));
            }
        }
    }

    /// <summary>
    /// Without the ghost hands, how far chart note <paramref name="i"/> is held down at <paramref name="time"/> (0–1):
    /// pressed over <see cref="PressLead"/> before it, held while the fingering holds it
    /// (<see cref="RiffRind.Charts.Guitar.Hands.Fingering.HeldEnd"/>), let go over <see cref="StringRelease"/>. The string presses
    /// and the finger labels both follow it.
    /// </summary>
    private static float HeldDown(GuitarChart chart, int i, double time)
    {
        ref readonly var note = ref chart.Notes[i];
        if (note.Time > time) return (float)Easing.Smooth(1 - (note.Time - time) / PressLead);
        var end = chart.Fingering.HeldEnd(i, note);
        return time <= end ? 1 : (float)(1 - Easing.Smooth((time - end) / StringRelease));
    }
}
