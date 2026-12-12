using RiffRind.Learn.Guitar;
using RiffRind.Learn;

namespace RiffRind.AppCore;

/// <summary>What the application adds to the lessons of <c>RiffRind.Learn</c>: who they are built for and how their views look.</summary>
public static class Lessons
{
    /// <summary>
    /// The instrument a lesson is built for when player <paramref name="player"/> takes it: their gear's instrument as
    /// its kind sets a lesson up (<see cref="InstrumentSupport.LessonContext"/>). Someone without a gear gets a guitar in standard tuning.
    /// </summary>
    public static LessonContext ContextOf(SettingsStore settings, int player) =>
        Instruments.Of(settings.Roster.Seats, player).LessonContext(settings, player);

    /// <summary>A guitar's or bass's lesson context: the gear's tuning (standard without a gear), the profile's hand.</summary>
    internal static GuitarContext GuitarContextOf(SettingsStore settings, int player)
    {
        var left = settings.Roster.ProfileOf(player).View.Guitar.LeftHanded;
        if (player >= settings.Roster.Seats.Count) return GuitarContext.Standard with { LeftHanded = left };
        var gear = settings.Roster.Seats[player].Gear;
        return new GuitarContext(gear.Instrument, [.. settings.Machine.TuningOf(gear).Strings], left);
    }

    /// <summary>
    /// <paramref name="view"/> as a lesson's exercise must show it (docs/learn.md §1, D9): what the lesson forces wins
    /// over the profile; the rest stays the profile's.
    /// </summary>
    public static ViewSettings Apply(ViewSettings view, LessonView forced)
    {
        if (!forced.ForcesAnything) return view;
        var theory = view.Theory;
        if (forced.Theory is { } on) theory = !on ? TheoryLabels.Off : forced.Numerals == false ? TheoryLabels.Names : TheoryLabels.NamesAndNumerals;
        else if (forced.Numerals == true) theory = TheoryLabels.NamesAndNumerals;
        // Scale positions are drawn only with the theory labels on.
        if (forced.ScalePositions == true && theory == TheoryLabels.Off) theory = TheoryLabels.Names;
        var guitar = view.Guitar;
        var mode = guitar.Mode;
        if (forced.Tab == true && mode == ViewMode.Highway) mode = ViewMode.HighwayAndTab;
        if (forced.Tab == false && mode == ViewMode.HighwayAndTab) mode = ViewMode.Highway;
        // Hidden notes: the tab would give them away.
        if (forced.HideNotes == true) mode = ViewMode.Highway;
        return view with
        {
            HideNotes = forced.HideNotes ?? false,
            Theory = theory,
            Guitar = guitar with
            {
                ShowFretNumbersOnNotes = forced.FretNumbers ?? guitar.ShowFretNumbersOnNotes,
                FingerNumbers = forced.FingerNumbers ?? guitar.FingerNumbers,
                PluckMarks = forced.PluckMarks ?? guitar.PluckMarks,
                GhostHands = forced.GhostHands ?? guitar.GhostHands,
                ScalePositions = forced.ScalePositions ?? guitar.ScalePositions,
                ScaleDegrees = forced.ScaleDegrees ?? guitar.ScaleDegrees,
                Mode = mode,
            },
        };
    }
}
