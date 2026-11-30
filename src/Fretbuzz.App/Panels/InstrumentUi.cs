using Fretbuzz.App.Panels.Guitar;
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
    public static IPartViews Views(InstrumentKind kind, ShellContext shell, float minTab) => kind switch
    {
        InstrumentKind.Guitar => new GuitarViewsPanel(shell, minTab),
        _ => throw new NotSupportedException($"No views for instruments of kind {kind}."),
    };

    public static IGearSection GearSection(InstrumentKind kind, ShellContext shell) => kind switch
    {
        InstrumentKind.Guitar => new GuitarGearSection(shell),
        _ => throw new NotSupportedException($"No gear section for instruments of kind {kind}."),
    };

    /// <param name="alone">The step is shown by itself (from the settings), not as part of the whole setup.</param>
    public static ISetupStep SetupStep(InstrumentKind kind, ShellContext shell, int seat, bool alone) => kind switch
    {
        InstrumentKind.Guitar => new GuitarSetupStep(shell, seat, alone),
        _ => throw new NotSupportedException($"No setup step for instruments of kind {kind}."),
    };
}
