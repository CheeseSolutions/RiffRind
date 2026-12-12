using RiffRind.Formats.Wav;
using RiffRind.Learn;
using RiffRind.Learn.Guitar;
using RiffRind.Play.Takes;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;
using RiffRind.Synth;

namespace RiffRind.AppCore.Tests;

public sealed class LessonTakeTests
{
    private const int Rate = 48000;

    /// <summary>A "take" of <paramref name="played"/> (the synthesized guitar) recorded from <paramref name="lead"/> seconds before chart time 0, with its sidecar.</summary>
    private static string Record(string folder, GuitarPart played, double lead)
    {
        var samples = PartSynth.Render(played, 0, played.Notes.Max(n => n.Time + n.Sustain) + 0.5, Rate);
        var path = Path.Combine(folder, "take.wav");
        using (var w = new WavWriter(path, 1, Rate)) w.Write([.. new float[(int)(lead * Rate)], .. samples]);
        new TakeSidecar
        {
            SongPath = "lesson:test",
            Track = played.Name,
            SampleRate = Rate,
            Anchors = [(0.0, (long)(lead * Rate)), (10.0, (long)((lead + 10) * Rate))],
        }.Write(TakeSidecar.PathFor(path));
        return path;
    }

    [Fact]
    public void A_take_is_mapped_to_the_chart_and_its_bends_measured()
    {
        var folder = Directory.CreateTempSubdirectory("riffrind-take").FullName;
        try
        {
            var chart = GuitarContext.Standard.Phrase(70);
            for (var k = 0; k < 3; k++) chart.Note(k * 3, 3, 7, 2, 3).Bend((0, 0), (0.5, 2), (1.8, 2));
            var song = chart.Build("t", "");
            // The player bends a quarter step short.
            var played = new GuitarPart { Name = "Lead", Tuning = song.GuitarParts()[0].Tuning };
            played.Notes.AddRange(song.GuitarParts()[0].Notes.Select(n => n with { Bend = [.. n.Bend!.Select(p => p with { Semitones = p.Semitones * 0.75 })], MaxBend = 1.5 }));
            var take = LessonTake.Load(Record(folder, played, 0.7))!;
            Assert.Equal(0.7 + 1.5, take.At(1.5), 3);
            var report = take.Measure(song.GuitarParts()[0]);
            Assert.Equal(3, report.Bends!.Count);
            Assert.InRange(report.Bends.MeanCents, -65, -35);
            Assert.True(take.Stretch(0, 5).Length > 4 * Rate);
        }
        finally { Directory.Delete(folder, true); }
    }
}
