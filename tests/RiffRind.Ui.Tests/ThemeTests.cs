using System.Numerics;
using System.Text.RegularExpressions;
using RiffRind.Ui;

namespace RiffRind.Ui.Tests;

public class ThemeTests
{
    [Fact]
    public void A_theme_written_as_a_file_reads_back_the_same()
    {
        var loud = ThemeLibrary.Loud(Theme.Dark) with { Radius = 3, Padding = 21 };
        var problems = new List<string>();
        var read = ThemeFile.Read(ThemeFile.Write(loud, "Loud"), Theme.Dark, problems);
        Assert.Empty(problems);
        // (Colours are bytes in a file.)
        Assert.Equal(ThemeFile.Color(loud.Accent), ThemeFile.Color(read.Accent));
        Assert.Equal(ThemeFile.Color(loud.Scrim), ThemeFile.Color(read.Scrim));
        Assert.Equal(ThemeFile.Color(loud.EffectColor("fuzz", null)), ThemeFile.Color(read.EffectColor("fuzz", null)));
        Assert.Equal(3, read.Radius);
        Assert.Equal(21, read.Padding);
        Assert.Equal(ThemeFile.Write(loud, "Loud"), ThemeFile.Write(read, "Loud"));
    }

    [Fact]
    public void A_file_names_only_what_it_changes()
    {
        var read = ThemeFile.Read("""{ "name": "Mine", "accent": "#FF8000", "scrim": "#00000080", "effects": { "fuzz": "#102030" }, /* a comment */ "gap": 9, }""", Theme.Dark);
        Assert.Equal(new Vector4(1, 128 / 255f, 0, 1), read.Accent);
        Assert.Equal(128 / 255f, read.Scrim.W);
        Assert.Equal(9, read.Gap);
        Assert.Equal(Theme.Dark.Text, read.Text);
        Assert.Equal("#102030", ThemeFile.Color(read.EffectColor("fuzz", null)));
        Assert.Equal(Theme.Dark.EffectColor("delay", null), read.EffectColor("delay", null));
        Assert.Equal(Theme.Dark.Accent, Theme.Dark.Accent); // the theme read over is not changed
        Assert.NotEqual(read.Accent, Theme.Dark.Accent);
    }

    [Fact]
    public void What_cannot_be_read_is_named_and_the_rest_is_kept()
    {
        var problems = new List<string>();
        var read = ThemeFile.Read("""{ "Accent": "orange", "Gap": "wide", "Sparkle": 1, "Good": "#00FF00" }""", Theme.Dark, problems);
        Assert.Equal(3, problems.Count);
        Assert.Contains(problems, p => p.StartsWith("Accent:"));
        Assert.Contains(problems, p => p.StartsWith("Sparkle:"));
        Assert.Equal(Theme.Dark.Accent, read.Accent);
        Assert.Equal(new Vector4(0, 1, 0, 1), read.Good);

        problems.Clear();
        Assert.Same(Theme.Dark, ThemeFile.Read("{ \"Accent\": ", Theme.Dark, problems)); // half-saved
        Assert.Single(problems);
    }

    [Fact]
    public void A_saved_theme_file_shows_without_a_restart()
    {
        var folder = Path.Combine(Path.GetTempPath(), "riffrind-themes-" + Guid.NewGuid().ToString("N"));
        try
        {
            var themes = new ThemeLibrary(folder);
            Assert.True(themes.Update(ThemeLibrary.BuiltIn, 0));
            Assert.Empty(themes.Names);
            Assert.False(themes.Update(ThemeLibrary.BuiltIn, 1));

            var name = themes.Export(Theme.Dark, "Mine")!;
            Assert.Equal("Mine 2", themes.Export(Theme.Dark, "Mine"));
            Assert.True(themes.Update(name, 1));
            Assert.Equal(["Mine", "Mine 2"], themes.Names);
            Assert.Equal(ThemeFile.Color(Theme.Dark.Accent), ThemeFile.Color(themes.Current.Accent));
            Assert.False(themes.Update(name, 1));

            File.WriteAllText(themes.FileOf(name), """{ "Accent": "#FF0000" }""");
            File.SetLastWriteTimeUtc(themes.FileOf(name), DateTime.UtcNow.AddSeconds(5)); // (a clock's grain apart)
            Assert.False(themes.Update(name, 0.01)); // not looked at every frame
            Assert.True(themes.Update(name, 1));
            Assert.Equal(new Vector4(1, 0, 0, 1), themes.Current.Accent);

            File.WriteAllText(themes.FileOf(name), "{ \"Accent\": \"#00");
            File.SetLastWriteTimeUtc(themes.FileOf(name), DateTime.UtcNow.AddSeconds(10));
            Assert.True(themes.Update(name, 1));
            Assert.NotEmpty(themes.Problems);
            Assert.True(themes.Update(ThemeLibrary.BuiltIn, 0));
            Assert.Empty(themes.Problems);
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    /// <summary>A colour written into a widget or a screen is one no theme can change.</summary>
    [Fact]
    public void Colours_are_the_themes_alone()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "RiffRind.sln")) && !File.Exists(Path.Combine(root, "RiffRind.slnx"))) root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("no repository above the tests");
        // The theme and the palettes hold colours; the in-game view is not the menus' (it has its own look settings).
        string[] theirs = ["Theme.cs", "ThemeFile.cs", "ThemeLibrary.cs", "StringPalette.cs", "KeyboardPalette.cs"];
        var literal = new Regex(@"new Vector4\(|Vector4\.One|Vector4 \w+ = new\(|(?<![\w.])new\((\d|\d\.\d+f?), ?(\d|\d\.\d+f?), ?(\d|\d\.\d+f?), ?(\d|\d\.\d+f?)\)");
        var found = new List<string>();
        foreach (var folder in new[] { "src/RiffRind.Ui", "src/RiffRind.App/Screens", "src/RiffRind.App/Panels" })
        {
            foreach (var file in Directory.GetFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
            {
                if (theirs.Contains(Path.GetFileName(file)) || file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")) continue;
                var lines = File.ReadAllLines(file);
                for (var i = 0; i < lines.Length; i++)
                    if (literal.IsMatch(lines[i])) found.Add($"{Path.GetRelativePath(root, file)}:{i + 1}: {lines[i].Trim()}");
            }
        }

        Assert.True(found.Count == 0, "Colours outside the theme:\n" + string.Join("\n", found));
    }
}
