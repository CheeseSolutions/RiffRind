using Fretbuzz.Game;

namespace Fretbuzz.Views;

/// <summary>
/// Which frets the highway shows. A camera that follows every hand position of a chart pans and zooms at every
/// chord change, which is tiring to look at and makes some people sick. This one frames everything that is played
/// in the next few seconds and then stays put: it moves only when notes would come in outside the picture, glides
/// there without overshooting, and narrows the picture again only after the wider one has been unnecessary for a
/// while. Positions are fret wires: 0 is the nut, fret n lies between n − 1 and n. Nothing allocates.
/// </summary>
internal sealed class HighwayCamera
{
    /// <summary>How far ahead the notes are looked at (seconds of the chart).</summary>
    public const double Lookahead = 4;
    /// <summary>The fewest frets shown.</summary>
    public const float MinWidth = 4;
    /// <summary>Frets are kept in the picture together up to this width; a jump further than that moves the picture instead of widening it.</summary>
    public const float MaxKept = 9;
    /// <summary>How long the picture has to be wider than needed (by <see cref="Slack"/> frets) before it narrows (seconds).</summary>
    public const float NarrowAfter = 3;
    private const float Slack = 2;
    /// <summary>About how long a move takes (seconds; the smoothing time of a critically damped spring).</summary>
    private const float SmoothTime = 0.55f;

    private float _targetLow = float.NaN, _targetHigh;
    private float _center, _width, _centerSpeed, _widthSpeed;
    private float _looseFor;
    private double _lastTime = double.NaN;

    /// <summary>The middle of the picture and how many frets it spans, as shown now.</summary>
    public float Center => _center;
    public float Width => _width;
    /// <summary>The frets the picture is heading for.</summary>
    public (float Low, float High) Target => (_targetLow, _targetHigh);

    /// <summary>Every frame: <paramref name="time"/> is the chart time drawn, <paramref name="dt"/> the seconds since the last frame.</summary>
    public void Update(ChartData chart, double time, float dt)
    {
        var jumped = double.IsNaN(_lastTime) || Math.Abs(time - _lastTime) > 1.5; // the first frame, or a seek
        _lastTime = time;
        var any = Needed(chart, time, out var low, out var high);
        if (float.IsNaN(_targetLow))
        {
            if (!any) (low, high) = (0, MinWidth);
            (_targetLow, _targetHigh) = (low, high);
        }
        else if (any)
        {
            float unionLow = Math.Min(low, _targetLow), unionHigh = Math.Max(high, _targetHigh);
            if (low < _targetLow || high > _targetHigh)
            {
                // Notes come in outside the picture: widen it while that stays readable, else go to them.
                (_targetLow, _targetHigh) = unionHigh - unionLow <= MaxKept ? (unionLow, unionHigh) : (low, high);
                _looseFor = 0;
            }
            else if (_targetHigh - _targetLow - (high - low) >= Slack)
            {
                // Wider than needed: only when that lasts, so the picture doesn't breathe with the chart.
                _looseFor += dt;
                if (_looseFor >= NarrowAfter || jumped)
                {
                    (_targetLow, _targetHigh) = (low, high);
                    _looseFor = 0;
                }
            }
            else _looseFor = 0;
        }

        float center = (_targetLow + _targetHigh) / 2, width = _targetHigh - _targetLow;
        if (jumped)
        {
            (_center, _width, _centerSpeed, _widthSpeed) = (center, width, 0, 0);
            return;
        }
        _center = Smooth(_center, center, ref _centerSpeed, dt);
        _width = Smooth(_width, width, ref _widthSpeed, dt);
    }

    /// <summary>
    /// The frets the notes of the next <see cref="Lookahead"/> seconds need (and those still ringing): each fretted
    /// note's fret and where it slides to, and the hand position at every note, since open strings and chord frames
    /// are drawn across it. At least <see cref="MinWidth"/> frets, on the neck. False when no note is in sight.
    /// </summary>
    internal static bool Needed(ChartData chart, double time, out float low, out float high)
    {
        low = float.MaxValue;
        high = float.MinValue;
        var notes = chart.Notes;
        for (var i = chart.FirstNote(time); i < notes.Length; i++)
        {
            ref readonly var note = ref notes[i];
            if (note.Time > time + Lookahead) break;
            if (note.Time + note.Sustain < time - 0.25) continue;
            if (note.Fret > 0)
            {
                low = Math.Min(low, note.Fret - 1);
                high = Math.Max(high, note.Fret);
                var slide = Math.Max(note.SlideTo, note.UnpitchedSlideTo);
                if (slide > 0)
                {
                    low = Math.Min(low, slide - 1);
                    high = Math.Max(high, slide);
                }
            }
            if (chart.HandAt(note.Time) is { } hand)
            {
                low = Math.Min(low, hand.Fret - 1);
                high = Math.Max(high, hand.Fret - 1 + Math.Max(1, hand.Width));
            }
        }
        if (low > high) return false;
        // At least the smallest picture, around what is needed, without leaving the neck.
        var missing = MinWidth - (high - low);
        if (missing > 0)
        {
            low -= missing / 2;
            high += missing / 2;
        }
        if (low < 0) (low, high) = (0, high - low);
        return true;
    }

    /// <summary>A critically damped spring towards <paramref name="target"/>: eases in and out and doesn't overshoot.</summary>
    private static float Smooth(float current, float target, ref float speed, float dt)
    {
        if (dt <= 0) return current;
        var omega = 2 / SmoothTime;
        var x = omega * dt;
        var exp = 1 / (1 + x + 0.48f * x * x + 0.235f * x * x * x);
        var change = current - target;
        var temp = (speed + omega * change) * dt;
        speed = (speed - omega * temp) * exp;
        var result = target + (change + temp) * exp;
        // Never past the target.
        if (target - current > 0 == result > target)
        {
            result = target;
            speed = 0;
        }
        return result;
    }
}
