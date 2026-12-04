using Fretbuzz.Charts;
using Fretbuzz.Music;
using Fretbuzz.Play;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;

namespace Fretbuzz.AppCore;

/// <summary>
/// What the app decides differently per kind of instrument, in one table (<see cref="Instruments"/>): code asks the
/// gear's entry instead of testing which instrument it is. A new kind of instrument is a new entry (and, in the
/// other layers, its part, chart, voice and views).
/// </summary>
public abstract class InstrumentSupport
{
    /// <summary>Who a lesson is built for when the player at <paramref name="player"/> takes it on this kind of instrument.</summary>
    public abstract Fretbuzz.Learn.LessonContext LessonContext(SettingsStore settings, int player);

    public abstract InstrumentKind Kind { get; }
    /// <summary>Songs made in code for this kind of instrument (its demo), added to the library at start. None by default.</summary>
    public virtual void AddSongs(Songs.Library.SongLibrary library) { }
    /// <summary>It reaches the computer as sound on an audio input (a guitar); false: it reports its notes through a note device.</summary>
    public abstract bool ListenedTo { get; }

    /// <summary>A new gear of <paramref name="instrument"/> as it comes out of the box (no id, name or connection yet).</summary>
    public abstract Gear NewGear(Instrument instrument);
    /// <summary>Whether <paramref name="gear"/> can play <paramref name="part"/> as it is set up now (nothing to retune or change).</summary>
    public abstract bool PlaysAsSetUp(MachineSettings machine, Gear gear, PartSummary part);
    /// <summary>
    /// The part <paramref name="gear"/> starts on in a song nobody chose a part of: an index into
    /// <paramref name="parts"/>, −1 without parts. A main arrangement comes before an alternate one
    /// (<see cref="PartSummary.First"/>).
    /// </summary>
    public abstract int DefaultPart(Gear gear, IReadOnlyList<PartSummary> parts);
    /// <summary>
    /// What a chart is prepared for: <paramref name="profile"/>'s choices, the instrument in the player's hands
    /// (<paramref name="gear"/>; null: none in particular) and, of a song's part (<paramref name="partKey"/>,
    /// <see cref="SongTones.Key"/>; null: no song's), what <paramref name="machine"/> keeps for it.
    /// </summary>
    public abstract PlayedBy PlayedBy(Profile profile, MachineSettings machine, Gear? gear, string? partKey = null);
    /// <summary>Its parts are played with a pick or with the fingers, chosen per part (<see cref="MachineSettings.Fingerstyle"/>).</summary>
    public abstract bool PickOrFingers { get; }
    /// <summary>What <paramref name="seat"/> has to do to its instrument before playing <paramref name="part"/>; null: nothing.</summary>
    public abstract TuneUp? TuneUp(Seat seat, Part part);
    /// <summary>What hears the instrument of seat <paramref name="seat"/> and judges it against a chart.</summary>
    public abstract INoteJudge Judge(AppHost app, int seat);
}

/// <summary>The table of the kinds of instrument the app supports.</summary>
public static class Instruments
{
    internal static readonly InstrumentSupport[] All = [new GuitarSupport(), new KeyboardSupport()];

    public static InstrumentSupport Of(InstrumentKind kind)
    {
        foreach (var support in All) if (support.Kind == kind) return support;
        throw new NotSupportedException($"No support for instruments of kind {kind}.");
    }

    public static InstrumentSupport Of(Instrument instrument) => Of(instrument.Kind);
    public static InstrumentSupport Of(Gear gear) => Of(gear.Instrument.Kind);
    /// <summary>The entry of a seat's gear; of a place nobody sits at (someone watching), the guitar's.</summary>
    public static InstrumentSupport Of(IReadOnlyList<Seat> seats, int seat) => seat < seats.Count ? Of(seats[seat].Gear) : Of(InstrumentKind.Guitar);

    /// <summary>
    /// What <paramref name="part"/> is prepared for when the player at <paramref name="seat"/> plays it: the one
    /// place that decides on which instrument a part is played. The seat's gear says; where nobody sits (someone
    /// watching), the part's own instrument.
    /// </summary>
    public static PlayedBy PlayedBy(SettingsStore settings, int seat, Part part, string? partKey = null)
    {
        var support = seat >= 0 && seat < settings.Roster.Seats.Count ? Of(settings.Roster.Seats[seat].Gear) : Of(part.Instrument);
        return support.PlayedBy(settings.Roster.ProfileOf(seat), settings.Machine, settings.Roster.GearOf(seat), partKey);
    }
}
