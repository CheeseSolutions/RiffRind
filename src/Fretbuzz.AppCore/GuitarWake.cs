namespace Fretbuzz.AppCore;

/// <summary>
/// The switch for the guitar as a controller (ADR 0013): someone with a guitar in their lap plays without meaning
/// to press buttons, so the controls fall asleep when no button was pressed with the guitar for a while, and can be
/// put to sleep by hand. They wake up from the guitar itself: the lowest open string, the highest, the lowest
/// again, within two seconds. One thread (the UI's).
/// </summary>
public sealed class GuitarWake
{
    /// <summary>Without a guitar press for this long, the controls fall asleep.</summary>
    public const double SleepAfterSeconds = 20;
    /// <summary>The three plucks of the wake-up have to fit into this.</summary>
    public const double GestureSeconds = 2;

    private readonly double[] _first = new double[Audio.Engine.EngineAbi.MaxInputs];
    private readonly int[] _step = new int[Audio.Engine.EngineAbi.MaxInputs];
    private double _lastPress;

    /// <summary>Plucks press buttons.</summary>
    public bool Awake { get; private set; } = true;

    /// <summary>Switches by hand (a key): asleep stays asleep until woken, awake starts its time again.</summary>
    public void Toggle(double now)
    {
        Awake = !Awake;
        _lastPress = now;
        Array.Clear(_step);
    }

    /// <summary>The guitars couldn't press buttons until now (a song, the tuner): the time starts again, so they can right after.</summary>
    public void Rest(double now) => _lastPress = now;

    /// <summary>Every frame: falls asleep when nothing was pressed for a while.</summary>
    public void Update(double now)
    {
        if (Awake && now - _lastPress > SleepAfterSeconds) Awake = false;
    }

    /// <summary>
    /// A seat plucked an open string (0 = lowest). Returns whether it presses a button: true while awake; while
    /// asleep it only counts towards the wake-up, and the pluck that completes it wakes the controls without
    /// pressing anything.
    /// </summary>
    public bool Pluck(int seat, int stringIndex, int stringCount, double now)
    {
        if (Awake)
        {
            _lastPress = now;
            return true;
        }
        if ((uint)seat >= (uint)_step.Length || stringCount < 2) return false;
        var lowest = stringIndex == 0;
        var highest = stringIndex == stringCount - 1;
        if (_step[seat] > 0 && now - _first[seat] > GestureSeconds) _step[seat] = 0;
        switch (_step[seat])
        {
            case 0 when lowest:
                _step[seat] = 1;
                _first[seat] = now;
                break;
            case 1 when highest:
                _step[seat] = 2;
                break;
            case 2 when lowest:
                Awake = true;
                _lastPress = now;
                Array.Clear(_step);
                break;
            default:
                // Anything else starts over; a low string may be the start of the next try.
                _step[seat] = lowest ? 1 : 0;
                _first[seat] = now;
                break;
        }
        return false;
    }
}
