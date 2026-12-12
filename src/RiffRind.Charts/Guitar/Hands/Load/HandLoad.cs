using RiffRind.Music.Guitar;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;

namespace RiffRind.Charts.Guitar.Hands;

/// <summary>
/// What the strings ask of the fretting hand through a part, in newtons (docs/string-forces.md): for every bent or
/// shaken note the sideways force its string pushes back with (<see cref="StringForces"/>), who holds it (the finger,
/// the fingers standing behind it, the thumb hooked over the neck) and how hard that is for the hand
/// (<see cref="HandStrength"/>). The plan reads it to choose fingers, helpers and the grip; the hand's motion reads
/// it per frame (<see cref="ForceAt"/>, <see cref="EffortAt"/>: no state, nothing allocated).
/// </summary>
public sealed class HandLoad
{
    private readonly GuitarNote[] _notes;
    private readonly sbyte[] _fingers, _helpers;
    private readonly float[] _peak, _together;
    private readonly bool _hooks;

    public StringForces Forces { get; }
    public HandStrength Strength { get; }

    internal HandLoad(GuitarNote[] notes, Fingering fingering, StringForces forces)
    {
        _notes = notes;
        Forces = forces;
        Strength = HandStrength.Of(fingering.Reach.Size);
        _hooks = fingering.Style.ThumbOver;
        _fingers = fingering.Fingers.ToArray();
        _helpers = new sbyte[notes.Length];
        _peak = new float[notes.Length];
        _together = new float[notes.Length];
        for (var i = 0; i < notes.Length; i++) _peak[i] = (float)Peak(forces, notes[i]);
        // Strings bent together: what one finger has under it (a chart's one finger across two strings), and what
        // the whole hand pushes at once (a finger each).
        for (var i = 0; i < notes.Length; i++)
        {
            if (_peak[i] <= 0) continue;
            var (own, all) = (0f, 0f);
            for (var j = i; j >= 0 && notes[i].Time - notes[j].Time <= GuitarChart.Together; j--) Add(j);
            for (var j = i + 1; j < notes.Length && notes[j].Time - notes[i].Time <= GuitarChart.Together; j++) Add(j);
            (_peak[i], _together[i]) = (own, all);

            void Add(int j)
            {
                var force = (float)Peak(forces, notes[j]);
                all += force;
                if (_fingers[j] == _fingers[i] && notes[j].Fret == notes[i].Fret) own += force;
            }
        }
    }

    /// <summary>How far a note's string is pushed at most, in semitones: its bend, or a vibrato's depth.</summary>
    public static double Most(in GuitarNote note) =>
        note.Fret <= 0 ? 0 : note.MaxBend > 0 ? note.MaxBend : note.Has(Technique.Vibrato) ? GuitarNote.VibratoDepth : 0;

    /// <summary>The most a note's string pushes back with while it is bent or shaken.</summary>
    public static double Peak(StringForces forces, in GuitarNote note) => forces.BendForce(note.String, note.Fret, Most(note));

    /// <summary>The most the finger of note <paramref name="note"/> holds sideways for it (every string it bends with it).</summary>
    public double Peak(int note) => _peak[note];

    /// <summary>The fretting finger of the note (1 to 4), 0 or less: none that bends.</summary>
    private int Finger(int note) => _fingers[note];

    /// <summary>How many fingers the note's finger wants behind it for the bend.</summary>
    public int HelpersWanted(int note) => Finger(note) < 2 ? 0 : Strength.HelpersFor(_peak[note], Finger(note), Finger(note) - 1);

    /// <summary>How many it has (the plan's: <see cref="HandIntent"/> gives it the free ones).</summary>
    public int Helpers(int note) => _helpers[note];
    /// <summary>The hold that starts with <paramref name="note"/> and lasts <paramref name="until"/> has
    /// <paramref name="helpers"/> fingers behind it: for every note its finger plays on that string meanwhile.</summary>
    internal void Helped(int note, int helpers, double until)
    {
        for (var i = note; i < _notes.Length && _notes[i].Time < until; i++)
            if (_notes[i].String == _notes[note].String && _fingers[i] == _fingers[note]) _helpers[i] = (sbyte)helpers;
    }

    /// <summary>
    /// How far the thumb is hooked over the neck for the note (0 behind it, 1 right over): by what the whole hand
    /// pushes at once, where the school has the thumb come over at all.
    /// </summary>
    public float Hook(int note) => _hooks && _peak[note] > 0 ? (float)Strength.Hook(_together[note]) : 0;

    /// <summary>The sideways force on the note's string at <paramref name="time"/>.</summary>
    public double ForceAt(int note, double time)
    {
        ref readonly var n = ref _notes[note];
        if (_peak[note] <= 0) return 0;
        return Forces.BendForce(n.String, n.FretAt(time), n.BendAt(time) + GuitarNote.VibratoDepth * n.VibratoAt(time));
    }

    /// <summary>How hard holding the note's string is at <paramref name="time"/> for the fingers on it.</summary>
    public double EffortAt(int note, double time) =>
        Finger(note) < 1 ? 0 : ForceAt(note, time) / Strength.BendCapacity(Finger(note), _helpers[note], Hook(note));

    /// <summary>What a finger lying on <paramref name="across"/> strings beyond <paramref name="string"/> at
    /// <paramref name="fret"/> presses with, against what it has (<paramref name="finger"/> 1 to 4).</summary>
    public double PressEffort(int finger, float @string, float across, float fret)
    {
        var force = 0.0;
        for (var s = (int)MathF.Round(@string); s <= (int)MathF.Round(@string + across) && s < Forces.Strings; s++) force += Forces.PressForce(Math.Max(0, s), fret);
        return Strength.PressEffort(force, finger);
    }
}
