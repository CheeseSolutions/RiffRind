using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;

namespace Fretbuzz.AppCore;

/// <summary>
/// The key of a part of a song in what is kept per part: the choices of <see cref="MachineSettings.SongParts"/>, a
/// profile's progress (<see cref="ProgressStore"/>).
/// </summary>
public static class PartKey
{
    public static string Of(LibraryEntry entry, Part part) => Of(entry, part.Name);
    public static string Of(LibraryEntry entry, string part) => $"{entry.Key}|{part}";
}

public enum ToneChoiceKind { Own, Chart, Library }

/// <summary>
/// What a tone a song names is set to play: the gear's own tone (on purpose), the tone the chart itself describes,
/// or a tone of the library by <see cref="Name"/>.
/// </summary>
public readonly record struct ToneChoice(ToneChoiceKind Kind, string Name = "");

/// <summary>What was chosen for one part of one song (<see cref="MachineSettings.SongParts"/>).</summary>
public sealed record SongPartSettings
{
    public static SongPartSettings Default { get; } = new();

    /// <summary>By the chart's tone name: what plays for it. A tone without an entry plays the library tone of the
    /// same name if there is one, else the chart's own, else the gear's own (<see cref="SongTones.PlayedFor"/>).</summary>
    public Dictionary<string, ToneChoice> Tones { get; set; } = new();
    /// <summary>Played with the fingers, not a pick.</summary>
    public bool Fingerstyle { get; set; }

    internal bool SaysNothing => Tones.Count == 0 && !Fingerstyle;
    internal SongPartSettings Normalized() => Tones is null ? this with { Tones = new() } : this;

    public SongPartSettings WithTone(string tone, ToneChoice choice) => this with { Tones = new Dictionary<string, ToneChoice>(Tones) { [tone] = choice } };

    // (By what it says: two records made from the same choices are the same settings.)
    public bool Equals(SongPartSettings? other) => other is not null && Fingerstyle == other.Fingerstyle && Tones.Count == other.Tones.Count
        && Tones.All(t => other.Tones.TryGetValue(t.Key, out var choice) && choice == t.Value);
    public override int GetHashCode() => HashCode.Combine(Fingerstyle, Tones.Count);
}
