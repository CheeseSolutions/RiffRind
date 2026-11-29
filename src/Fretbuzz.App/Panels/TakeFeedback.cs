using System.Globalization;
using Fretbuzz.Analysis.Technique;

namespace Fretbuzz.App.Panels;

/// <summary>
/// A lesson take's measurements in words (docs/learn.md §6): descriptions with a hint, by the limits of
/// <see cref="TechniqueLimits"/>.
/// </summary>
internal static class TakeFeedback
{
    public static IEnumerable<string> Lines(TechniqueReport report, Func<string, string> t)
    {
        static string N(double x, string format = "0") => x.ToString(format, CultureInfo.InvariantCulture);
        if (report.Bends is { } b)
        {
            var key = b.Verdict switch { PitchVerdict.Flat => "flat", PitchVerdict.Sharp => "sharp", _ => "ok" };
            yield return t("learnui.tech.bend." + key).Replace("{c}", N(Math.Abs(key == "ok" ? b.WorstCents : b.MeanCents)));
        }
        if (report.Vibrato is { } v)
        {
            var key = v.Verdict switch { VibratoVerdict.Narrow => "learnui.tech.vibrato.narrow", VibratoVerdict.Uneven => "learnui.tech.vibrato.uneven", _ => "learnui.tech.vibrato.even" };
            yield return t(key).Replace("{rate}", N(v.RateHz, "0.0")).Replace("{width}", N(v.WidthCents));
        }
        if (report.Tremolo is { } tr)
            yield return t(tr.Even ? "learnui.tech.tremolo.even" : "learnui.tech.tremolo.uneven").Replace("{rate}", N(tr.PicksPerSecond)).Replace("{spread}", N(tr.SpreadMs));
        if (report.PalmMute is { } m)
            yield return !m.Muted ? t("learnui.tech.mute.open")
                : t("learnui.tech.mute.ok").Replace("{x}", N(1 / Math.Max(0.01, m.Decay)));
        if (report.Pinch is { } p)
            yield return t(p.Squealed == 0 ? "learnui.tech.pinch.none" : "learnui.tech.pinch").Replace("{n}", N(p.Squealed)).Replace("{of}", N(p.Count));
    }
}
