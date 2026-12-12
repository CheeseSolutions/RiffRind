using System.Globalization;
using System.Numerics;
using System.Text;
using RiffRind.Charts.Guitar;
using RiffRind.Render;
using RiffRind.Songs.Guitar;
using RiffRind.Views.Body;
using RiffRind.Views.Guitar;

namespace RiffRind.Shots;

/// <summary>
/// Flicks of a ghost hand (<see cref="IHandProbe"/>: a guitar's fretting hand, a keyboard's either hand): where its
/// posture leaves its own path and is back within a frame or three, the glitch the eye catches (docs/ghost-hands.md,
/// "Flicks"). One measure for the palm and every finger, in the view's units (on the highway a string gap is 0.2),
/// so a song's moments come out as one list, the worst first.
///
/// The measure, per frame at 60 a second and per part of the hand (the palm; each finger's tip and joints): the
/// posture then against where the frames around it say it should be (a parabola through the three frames on each
/// side that leaves out the frame's neighbours: a move, however quick, lies on it; a hop out and back doesn't).
/// What a lasting change of posture explains of that (half of how far the part went over the seven frames) is
/// taken off: a finger that lands and stays is a step, listed apart, not a flick.
/// </summary>
internal sealed class Flicks(int digits)
{
    /// <summary>The frames a second the song is walked at.</summary>
    public const double Rate = 60;
    /// <summary>The palm (its knuckles and its turn), then the digits that play (the tip, where it is on the screen, and the joints).</summary>
    private const int PalmWidth = 6, FingerWidth = 7;
    private int Parts => 1 + digits;
    private int Width => PalmWidth + digits * FingerWidth;
    /// <summary>What a turn of the palm moves (the hand's width in the highway's units) and what a radian of a
    /// finger's joint moves (about a finger bone), so that angles count like places. [EST]</summary>
    private const float AcrossArm = 2f, JointArm = 0.5f;
    /// <summary>The parabola's weights for the frames 2, 3 and 4 away on each side (least squares, at its middle).</summary>
    private static readonly float[] Around = [474f / 872, 184f / 872, -222f / 872];
    private const int Side = 4, Net = 3;
    /// <summary>Flicks nearer than this are one moment.</summary>
    private const double Apart = 0.15;

    private static readonly string[] FourNames = ["palm", "index", "middle", "ring", "little"], FiveNames = ["palm", "thumb", "index", "middle", "ring", "little"];

    private readonly List<(long Frame, bool There, float[] Posture)> _frames = [];

    public readonly record struct Moment(double Time, float Flick, float Step, int Part, int Digits)
    {
        public string PartName => (Digits == 5 ? FiveNames : FourNames)[Part];
        public float Size(bool step) => step ? Step : Flick;
    }

    public void Add(long frame, IHandProbe highway)
    {
        var posture = new float[Width];
        var knuckles = highway.HandKnuckles;
        (posture[0], posture[1], posture[2]) = (knuckles.X, knuckles.Y, knuckles.Z);
        (posture[3], posture[4], posture[5]) = (highway.HandAcross.X * AcrossArm, highway.HandAcross.Y * AcrossArm, highway.HandAcross.Z * AcrossArm);
        for (var f = 0; f < digits; f++)
        {
            var (at, tip) = (PalmWidth + f * FingerWidth, highway.HandTips[f]);
            (posture[at], posture[at + 1], posture[at + 2]) = (tip.X, tip.Y, tip.Z);
            for (var j = 0; j < 4; j++) posture[at + 3 + j] = highway.HandBends[f * 4 + j] * JointArm;
        }
        _frames.Add((frame, highway.HandPresence > 0.5f, posture));
    }

    /// <summary>A part's flick and step at a frame (0 where the hand isn't there for the frames around).</summary>
    private (float Flick, float Step) At(int i, int part)
    {
        if (i < Side || i + Side >= _frames.Count) return default;
        for (var k = -Side; k <= Side; k++) if (!_frames[i + k].There) return default;
        var (from, to) = part == 0 ? (0, PalmWidth) : (PalmWidth + (part - 1) * FingerWidth, PalmWidth + part * FingerWidth);
        float off = 0, net = 0;
        for (var c = from; c < to; c++)
        {
            var expected = 0f;
            for (var k = 2; k <= Side; k++) expected += Around[k - 2] * (_frames[i - k].Posture[c] + _frames[i + k].Posture[c]);
            var (d, n) = (_frames[i].Posture[c] - expected, _frames[i + Net].Posture[c] - _frames[i - Net].Posture[c]);
            (off, net) = (off + d * d, net + n * n);
        }
        (off, net) = (MathF.Sqrt(off), MathF.Sqrt(net));
        return (MathF.Max(0, off - net / 2), MathF.Min(off, net / 2));
    }

    /// <summary>The moments of the walk from <paramref name="from"/> on, each the worst frame of those close together,
    /// the worst first: flicks of any part of the hand, or (<paramref name="steps"/>) steps of the palm, a posture
    /// that changes within a frame or two and stays. (A finger's step is a finger landing; the palm has weight.)</summary>
    public List<Moment> Moments(double from, float floor, bool steps = false)
    {
        var moments = new List<Moment>();
        for (var i = 0; i < _frames.Count; i++)
        {
            var worst = new Moment(_frames[i].Frame / Rate, 0, 0, 0, digits);
            for (var part = 0; part < (steps ? 1 : Parts); part++)
            {
                var (flick, step) = At(i, part);
                if ((steps ? step : flick) > worst.Size(steps)) worst = worst with { Flick = flick, Step = step, Part = part };
            }
            if (worst.Size(steps) < floor || worst.Time < from) continue;
            if (moments.Count > 0 && worst.Time - moments[^1].Time < Apart) { if (worst.Size(steps) > moments[^1].Size(steps)) moments[^1] = worst; }
            else
            {
                moments.Add(worst);
            }
        }
        moments.Sort((a, b) => b.Size(steps).CompareTo(a.Size(steps)));
        return moments;
    }

    /// <summary>
    /// <c>--flicks [count] [--steps count]</c>: walks the part (<c>--from</c>/<c>--to</c>), lists its worst flicks and how many there are
    /// above each of a few sizes, and with <c>--page</c> writes <c>flicks.html</c> in the folder: every listed moment
    /// as a short film of the frames around it (slowed; the fretting hand's part of the picture), to say by eye
    /// which of them are faults.
    /// </summary>
    public static void Run(string[] args, string folder, IHandProbe highway, Action<int, int, double> draw, RenderTarget target, Func<double, string> playing, Action<double>? trace, string title, double length, int width, int height, HandCheck.Words words)
    {
        double Number(string name, double otherwise) => Array.IndexOf(args, name) is var i and >= 0 && i + 1 < args.Length && double.TryParse(args[i + 1], CultureInfo.InvariantCulture, out var v) ? v : otherwise;
        double from = Number("--from", 0), to = Number("--to", length);
        var count = (int)Number("--flicks", 20);
        var floor = (float)Number("--floor", 0.01);
        var flicks = new Flicks(highway.HandDigits);
        for (var frame = (long)(Math.Max(0, from - 1) * Rate); frame / Rate < to; frame++)
        {
            draw(320, 180, frame / Rate);
            flicks.Add(frame, highway);
            // (--trace: the palm and the fingertips, with what the plan asks of each finger.)
            if (args.Contains("--trace") && frame / Rate >= from) trace?.Invoke(frame / Rate);
        }
        var moments = flicks.Moments(from, floor);
        var steps = flicks.Moments(from, 0.05f, steps: true);
        var stepCount = (int)Number("--steps", count / 2);
        float[] sizes = [0.02f, 0.03f, 0.05f, 0.08f, 0.12f], stepSizes = [0.1f, 0.15f, 0.2f, 0.3f, 0.4f];
        Console.WriteLine($"{title}: flicks of {words.Hand} (it leaves its path and is back within three frames; {words.Units})");
        Console.WriteLine("  " + string.Join(", ", sizes.Select(size => $"{moments.Count(m => m.Flick >= size)} of {size:0.00} or more")));
        foreach (var m in moments.Take(count)) Console.WriteLine($"  {m.Time,8:0.000}  flick {m.Flick:0.000}  {m.PartName,-6} {playing(m.Time)}");
        Console.WriteLine("steps of the palm (its place or turn changes within a frame or two and stays):");
        Console.WriteLine("  " + string.Join(", ", stepSizes.Select(size => $"{steps.Count(m => m.Step >= size)} of {size:0.00} or more")));
        foreach (var m in steps.Take(stepCount)) Console.WriteLine($"  {m.Time,8:0.000}  step {m.Step:0.000} {playing(m.Time)}");
        if (!args.Contains("--page")) return;

        // The films: the frames around each moment, as the game draws them on the way there.
        const int Before = 9, After = 9;
        var page = new StringBuilder("""
            <!doctype html><meta charset=utf-8><title>RiffRind flicks</title>
            <style>
              body { background: #14141a; color: #e6e6ee; font: 14px system-ui; margin: 24px; }
              section { display: inline-block; margin: 0 16px 28px 0; vertical-align: top; }
              img { display: block; border-radius: 6px; background: #1d1d26; }
              h3 { margin: 0 0 4px; font-size: 15px; } p { margin: 2px 0 6px; color: #a0a0b4; max-width: 960px; }
              button { background: #2a2a38; color: inherit; border: 0; border-radius: 4px; padding: 3px 9px; margin-right: 4px; }
              button.on { background: #5b6ee1; } .say { margin-left: 24px; } h2 { margin: 28px 0 12px; } textarea { background: #1d1d26; color: inherit; border: 0; }
            </style>
            <p>Each film is the nineteen frames around a moment, played slowed (the buttons change the speed; "step" goes frame by frame on a click of the picture). Frame 0 is the moment. Say of each whether the hand glitches there; the verdicts collect at the bottom.</p>

            """);
        var number = 0;
        foreach (var (list, step) in new[] { (moments.Take(count), false), (steps.Take(stepCount), true) })
        {
            page.Append(step ? "<h2>Steps of the palm</h2>\n" : "<h2>Flicks</h2>\n");
            foreach (var m in list)
            {
                number++;
                var middle = (long)Math.Round(m.Time * Rate);
                for (var frame = middle - Before - (long)(1.5 * Rate); frame < middle - Before; frame++) draw(320, 180, Math.Max(0, frame / Rate));
                for (var k = -Before; k <= After; k++)
                {
                    draw(width, height, (middle + k) / Rate);
                    var (pixels, w, h) = Cut(target.ReadPixels(), width, height);
                    Png.Write(Path.Combine(folder, $"flick-{number:00}-{k + Before:00}.png"), pixels, w, h);
                }
                var name = $"{(step ? "step" : "flick")} {m.Time:0.00} {(step ? "palm" : m.PartName)} {m.Size(step):0.000}";
                page.Append($"<section data-name='{name}'><h3>{number}. {m.Time:0.00} s · {(step ? "palm" : m.PartName)} · {(step ? "step" : "flick")} {m.Size(step):0.000}</h3><p>{playing(m.Time)}</p>"
                    + $"<img data-film='flick-{number:00}-' width=960><div><button data-ms=267>1/16</button><button data-ms=67>1/4</button><button data-ms=17>real</button><button data-ms=0>step</button> <span></span>"
                    + "<span class=say><button data-say=glitch>glitch</button><button data-say=fine>fine</button><button data-say=unsure>unsure</button></span></div></section>\n");
            }
        }
        page.Append("<h2>Your verdicts</h2><p>Copy this back:</p><textarea id=verdicts rows=12 cols=80 readonly></textarea>\n");
        page.Append($$"""
            <script>
            const frames = {{Before + After + 1}};
            for (const img of document.querySelectorAll('img[data-film]')) {
              let at = 0, timer = 0;
              const label = img.parentElement.querySelector('span');
              const show = () => { img.src = img.dataset.film + String(at).padStart(2, '0') + '.png'; label.textContent = (at - {{Before}} > 0 ? '+' : '') + (at - {{Before}}); };
              const play = ms => { clearInterval(timer); if (ms > 0) timer = setInterval(() => { at = (at + 1) % frames; show(); }, ms); };
              img.onclick = () => { at = (at + 1) % frames; show(); };
              for (const b of img.parentElement.querySelectorAll('button[data-ms]')) b.onclick = () => play(+b.dataset.ms);
              show(); play(67);
            }
            const said = JSON.parse(localStorage.getItem(location.pathname) || '{}');
            const tell = () => {
              localStorage.setItem(location.pathname, JSON.stringify(said));
              document.getElementById('verdicts').value = [...document.querySelectorAll('section')].map(s => s.dataset.name + ': ' + (said[s.dataset.name] || '-')).join('\n');
              for (const b of document.querySelectorAll('button[data-say]')) b.classList.toggle('on', said[b.closest('section').dataset.name] === b.dataset.say);
            };
            for (const b of document.querySelectorAll('button[data-say]')) b.onclick = () => { said[b.closest('section').dataset.name] = b.dataset.say; tell(); };
            tell();
            </script>
            """);
        File.WriteAllText(Path.Combine(folder, "flicks.html"), page.ToString());
        Console.WriteLine($"films in {Path.Combine(folder, "flicks.html")}");
    }

    /// <summary>The hands' part of the picture.</summary>
    private static (byte[], int, int) Cut(byte[] rgb, int width, int height)
    {
        // (The whole width: the hand is wherever on the neck the song has it.)
        int x0 = 0, y0 = (int)(0.35f * height), w = width, h = height - y0;
        var cut = new byte[w * h * 3];
        for (var y = 0; y < h; y++) Buffer.BlockCopy(rgb, ((y0 + y) * width + x0) * 3, cut, y * w * 3, w * 3);
        return (cut, w, h);
    }
}

/// <summary>What the flick listing says of a guitar chart.</summary>
internal static class GuitarFlicks
{
    /// <summary>What the chart plays around a moment: the notes within a tenth of a second, for the listing.</summary>
    public static string Playing(this GuitarChart chart, double time)
    {
        var text = new StringBuilder();
        foreach (var note in chart.Notes)
        {
            if (note.Time > time + 0.1) break;
            if (note.Time < time - 0.1 && note.Time + note.Sustain < time) continue;
            if (note.Time < time - 0.1 && note.MaxBend <= 0 && note.SlideTo < 0 && !note.Has(Technique.Vibrato)) continue;
            var marks = note.Techniques & ~(Technique.LetRing | Technique.Accent);
            text.Append($" s{note.String}f{note.Fret}{(note.Time < time - 0.1 ? "~" : "")}{(note.MaxBend > 0 ? " bend" : "")}{(note.SlideTo >= 0 ? " slide" : "")}{(marks != 0 ? " " + marks : "")};");
        }
        return text.Length == 0 ? " nothing struck" : text.ToString().TrimEnd(';');
    }

    /// <summary>A line per frame for <c>--trace</c>: the palm and the fingertips along the neck, with the plan's fret and press per finger.</summary>
    public static Action<double> Trace(this GuitarChart chart, HighwayView highway) => time =>
    {
        var pose = new RiffRind.Charts.Guitar.Hands.HandPose();
        chart.Hands.At(time, ref pose);
        Console.WriteLine($"  {time,8:0.000}  palm {highway.HandKnuckles.X,6:0.00} pos {pose.Position,5:0.00} | " + string.Join(" | ", Enumerable.Range(0, 4).Select(f =>
            $"x {highway.HandTips[f].X,6:0.00} f {pose[f].Fret,5:0.00} s {pose[f].String,3:0.0} p {pose[f].Press:0.0}")));
    };
}
