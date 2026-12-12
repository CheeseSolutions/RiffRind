using RiffRind.Music;
using RiffRind.Songs;
using RiffRind.Songs.Sync;

namespace RiffRind.Tests.Tones;

/// <summary>
/// The smallest instrument there can be, for proving that nothing between a song and its score needs a guitar: a part
/// that is only pitches (no strings, no frets, no hands) and a judge that is told what was played instead of
/// listening. What a keyboard needs to bring is at least this (docs/adr/0019).
/// </summary>
public sealed class TonePart : Part
{
    public List<(double Time, double Length, int Pitch)> Notes { get; set; } = [];
    /// <summary>Chords the part names: tones struck together at a time, with a name ("" for none).</summary>
    public List<(double Time, string Name)> Named { get; set; } = [];

    private IEnumerable<(double Time, double Length, int Pitch)> Sorted => Notes.OrderBy(t => t.Time).ThenBy(t => t.Pitch);

    public override int NoteCount => Notes.Count;
    public override IEnumerable<double> NoteTimes => Sorted.Select(t => t.Time);
    public override double? Start => Notes.Count == 0 ? null : Notes.Min(t => t.Time);
    public override double End => Notes.Count == 0 ? 0 : Notes.Max(t => t.Time + t.Length);

    public override PartNote[] PitchNotes()
    {
        var together = Notes.GroupBy(t => t.Time).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        return [.. Sorted.Select(t => new PartNote(t.Time, t.Length)
        {
            Pitch = t.Pitch, Attack = t.Pitch, Traits = together.Contains(t.Time) ? NoteTraits.InChord : NoteTraits.None,
        })];
    }

    public override PartChord[] PitchChords() =>
        [.. Named.OrderBy(c => c.Time).Select(c => new PartChord(c.Time, [.. Sorted.Where(t => t.Time == c.Time).Select(t => t.Pitch)], c.Name, Muted: false))];

    public override Part Retimed(Retiming to) => RetimedInto(new TonePart
    {
        Notes = [.. Notes.Select(t => (to.Time(t.Time), to.Time(t.Time + t.Length) - to.Time(t.Time), t.Pitch))],
        Named = [.. Named.Select(c => (to.Time(c.Time), c.Name))],
    }, to);

    /// <summary>A song of this one part at 120 bpm.</summary>
    public Song AsSong(string title = "Tones") =>
        Song.Steady(new SongInfo { Title = title, Artist = "RiffRind", Format = "test", Length = Math.Ceiling(End / 2 + 1) * 2 }, this, 120, 4, (int)Math.Ceiling(End / 2 + 1) * 4);
}
