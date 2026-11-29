using Fretbuzz.Learn;

namespace Fretbuzz.AppCore;

/// <summary>What the application adds to the lessons of <c>Fretbuzz.Learn</c>: who they are built for and how their views look.</summary>
public static class Lessons
{
    /// <summary>
    /// The instrument a lesson is built for when player <paramref name="player"/> takes it: their gear's instrument and
    /// tuning, their hand. Someone without a gear gets a guitar in standard tuning.
    /// </summary>
    public static LessonContext ContextOf(SettingsStore settings, int player)
    {
        var left = settings.ProfileOf(player).View.LeftHanded;
        if (player >= settings.Seats.Count) return LessonContext.Standard with { LeftHanded = left };
        var gear = settings.Seats[player].Gear;
        return new LessonContext(gear.Instrument, [.. settings.Machine.TuningOf(gear).Strings], left);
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
        var mode = view.Mode;
        if (forced.Tab == true && mode == ViewMode.Highway) mode = ViewMode.HighwayAndTab;
        if (forced.Tab == false && mode == ViewMode.HighwayAndTab) mode = ViewMode.Highway;
        // Hidden notes: the tab would give them away.
        if (forced.HideNotes == true) mode = ViewMode.Highway;
        return view with
        {
            ShowFretNumbersOnNotes = forced.FretNumbers ?? view.ShowFretNumbersOnNotes,
            FingerNumbers = forced.FingerNumbers ?? view.FingerNumbers,
            GhostHands = forced.GhostHands ?? view.GhostHands,
            ScalePositions = forced.ScalePositions ?? view.ScalePositions,
            ScaleDegrees = forced.ScaleDegrees ?? view.ScaleDegrees,
            HideNotes = forced.HideNotes ?? false,
            Theory = theory,
            Mode = mode,
        };
    }
}
