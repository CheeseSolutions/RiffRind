using RiffRind.Songs;
using RiffRind.Songs.Library;

namespace RiffRind.AppCore.Tests;

public sealed class DropsTests : IDisposable
{
    /// <summary>A song format by its ending alone: nothing is read here.</summary>
    private sealed class TabFormat : ISongFormat
    {
        public bool Accepts(string path) => path.EndsWith(".tab", StringComparison.Ordinal);
        public List<Song> Import(string path, List<string> warnings) => [];
    }

    private readonly string _dir = Directory.CreateTempSubdirectory("riffrind-drops").FullName;
    private readonly AppPaths _paths;
    private readonly SettingsStore _settings;
    private readonly SongLibrary _library;
    private readonly string _songs, _elsewhere;

    public DropsTests()
    {
        _paths = new AppPaths(Path.Combine(_dir, "config"));
        _settings = new SettingsStore(_paths);
        _songs = Directory.CreateDirectory(Path.Combine(_dir, "songs")).FullName;
        _elsewhere = Directory.CreateDirectory(Path.Combine(_dir, "elsewhere")).FullName;
        _library = new SongLibrary(Path.Combine(_dir, "library.json"), () => [_songs, .. _settings.Machine.SongFolders], [new TabFormat()]);
    }

    public void Dispose()
    {
        _library.Wait();
        Directory.Delete(_dir, recursive: true);
    }

    private DropResult Drop(string path) => Drops.Take(_settings, _library, _paths, path, _songs);

    private string File_(string name)
    {
        var path = Path.Combine(_elsewhere, name);
        File.WriteAllText(path, "x");
        return path;
    }

    [Fact]
    public void A_folder_becomes_a_song_folder_once()
    {
        Assert.Equal(new DropResult(DropKind.SongFolder, "elsewhere"), Drop(_elsewhere + Path.DirectorySeparatorChar));
        Assert.Equal([_elsewhere], _settings.Machine.SongFolders);
        Assert.Equal(DropKind.Known, Drop(_elsewhere).Kind);
        Assert.Equal(DropKind.Known, Drop(_songs).Kind); // the songs folder itself
        Assert.Single(_settings.Machine.SongFolders);
    }

    [Fact]
    public void A_song_file_is_copied_to_the_songs_and_left_alone_when_it_is_there()
    {
        var song = File_("riff.tab");
        Assert.Equal(new DropResult(DropKind.Song, "riff.tab"), Drop(song));
        Assert.True(File.Exists(Path.Combine(_songs, "riff.tab")));
        Assert.True(File.Exists(song)); // copied, not moved
        Assert.Equal(DropKind.Known, Drop(song).Kind); // a file of that name is there
        Assert.Equal(DropKind.Known, Drop(Path.Combine(_songs, "riff.tab")).Kind); // dropped from the songs folder itself
    }

    [Fact]
    public void A_captured_amp_goes_to_the_models_and_anything_else_nowhere()
    {
        Assert.Equal(DropKind.AmpModel, Drop(File_("Plexi.NAM")).Kind);
        Assert.True(File.Exists(Path.Combine(_paths.ModelsDirectory, "Plexi.NAM")));
        Assert.Equal(DropKind.Unknown, Drop(File_("notes.txt")).Kind);
        Assert.Equal(DropKind.Unknown, Drop(File_("cab.wav")).Kind);
        Assert.Equal(DropKind.Failed, Drop(Path.Combine(_elsewhere, "gone.tab")).Kind);
        Assert.Empty(Directory.GetFiles(_songs));
    }
}
