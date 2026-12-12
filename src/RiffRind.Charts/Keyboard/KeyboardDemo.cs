using RiffRind.Songs;
using RiffRind.Songs.Keyboard;

namespace RiffRind.Charts.Keyboard;

/// <summary>
/// A short song for a keyboard made in code, one kind of passage after the other: a scale, chords, both hands, held
/// notes, a quick run, black keys, soft and hard notes. Something to play before any file is imported, and what the
/// catalog of stills (tools/RiffRind.Shots) is taken from. It stays within the two octaves and a third the
/// computer's key rows reach (C3 to E5) and has no audio.
/// </summary>
public static class KeyboardDemo
{
    /// <summary>A passage of the demo: its name, when it starts, and a moment that shows it well.</summary>
    public sealed record Scene(string Id, string Name, double Start, double Still);

    public static IReadOnlyList<Scene> Scenes { get; } =
    [
        new("scale", "Scale", 2, 3.6), new("chords", "Chords", 8, 9.1), new("hands", "Both hands", 17, 18.3),
        new("held", "Held notes", 26, 27.4), new("run", "Quick run", 33, 33.8), new("black", "Black keys", 38, 39.3),
        new("accents", "Soft and hard", 44, 45.3),
    ];

    /// <summary>How long the demo is; it can be looped.</summary>
    public const double Length = 50;
    public const double Bpm = 120;
    private const double Beat = 60 / Bpm;
    /// <summary>Middle C (MIDI).</summary>
    private const int C4 = 60;

    public static Scene SceneOf(string id) => Scenes.First(s => s.Id == id);

    public static Song Build()
    {
        var part = new KeyboardPart { Name = "Keys" };
        var notes = part.Notes;
        void Add(double time, int pitch, double beats, KeyHand hand = KeyHand.Right, int velocity = KeyboardNote.Usual) =>
            notes.Add(new KeyboardNote(time, beats * Beat * Legato, pitch, velocity, hand));
        void Chord(double time, string name, double beats, KeyHand hand, params int[] pitches)
        {
            foreach (var p in pitches) Add(time, p, beats, hand);
            part.ChordNames.Add((time, name));
        }
        static double At(string id) => SceneOf(id).Start;

        // C major up and down, a key a beat then two.
        int[] major = [0, 2, 4, 5, 7, 9, 11, 12];
        var t = At("scale");
        for (var k = 0; k < 8; k++) Add(t + k * Beat / 2, C4 + major[k], 0.5);
        for (var k = 0; k < 4; k++) Add(t + (8 + k) * Beat / 2, C4 + major[7 - 2 * k], 0.5);

        // I-IV-V-I in the right hand, two beats each, twice.
        t = At("chords");
        (string Name, int[] Keys)[] changes = [("C", [60, 64, 67]), ("F", [60, 65, 69]), ("G", [59, 62, 67]), ("C", [60, 64, 67])];
        for (var k = 0; k < 8; k++) Chord(t + k * 2 * Beat, changes[k % 4].Name, 2, KeyHand.Right, changes[k % 4].Keys);

        // The left hand walks roots and fifths under a tune in the right.
        t = At("hands");
        int[] bass = [48, 55, 53, 55, 48, 55, 55, 48];
        int[] tune = [64, 62, 60, 62, 64, 64, 64, -1, 62, 62, 62, -1, 64, 67, 67, -1];
        for (var k = 0; k < bass.Length; k++) Add(t + k * 2 * Beat, bass[k], 2, KeyHand.Left);
        for (var k = 0; k < tune.Length; k++)
            if (tune[k] >= 0) Add(t + k * Beat, tune[k], tune[(k + 1) % tune.Length] < 0 ? 2 : 1);

        // A fifth held in the left hand while the right moves over it.
        t = At("held");
        Add(t, 48, 8, KeyHand.Left);
        Add(t, 55, 8, KeyHand.Left);
        int[] over = [72, 71, 67, 64, 65, 67, 72];
        for (var k = 0; k < over.Length; k++) Add(t + k * Beat, over[k], k == over.Length - 1 ? 2 : 1);

        // Four keys a beat, up two octaves of the scale and back.
        t = At("run");
        var run = new List<int>();
        for (var k = 0; k < 15; k++) run.Add(48 + 12 * (k / 7) + major[k % 7]);
        for (var k = 13; k >= 0; k--) run.Add(48 + 12 * (k / 7) + major[k % 7]);
        for (var k = 0; k < run.Count; k++) Add(t + k * Beat / 4, run[k], 0.25, run[k] < C4 ? KeyHand.Left : KeyHand.Right);

        // The black keys' pentatonic, then both neighbours of a white key.
        t = At("black");
        int[] black = [61, 63, 66, 68, 70, 68, 66, 63, 61];
        for (var k = 0; k < black.Length; k++) Add(t + k * Beat / 2, black[k], 0.5);
        Add(t + 5 * Beat, 63, 1);
        Add(t + 6 * Beat, 64, 1);
        Add(t + 7 * Beat, 66, 1);

        // The same key soft, plain and hard, twice, then a chord of each.
        t = At("accents");
        int[] force = [Soft, KeyboardNote.Usual, Hard];
        for (var k = 0; k < 6; k++) Add(t + k * Beat, 67, 0.9, KeyHand.Right, force[k % 3]);
        for (var k = 0; k < 2; k++)
            foreach (var p in changes[0].Keys) Add(t + (6 + 2 * k) * Beat, p, 2, KeyHand.Right, k == 0 ? Soft : Hard);

        var info = new SongInfo { Title = "Keyboard demo", Artist = "RiffRind", Length = Length, Format = "demo" };
        var song = Song.Steady(info, part, Bpm, 4, (int)Math.Floor(Length / Beat) + 1);
        for (var i = 0; i < Scenes.Count; i++)
            song.Sections.Add(new Section(Scenes[i].Name, i == 0 ? 0 : Scenes[i].Start - Beat, i + 1 < Scenes.Count ? Scenes[i + 1].Start - Beat : Length));
        return song;
    }

    /// <summary>How much of its written length a key is held: the rest is the hand moving on.</summary>
    private const double Legato = 0.92;
    /// <summary>The velocities of the soft and the hard notes.</summary>
    private const int Soft = 40, Hard = 120;
}
