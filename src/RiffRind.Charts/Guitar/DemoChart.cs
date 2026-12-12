using RiffRind.Music;
using RiffRind.Music.Guitar;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;

namespace RiffRind.Charts.Guitar;

/// <summary>
/// A short song made in code that shows what the highway can draw, one technique after the other: a chord, a barre,
/// a bend, a pre-bend, a slide, vibrato, harmonics, dead notes, hammer-ons, taps, a scale run, palm mutes, bends that
/// take little and much of the hand (docs/string-forces.md), soft and hard strokes, the tremolo bar. The look
/// settings' preview loops it, and the catalog of stills (tools/RiffRind.Shots) is taken from it: no song of the
/// player's is needed. It has no audio.
/// </summary>
public static class DemoChart
{
    /// <summary>A passage of the demo: its name, when it starts, and a moment that shows it well.</summary>
    public sealed record Scene(string Id, string Name, double Start, double Still);

    public static IReadOnlyList<Scene> Scenes { get; } =
    [
        new("chord", "Open chord", 1, 2.2), new("barre", "Barre chord", 5, 6.2), new("bend", "Bend", 9, 10.3),
        new("prebend", "Pre-bend", 13, 13.4), new("slide", "Slide", 17, 18.0), new("vibrato", "Vibrato", 21, 22.1),
        new("harmonic", "Harmonics", 25, 25.6), new("dead", "Dead notes", 29, 30.03), new("hammer", "Hammer-ons", 33, 33.62),
        new("tap", "Tapping", 37, 37.65), new("scale", "Scale run", 41, 42.6), new("palm", "Palm mutes", 46, 47.08),
        new("fingers", "Fingerstyle", 51, 52.0), new("hybrid", "Hybrid picking", 56, 56.6),
        new("lightbend", "Light bend", 61, 62.0), new("heavybend", "Heavy bend", 65, 66.2), new("doublebend", "Double-stop bend", 69, 70.2),
        new("accents", "Soft and hard strokes", 73, 74.5), new("bar", "Tremolo bar", 78, 79.6),
        new("barpick", "Tremolo bar while picking", 83, 83.72),
    ];

    /// <summary>How long the demo is; it can be looped.</summary>
    public const double Length = 86;

    public static Scene SceneOf(string id) => Scenes.First(s => s.Id == id);

    /// <summary>
    /// The demo for an instrument with <paramref name="strings"/> strings (4 to 8): written for a guitar's six, moved
    /// onto the highest strings of a longer neck; a bass plays what fits its four.
    /// </summary>
    public static Song Build(int strings = 6)
    {
        strings = Math.Clamp(strings, 4, 8);
        var shift = strings - 6;
        var tuning = TuningPresets.StandardPitches(strings <= 5 ? Instrument.Bass : Instrument.Guitar, strings);
        var track = new GuitarPart
        {
            Name = strings <= 5 ? "Bass" : "Lead",
            Role = strings <= 5 ? PartRole.Bass : PartRole.Lead,
            Instrument = strings <= 5 ? Instrument.Bass : Instrument.Guitar,
            Tuning = tuning,
        };
        var notes = track.Notes;
        void Add(double time, int s, int fret, double sustain = 0, Technique techniques = Technique.None, int slideTo = -1, BendPoint[]? bend = null, int chord = -1)
        {
            if (s + shift < 0) return;
            notes.Add(new GuitarNote(time, s + shift, fret)
            {
                Sustain = sustain,
                Techniques = techniques,
                SlideTo = slideTo,
                Bend = bend,
                MaxBend = bend is null ? 0 : bend.Max(b => b.Semitones),
                Chord = chord,
            });
        }
        void Strum(double time, string name, int[] frets, int[] fingers, double sustain, Technique techniques = Technique.None)
        {
            var shape = new int[strings];
            var finger = new int[strings];
            Array.Fill(shape, -1);
            Array.Fill(finger, -1);
            var any = false;
            for (var s = 0; s < 6; s++)
            {
                if (s + shift < 0 || frets[s] < 0) continue;
                shape[s + shift] = frets[s];
                finger[s + shift] = fingers[s];
                any = true;
            }
            if (!any) return;
            var index = track.Shapes.FindIndex(x => x.Name == name);
            if (index < 0) { index = track.Shapes.Count; track.Shapes.Add(new ChordShape(name, shape, finger)); }
            var style = (techniques.HasFlag(Technique.PalmMute) ? ChordStyle.PalmMute : 0) | (techniques.HasFlag(Technique.Mute) ? ChordStyle.Mute : 0);
            track.Chords.Add(new Chord(time, index, style, sustain));
            for (var s = 0; s < 6; s++)
                if (frets[s] >= 0) Add(time, s, frets[s], sustain, techniques, chord: track.Chords.Count - 1);
        }
        double At(string id) => SceneOf(id).Start;

        // An open A minor, then an A major barre at the fifth fret.
        Strum(At("chord"), "Am", [-1, 0, 2, 2, 1, 0], [-1, -1, 2, 3, 1, -1], 2.6);
        track.HandPositions.Add(new HandPosition(0, 1, 4));
        Strum(At("barre"), "A", [5, 7, 7, 6, 5, 5], [1, 3, 4, 2, 1, 1], 2.6);
        track.HandPositions.Add(new HandPosition(At("barre") - 1, 5, 4));

        // A whole-step bend, held; then one bent before it is struck, and let down.
        var t = At("bend");
        Add(t, 3, 7, 2.6, bend: [new(t + 0.6, 2), new(t + 2.6, 2)]);
        t = At("prebend");
        Add(t, 3, 9, 2.4, bend: [new(t, 2), new(t + 1.0, 2), new(t + 2.0, 0)]);
        track.HandPositions.Add(new HandPosition(At("prebend") - 1, 7, 4));

        // A slide up four frets, a note with vibrato.
        Add(At("slide"), 2, 5, 2.0, slideTo: 9);
        track.HandPositions.Add(new HandPosition(At("slide") - 1, 5, 4));
        Add(At("vibrato"), 4, 8, 2.6, Technique.Vibrato);

        // Natural harmonics over the twelfth fret, one after the other, ringing on.
        t = At("harmonic");
        track.HandPositions.Add(new HandPosition(t - 1, 9, 4));
        for (var k = 0; k < 3; k++) Add(t + 0.4 * k, 3 + k, 12, 2.4 - 0.4 * k, Technique.Harmonic | Technique.LetRing);

        // Dead notes, then hammer-ons and pull-offs.
        t = At("dead");
        track.HandPositions.Add(new HandPosition(t - 1, 5, 4));
        for (var k = 0; k < 4; k++)
        {
            Add(t + 0.5 * k, 2, 7, 0, Technique.Mute);
            Add(t + 0.5 * k, 3, 7, 0, Technique.Mute);
        }
        t = At("hammer");
        for (var k = 0; k < 6; k++)
            Add(t + 0.5 * k, 3, k % 2 == 0 ? 5 : 7, 0.45, k == 0 ? 0 : k % 2 == 0 ? Technique.PullOff : Technique.HammerOn);

        // Tapping: the picking hand's finger at the twelfth fret, pulled off to the fretted note.
        t = At("tap");
        for (var k = 0; k < 6; k++)
            Add(t + 0.5 * k, 4, k % 2 == 0 ? 5 : 12, 0.45, k == 0 ? 0 : k % 2 == 0 ? Technique.PullOff : Technique.Tap);

        // A minor pentatonic at the fifth fret, up and back.
        t = At("scale");
        (int String, int Fret)[] run = [(0, 5), (0, 8), (1, 5), (1, 7), (2, 5), (2, 7), (3, 5), (3, 7), (4, 5), (4, 8), (5, 5), (5, 8), (5, 5), (4, 8), (4, 5), (3, 7)];
        for (var k = 0; k < run.Length; k++) Add(t + 0.25 * k, run[k].String, run[k].Fret, 0.22);

        // Palm-muted power chords.
        t = At("palm");
        for (var k = 0; k < 6; k++) Strum(t + 0.5 * k, "A5", [5, 7, 7, -1, -1, -1], [1, 3, 4, -1, -1, -1], 0.3, Technique.PalmMute);

        // Fingerstyle over a C chord: the thumb alternates on two bass strings, index and middle fill in above
        // (the plucking fingers are the chart's: the hand puts its pick away for them).
        t = At("fingers");
        (int String, int Fret, Pluck With)[] pattern = [(1, 3, Pluck.Thumb), (3, 0, Pluck.Index), (2, 2, Pluck.Thumb), (4, 1, Pluck.Middle)];
        for (var k = 0; k < 12; k++)
        {
            var (s, fret, with) = pattern[k % 4];
            if (s + shift < 0) continue;
            notes.Add(new GuitarNote(t + 0.25 * k, s + shift, fret) { Sustain = 0.4, Techniques = Technique.LetRing, Pluck = with });
            // (Every other bar starts with a pinch: thumb and middle finger together.)
            if (k % 8 == 0) notes.Add(new GuitarNote(t + 0.25 * k, 4 + shift, 1) { Sustain = 0.4, Techniques = Technique.LetRing, Pluck = Pluck.Middle });
        }

        // Hybrid picking: the pick takes a bass note, the middle and ring finger the two strings above a gap
        // (the pick's strokes are the chart's: the hand keeps its pick).
        t = At("hybrid");
        var low = Math.Max(0, 1 + shift);
        for (var k = 0; k < 6; k++)
        {
            var at = t + 0.3 * k;
            notes.Add(new GuitarNote(at, low, 3) { Stroke = Stroke.Down, Sustain = 0.25 });
            if (k % 2 == 0) continue;
            notes.Add(new GuitarNote(at, 4 + shift, 1) { Sustain = 0.25 });
            notes.Add(new GuitarNote(at, 5 + shift, 0) { Sustain = 0.25 });
        }

        // What the strings ask of the hand: a quarter tone on the G (a finger's own, the thumb stays behind the neck),
        // a minor third on the top string (fingers behind it, the thumb hooked over), two strings bent together.
        t = At("lightbend");
        track.HandPositions.Add(new HandPosition(t - 1, 10, 4));
        Add(t, 3, 12, 2.6, bend: [new(t + 0.5, 0.5), new(t + 2.6, 0.5)]);
        t = At("heavybend");
        Add(t, 5, 12, 2.6, bend: [new(t + 0.7, 3), new(t + 2.6, 3)]);
        t = At("doublebend");
        Add(t, 3, 12, 2.6, bend: [new(t + 0.6, 2), new(t + 2.6, 2)]);
        Add(t, 4, 12, 2.6, bend: [new(t + 0.6, 1), new(t + 2.6, 1)]);

        // The same note soft, plain and hard, twice: a ghost note, an ordinary stroke, an accent.
        t = At("accents");
        track.HandPositions.Add(new HandPosition(t - 1, 5, 4));
        for (var k = 0; k < 6; k++)
            Add(t + 0.5 * k, 2, 7, 0.45, (k % 3) switch { 0 => Technique.Ghost, 2 => Technique.Accent, _ => Technique.None });

        // The tremolo bar (docs/whammy.md): a long note dived a fourth and let back up (the hand leaves the strings
        // for the bar); then, a scene of its own, a dip on each of three picked notes (the hand holds the bar while it
        // plays).
        t = At("bar");
        var bar = new List<BendPoint[]>();
        Add(t, 3, 7, 3.2);
        bar.Add([new(t + 0.65, 0), new(t + 1.55, -5), new(t + 2.05, -5), new(t + 2.95, 0)]);
        t = At("barpick");
        for (var k = 0; k < 3; k++)
        {
            var at = t + 0.5 * k;
            Add(at, 3, 7, 0.45);
            bar.Add([new(at + 0.08, 0), new(at + 0.22, -1), new(at + 0.4, 0)]);
        }
        track.Bar = new GuitarBar(bar);

        notes.Sort(static (a, b) => a.Time != b.Time ? a.Time.CompareTo(b.Time) : a.String.CompareTo(b.String));
        var info = new SongInfo { Title = "RiffRind demo", Artist = "RiffRind", Length = Length, Format = "demo" };
        var song = Song.Steady(info, track, 120, 4, (int)Math.Floor(Length / 0.5) + 1);
        for (var i = 0; i < Scenes.Count; i++)
            song.Sections.Add(new Section(Scenes[i].Name, i == 0 ? 0 : Scenes[i].Start - 0.5, i + 1 < Scenes.Count ? Scenes[i + 1].Start - 0.5 : Length));
        return song;
    }
}
