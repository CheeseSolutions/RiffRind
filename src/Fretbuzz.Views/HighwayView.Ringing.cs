using Fretbuzz.Game;
using Fretbuzz.Songs;

namespace Fretbuzz.Views;

/// <summary>
/// Ringing strings: while a note sounds, the part of its string that speaks shimmers at the now line. A fretted note
/// vibrates from its fret wire to the bridge (the nut side, held down under the finger, stays still), an open string
/// from the nut, a harmonic along the whole string with a still node at the touched fret. The swing is strongest at
/// the pluck, settles to a steady ring through the sustain and dies away after it (soon for a short note, quickly
/// under a palm mute, slowly when let ring); the next note on the string takes over.
/// </summary>
public sealed partial class HighwayView
{
    /// <summary>How far a ringing string swings at most (a string gap is <see cref="StringGap"/>), how far from a still
    /// point it takes to reach its full swing, and the wavelength of the ripple running along it.</summary>
    private const float RingSwing = 0.05f, RingRise = 0.7f, RingRipple = 2.6f;
    /// <summary>How long a note rings after its sustain (or a short note after its attack), until its swing has fallen
    /// to 1/e; let ring, palm muted, dead.</summary>
    private const double RingDecay = 0.25, LetRingDecay = 1.2, MutedDecay = 0.06, DeadDecay = 0.035;
    /// <summary>The longest a note is followed after its sustain (the slowest decay down to nothing to see).</summary>
    private const double RingLookBack = LetRingDecay * 4;
    /// <summary>The longest piece of a ringing string: short enough that its swing and ripple look smooth.</summary>
    private const float RingPiece = 0.22f;

    /// <summary>How a string rings this frame (along the neck from the nut).</summary>
    private struct StringRing
    {
        /// <summary>The swing (0: still).</summary>
        public float Swing;
        /// <summary>Where it starts to speak: the fret wire, the nut (or the capo).</summary>
        public float Start;
        /// <summary>A harmonic's still point (0: none).</summary>
        public float Node;
        /// <summary>The two motions' cosines now: the whole string swinging, and the ripple along it.</summary>
        public float Sway, Ripple;
    }

    /// <summary>The ring of each string this frame (set by <see cref="StringRings"/>, grown with the string count only).</summary>
    private StringRing[] _rings = new StringRing[8];

    /// <summary>How a string is drawn: still, as it is now, or one edge of its blur (the swing's reach on either side).</summary>
    private enum Vibration { None, Now, Above, Below }

    /// <summary>Works out how every string rings at <paramref name="time"/>, from the latest note struck on it.</summary>
    private void StringRings(ChartData chart, double time)
    {
        if (_rings.Length < chart.Strings) _rings = new StringRing[chart.Strings];
        Array.Clear(_rings);
        if (!Options.Ringing) return;
        Span<int> latest = stackalloc int[chart.Strings];
        Span<double> attack = stackalloc double[chart.Strings];
        latest.Fill(-1);
        for (var i = chart.FirstNote(time - RingLookBack); i < chart.Notes.Length; i++)
        {
            ref readonly var note = ref chart.Notes[i];
            if (note.Time > time) break;
            if ((uint)note.String >= (uint)latest.Length) continue;
            // A tied note keeps ringing from the attack that started the chain.
            var tied = latest[note.String] >= 0 && chart.Notes[latest[note.String]].Has(Technique.LinkNext);
            if (!tied) attack[note.String] = note.Time;
            latest[note.String] = i;
        }
        for (var s = 0; s < chart.Strings; s++)
        {
            if (latest[s] < 0) continue;
            ref readonly var note = ref chart.Notes[latest[s]];
            var envelope = RingEnvelope(note, attack[s], time);
            if (envelope <= 0.03) continue;
            ref var ring = ref _rings[s];
            ring.Swing = RingSwing * (float)envelope;
            var capo = FretScale.Wire(chart.Track.Capo);
            if (note.Has(Technique.Harmonic) && note.Fret > 0)
            {
                ring.Start = capo;
                ring.Node = FretScale.Wire(note.Fret);
            }
            else ring.Start = note.Fret > 0 ? FretScale.Wire(SoundingFret(note, time)) : capo;
            // Higher strings and shorter lengths swing faster (slowly enough to see: the eye can't follow the real one).
            var since = time - attack[s];
            var rate = 9 * Math.Pow(2, (s * 5 + Math.Max(0, note.Fret)) / 40.0);
            ring.Sway = (float)Math.Cos(since * rate * Math.Tau);
            ring.Ripple = (float)Math.Cos(since * rate * 1.7 * Math.Tau + 1);
        }
    }

    /// <summary>How hard a note rings at <paramref name="time"/>, 1 at its pluck: settling to a steady ring through the
    /// sustain, dying away after it.</summary>
    private static double RingEnvelope(in Note note, double attack, double time)
    {
        var strength = note.Has(Technique.Mute) ? 0.35 : note.Has(Technique.PalmMute) ? 0.55 : note.Has(Technique.Ghost) ? 0.6 : 1.0;
        var decay = note.Has(Technique.Mute) ? DeadDecay : note.Has(Technique.PalmMute) ? MutedDecay
            : note.Has(Technique.LetRing) ? LetRingDecay : RingDecay;
        // A dead or muted note doesn't hold its sustain.
        var end = note.Has(Technique.Mute) || note.Has(Technique.PalmMute) ? note.Time : note.Time + note.Sustain;
        double Held(double t) => 0.6 + 0.4 * Math.Exp(-Math.Max(0, t - attack) / 0.3);
        var envelope = time <= end ? Held(time) : Held(end) * Math.Exp(-(time - end) / decay);
        return strength * envelope;
    }

    /// <summary>The fret a note sounds from at <paramref name="time"/>: moved along by a slide (as its tail is).</summary>
    private static float SoundingFret(in Note note, double time)
    {
        var slideTo = note.SlideTarget;
        if (slideTo <= 0 || note.Sustain <= 0) return note.Fret;
        var e = (float)Easing.Slide(Math.Clamp((time - note.Time) / note.Sustain, 0, 1));
        return note.Fret + (slideTo - note.Fret) * e;
    }

    /// <summary>How far string <paramref name="s"/> is moved by its ring at <paramref name="along"/> (from the nut).</summary>
    private float Vibrated(int s, float along, Vibration how)
    {
        if (how == Vibration.None || (uint)s >= (uint)_rings.Length) return 0;
        ref readonly var ring = ref _rings[s];
        if (ring.Swing == 0 || along <= ring.Start || along >= FretScale.Bridge) return 0;
        // Still at both ends of the speaking length and at a harmonic's node, the far side of which swings the other way.
        var d = MathF.Min(along - ring.Start, FretScale.Bridge - along);
        var sign = 1f;
        if (ring.Node > ring.Start)
        {
            d = MathF.Min(d, MathF.Abs(along - ring.Node));
            if (along > ring.Node) sign = -1;
        }
        // Up to its full swing within a fret or so of a still point (on the highway's scale the bridge is far off, and
        // a true half sine would hardly move near the fret where the eye is), with a ripple running along it.
        var shape = 1 - MathF.Exp(-d / RingRise);
        var reach = ring.Swing * shape;
        return how switch
        {
            Vibration.Above => reach,
            Vibration.Below => -reach,
            _ => sign * reach * (0.75f * ring.Sway + 0.25f * MathF.Sin(MathF.Tau * d / RingRipple) * ring.Ripple),
        };
    }

    /// <summary>Whether string <paramref name="s"/> rings this frame.</summary>
    private bool Rings(int s) => (uint)s < (uint)_rings.Length && _rings[s].Swing != 0;
}
