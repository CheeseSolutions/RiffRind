using System.Text.Json;
using System.Text.Json.Serialization;

namespace RiffRind.Music;

/// <summary>
/// What kind of instrument something is: which notes it has, how it is drawn, fingered, heard and judged. A bass is a
/// guitar with other strings; a keyboard is a kind of its own.
/// </summary>
public enum InstrumentKind { Guitar, Keyboard }

/// <summary>
/// An instrument as data: its id (kept in settings and caches) and its kind. Code that differs between a guitar and
/// a bass compares with <see cref="Guitar"/> / <see cref="Bass"/>; code that differs between kinds asks <see cref="Kind"/>.
/// </summary>
[JsonConverter(typeof(InstrumentJson))]
public sealed class Instrument
{
    public static readonly Instrument Guitar = new("guitar", InstrumentKind.Guitar);
    public static readonly Instrument Bass = new("bass", InstrumentKind.Guitar);
    public static readonly Instrument Keyboard = new("keyboard", InstrumentKind.Keyboard);

    /// <summary>Every instrument, in the order a choice lists them.</summary>
    public static IReadOnlyList<Instrument> All { get; } = new List<Instrument> { Guitar, Bass, Keyboard };

    /// <summary>Its place in <see cref="All"/>.</summary>
    public int Index => ((IList<Instrument>)All).IndexOf(this);

    public string Id { get; }
    public InstrumentKind Kind { get; }

    /// <summary>The instruments of a kind, in <see cref="All"/>'s order.</summary>
    public static IEnumerable<Instrument> Of(InstrumentKind kind) => All.Where(i => i.Kind == kind);

    private Instrument(string id, InstrumentKind kind) => (Id, Kind) = (id, kind);

    /// <summary>The instrument with that id (any case), or null.</summary>
    public static Instrument? Find(string? id)
    {
        foreach (var i in All)
            if (i.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) return i;
        return null;
    }

    public override string ToString() => Id;
}

/// <summary>An instrument is stored as its id; an unknown id reads as a guitar (a file from a newer version).</summary>
public sealed class InstrumentJson : JsonConverter<Instrument>
{
    public override Instrument Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        Instrument.Find(reader.TokenType == JsonTokenType.String ? reader.GetString() : null) ?? Instrument.Guitar;

    public override void Write(Utf8JsonWriter writer, Instrument value, JsonSerializerOptions options) => writer.WriteStringValue(value.Id);
}
