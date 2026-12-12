using RiffRind.AppCore;
using Xunit;

namespace RiffRind.AppCore.Tests;

public class AppPathsTests
{
    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    [Fact]
    public void TypedPathsBecomeFullPaths()
    {
        Assert.Equal("", AppPaths.FromTyped("   "));
        Assert.Equal(Path.Combine(Home, "Songs"), AppPaths.FromTyped(" \"~/Songs\" "));
        Assert.Equal(Home, AppPaths.FromTyped("~"));
        // Only a leading ~ is the home folder.
        Assert.Equal(Path.GetFullPath("/tmp/a~b"), AppPaths.FromTyped("/tmp/a~b"));
        Assert.Null(AppPaths.FromTyped("bad\0path"));
    }

    [Fact]
    public void ExistingFileNeedsTheExtensionAndTheFile()
    {
        var file = Path.Combine(Path.GetTempPath(), $"riffrind-{Guid.NewGuid():N}.WAV");
        File.WriteAllBytes(file, []);
        try
        {
            Assert.Equal(file, AppPaths.ExistingFile(file, ["wav"]));
            Assert.Null(AppPaths.ExistingFile(file, ["nam"]));
            Assert.Null(AppPaths.ExistingFile(file + ".missing", ["missing"]));
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void An_old_folder_moves_once_and_only_where_nothing_is()
    {
        var root = Directory.CreateTempSubdirectory("riffrind-move").FullName;
        try
        {
            var old = Path.Combine(root, "fretbuzz");
            var target = Path.Combine(root, "CheeseHub", "RiffRind");
            Directory.CreateDirectory(old);
            File.WriteAllText(Path.Combine(old, "machine.json"), "{}");
            var notes = new List<string>();

            AppPaths.MoveOnce(old, target, notes);
            Assert.True(File.Exists(Path.Combine(target, "machine.json")));
            Assert.False(Directory.Exists(old));
            Assert.Single(notes);

            // A second old folder never lands on top of the new one.
            Directory.CreateDirectory(old);
            AppPaths.MoveOnce(old, target, notes);
            Assert.True(Directory.Exists(old));
            Assert.Single(notes);
        }
        finally { Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // Windows: the cache folder is inside the data folder
    public void The_players_files_move_out_of_the_config_folder_once(bool cacheInsideData)
    {
        var root = Directory.CreateTempSubdirectory("riffrind-split").FullName;
        try
        {
            var data = Path.Combine(root, "data");
            var paths = new AppPaths(Path.Combine(root, "config"), data, cacheInsideData ? Path.Combine(data, "Cache") : Path.Combine(root, "cache"));
            Directory.CreateDirectory(Path.Combine(paths.ConfigDirectory, "tones"));
            File.WriteAllText(Path.Combine(paths.ConfigDirectory, "tones", "clean.json"), "{}");
            Directory.CreateDirectory(Path.Combine(paths.ConfigDirectory, "art"));
            File.WriteAllText(Path.Combine(paths.ConfigDirectory, "library.json"), "{}");
            File.WriteAllText(paths.MachineFile, "{}");

            Assert.Equal(2, paths.SplitConfig().Count);
            Assert.True(File.Exists(Path.Combine(paths.TonesDirectory, "clean.json")));
            Assert.True(Directory.Exists(paths.ArtDirectory));
            Assert.True(File.Exists(paths.SongLibraryCache));
            Assert.True(File.Exists(paths.MachineFile)); // settings stay
            Assert.False(Directory.Exists(Path.Combine(paths.ConfigDirectory, "tones")));

            // Once: a later tones folder in the config folder stays there.
            Directory.CreateDirectory(Path.Combine(paths.ConfigDirectory, "tones"));
            Assert.Empty(paths.SplitConfig());
            Assert.True(Directory.Exists(Path.Combine(paths.ConfigDirectory, "tones")));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void One_folder_for_everything_moves_nothing()
    {
        var root = Directory.CreateTempSubdirectory("riffrind-one").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "tones"));
            Assert.Empty(new AppPaths(root).SplitConfig());
            Assert.Equal(Path.Combine(root, "tones"), new AppPaths(root).TonesDirectory);
        }
        finally { Directory.Delete(root, true); }
    }
}
