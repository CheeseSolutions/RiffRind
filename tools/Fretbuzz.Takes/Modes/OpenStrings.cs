using Fretbuzz.Analysis.Guitar;
using Fretbuzz.Songs.Guitar;
using Fretbuzz.Songs.Library;

internal static class OpenStringsMode
{
    public static readonly Mode Mode = new("--open-strings", """
        --open-strings [takes folder or take.json] [--list]
            What the open string detector (guitar navigation, ADR 0013) makes of the takes: how many charted single
            open-string notes it names, and how often other playing presses a "button".
            --list  the onsets it got wrong or pressed a button at
        """, [new("--open-strings"), new("--list")], Run);

    private static void Run(CommandLine command, ISongFormat[] formats)
    {
        foreach (var file in Take.Files(command))
            if (Take.Load(file, formats) is { } t) OpenStrings(t, Path.GetFileName(file), command.Has("--list"));
    }

    private static void OpenStrings(Take take, string name, bool list)
    {
        var chart = take.Chart;
        var tuning = chart.Track.Tuning;
        var detector = new OpenStringDetector(take.Rate, tuning) { Cents = chart.Track.CentOffset + take.TuningOffset };
        var readings = new List<OpenStringReading>();
        var plucked = new List<int>();
        for (var i = 0; i < take.Audio.Length; i += 512)
        {
            var before = detector.Last;
            detector.Process(take.Audio.AsSpan(i, Math.Min(512, take.Audio.Length - i)), plucked);
            if (detector.Last != before) readings.Add(detector.Last);
        }
        // What the chart has at each onset: a single open string, a single fretted note at an open string's pitch
        // (can't be told apart), or something else.
        int openHit = 0, openMissed = 0, openWrong = 0, samePitch = 0, samePitchPressed = 0, other = 0, otherPressed = 0;
        foreach (var r in readings)
        {
            var expected = -1;
            var kind = "other";
            var what = "";
            var nearest = double.MaxValue;
            foreach (var group in chart.Groups)
            {
                var d = (r.Sample - take.SampleAt(group.Time)) * 1000.0 / take.Rate;
                if (Math.Abs(d) >= Math.Abs(nearest)) continue;
                nearest = d;
                var n = chart.Notes[group.First];
                what = $"{group.Midis.Length} note(s), string {n.String} fret {n.Fret} {n.Techniques}";
            }
            for (var g = 0; g < chart.Groups.Length; g++)
            {
                var group = chart.Groups[g];
                if (Math.Abs(take.SampleAt(group.Time) - r.Sample) > 0.1 * take.Rate) continue;
                if (group.Unpitched || group.Midis.Length != 1) { kind = "other"; break; }
                var note = chart.Notes[group.First];
                var open = Array.IndexOf(tuning, group.Midis[0]);
                kind = note.Fret == 0 && !note.Has(Technique.Harmonic) ? "open" : open >= 0 ? "same pitch" : "other";
                expected = kind == "other" ? -1 : kind == "open" ? note.String : open;
                break;
            }
            var time = (r.Sample - take.Anchors[0].Sample) / (double)take.Rate + take.Anchors[0].Chart;
            var line = $"    {(int)time / 60}:{time % 60:00.00} {kind,-10} expected {expected,2} heard {r.String,2}  salience {r.Salience:0.00} rise {r.Rise:0.00} odd {r.Odd:0.00} margin {r.Margin:0.00}  | {nearest:+0;-0} ms from: {what}";
            switch (kind)
            {
                case "open":
                    if (r.String == expected) openHit++; else if (r.String < 0) openMissed++; else openWrong++;
                    if (list) Console.WriteLine(line);
                    break;
                case "same pitch":
                    samePitch++;
                    if (r.String >= 0) samePitchPressed++;
                    break;
                default:
                    other++;
                    if (r.String >= 0) { otherPressed++; if (list) Console.WriteLine(line); }
                    break;
            }
        }
        var minutes = take.Audio.Length / (double)take.Rate / 60;
        Console.WriteLine($"{name}: {minutes:0.0} min, {readings.Count} onsets");
        Console.WriteLine($"  open strings charted alone: {openHit + openMissed + openWrong}: named {openHit}, not heard {openMissed}, wrong string {openWrong}");
        Console.WriteLine($"  fretted at an open string's pitch: {samePitch}: pressed {samePitchPressed} (can't be told apart)");
        Console.WriteLine($"  everything else: {other} onsets: pressed {otherPressed} ({otherPressed / minutes:0.0} per minute)");
    }
}
