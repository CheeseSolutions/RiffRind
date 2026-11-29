using System.Globalization;
using Fretbuzz.Analysis.Technique;

namespace Fretbuzz.App.Panels;

/// <summary>
/// A lesson take's measurements in words (docs/learn.md §6): descriptions with a hint, not verdicts. The limits are
/// first guesses until real takes are measured, as detection's were.
/// </summary>
internal static class TakeFeedback
{
    /// <summary>A bend counts as on pitch within this; tremolo gaps as even within this spread; a palm mute as muted under this much of an open note's ring.</summary>
    private const double BendCents = 20, TremoloMs = 12, MuteDecay = 0.6, VibratoUneven = 0.35, VibratoNarrow = 10;

    public static IEnumerable<string> Lines(TechniqueReport report, Func<string, string> t)
    {
        static string N(double x, string format = "0") => x.ToString(format, CultureInfo.InvariantCulture);
        if (report.Bends is { } b)
        {
            var key = b.MeanCents < -BendCents ? "flat" : b.MeanCents > BendCents ? "sharp" : "ok";
            yield return t("learnui.tech.bend." + key).Replace("{c}", N(Math.Abs(key == "ok" ? b.WorstCents : b.MeanCents)));
        }
        if (report.Vibrato is { } v)
        {
            var line = t("learnui.tech.vibrato").Replace("{rate}", N(v.RateHz, "0.0")).Replace("{width}", N(v.WidthCents));
            line += " " + t(v.WidthCents < VibratoNarrow ? "learnui.tech.vibrato.narrow" : v.Unevenness > VibratoUneven ? "learnui.tech.vibrato.uneven" : "learnui.tech.vibrato.even");
            yield return line;
        }
        if (report.Tremolo is { } tr)
            yield return t("learnui.tech.tremolo").Replace("{rate}", N(tr.PicksPerSecond)).Replace("{spread}", N(tr.SpreadMs))
                + " " + t(tr.SpreadMs > TremoloMs ? "learnui.tech.tremolo.uneven" : "learnui.tech.tremolo.even");
        if (report.PalmMute is { } m)
            yield return m.Decay >= MuteDecay ? t("learnui.tech.mute.open")
                : t("learnui.tech.mute.ok").Replace("{x}", N(1 / Math.Max(0.01, m.Decay)));
        if (report.Pinch is { } p)
            yield return t("learnui.tech.pinch").Replace("{n}", N(p.Squealed)).Replace("{of}", N(p.Count))
                + (p.Squealed == 0 ? " " + t("learnui.tech.pinch.none") : "");
    }
}
