using Fretbuzz.Formats.GuitarPro;
using Fretbuzz.Formats.Rb3;
using Fretbuzz.Formats.Rocksmith;
using Fretbuzz.Songs.Library;

namespace Fretbuzz.Songs.Tests;

public sealed class LibraryTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("fretbuzz-library").FullName;
    private readonly string _songs;
    private readonly RocksmithKeys _keys = TestFiles.RandomKeys();

    public LibraryTests()
    {
        _songs = Directory.CreateDirectory(Path.Combine(_dir, "songs")).FullName;
        File.WriteAllText(Path.Combine(_songs, "tex.atex"), "\\title \"Tex\" \\artist \"B Band\" . \\track \"Gtr\" \\staff {tabs} :4 0.6 1.6 2.6 3.6");
        var cdlc = Directory.CreateDirectory(Path.Combine(_songs, "cdlc", "Test Song")).FullName;
        File.WriteAllText(Path.Combine(cdlc, "test_lead.xml"), Charts.DropDLead);
        File.WriteAllText(Path.Combine(cdlc, "test_rhythm.xml"), Charts.DropDLead.Replace("<arrangement>Lead</arrangement>", "<arrangement>Rhythm</arrangement>")
            .Replace("pathLead=\"1\" pathRhythm=\"0\"", "pathLead=\"0\" pathRhythm=\"1\""));
        File.WriteAllText(Path.Combine(cdlc, "test_vocals.xml"), "<vocals count=\"0\" />");
        File.WriteAllBytes(Path.Combine(_songs, "broken.gp5"), [1, 2, 3]);
        File.WriteAllText(Path.Combine(_songs, "readme.txt"), "not a song");
        new RocksmithTests { Folder = _songs }.Dlc(_keys, withBass: false);
    }

    /// <summary>What the Rocksmith format gets asked for keys (the user adds them while the app runs).</summary>
    private (RocksmithKeys? Keys, string? Error) _available = (null, null);

    private SongLibrary Library() => new(Path.Combine(_dir, "library.json"), () => [_songs, Path.Combine(_dir, "missing")],
        [new RocksmithPsarcFormat(() => _available), new RocksmithXmlFormat(), new GuitarProFormat(), new Rb3Format()]);

    [Fact]
    public void A_song_without_a_title_is_called_after_its_file()
    {
        // (Scores exported without their header: two of them stood nameless at the top of the list.)
        File.WriteAllText(Path.Combine(_songs, "The_Entertainer_-_Scott_Joplin.atex"), "\\track \"Gtr\" \\staff {tabs} :4 0.6 1.6 2.6 3.6");
        var library = Library();
        library.Rescan();
        library.Wait();
        var entry = Assert.Single(library.Songs, e => e.Path.EndsWith("Joplin.atex", StringComparison.Ordinal));
        Assert.Equal("The Entertainer - Scott Joplin", entry.Title);
        Assert.Equal("The Entertainer - Scott Joplin", library.Open(entry).Info.Title);
        Assert.DoesNotContain(library.Songs, e => e.Title.Length == 0);
    }

    [Fact]
    public void Scan_lists_every_format_and_explains_failures()
    {
        var library = Library();
        _available = (null, "no keys file");
        library.Rescan();
        library.Wait();
        Assert.Equal(["B Band", "Test Artist"], library.Songs.Select(s => s.Artist));
        var cdlc = library.Songs[1];
        Assert.Equal(("rocksmith-xml", 2), (cdlc.Format, cdlc.Parts.Count));
        Assert.Equal(["Lead", "Rhythm"], cdlc.Parts.Select(t => t.Name));

        Assert.Equal(2, library.Errors.Count);
        var psarc = library.Errors.Single(e => e.Path.EndsWith(".psarc"));
        Assert.True(psarc.Blocked);
        Assert.Equal("no keys file", psarc.Message);
        Assert.False(library.Errors.Single(e => e.Path.EndsWith(".gp5")).Blocked);

        // Keys arrive: the archive is imported on the next (incremental) scan.
        _available = (_keys, null);
        library.Rescan();
        library.Wait();
        Assert.Contains(library.Songs, s => s.Title == "Packed Song" && s.HasAudio && s.Format == "rocksmith");
        Assert.Single(library.Errors);
    }

    [Fact]
    public void An_xml_chart_folder_plays_the_audio_next_to_it()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_dir, "with audio")).FullName;
        File.WriteAllText(Path.Combine(folder, "tour_lead.xml"), Charts.DropDLead);
        File.WriteAllBytes(Path.Combine(folder, "tour_preview.wav"), [0]);
        File.WriteAllBytes(Path.Combine(folder, "tour.wav"), [1, 2, 3]);
        var song = Assert.Single(new RocksmithXmlFormat().Import(Path.Combine(folder, "tour_lead.xml"), []));
        Assert.NotNull(song.Audio);
        Assert.Equal(("wav", "tour.wav"), (song.Audio!.Format, song.Audio.Name));
        using var stream = song.Audio.Open();
        Assert.Equal(3, stream.Length);
    }

    [Fact]
    public void Cache_lists_songs_before_scanning_and_opens_them()
    {
        var first = Library();
        _available = (_keys, null);
        first.Rescan();
        first.Wait();
        var second = Library();
        Assert.Equal(first.Songs.Select(s => s.Key), second.Songs.Select(s => s.Key));
        Assert.Equal(PartRole.Lead, second.Songs.Single(s => s.Title == "Test Song").Parts[0].Role);

        var song = second.Open(second.Songs.Single(s => s.Title == "Packed Song"));
        Assert.Single(song.Parts);
    }

    [Fact]
    public void Changed_files_are_imported_again()
    {
        var library = Library();
        library.Rescan();
        library.Wait();
        var tex = Path.Combine(_songs, "tex.atex");
        File.WriteAllText(tex, "\\title \"Tex 2\" \\artist \"B Band\" . \\track \"Gtr\" \\staff {tabs} :4 0.6");
        File.SetLastWriteTimeUtc(tex, DateTime.UtcNow.AddMinutes(1));
        library.Rescan();
        library.Wait();
        Assert.Contains(library.Songs, s => s.Title == "Tex 2");
        File.Delete(tex);
        library.Rescan();
        library.Wait();
        Assert.DoesNotContain(library.Songs, s => s.Artist == "B Band");
    }

    [Fact]
    public void Archives_that_needed_keys_in_an_old_cache_are_retried()
    {
        var library = Library();
        _available = (null, "no keys file");
        library.Rescan();
        library.Wait();
        // The cache as written before "NeedsKeys" became "Blocked".
        var cache = Path.Combine(_dir, "library.json");
        var json = File.ReadAllText(cache);
        Assert.Contains("\"Blocked\":true", json);
        File.WriteAllText(cache, json.Replace("\"Blocked\":true", "\"Blocked\":false,\"NeedsKeys\":true"));
        Assert.DoesNotContain("Retry", json);

        _available = (_keys, null);
        var reopened = Library();
        reopened.Rescan();
        reopened.Wait();
        Assert.Contains(reopened.Songs, s => s.Title == "Packed Song");
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }
}
