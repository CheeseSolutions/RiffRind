using System.Diagnostics;
using System.Text;

namespace Fretbuzz.Shots;

/// <summary>
/// --jumps: what a frame of a view costs the processor while the song plays on, and in the frames after a step of
/// <see cref="Step"/> seconds on and back (what the arrow keys do in a song) and of <see cref="Back"/> (what a song
/// does that waits for a note): a step must not cost much more than a frame of the song playing on does.
/// </summary>
internal static class Jumps
{
    private const double Step = 5, Back = 0.1, Frame = 1 / 60.0;
    private const int Shown = 20;

    /// <param name="draw">Draws the view at a time of the song.</param>
    /// <param name="starts">Where in the song to try it.</param>
    public static void Run(Action<double> draw, IReadOnlyList<double> starts)
    {
        var watch = new Stopwatch();
        double Timed(double t) { watch.Restart(); draw(t); return watch.Elapsed.TotalMilliseconds; }
        var worst = 0.0;
        foreach (var start in starts)
        {
            var at = start;
            for (var k = 0; k < 120; k++) Timed(at += Frame);
            var steady = 0.0;
            for (var k = 0; k < 60; k++) steady = Math.Max(steady, Timed(at += Frame));
            foreach (var step in new[] { Step, Step, -Step, -Step, -Back })
            {
                at += step;
                var line = new StringBuilder($"{at,7:0.00} s (step {step:+0.#;-0.#}): playing on {steady:0.0} ms at worst; after the step");
                for (var k = 0; k < Shown; k++)
                {
                    var ms = Timed(at += Frame);
                    worst = Math.Max(worst, ms);
                    line.Append($" {ms:0.0}");
                }
                Console.WriteLine(line.Append(" ms"));
            }
        }
        Console.WriteLine($"the worst frame after a step: {worst:0.0} ms");
    }
}
