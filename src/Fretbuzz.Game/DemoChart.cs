using Fretbuzz.Music;
using Fretbuzz.Songs;

namespace Fretbuzz.Game;

/// <summary>
/// A short song made in code that shows what the highway can draw, one technique after the other: a chord, a barre,
/// a bend, a pre-bend, a slide, vibrato, harmonics, dead notes, hammer-ons, taps, a scale run, palm mutes. The look
/// settings' preview loops it, and the catalog of stills (tools/Fretbuzz.Shots) is taken from it: no song of the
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
    ];

    /// <summary>How long the demo is; it can be looped.</summary>
    public const double Length = 50;

    public static Scene SceneOf(string id) => Scenes.First(s => s.Id == id);

    /// <summary>
    /// The demo for an instrument with <paramref name="strings"/> strings (4 to 8): written for a guitar's six, moved
    /// onto the highest strings of a longer neck; a bass plays what fits its four.
    /// </summary>
    public static Song Build(int strings = 6)
    {
        strings = Math.Clamp(strings, 4, 8);
        var shift = strings - 6;
        int[] tuning = strings switch
        {
            4 => [28, 33, 38, 43],
            5 => [23, 28, 33, 38, 43],
            7 => [35, 40, 45, 50, 55, 59, 64],
            8 => [30, 35, 40, 45, 50, 55, 59, 64],
            _ => [40, 45, 50, 55, 59, 64],
        };
        var track = new Track
        {
            Name = strings <= 5 ? "Bass" : "Lead",
            Role = strings <= 5 ? TrackRole.Bass : TrackRole.Lead,
            Instrument = strings <= 5 ? Instrument.Bass : Instrument.Guitar,
            Tuning = tuning,
        };
        var notes = track.Notes;
        void Add(double time, int s, int fret, double sustain = 0, Technique techniques = Technique.None, int slideTo = -1, BendPoint[]? bend = null, int chord = -1)
        {
            if (s + shift < 0) return;
            notes.Add(new Note(time, s + shift, fret)
            {
                Sustain = sustain, Techniques = techniques | (chord >= 0 ? Technique.ChordNote : 0), SlideTo = slideTo, Bend = bend,
                MaxBend = bend is null ? 0 : bend.Max(b => b.Semitones), Chord = chord,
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

        notes.Sort(static (a, b) => a.Time != b.Time ? a.Time.CompareTo(b.Time) : a.String.CompareTo(b.String));
        var song = new Song { Info = new SongInfo { Title = "Fretbuzz demo", Artist = "Fretbuzz", Length = Length, Format = "demo" }, Tracks = [track] };
        for (var beat = 0; beat * 0.5 <= Length; beat++) song.Beats.Add(new Beat(beat * 0.5, beat % 4 == 0 ? beat / 4 + 1 : -1));
        song.Tempos.Add(new TempoChange(0, 120));
        song.TimeSignatures.Add(new TimeSignature(0, 4, 4));
        for (var i = 0; i < Scenes.Count; i++)
            song.Sections.Add(new Section(Scenes[i].Name, i == 0 ? 0 : Scenes[i].Start - 0.5, i + 1 < Scenes.Count ? Scenes[i + 1].Start - 0.5 : Length));
        return song;
    }
}
