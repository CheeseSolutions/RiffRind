using Fretbuzz.AppCore;
using Xunit;

namespace Fretbuzz.AppCore.Tests;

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
        var file = Path.Combine(Path.GetTempPath(), $"fretbuzz-{Guid.NewGuid():N}.WAV");
        File.WriteAllBytes(file, []);
        try
        {
            Assert.Equal(file, AppPaths.ExistingFile(file, ["wav"]));
            Assert.Null(AppPaths.ExistingFile(file, ["nam"]));
            Assert.Null(AppPaths.ExistingFile(file + ".missing", ["missing"]));
        }
        finally { File.Delete(file); }
    }
}
