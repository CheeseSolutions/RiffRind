using System.Runtime.CompilerServices;

namespace RiffRind.Audio.PluginFormats.Tests;

/// <summary>
/// A test that loads the C test plugins (tests/plugins), which the build compiles with gcc (Linux; Windows when MinGW's gcc
/// is on the PATH): skipped where they weren't built (macOS, Windows without gcc), so the rest of the suite still runs.
/// </summary>
public sealed class TestPluginFactAttribute : FactAttribute
{
    public static string Folder => Path.Combine(AppContext.BaseDirectory, "plugins");

    public TestPluginFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        if (!File.Exists(Path.Combine(Folder, "test-gain.clap"))) Skip = "The C test plugins weren't built: they need gcc (tests/plugins/build.sh; MinGW on Windows).";
    }
}
