using Fretbuzz.App.Panels.Guitar;
using Fretbuzz.App.Panels.Keyboard;
using Fretbuzz.App.Screens;
using Fretbuzz.AppCore;
using Fretbuzz.Charts;
using Fretbuzz.Music;
using Fretbuzz.Play;
using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Panels;

/// <summary>A part of one kind of instrument as a player sees it (the guitar: highway and tab).</summary>
internal interface IPartViews : IDisposable
{
    NoteResults? Results { set; }
    void Draw(Gui ui, RectF pixels, Chart chart, double time, Profile profile, Gear? gear);
}

/// <summary>What the Gear screen shows of an instrument's own setup (the guitar: tuning, neck, calibration).</summary>
internal interface IGearSection
{
    /// <summary>The gear to show changed: word it again.</summary>
    void Describe(Gear gear);
    void Draw(Gui ui, Gear gear, Seat? seat);
}

/// <summary>The setup's step that gets an instrument ready to be judged (the guitar: its calibration).</summary>
internal interface ISetupStep : IDisposable
{
    /// <summary>The step's title (a key of the string table).</summary>
    string Title { get; }
    /// <summary>It is measuring: what the player plays is the test's, not button presses.</summary>
    bool Busy { get; }
    void Cancel();
    void Update();
    void Draw(Gui ui);
}

/// <summary>
/// The screens' side of the instrument table (<see cref="Instruments"/> decides, this draws): per kind of instrument,
/// its views of a chart, its section of the Gear screen and its step of the setup.
/// </summary>
internal static class InstrumentUi
{
    /// <summary>
    /// The kind of instrument whose views show <paramref name="chart"/> to someone playing <paramref name="gear"/>: a
    /// keyboard shows any part as the keys that sound it; otherwise a part is seen as its own instrument's.
    /// </summary>
    public static InstrumentKind ViewsFor(Chart chart, Gear? gear) =>
        gear is { Instrument.Kind: InstrumentKind.Keyboard } ? InstrumentKind.Keyboard : chart.Part.Instrument.Kind;

    public static IPartViews Views(InstrumentKind kind, ShellContext shell, float minTab) => kind switch
    {
        InstrumentKind.Guitar => new GuitarViewsPanel(shell, minTab),
        InstrumentKind.Keyboard => new KeyboardViewsPanel(shell),
        _ => throw new NotSupportedException($"No views for instruments of kind {kind}."),
    };

    /// <summary>The page where a player sets how an instrument's chart looks, with a preview: the profile's view
    /// and, for a guitar, the gear's neck.</summary>
    public static IScreen LookScreen(InstrumentKind kind, ShellContext shell, string profileId, string? gearId) => kind switch
    {
        InstrumentKind.Keyboard => new Screens.Keyboard.KeyboardLookScreen(shell, profileId, gearId),
        _ => new Screens.Guitar.LookScreen(shell, profileId, gearId),
    };

    public static IGearSection GearSection(InstrumentKind kind, ShellContext shell) => kind switch
    {
        InstrumentKind.Guitar => new GuitarGearSection(shell),
        InstrumentKind.Keyboard => new KeyboardGearSection(shell),
        _ => throw new NotSupportedException($"No gear section for instruments of kind {kind}."),
    };

    /// <param name="alone">The step is shown by itself (from the settings), not as part of the whole setup.</param>
    public static ISetupStep SetupStep(InstrumentKind kind, ShellContext shell, int seat, bool alone) => kind switch
    {
        InstrumentKind.Guitar => new GuitarSetupStep(shell, seat, alone),
        InstrumentKind.Keyboard => new KeyboardSetupStep(shell, seat),
        _ => throw new NotSupportedException($"No setup step for instruments of kind {kind}."),
    };
}
