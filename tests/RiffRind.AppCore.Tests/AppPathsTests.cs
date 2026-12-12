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
}
