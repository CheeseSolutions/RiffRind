using Fretbuzz.Formats.GuitarPro;
using Fretbuzz.Formats.Rb3;
using Fretbuzz.Formats.Rocksmith;
using Fretbuzz.Music;
using Fretbuzz.Songs.Library;

namespace Fretbuzz.App;

/// <summary>Where the app's songs come from: the formats it offers and the folders it finds by itself.</summary>
internal static class SongSources
{
    /// <summary>The song formats the app offers.</summary>
    public static readonly IReadOnlyList<ISongFormat> Formats =
        [new RocksmithPsarcFormat(Keys), new RocksmithXmlFormat(), new GuitarProFormat(), new Rb3Format()];

    private static (RocksmithKeys? Keys, string? Error) Keys()
    {
        var keys = RocksmithKeys.Load(RocksmithKeys.DefaultPath, out var error);
        return (keys, error);
    }

    /// <summary>Rocksmith 2014's DLC folder in a Steam install, if there is one.</summary>
    public static IEnumerable<string> RocksmithFolders()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var steam = OperatingSystem.IsWindows()
            ? [Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam")]
            : new[] { Path.Combine(home, ".local/share/Steam"), Path.Combine(home, ".steam/steam"), Path.Combine(home, ".var/app/com.valvesoftware.Steam/.local/share/Steam") };
        return steam.Select(s => Path.Combine(s, "steamapps", "common", "Rocksmith2014", "dlc")).Where(Directory.Exists).Distinct();
    }

    /// <summary>"Drop D", "Eb standard"... from the presets, else the notes.</summary>
    public static string TuningName(Instrument instrument, int[] tuning)
    {
        var preset = TuningPresets.All.FirstOrDefault(p => p.Instrument == instrument && p.Strings.AsSpan().SequenceEqual(tuning));
        if (preset is not null) return preset.Name;
        return string.Join(' ', tuning.Select(n => Notes.Name(n, signs: true)));
    }
}
