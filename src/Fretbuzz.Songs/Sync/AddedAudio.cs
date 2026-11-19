using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fretbuzz.Songs.Sync;

/// <summary>
/// Music the user added to a chart that came without any (a Guitar Pro tab and the album's track): the audio file
/// and where the chart's bars are in it.
/// </summary>
public sealed record AddedAudio
{
    /// <summary>The audio file: relative to the chart's folder when it is in or under it, else a full path.</summary>
    public string File { get; set; } = "";
    /// <summary>
    /// How far the recording sounds from the chart, in semitones (-1: the band tuned down to E♭ for it). The song's
    /// parts get it as their cent offset, so that the player tunes to the recording and detection listens there.
    /// </summary>
    public int Semitones { get; set; }
    /// <summary>The sync points as [chart seconds, audio seconds] pairs (see <see cref="SyncMap"/>).</summary>
    public List<double[]> Points { get; set; } = [];

    [JsonIgnore]
    public SyncMap Map => new(Points.Where(p => p.Length == 2).Select(p => new SyncPoint(p[0], p[1])));

    public static AddedAudio From(string chartPath, string audioPath, SyncMap map, int semitones) => new()
    {
        File = Relative(chartPath, audioPath),
        Semitones = semitones,
        Points = [.. map.Points.Select(p => new[] { Math.Round(p.Chart, 4), Math.Round(p.Audio, 4) })],
    };

    /// <summary>The audio file's full path, for the chart at <paramref name="chartPath"/>.</summary>
    public string Resolve(string chartPath) =>
        Path.GetFullPath(File, Path.GetDirectoryName(Path.GetFullPath(chartPath)) ?? ".");

    private static string Relative(string chartPath, string audioPath)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(chartPath)) ?? ".";
        var relative = Path.GetRelativePath(folder, Path.GetFullPath(audioPath));
        return relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative) ? Path.GetFullPath(audioPath) : relative;
    }
}

/// <summary>
/// Where added music is remembered: a small file next to the chart (<c>song.gp5</c> → <c>song.gp5.fretbuzz.json</c>),
/// so that it travels with the song folder. One entry per song of the file (archives can hold several).
/// </summary>
public static class AddedAudioFile
{
    public const string Extension = ".fretbuzz.json";

    public static string PathFor(string chartPath) => chartPath + Extension;

    internal sealed class Contents
    {
        public int Version { get; set; } = 1;
        /// <summary>By the song's index in the chart file.</summary>
        public Dictionary<string, AddedAudio> Songs { get; set; } = [];
    }

    /// <summary>The music added to song <paramref name="index"/> of the chart file, or null (also when the file can't be read).</summary>
    public static AddedAudio? Load(string chartPath, int index) => Read(chartPath)?.Songs.GetValueOrDefault(Key(index));

    /// <summary>Writes (or with null removes) the music of song <paramref name="index"/>; the file goes when nothing is left in it.</summary>
    /// <exception cref="IOException">The folder can't be written.</exception>
    public static void Save(string chartPath, int index, AddedAudio? audio)
    {
        var contents = Read(chartPath) ?? new Contents();
        if (audio is null) contents.Songs.Remove(Key(index));
        else contents.Songs[Key(index)] = audio;
        var path = PathFor(chartPath);
        try
        {
            if (contents.Songs.Count == 0) { System.IO.File.Delete(path); return; }
            var temp = path + ".tmp";
            System.IO.File.WriteAllText(temp, JsonSerializer.Serialize(contents, AddedAudioJson.Default.Contents));
            System.IO.File.Move(temp, path, overwrite: true);
        }
        catch (UnauthorizedAccessException e) { throw new IOException(e.Message, e); }
    }

    private static string Key(int index) => index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static Contents? Read(string chartPath)
    {
        try
        {
            var path = PathFor(chartPath);
            return System.IO.File.Exists(path) ? JsonSerializer.Deserialize(System.IO.File.ReadAllText(path), AddedAudioJson.Default.Contents) : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// <paramref name="song"/> with the music added to it: its times moved onto the recording, the audio set, and the
    /// parts' cent offset following the recording's pitch. Without added music, or when its file is gone (a
    /// warning), the song comes back as it is.
    /// </summary>
    public static Song Apply(Song song, string chartPath, AddedAudio? added, List<string>? warnings = null)
    {
        if (added is null || added.File.Length == 0) return song;
        var file = added.Resolve(chartPath);
        if (!System.IO.File.Exists(file))
        {
            warnings?.Add($"the music added to this song is gone: {file}");
            return song;
        }
        var result = SongRetimer.Retime(song, added.Map);
        foreach (var track in result.Tracks) track.CentOffset += 100 * added.Semitones;
        result.Audio = new SongAudio
        {
            Format = Path.GetExtension(file).TrimStart('.').ToLowerInvariant(), Name = Path.GetFileName(file),
            Open = () => System.IO.File.OpenRead(file), Added = true,
        };
        return result;
    }
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(AddedAudioFile.Contents))]
internal sealed partial class AddedAudioJson : JsonSerializerContext;
