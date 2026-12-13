using System.Globalization;
using System.Numerics;
using RiffRind.Views.Body;
using RiffRind.Views.Guitar;

namespace RiffRind.Shots;

/// <summary>
/// <c>--song &lt;file&gt; --check</c>: a whole part drawn frame by frame (small, nothing written) and its ghost hand
/// measured through <see cref="IHandProbe"/>: fingers out of shape, jerks, starts and stops, twitches, joints that
/// snap, fingertips drawn off their place, restless free fingers. The same measures for a hand on any instrument;
/// what only a guitar's hands have (the neck's wood, the bracing thumb, plucking fingers) is asked of the highway.
/// </summary>
internal static class HandCheck
{
    /// <summary>What the listing calls an instrument's things: the place a finger plays in, what it presses, the
    /// palm's four numbers after the joints (<see cref="IHandProbe.HandBends"/>) and each digit.</summary>
    public sealed record Words(string Place, string On, string[] Palm, Func<int, string> Digit, string Hand, string Units)
    {
        public static Words Guitar { get; } = new("fret", "string",
            ["the palm's turn", "the palm along the neck", "the palm past the edge", "the palm toward the player"], f => $"finger {f + 1}",
            "the fretting hand", "highway units, a string gap is 0.2");
        private static readonly string[] Five = ["the thumb", "finger 2", "finger 3", "finger 4", "finger 5"];
        public static Words Keyboard(string hand) => new("key", "key",
            ["the palm's turn", "the palm along the keys", "the palm above the keys", "the palm toward the player"], f => Five[f],
            $"the {hand} hand", "view units, a white key is at most 0.42");
    }

    public static void Run(string[] args, IHandProbe hand, HighwayView? guitar, Action<double> draw, string title, double length, Words words)
    {
        var n = hand.HandDigits;
        // --check: the whole part drawn at 30 frames a second (small, nothing written), listing where a pressing
        // finger of the ghost hand was bent out of shape (HighwayView.HandStrain) and by how much at its worst.
        var runs = new List<(double From, double To, float Worst, double At)>();
        double Number(string name, double otherwise)
        {
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? double.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture) : otherwise;
        }
        double from = Number("--from", 0), to = Number("--to", length);
        for (var t = Math.Max(0, from - 1); t < to; t += 1 / 30.0)
        {
            draw(t);
            if (hand.HandStrain < 0.08f) continue;
            if (runs.Count > 0 && t - runs[^1].To < 0.5) runs[^1] = (runs[^1].From, t, Math.Max(runs[^1].Worst, hand.HandStrain), hand.HandStrain > runs[^1].Worst ? t : runs[^1].At);
            else runs.Add((t, t, hand.HandStrain, t));
        }
        Console.WriteLine($"{title}: {runs.Count} passages with a finger out of shape");
        foreach (var r in runs.OrderByDescending(r => r.Worst).Take(25)) Console.WriteLine($"  {r.From,7:0.00}-{r.To,7:0.00}  worst {r.Worst:0.00} of a finger's length at {r.At:0.00}");
        // And where the hand jerks: the knuckles' way and the hand's turn from one frame to the next at 60 frames a
        // second (world units, a fret low on the neck is about 1; degrees).
        var jerks = new List<(double At, float Moved, float Turned)>();
        // And where it starts or stops at a stroke: its velocity changing by more than this from one frame to the next
        // (world units a frame: from rest to 15 units a second within a sixtieth). Quick moves the music asks for (a
        // slide of twelve frets) are jerks above but not this: they speed up and slow down.
        const float Kick = 0.25f;
        var kicks = new List<(double At, float By)>();
        var (wasVelocity, wasMoving) = (default(Vector3), false);
        var (was, wasAcross, wasThere) = (default(Vector3), default(Vector3), false);
        // And how restless the free fingers are: a fingertip that doesn't press, against the hand's knuckles. How far it
        // travels a second, how often it turns back (off the strings and on again, or along the neck) and its
        // fastest (world units; the string gap is 0.2).
        var (inNeckFrames, inNeckWorst, inNeckSum, thereFrames) = (0, float.MinValue, 0.0, 0);
        // (Frames where the thumb that braces a bend falls short of its place over the neck's edge by more than a fifth of the back's half.)
        var (thumbShort, thumbWorst) = (0, 0f);
        // And joints that snap: a finger's joint or the palm's place changing by more than a hand does in a sixtieth
        // of a second (0.25 radians: 15 radians a second).
        var wasBends = new float[4 * n + 4];
        var snaps = new List<(double At, int Joint, float By)>();
        // And pressing fingertips drawn outside their fret's wires: the picture of a wrong note.
        var offFret = new List<(double At, float By)>();
        // And pressing fingertips that stand on their nails (their last bone past straight into the board toward the
        // hand's edge) or lean far along the neck: a guitarist presses with the pad, the last bone near upright.
        const float NailLean = -0.17f, AlongLean = 0.6f;
        var (onNails, alongFar, leanFrames) = (new List<(double At, int Finger, float By)>(), new List<(double At, int Finger, float By)>(), 0);
        var (acrossSum, alongSum) = (0.0, 0.0);
        // And fingers that hold the tremolo bar while the hand plays, drawn off it.
        var (offBar, throughBar, inStrings) = (new List<(double At, float By)>(), new List<(double At, float By)>(), new List<(double At, float By)>());
        var (barHeldFrames, barWorst) = (0, float.NegativeInfinity);
        var (drawing, drawn) = (0.0, 0);
        // (Each second's frames' time, for the slowest passages.)
        var perSecond = new Dictionary<int, (double Ms, int Frames, double Worst)>();
        var wasTips = new Vector3[n];
        var wasMoves = new Vector3[n];
        var steady = new int[n];
        double freeTime = 0, freePath = 0;
        var turns = 0;
        var speeds = new List<float>();
        // The picking hand's fingers (a part played with them): tips that jump, and tips on a string that aren't at it.
        const float TipJump = 0.3f; // (a stroke through a string is half that: 0.19 in the frame it lets go)
        var (pluckFrames, tipJumps, tipOff, tipOffWorst, tipFastest, wasPlucking) = (0, 0, 0, 0f, 0f, false);
        var wasPluckTips = new Vector3[4];
        var (jerkCaught, jerkShift, kickCaught, kickShift, framesSeen, framesCaught, framesUnreached, wasCaught, wasPosition) = (0, 0, 0, 0, 0, 0, 0, 0f, 0f);
        var (pressed, strained, strainSum) = (0, 0, 0.0);
        var (kickUnreached, lastUnreached) = (0, double.MinValue);
        var (kickWithFit, kickAlone, lastFitKick, wasSolvedVelocity) = (0, 0, double.MinValue, default(Vector3));
        var alone = new List<double>();
        var unreachedAt = new List<(double From, double To, float By)>();
        const float Blip = 0.03f;
        const float BarOffMost = 1.5f; // (millimetres of hand: a finger on the arm, in neither the arm nor the strings)
        var (blips, blipsStill, blipsCaught, wasAccel) = (0, 0, 0, default(Vector3));
        var blipsAt = new List<(double T, float By)>();
        var (wasPress, wasTipAt, kinds, lastSlide, lastShift, lastPressing) = (new float[n], new Vector3[n], new int[4], double.MinValue, double.MinValue, double.MinValue);
        List<double>[] kindsAt = [[], [], [], []];
        var (travel, fitTravel) = (0.0, 0.0);
        var (solveLeaps, solveBig, costSum, wasSolved) = (0, 0, 0.0, default(Vector3));
        for (var t = Math.Max(0, from - 1); t < to; t += 1 / 60.0)
        {
            var began = System.Diagnostics.Stopwatch.GetTimestamp();
            draw(t);
            var took = System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds;
            (drawing, drawn) = (drawing + took, drawn + 1);
            if (t >= from)
            {
                var second = perSecond.GetValueOrDefault((int)t);
                perSecond[(int)t] = (second.Ms + took, second.Frames + 1, Math.Max(second.Worst, took));
            }
            var there = hand.HandPresence > 0.5f;
            if (there && wasThere && t >= from)
            {
                var moved = Vector3.Distance(hand.HandKnuckles, was);
                var turned = MathF.Acos(Math.Clamp(Vector3.Dot(hand.HandAcross, wasAcross), -1, 1)) * 180 / MathF.PI;
                if (moved > 0.12f || turned > 2.5f) jerks.Add((t, moved, turned));
                // (What the frame's move goes with: the palm brought up at once, a finger that can't reach, the plan's own shift.)
                var shifting = MathF.Abs(hand.HandPosition - wasPosition) > 0.02f;
                var caught = MathF.Abs(hand.HandCaughtUp - wasCaught) > 0.1f;
                if (moved > 0.12f || turned > 2.5f) { jerkCaught += caught ? 1 : 0; jerkShift += !caught && shifting ? 1 : 0; }
                if (wasMoving && (hand.HandKnuckles - was - wasVelocity).Length() > Kick) { kickCaught += caught ? 1 : 0; kickShift += !caught && shifting ? 1 : 0; }
                if (hand.HandUnreached > 1.5f) lastUnreached = t;
                if (hand.HandUnreached > 1.5f) { if (unreachedAt.Count == 0 || t - unreachedAt[^1].To > 0.1) unreachedAt.Add((t, t, hand.HandUnreached)); else unreachedAt[^1] = (unreachedAt[^1].From, t, MathF.Max(unreachedAt[^1].By, hand.HandUnreached)); }
                if (wasMoving && (hand.HandKnuckles - was - wasVelocity).Length() > Kick && t - lastUnreached < 0.15) kickUnreached++;
                for (var f = 0; f < n; f++) if (hand.HandPresses[f] > 0.9f) { pressed++; break; }
                if (hand.HandStrain > 0.03f) strained++;
                strainSum += hand.HandStrain;
                var solvedMove = (hand.HandSolved - wasSolved).Length();
                {
                    var (slides, presses2) = (false, false);
                    for (var f = 0; f < n; f++)
                    {
                        if (hand.HandPresses[f] > 0.9f && wasPress[f] > 0.9f && MathF.Abs(hand.HandTips[f].X - wasTipAt[f].X) > 0.04f) slides = true;
                        if (MathF.Abs(hand.HandPresses[f] - wasPress[f]) > 0.15f) presses2 = true;
                        (wasPress[f], wasTipAt[f]) = (hand.HandPresses[f], hand.HandTips[f]);
                    }
                    if (slides) lastSlide = t;
                    if (presses2) lastPressing = t;
                    if (MathF.Abs(hand.HandPosition - wasPosition) > 0.02f) lastShift = t;
                    if (wasMoving && (hand.HandKnuckles - was - wasVelocity).Length() > Kick)
                    {
                        var kind = t - lastSlide < 0.035 ? 0 : t - lastShift < 0.035 ? 1 : t - lastPressing < 0.035 ? 2 : 3;
                        kinds[kind]++;
                        kindsAt[kind].Add(t);
                    }
                }
                {
                    // A blip: the hand speeds up and slows down again within two frames (what the eye sees as a twitch).
                    var accel = wasMoving ? hand.HandKnuckles - was - wasVelocity : default;
                    if (wasMoving && accel.Length() > Blip && wasAccel.Length() > Blip && Vector3.Dot(accel, wasAccel) < -0.5f * accel.Length() * wasAccel.Length())
                    {
                        blips++;
                        if (hand.HandCaughtUp > 0.02f || wasCaught > 0.02f) blipsCaught++;
                        if (t - lastSlide >= 0.035) { blipsStill++; blipsAt.Add((t - 1 / 60.0, MathF.Min(accel.Length(), wasAccel.Length()))); }
                    }
                    wasAccel = accel;
                }
                var solvedVelocity = hand.HandSolved - wasSolved;
                if (wasMoving) { travel += (hand.HandKnuckles - was).Length(); fitTravel += solvedMove; }
                var fitKicks = wasMoving && (solvedVelocity - wasSolvedVelocity).Length() > Kick;
                if (fitKicks) lastFitKick = t;
                if (wasMoving && (hand.HandKnuckles - was - wasVelocity).Length() > Kick) { if (t - lastFitKick < 0.035) { kickWithFit++; } else { kickAlone++; if (alone.Count < 60) alone.Add(t); } }
                wasSolvedVelocity = solvedVelocity;
                if (wasMoving) { if (solvedMove > 0.12f) solveLeaps++; if (solvedMove > 0.36f) solveBig++; costSum += hand.HandSolvedCost; }
                wasSolved = hand.HandSolved;
                (framesSeen, framesCaught, framesUnreached) = (framesSeen + 1, framesCaught + (hand.HandCaughtUp > 0.02f ? 1 : 0), framesUnreached + (hand.HandUnreached > 1.5f ? 1 : 0));
                var velocity = hand.HandKnuckles - was;
                if (wasMoving && (velocity - wasVelocity).Length() > Kick) kicks.Add((t, (velocity - wasVelocity).Length()));
                (wasVelocity, wasMoving) = (velocity, true);
                if (args.Contains("--trace")) Console.WriteLine($"  {t,7:0.000}  {hand.HandKnuckles.X - was.X,6:0.00} {hand.HandKnuckles.Y - was.Y,6:0.00} {hand.HandKnuckles.Z - was.Z,6:0.00}  strain {hand.HandStrain:0.00}  fit {hand.HandSolved.X,6:0.00} {hand.HandSolved.Y,6:0.00} {hand.HandSolved.Z,6:0.00} at {hand.HandKnuckles.X,6:0.00} {hand.HandKnuckles.Y,6:0.00} {hand.HandKnuckles.Z,6:0.00} up {hand.HandCaughtUp:0.00} press {string.Join(" ", Enumerable.Range(0, n).Select(f => hand.HandPresses[f].ToString("0.0")))} pos {hand.HandPosition:0.00} cost {hand.HandSolvedCost:0.00}");
            }
            if (there && wasThere && t >= from)
            {
                var (worst, joint) = (0f, -1);
                for (var j = 0; j < 4 * n + 4; j++)
                    if (MathF.Abs(hand.HandBends[j] - wasBends[j]) > worst) (worst, joint) = (MathF.Abs(hand.HandBends[j] - wasBends[j]), j);
                if (worst > 0.25f) snaps.Add((t, joint, worst));
                if (args.Contains("--joints")) Console.WriteLine($"  j {t,7:0.000}  index {hand.HandBends[0],5:0.00} {hand.HandBends[1],5:0.00} {hand.HandBends[2],5:0.00} {hand.HandBends[3],5:0.00}  middle {hand.HandBends[5],5:0.00} {hand.HandBends[6],5:0.00}  ring {hand.HandBends[9],5:0.00} {hand.HandBends[10],5:0.00}  palm {hand.HandBends[4 * n],5:0.00} {hand.HandBends[4 * n + 1],5:0.00} {hand.HandBends[4 * n + 2],5:0.00} {hand.HandBends[4 * n + 3],5:0.00}  up {hand.HandCaughtUp:0.00} tip {hand.HandTips[0].X,6:0.00} {hand.HandTips[0].Y,6:0.00} {hand.HandTips[0].Z,6:0.00}");
            }
            if (there && t >= from && hand.HandOffPlace > 0.02f) offFret.Add((t, hand.HandOffPlace));
            if (there && t >= from && guitar is not null)
            {
                var leans = guitar.HandTipLeans.ToArray();
                for (var f = 0; f < leans.Length; f++)
                {
                    if (float.IsNaN(leans[f].X)) continue;
                    (leanFrames, acrossSum, alongSum) = (leanFrames + 1, acrossSum + leans[f].X, alongSum + MathF.Abs(leans[f].Y));
                    if (leans[f].X < NailLean) onNails.Add((t, f, -leans[f].X));
                    if (MathF.Abs(leans[f].Y) > AlongLean) alongFar.Add((t, f, MathF.Abs(leans[f].Y)));
                }
                if (args.Contains("--leans")) Console.WriteLine($"  lean {t,7:0.000}  " + string.Join("  ", Enumerable.Range(0, leans.Length).Select(f => float.IsNaN(leans[f].X) ? "    -       " : $"{leans[f].X * 180 / MathF.PI,5:0} {leans[f].Y * 180 / MathF.PI,5:0}")));
            }
            if (t >= from && guitar?.BarGrip is { } bar)
            {
                (barHeldFrames, barWorst) = (barHeldFrames + 1, MathF.Max(barWorst, bar.Off));
                if (bar.Off > BarOffMost) offBar.Add((t, bar.Off));
                if (bar.Through > BarOffMost) throughBar.Add((t, bar.Through));
                if (bar.InStrings > BarOffMost) inStrings.Add((t, bar.InStrings));
            }
            hand.HandBends.CopyTo(wasBends);
            if (there && t >= from)
            {
                thereFrames++;
                if (guitar is not null)
                {
                    if (guitar.HandThumbShort > 0.2f) { thumbShort++; thumbWorst = MathF.Max(thumbWorst, guitar.HandThumbShort); }
                    if (guitar.HandInNeck > 1) inNeckFrames++;
                    inNeckWorst = MathF.Max(inNeckWorst, guitar.HandInNeck);
                    inNeckSum += guitar.HandInNeck;
                }
            }
            for (var f = 0; f < n; f++)
            {
                var tip = hand.HandTips[f] - hand.HandKnuckles;
                if (!there || !wasThere || hand.HandPresses[f] > 0.1f) { steady[f] = 0; wasTips[f] = tip; continue; }
                var move = tip - wasTips[f];
                if (steady[f] >= 1 && t >= from)
                {
                    freeTime += 1 / 60.0;
                    freePath += move.Length();
                    speeds.Add(move.Length() * 60);
                    // (A turn: it was going one way by more than a trifle and now goes the other.)
                    if (steady[f] >= 2)
                    {
                        foreach (var (now, then) in new[] { (move.X, wasMoves[f].X), (move.Z, wasMoves[f].Z) })
                            if (now * then < 0 && MathF.Abs(now) > 0.002f && MathF.Abs(then) > 0.002f) turns++;
                    }
                }
                (wasTips[f], wasMoves[f]) = (tip, move);
                steady[f]++;
            }
            if (guitar is not null && guitar.PluckingWithFingers && t >= from)
            {
                pluckFrames++;
                var (jumped, off) = (false, false);
                for (var f = 0; f < 4; f++)
                {
                    var moved = Vector3.Distance(guitar.PluckTips[f], wasPluckTips[f]);
                    if (wasPlucking) (tipFastest, jumped) = (MathF.Max(tipFastest, moved), jumped || moved > TipJump);
                    (tipOffWorst, off) = (MathF.Max(tipOffWorst, guitar.PluckOff[f]), off || guitar.PluckOff[f] > 1);
                }
                if (args.Contains("--trace") && wasPlucking) Console.WriteLine($"  {t,7:0.000}  tips " + string.Join(" ", Enumerable.Range(0, 4).Select(f => $"{Vector3.Distance(guitar.PluckTips[f], wasPluckTips[f]),5:0.00}")));
                if (jumped && args.Contains("--all")) Console.WriteLine($"  {t,7:0.000}  a plucking tip jumps");
                if (jumped) tipJumps++;
                if (off) tipOff++;
            }
            wasPlucking = guitar is not null && guitar.PluckingWithFingers && t >= from;
            guitar?.PluckTips.CopyTo(wasPluckTips);
            if (!(there && wasThere)) wasMoving = false;
            (was, wasAcross, wasThere) = (hand.HandKnuckles, hand.HandAcross, there);
            (wasCaught, wasPosition) = (hand.HandCaughtUp, hand.HandPosition);
        }
        static string WorstLeans(List<(double At, int Finger, float By)> found) => string.Join(" ", found.GroupBy(o => (int)o.At).OrderByDescending(g => g.Max(o => o.By)).Take(12)
            .Select(g => $"{g.Key}s:{g.Count()}({g.Max(o => o.By) * 180 / MathF.PI:0}° finger {g.MaxBy(o => o.By).Finger + 1})"));
        if (leanFrames > 0)
        {
            Console.WriteLine($"pressing fingertips: last bone {acrossSum / leanFrames * 180 / Math.PI:0}° from upright across the strings on average, {alongSum / leanFrames * 180 / Math.PI:0}° along the neck");
            Console.WriteLine($"{onNails.Count} fingertip frames on the nail (last bone over 10° past upright toward the hand's edge): {WorstLeans(onNails)}");
            Console.WriteLine($"{alongFar.Count} fingertip frames leaning over {AlongLean * 180 / MathF.PI:0}° along the neck: {WorstLeans(alongFar)}");
        }
        Console.WriteLine($"{offFret.Count} frames with a pressing finger drawn outside its {words.Place}" + (offFret.Count > 0 ? ": " + string.Join(" ", offFret.GroupBy(o => (int)o.At).OrderByDescending(g => g.Max(o => o.By)).Take(40).Select(g => $"{g.Key}s:{g.Count()}({g.Max(o => o.By):0.00})")) : ""));
        if (barHeldFrames > 0)
        {
            static string Worst(List<(double At, float By)> list) => list.Count == 0 ? "" : ": " + string.Join(" ", list.GroupBy(o => Math.Round(o.At, 1)).OrderByDescending(g => g.Max(o => o.By)).Take(20).Select(g => $"{g.Key:0.0}s({g.Max(o => o.By):0.0})"));
            Console.WriteLine($"{offBar.Count} of {barHeldFrames} frames with the hand on the bar and a holding finger more than {BarOffMost} mm off it (worst {barWorst:0.0} mm){Worst(offBar)}");
            Console.WriteLine($"{throughBar.Count} of {barHeldFrames} frames with the hand on the bar and a bone more than {BarOffMost} mm in it{Worst(throughBar)}");
            Console.WriteLine($"{inStrings.Count} of {barHeldFrames} frames with the hand on the bar and a holding finger more than {BarOffMost} mm in the strings or the body{Worst(inStrings)}");
        }
        Console.WriteLine($"{jerks.Count} frames where the hand jerks");
        Console.WriteLine($"{drawing / Math.Max(1, drawn):0.00} ms to draw a frame (320 x 180, on this machine); the slowest seconds (average, worst frame): "
            + string.Join(" ", perSecond.OrderByDescending(p => p.Value.Ms / p.Value.Frames).Take(15).Select(p => $"{p.Key}s:{p.Value.Ms / p.Value.Frames:0.0}/{p.Value.Worst:0.0}")));
        Console.WriteLine($"of the jerks {jerkCaught} as the palm is brought up at once, {jerkShift} more in the plan's shifts; of the starts and stops {kickCaught} and {kickShift}; the palm is brought up in {framesCaught} of {framesSeen} frames, a pressing finger can't reach in {framesUnreached} ({kickUnreached} of the starts and stops are within 0.15 s after such a frame)");
        Console.WriteLine($"the moment's own fit moves more than a jerk in {solveLeaps} frames, more than three in {solveBig}; it leaves {costSum / Math.Max(1, framesSeen):0.000} on average");
        Console.WriteLine($"of the starts and stops {kickWithFit} come as the moment's own fit starts or stops (the fingers' own motion), {kickAlone} without: {string.Join(' ', alone.Take(30).Select(a => a.ToString("0.00", CultureInfo.InvariantCulture)))}");
        Console.WriteLine($"the palm travels {travel:0} units in all, the moment's own fit {fitTravel:0}");
        Console.WriteLine($"the starts and stops by what the plan does: {kinds[0]} in a slide, {kinds[1]} in a shift, {kinds[2]} as a finger presses or lets go, {kinds[3]} in none of these");
        if (args.Contains("--trace")) for (var k = 0; k < 4; k++) Console.WriteLine($"  kind {k}: {string.Join(' ', kindsAt[k].Take(40).Select(a => a.ToString("0.00", CultureInfo.InvariantCulture)))}");
        Console.WriteLine($"{blips} twitches (the hand speeds up and slows again within two frames, by more than {Blip}), {blipsStill} of them outside slides, {blipsCaught} as the palm is brought up: {string.Join(' ', blipsAt.OrderByDescending(b => b.By).Take(args.Contains("--trace") ? 60 : 12).Select(b => $"{b.T.ToString("0.00", CultureInfo.InvariantCulture)}({b.By.ToString("0.00", CultureInfo.InvariantCulture)})"))}");
        Console.WriteLine($"{unreachedAt.Count} passages where a pressing finger can't reach its {words.On} with the palm at its place: {string.Join(' ', unreachedAt.OrderByDescending(u => u.By).Take(args.Contains("--trace") ? 200 : 15).Select(u => $"{u.From.ToString("0.00", CultureInfo.InvariantCulture)}-{u.To.ToString("0.00", CultureInfo.InvariantCulture)}({u.By.ToString("0.0", CultureInfo.InvariantCulture)})"))}");
        Console.WriteLine($"pressing fingers short of their {words.On}s: in {strained} frames by more than 3 % of the finger's length, {1000 * strainSum / Math.Max(1, framesSeen):0.00} thousandths on average");
        Console.WriteLine($"{kicks.Count} frames where the hand starts or stops at a stroke" + (kicks.Count > 0 ? ": " + string.Join(" ", kicks.OrderByDescending(k => k.By).Take(40).Select(k => $"{k.At:0.00}({k.By:0.00})")) : ""));
        if (pluckFrames > 0) Console.WriteLine($"plucking fingers ({pluckFrames} frames): {tipJumps} frames where a tip jumps (more than {TipJump} units; fastest {tipFastest:0.00}), {tipOff} with a tip on its string further than its radius from it (worst {tipOffWorst:0.00} radii)");
        if (guitar is not null) Console.WriteLine($"{thumbShort} frames where the bracing thumb misses its place over the neck (worst {thumbWorst:0.00} of the back's half)");
        if (guitar is not null && thereFrames > 0) Console.WriteLine($"palm in the neck: {inNeckFrames} of {thereFrames} frames deeper than 1 mm, worst {inNeckWorst:0.0} mm, on average {inNeckSum / thereFrames:0.0} mm (negative: clear)");
        string Joint(int j) => j >= 4 * n ? words.Palm[j - 4 * n]
            : $"{words.Digit(j / 4)}'s {new[] { "spread", "knuckle", "middle joint", "end joint" }[j % 4]}";
        Console.WriteLine($"{snaps.Count} frames where a joint snaps");
        foreach (var group in snaps.GroupBy(x => x.Joint).OrderByDescending(g => g.Count())) Console.WriteLine($"  {group.Count(),5}  {Joint(group.Key)}, worst {group.Max(x => x.By):0.00} at {group.MaxBy(x => x.By).At:0.00}; " + string.Join(" ", group.GroupBy(x => (int)x.At).OrderByDescending(g => g.Count()).Take(12).Select(g => $"{g.Key}s:{g.Count()}")));
        speeds.Sort();
        if (freeTime > 0) Console.WriteLine($"free fingers: {freePath / freeTime:0.00} units a second, {turns / freeTime:0.00} turns a second, fastest {speeds[^1]:0.0}, 99 % under {speeds[(int)(speeds.Count * 0.99)]:0.0}, 90 % under {speeds[(int)(speeds.Count * 0.9)]:0.0} units a second ({freeTime:0} finger-seconds)");
        if (args.Contains("--all")) foreach (var j in jerks) Console.WriteLine($"  {j.At,7:0.000}  moved {j.Moved:0.00}  turned {j.Turned:0.0}°");
        else foreach (var j in jerks.OrderByDescending(j => j.Moved / 0.12f + j.Turned / 2.5f).Take(25)) Console.WriteLine($"  {j.At,7:0.000}  moved {j.Moved:0.00}  turned {j.Turned:0.0}°");
    }
}
