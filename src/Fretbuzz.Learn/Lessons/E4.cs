namespace Fretbuzz.Learn.Lessons;

/// <summary>
/// E4.1, transcribing a riff (docs/learn.md §4): from a song's own audio, slowed down, with the notes hidden; the score
/// says how close the player got, and the pause menu shows the chart to compare.
/// </summary>
internal static class E4
{
    public static IReadOnlyList<Step> Transcribe(LessonBuilder b) =>
    [
        b.Read("how", "Working it out",
            "Transcribing is finding a part from the recording alone. Go a little at a time:\n\n" +
            "1. Loop a short stretch: two bars or less, slowed down until you can sing it.\n" +
            "2. Find the first note: hum it, then look for it on the {low} and {s1} strings, low on the neck, where riffs live.\n" +
            "3. From there each next note is a step: up or down, a little or more (the melodies of E3.3).\n" +
            "4. Then the rhythm: which notes fall on the beat, which between.\n" +
            "5. Play along with the recording: when your {instrument} blends into it, you have it."),
        b.Read("fretbuzz", "In Fretbuzz",
            "Choose a riff below. It opens in practice at 70 % speed with the notes hidden: the highway shows the neck and the " +
            "beat, nothing else. Pick the stretch to loop at the top, slow it down more if you need to.\n\n" +
            "The score still counts every note you play right, hidden or not: when it climbs, you're close. When you think you " +
            "have it, pause and choose Show the notes to compare with the chart."),
    ];
}
