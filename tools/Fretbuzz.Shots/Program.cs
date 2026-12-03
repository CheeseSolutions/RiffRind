using Fretbuzz.Ui.Guitar;
using Fretbuzz.Views.Guitar;
using Fretbuzz.Charts.Guitar;
using Fretbuzz.Songs.Guitar;
using Fretbuzz.Charts;
using System.Globalization;
using System.Net;
using System.Text;
using Fretbuzz.Songs.Library;
using Fretbuzz.Render;
using Fretbuzz.Ui;
using Fretbuzz.Views;

// Draws a catalog of highway stills across the look settings and writes them with an index.html to look through
// (docs/look-settings.md): the demo chart (Fretbuzz.Charts.DemoChart) at fixed moments, one group per question
// ("does every facing work with every handedness?"), each still captioned with what differs from the defaults.
//
//   dotnet run -c Release --project tools/Fretbuzz.Shots -- [folder] [--only <group>] [--size 1280x720]
//   dotnet run -c Release --project tools/Fretbuzz.Shots -- [folder] --song <file> [--track <name>] --at 57.2,57.4 [--low-bottom] [--toward] [--widening 0..1]
//     stills of a song of the player's at those moments (seconds, as played), with the base look: song-<time>.png.
//     --check instead of --at: the whole part drawn, listing where a ghost finger was bent out of shape.
//     --at 57:59:0.1 is a run from 57 to 59 s every 0.1 s; --close cuts the strings at the hand from a larger picture.
//   dotnet run -c Release --project tools/Fretbuzz.Shots -- [folder] --only keys
//     the keyboard's view of its demo song (Fretbuzz.Charts.Keyboard.KeyboardDemo), plain, judged, with keys held and
//     waited for: keys-<scene>.png and keys.html.
//   dotnet run -c Release --project tools/Fretbuzz.Shots -- [folder] --only learn [--lesson T8]
//     every lesson step with a figure (docs/learn.md §8), drawn by the app itself (FRETBUZZ_STILLS) with a scratch
//     configuration (a guitar in standard tuning): learn/<lesson>-<step>.png and learn.html. Run from the repository.
//
// Needs a display (a hidden window gives the graphics context). Default folder: ~/.cache/fretbuzz/shots.

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
var folder = args.FirstOrDefault(a => !a.StartsWith("--") && !IsValueOf(a))
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "fretbuzz", "shots");
var only = Value("--only");
var size = (Value("--size") ?? "1280x720").Split('x');
int width = int.Parse(size[0]), height = int.Parse(size[1]);
Directory.CreateDirectory(folder);

string? Value(string name)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}
bool IsValueOf(string a)
{
    var i = Array.IndexOf(args, a);
    return i > 0 && args[i - 1] is "--only" or "--size" or "--song" or "--track" or "--at" or "--lesson" or "--widening" or "--palm" or "--fit";
}

if (only == "learn")
{
    LessonStills.Write(folder, Value("--lesson") ?? "");
    return;
}

static Fretbuzz.Songs.Song LessonSong(string what)
{
    var parts = what.Split(':');
    var lesson = Fretbuzz.Learn.Curriculum.Find(parts[1]) ?? throw new ArgumentException($"no lesson {parts[1]}");
    var steps = lesson.Build(Fretbuzz.Learn.Guitar.GuitarContext.Standard).Steps;
    var step = parts.Length > 2 ? steps[int.Parse(parts[2])] : steps.First(x => x is Fretbuzz.Learn.WatchStep);
    return step switch
    {
        Fretbuzz.Learn.WatchStep w => w.Exercise.Song,
        Fretbuzz.Learn.TryStep t => t.Exercise.Song,
        _ => throw new ArgumentException("not a Watch or Try step"),
    };
}

var groups = Catalog.Groups();
using var window = new GameWindow("Fretbuzz shots", 320, 200, vsync: false, hidden: true);
using var font = new Font();
using var target = new RenderTarget(window.Renderer, samples: 4);
var options = new ViewOptions { StringColor = StringPalette.Standard.Color };
if (only == "anatomy")
{
    // A hand by itself: every posture from every side, and one row stretched as over the classic highway's frets.
    using var study = new Fretbuzz.Views.Body.HandStudy(window.Renderer);
    var page = new StringBuilder("<!doctype html><meta charset=utf-8><title>Fretbuzz hand</title><body style='background:#14141a;color:#e6e6ee;font:14px system-ui'>");
    foreach (var posture in Fretbuzz.Views.Body.HandStudy.Postures)
    {
        page.Append($"<h3>{posture}</h3>");
        foreach (var side in Fretbuzz.Views.Body.HandStudy.Sides)
        {
            study.Draw(target, 560, 560, posture, side);
            var name = $"anatomy-{posture}-{side}.png";
            Png.Write(Path.Combine(folder, name), target.ReadPixels(), 560, 560);
            page.Append($"<img src='{name}' width=280 title='{side}'>");
        }
    }
    foreach (var stretch in new[] { 1.3f, 1.6f })
    {
        study.Draw(target, 560, 560, "rest", "palm", stretch: stretch);
        Png.Write(Path.Combine(folder, $"anatomy-stretched-{stretch:0.0}.png"), target.ReadPixels(), 560, 560);
        page.Append($"<img src='anatomy-stretched-{stretch:0.0}.png' width=280 title='stretched {stretch:0.0}'>");
    }
    File.WriteAllText(Path.Combine(folder, "anatomy.html"), page.ToString());
    Console.WriteLine($"hand stills in {folder}; open {Path.Combine(folder, "anatomy.html")}");
    return;
}
if (only == "keys")
{
    // (--song <file> --at 3,12.5: a song of the player's in the keyboard's view at those moments, keys-song-<time>.png.)
    if (Value("--song") is { } keysSong)
        KeyStills.WriteSong(folder, window.Renderer, font, target, width, height,
            Fretbuzz.Formats.All.StandardFormats.Songs(Fretbuzz.Formats.Rocksmith.RocksmithKeys.DefaultPath).OpenAsPlayed(keysSong), Value("--track"),
            [.. (Value("--at") ?? "5").Split(',').Select(t => double.Parse(t, CultureInfo.InvariantCulture))]);
    else KeyStills.Write(folder, window.Renderer, font, target, width, height);
    return;
}
var highway = new HighwayView(window.Renderer, font) { Options = options };
var charts = new Dictionary<(int Strings, bool Fingers, float Scale, string? Set), GuitarChart>();

if (Value("--song") is { } songPath)
{
    // (lesson:<id>[:<step>]: a lesson's exercise, its first Watch step or step number <step>, on a standard guitar.)
    var song = songPath.StartsWith("lesson:") ? LessonSong(songPath)
        : Fretbuzz.Formats.All.StandardFormats.Songs(Fretbuzz.Formats.Rocksmith.RocksmithKeys.DefaultPath).OpenAsPlayed(songPath);
    var track = song.GuitarParts().FirstOrDefault(t => t.Name == Value("--track")) ?? song.GuitarParts()[0];
    // (--toward: the neck facing the player, the mirror image in depth: the hands are in front of the strings.)
    var look = new Look() with { LowStringOnTop = !args.Contains("--low-bottom"), Facing = args.Contains("--toward") ? NeckFacing.Toward : default };
    // --widening 0..1: how far the frets are drawn wider than the neck's own (1 the classic highway, 0 a real neck, the default).
    if (Value("--widening") is { } widening) look = look with { Neck = look.Neck with { FretWidening = float.Parse(widening) } };
    look.Apply(options);
    // --palm planned: the fretting palm on the planned path (ViewOptions.PalmPath), to measure it against the averaged one.
    if (Value("--palm") == "planned") options.PalmPath = PalmPath.Planned;
    if (Value("--palm") == "riding") options.PalmPath = PalmPath.Riding;
    if (Value("--fit") == "followed") options.PalmFit = PalmFit.Followed;
    // (Fingered for the neck that is drawn, as the game does for a gear's.)
    // (--fingers: the part played with the fingers, as chosen under "Played with" on the Songs screen.)
    var played = new GuitarChart(song, track, plucking: args.Contains("--fingers") ? Fretbuzz.Charts.Guitar.Hands.PluckChoice.Fingers : Fretbuzz.Charts.Guitar.Hands.PluckChoice.Pick, scaleLength: look.Neck.ScaleLengthMm);
    var moments = new List<double>();
    foreach (var part in (Value("--at") ?? "0").Split(','))
    {
        var run = part.Split(':').Select(double.Parse).ToArray();
        if (run.Length == 3) for (var t = run[0]; t <= run[1] + 1e-6; t += run[2]) moments.Add(t);
        else moments.Add(run[0]);
    }
    if (args.Contains("--check"))
    {
        // --check: the whole part drawn at 30 frames a second (small, nothing written), listing where a pressing
        // finger of the ghost hand was bent out of shape (HighwayView.HandStrain) and by how much at its worst.
        var runs = new List<(double From, double To, float Worst, double At)>();
        for (var t = 0.0; t < song.Length; t += 1 / 30.0)
        {
            highway.Draw(target, 320, 180, played, t);
            if (highway.HandStrain < 0.08f) continue;
            if (runs.Count > 0 && t - runs[^1].To < 0.5) runs[^1] = (runs[^1].From, t, Math.Max(runs[^1].Worst, highway.HandStrain), highway.HandStrain > runs[^1].Worst ? t : runs[^1].At);
            else runs.Add((t, t, highway.HandStrain, t));
        }
        Console.WriteLine($"{song.Info.Title} / {track.Name}: {runs.Count} passages with a finger out of shape");
        foreach (var r in runs.OrderByDescending(r => r.Worst).Take(25)) Console.WriteLine($"  {r.From,7:0.00}-{r.To,7:0.00}  worst {r.Worst:0.00} of a finger's length at {r.At:0.00}");
        // And where the hand jerks: the knuckles' way and the hand's turn from one frame to the next at 60 frames a
        // second (world units, a fret low on the neck is about 1; degrees).
        var jerks = new List<(double At, float Moved, float Turned)>();
        // And where it starts or stops at a stroke: its velocity changing by more than this from one frame to the next
        // (world units a frame: from rest to 15 units a second within a sixtieth). Quick moves the music asks for (a
        // slide of twelve frets) are jerks above but not this: they speed up and slow down.
        const float Kick = 0.25f;
        var kicks = new List<(double At, float By)>();
        var (wasVelocity, wasMoving) = (default(System.Numerics.Vector3), false);
        var (was, wasAcross, wasThere) = (default(System.Numerics.Vector3), default(System.Numerics.Vector3), false);
        // And how restless the free fingers are: a fingertip that doesn't press, against the hand's knuckles. How far it
        // travels a second, how often it turns back (off the strings and on again, or along the neck) and its
        // fastest (world units; the string gap is 0.2).
        var (inNeckFrames, inNeckWorst, inNeckSum, thereFrames) = (0, float.MinValue, 0.0, 0);
        // (Frames where the thumb that braces a bend falls short of its place over the neck's edge by more than a fifth of the back's half.)
        var (thumbShort, thumbWorst) = (0, 0f);
        // And joints that snap: a finger's joint or the palm's place changing by more than a hand does in a sixtieth
        // of a second (0.25 radians: 15 radians a second).
        var wasBends = new float[20];
        var snaps = new List<(double At, int Joint, float By)>();
        // And pressing fingertips drawn outside their fret's wires: the picture of a wrong note.
        var offFret = new List<(double At, float By)>();
        var (drawing, drawn) = (0.0, 0);
        var wasTips = new System.Numerics.Vector3[4];
        var wasMoves = new System.Numerics.Vector3[4];
        var steady = new int[4];
        double freeTime = 0, freePath = 0;
        var turns = 0;
        var speeds = new List<float>();
        double Number(string name, double otherwise)
        {
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? double.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture) : otherwise;
        }
        double from = Number("--from", 0), to = Number("--to", song.Length);
        highway.HandDiagnosis = true;
        // The picking hand's fingers (a part played with them): tips that jump, and tips on a string that aren't at it.
        const float TipJump = 0.3f; // (a stroke through a string is half that: 0.19 in the frame it lets go)
        var (pluckFrames, tipJumps, tipOff, tipOffWorst, tipFastest, wasPlucking) = (0, 0, 0, 0f, 0f, false);
        var wasPluckTips = new System.Numerics.Vector3[4];
        var (jerkCaught, jerkShift, kickCaught, kickShift, framesSeen, framesCaught, framesUnreached, wasCaught, wasPosition) = (0, 0, 0, 0, 0, 0, 0, 0f, 0f);
        var (pressed, strained, strainSum) = (0, 0, 0.0);
        var (kickUnreached, lastUnreached) = (0, double.MinValue);
        var (byBarre, byClaim, byTip, byTwo, byOther) = (0, 0, 0, 0, 0);
        var leapsAt = new List<(double T, float Move, float Claim, float Tip, float Whole, bool Two)>();
        var (kickWithFit, kickAlone, lastFitKick, wasSolvedVelocity) = (0, 0, double.MinValue, default(System.Numerics.Vector3));
        var alone = new List<double>();
        const float Blip = 0.03f;
        var (blips, blipsStill, blipsCaught, wasAccel) = (0, 0, 0, default(System.Numerics.Vector3));
        var blipsAt = new List<(double T, float By)>();
        var (wasPress, wasTipAt, kinds, lastSlide, lastShift, lastPressing) = (new float[4], new System.Numerics.Vector3[4], new int[4], double.MinValue, double.MinValue, double.MinValue);
        List<double>[] kindsAt = [[], [], [], []];
        var (travel, fitTravel) = (0.0, 0.0);
        var (twoBetter, twoSame, twoWorse, leapTwo) = (0, 0, 0, 0);
        var (solveLeaps, solveBig, costSum, wasSolved) = (0, 0, 0.0, default(System.Numerics.Vector3));
        for (var t = Math.Max(0, from - 1); t < to; t += 1 / 60.0)
        {
            var began = System.Diagnostics.Stopwatch.GetTimestamp();
            highway.Draw(target, 320, 180, played, t);
            (drawing, drawn) = (drawing + System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds, drawn + 1);
            var there = highway.HandPresence > 0.5f;
            if (there && wasThere && t >= from)
            {
                var moved = System.Numerics.Vector3.Distance(highway.HandKnuckles, was);
                var turned = MathF.Acos(Math.Clamp(System.Numerics.Vector3.Dot(highway.HandAcross, wasAcross), -1, 1)) * 180 / MathF.PI;
                if (moved > 0.12f || turned > 2.5f) jerks.Add((t, moved, turned));
                // (What the frame's move goes with: the palm brought up at once, a finger that can't reach, the plan's own shift.)
                var shifting = MathF.Abs(highway.HandPosition - wasPosition) > 0.02f;
                var caught = MathF.Abs(highway.HandCaughtUp - wasCaught) > 0.1f;
                if (moved > 0.12f || turned > 2.5f) { jerkCaught += caught ? 1 : 0; jerkShift += !caught && shifting ? 1 : 0; }
                if (wasMoving && (highway.HandKnuckles - was - wasVelocity).Length() > Kick) { kickCaught += caught ? 1 : 0; kickShift += !caught && shifting ? 1 : 0; }
                if (highway.HandUnreached > 1.5f) lastUnreached = t;
                if (wasMoving && (highway.HandKnuckles - was - wasVelocity).Length() > Kick && t - lastUnreached < 0.15) kickUnreached++;
                for (var f = 0; f < 4; f++) if (highway.HandPresses[f] > 0.9f) { pressed++; break; }
                if (highway.HandStrain > 0.03f) strained++;
                strainSum += highway.HandStrain;
                var solvedMove = (highway.HandSolved - wasSolved).Length();
                {
                    var (slides, presses2) = (false, false);
                    for (var f = 0; f < 4; f++)
                    {
                        if (highway.HandPresses[f] > 0.9f && wasPress[f] > 0.9f && MathF.Abs(highway.HandTips[f].X - wasTipAt[f].X) > 0.04f) slides = true;
                        if (MathF.Abs(highway.HandPresses[f] - wasPress[f]) > 0.15f) presses2 = true;
                        (wasPress[f], wasTipAt[f]) = (highway.HandPresses[f], highway.HandTips[f]);
                    }
                    if (slides) lastSlide = t;
                    if (presses2) lastPressing = t;
                    if (MathF.Abs(highway.HandPosition - wasPosition) > 0.02f) lastShift = t;
                    if (wasMoving && (highway.HandKnuckles - was - wasVelocity).Length() > Kick)
                    {
                        var kind = t - lastSlide < 0.035 ? 0 : t - lastShift < 0.035 ? 1 : t - lastPressing < 0.035 ? 2 : 3;
                        kinds[kind]++;
                        kindsAt[kind].Add(t);
                    }
                }
                {
                    // A blip: the hand speeds up and slows down again within two frames (what the eye sees as a twitch).
                    var accel = wasMoving ? highway.HandKnuckles - was - wasVelocity : default;
                    if (wasMoving && accel.Length() > Blip && wasAccel.Length() > Blip && System.Numerics.Vector3.Dot(accel, wasAccel) < -0.5f * accel.Length() * wasAccel.Length())
                    {
                        blips++;
                        if (highway.HandCaughtUp > 0.02f || wasCaught > 0.02f) blipsCaught++;
                        if (t - lastSlide >= 0.035) { blipsStill++; blipsAt.Add((t - 1 / 60.0, MathF.Min(accel.Length(), wasAccel.Length()))); }
                    }
                    wasAccel = accel;
                }
                var solvedVelocity = highway.HandSolved - wasSolved;
                if (wasMoving) { travel += (highway.HandKnuckles - was).Length(); fitTravel += solvedMove; }
                var fitKicks = wasMoving && (solvedVelocity - wasSolvedVelocity).Length() > Kick;
                if (fitKicks) lastFitKick = t;
                if (wasMoving && (highway.HandKnuckles - was - wasVelocity).Length() > Kick) { if (t - lastFitKick < 0.035) kickWithFit++; else { kickAlone++; if (alone.Count < 60) alone.Add(t); } }
                wasSolvedVelocity = solvedVelocity;
                if (wasMoving) { if (solvedMove > 0.12f) solveLeaps++; if (solvedMove > 0.36f) solveBig++; costSum += highway.HandSolvedCost; }
                if (wasMoving && solvedMove > 0.12f)
                {
                    var two = highway.HandWarmApart > 2;
                    if (highway.HandWholeChange > 0.1f) byBarre++;
                    else if (highway.HandClaimChange > 0.15f) byClaim++;
                    else if (highway.HandTipMove > 3f) byTip++;
                    else if (two) byTwo++;
                    else byOther++;
                    if (solvedMove > 0.36f && leapsAt.Count < 400) leapsAt.Add((t, solvedMove, highway.HandClaimChange, highway.HandTipMove, highway.HandWholeChange, two));
                }
                wasSolved = highway.HandSolved;
                if (highway.HandWarmApart > 2) { twoBetter += highway.HandWarmCost < highway.HandSolvedCost * 0.98f ? 1 : 0; twoSame += Math.Abs(highway.HandWarmCost - highway.HandSolvedCost) <= highway.HandSolvedCost * 0.02f + 1e-3f ? 1 : 0; twoWorse += highway.HandWarmCost > highway.HandSolvedCost * 1.02f + 1e-3f ? 1 : 0; if (solvedMove > 0.12f) leapTwo++; }
                (framesSeen, framesCaught, framesUnreached) = (framesSeen + 1, framesCaught + (highway.HandCaughtUp > 0.02f ? 1 : 0), framesUnreached + (highway.HandUnreached > 1.5f ? 1 : 0));
                var velocity = highway.HandKnuckles - was;
                if (wasMoving && (velocity - wasVelocity).Length() > Kick) kicks.Add((t, (velocity - wasVelocity).Length()));
                (wasVelocity, wasMoving) = (velocity, true);
                if (args.Contains("--trace")) Console.WriteLine($"  {t,7:0.000}  {highway.HandKnuckles.X - was.X,6:0.00} {highway.HandKnuckles.Y - was.Y,6:0.00} {highway.HandKnuckles.Z - was.Z,6:0.00}  strain {highway.HandStrain:0.00}  fit {highway.HandSolved.X,6:0.00} {highway.HandSolved.Y,6:0.00} {highway.HandSolved.Z,6:0.00} at {highway.HandKnuckles.X,6:0.00} {highway.HandKnuckles.Y,6:0.00} {highway.HandKnuckles.Z,6:0.00} up {highway.HandCaughtUp:0.00} press {string.Join(" ", Enumerable.Range(0, 4).Select(f => highway.HandPresses[f].ToString("0.0")))} pos {highway.HandPosition:0.00} cost {highway.HandSolvedCost:0.00} warm {highway.HandWarmCost:0.00} apart {highway.HandWarmApart:0.0}");
            }
            if (there && wasThere && t >= from)
            {
                var (worst, joint) = (0f, -1);
                for (var j = 0; j < 20; j++)
                    if (MathF.Abs(highway.HandBends[j] - wasBends[j]) > worst) (worst, joint) = (MathF.Abs(highway.HandBends[j] - wasBends[j]), j);
                if (worst > 0.25f) snaps.Add((t, joint, worst));
                if (args.Contains("--joints")) Console.WriteLine($"  j {t,7:0.000}  index {highway.HandBends[0],5:0.00} {highway.HandBends[1],5:0.00} {highway.HandBends[2],5:0.00} {highway.HandBends[3],5:0.00}  middle {highway.HandBends[5],5:0.00} {highway.HandBends[6],5:0.00}  ring {highway.HandBends[9],5:0.00} {highway.HandBends[10],5:0.00}  palm {highway.HandBends[16],5:0.00} {highway.HandBends[17],5:0.00} {highway.HandBends[18],5:0.00} {highway.HandBends[19],5:0.00}  up {highway.HandCaughtUp:0.00} tip {highway.HandTips[0].X,6:0.00} {highway.HandTips[0].Y,6:0.00} {highway.HandTips[0].Z,6:0.00}");
            }
            if (there && t >= from && highway.HandOffFret > 0.02f) offFret.Add((t, highway.HandOffFret));
            highway.HandBends.CopyTo(wasBends);
            if (there && t >= from)
            {
                thereFrames++;
                if (highway.HandThumbShort > 0.2f) { thumbShort++; thumbWorst = MathF.Max(thumbWorst, highway.HandThumbShort); }
                if (highway.HandInNeck > 1) inNeckFrames++;
                inNeckWorst = MathF.Max(inNeckWorst, highway.HandInNeck);
                inNeckSum += highway.HandInNeck;
            }
            for (var f = 0; f < 4; f++)
            {
                var tip = highway.HandTips[f] - highway.HandKnuckles;
                if (!there || !wasThere || highway.HandPresses[f] > 0.1f) { steady[f] = 0; wasTips[f] = tip; continue; }
                var move = tip - wasTips[f];
                if (steady[f] >= 1 && t >= from)
                {
                    freeTime += 1 / 60.0;
                    freePath += move.Length();
                    speeds.Add(move.Length() * 60);
                    // (A turn: it was going one way by more than a trifle and now goes the other.)
                    if (steady[f] >= 2)
                        foreach (var (now, then) in new[] { (move.X, wasMoves[f].X), (move.Z, wasMoves[f].Z) })
                            if (now * then < 0 && MathF.Abs(now) > 0.002f && MathF.Abs(then) > 0.002f) turns++;
                }
                (wasTips[f], wasMoves[f]) = (tip, move);
                steady[f]++;
            }
            if (highway.PluckingWithFingers && t >= from)
            {
                pluckFrames++;
                var (jumped, off) = (false, false);
                for (var f = 0; f < 4; f++)
                {
                    var moved = System.Numerics.Vector3.Distance(highway.PluckTips[f], wasPluckTips[f]);
                    if (wasPlucking) (tipFastest, jumped) = (MathF.Max(tipFastest, moved), jumped || moved > TipJump);
                    (tipOffWorst, off) = (MathF.Max(tipOffWorst, highway.PluckOff[f]), off || highway.PluckOff[f] > 1);
                }
                if (args.Contains("--trace") && wasPlucking) Console.WriteLine($"  {t,7:0.000}  tips " + string.Join(" ", Enumerable.Range(0, 4).Select(f => $"{System.Numerics.Vector3.Distance(highway.PluckTips[f], wasPluckTips[f]),5:0.00}")));
                if (jumped && args.Contains("--all")) Console.WriteLine($"  {t,7:0.000}  a plucking tip jumps");
                if (jumped) tipJumps++;
                if (off) tipOff++;
            }
            wasPlucking = highway.PluckingWithFingers && t >= from;
            highway.PluckTips.CopyTo(wasPluckTips);
            if (!(there && wasThere)) wasMoving = false;
            (was, wasAcross, wasThere) = (highway.HandKnuckles, highway.HandAcross, there);
            (wasCaught, wasPosition) = (highway.HandCaughtUp, highway.HandPosition);
        }
        Console.WriteLine($"{offFret.Count} frames with a pressing finger drawn outside its fret" + (offFret.Count > 0 ? ": " + string.Join(" ", offFret.GroupBy(o => (int)o.At).OrderByDescending(g => g.Max(o => o.By)).Take(40).Select(g => $"{g.Key}s:{g.Count()}({g.Max(o => o.By):0.00})")) : ""));
        Console.WriteLine($"{jerks.Count} frames where the hand jerks");
        Console.WriteLine($"{drawing / Math.Max(1, drawn):0.00} ms to draw a frame (320 x 180, on this machine)");
        Console.WriteLine($"of the jerks {jerkCaught} as the palm is brought up at once, {jerkShift} more in the plan's shifts; of the starts and stops {kickCaught} and {kickShift}; the palm is brought up in {framesCaught} of {framesSeen} frames, a pressing finger can't reach in {framesUnreached} ({kickUnreached} of the starts and stops are within 0.15 s after such a frame)");
        Console.WriteLine($"the moment's own fit moves more than a jerk in {solveLeaps} frames, more than three in {solveBig}; it leaves {costSum / Math.Max(1, framesSeen):0.000} on average");
        Console.WriteLine($"started from the last frame's answer the fit ends more than 2 mm elsewhere: better in {twoBetter} frames, as good in {twoSame}, worse in {twoWorse}; {leapTwo} of the fit's leaps are in such frames");
        Console.WriteLine($"the fit's leaps go with: a barre coming or going {byBarre}, a finger's claim changing by more than 0.15 in the frame {byClaim}, a claimed fingertip moving more than 3 mm in the frame {byTip}, two answers {byTwo}, none of these {byOther}");
        if (args.Contains("--trace")) foreach (var l in leapsAt.OrderByDescending(l => l.Move).Take(40)) Console.WriteLine($"  leap {l.T:0.000} moved {l.Move:0.00} claim {l.Claim:0.00} tip {l.Tip:0.0} whole {l.Whole:0.00} two {l.Two}");
        Console.WriteLine($"of the starts and stops {kickWithFit} come as the moment's own fit starts or stops (the fingers' own motion), {kickAlone} without: {string.Join(' ', alone.Take(30).Select(a => a.ToString("0.00", CultureInfo.InvariantCulture)))}");
        Console.WriteLine($"the palm travels {travel:0} units in all, the moment's own fit {fitTravel:0}");
        Console.WriteLine($"the starts and stops by what the plan does: {kinds[0]} in a slide, {kinds[1]} in a shift, {kinds[2]} as a finger presses or lets go, {kinds[3]} in none of these");
        if (args.Contains("--trace")) for (var k = 0; k < 4; k++) Console.WriteLine($"  kind {k}: {string.Join(' ', kindsAt[k].Take(40).Select(a => a.ToString("0.00", CultureInfo.InvariantCulture)))}");
        Console.WriteLine($"{blips} twitches (the hand speeds up and slows again within two frames, by more than {Blip}), {blipsStill} of them outside slides, {blipsCaught} as the palm is brought up: {string.Join(' ', blipsAt.OrderByDescending(b => b.By).Take(args.Contains("--trace") ? 60 : 12).Select(b => $"{b.T.ToString("0.00", CultureInfo.InvariantCulture)}({b.By.ToString("0.00", CultureInfo.InvariantCulture)})"))}");
        Console.WriteLine($"pressing fingers short of their strings: in {strained} frames by more than 3 % of the finger's length, {1000 * strainSum / Math.Max(1, framesSeen):0.00} thousandths on average");
        Console.WriteLine($"{kicks.Count} frames where the hand starts or stops at a stroke" + (kicks.Count > 0 ? ": " + string.Join(" ", kicks.OrderByDescending(k => k.By).Take(40).Select(k => $"{k.At:0.00}({k.By:0.00})")) : ""));
        if (pluckFrames > 0) Console.WriteLine($"plucking fingers ({pluckFrames} frames): {tipJumps} frames where a tip jumps (more than {TipJump} units; fastest {tipFastest:0.00}), {tipOff} with a tip on its string further than its radius from it (worst {tipOffWorst:0.00} radii)");
        Console.WriteLine($"{thumbShort} frames where the bracing thumb misses its place over the neck (worst {thumbWorst:0.00} of the back's half)");
        if (thereFrames > 0) Console.WriteLine($"palm in the neck: {inNeckFrames} of {thereFrames} frames deeper than 1 mm, worst {inNeckWorst:0.0} mm, on average {inNeckSum / thereFrames:0.0} mm (negative: clear)");
        string Joint(int j) => j >= 16 ? new[] { "the palm's turn", "the palm along the neck", "the palm past the edge", "the palm toward the player" }[j - 16]
            : $"finger {j / 4 + 1}'s {new[] { "spread", "knuckle", "middle joint", "end joint" }[j % 4]}";
        Console.WriteLine($"{snaps.Count} frames where a joint snaps");
        foreach (var group in snaps.GroupBy(x => x.Joint).OrderByDescending(g => g.Count())) Console.WriteLine($"  {group.Count(),5}  {Joint(group.Key)}, worst {group.Max(x => x.By):0.00} at {group.MaxBy(x => x.By).At:0.00}; " + string.Join(" ", group.GroupBy(x => (int)x.At).OrderByDescending(g => g.Count()).Take(12).Select(g => $"{g.Key}s:{g.Count()}")));
        speeds.Sort();
        if (freeTime > 0) Console.WriteLine($"free fingers: {freePath / freeTime:0.00} units a second, {turns / freeTime:0.00} turns a second, fastest {speeds[^1]:0.0}, 99 % under {speeds[(int)(speeds.Count * 0.99)]:0.0}, 90 % under {speeds[(int)(speeds.Count * 0.9)]:0.0} units a second ({freeTime:0} finger-seconds)");
        if (args.Contains("--all")) foreach (var j in jerks) Console.WriteLine($"  {j.At,7:0.000}  moved {j.Moved:0.00}  turned {j.Turned:0.0}°");
        else foreach (var j in jerks.OrderByDescending(j => j.Moved / 0.12f + j.Turned / 2.5f).Take(25)) Console.WriteLine($"  {j.At,7:0.000}  moved {j.Moved:0.00}  turned {j.Turned:0.0}°");
        highway.Dispose();
        return;
    }
    var close = args.Contains("--close");
    var last = double.NegativeInfinity;
    foreach (var time in moments)
    {
        // Run up to the moment as the game would (the hands and the camera ease); on from the still before when it is near.
        for (var t = Math.Max(time - 1.5, last + 1 / 60.0); t < time - 1e-6; t += 1 / 60.0) highway.Draw(target, width, height, played, t);
        int w = close ? width * 2 : width, h = close ? height * 2 : height;
        highway.Draw(target, w, h, played, time);
        last = time;
        var pixels = target.ReadPixels();
        if (close) (pixels, w, h) = Cut(pixels, w, h, new Crop(0.1f, 0.4f, 0.6f, 0.6f));
        var file = Path.Combine(folder, $"song-{time:000.00}.png");
        Png.Write(file, pixels, w, h);
        Console.WriteLine(file);
    }
    highway.Dispose();
    return;
}

var html = new StringBuilder();
html.Append("""
    <!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
    <title>Fretbuzz look catalog</title>
    <style>
    :root { color-scheme: dark; }
    body { background: #14141a; color: #e6e6ee; font: 15px/1.45 system-ui, sans-serif; margin: 0 16px 48px; }
    h1 { font-size: 22px; margin: 20px 0 4px; } h2 { font-size: 18px; margin: 36px 0 2px; }
    p { color: #a8a8b8; margin: 2px 0 12px; max-width: 900px; }
    nav a { color: #9ecbff; margin-right: 14px; white-space: nowrap; }
    .grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(360px, 1fr)); gap: 12px; }
    .grid.wide { grid-template-columns: repeat(auto-fill, minmax(560px, 1fr)); }
    figure { margin: 0; background: #1d1d26; border-radius: 6px; overflow: hidden; }
    figure img { display: block; width: 100%; height: auto; }
    figcaption { padding: 6px 10px 8px; font-size: 13px; } figcaption b { color: #fff; font-weight: 600; }
    figcaption span { color: #a8a8b8; }
    figure a { cursor: zoom-in; }
    #viewer { position: fixed; inset: 0; background: rgba(8, 8, 12, 0.96); display: none; flex-direction: column; z-index: 10; }
    #viewer.open { display: flex; }
    #viewer .stage { flex: 1; min-height: 0; display: flex; align-items: center; justify-content: center; padding: 12px 64px 0; }
    #viewer img { max-width: 100%; max-height: 100%; object-fit: contain; border-radius: 4px; }
    #viewer .about { padding: 10px 72px 16px; text-align: center; font-size: 16px; }
    #viewer .about small { display: block; color: #a8a8b8; font-size: 13px; margin-bottom: 2px; }
    #viewer .about b { color: #fff; } #viewer .about span { color: #c4c4d0; }
    #viewer button { position: absolute; background: rgba(40, 40, 54, 0.85); color: #e6e6ee; border: 0; border-radius: 6px; font-size: 26px; cursor: pointer; }
    #viewer button:hover { background: #3a3a50; }
    #viewer .prev, #viewer .next { top: 50%; transform: translateY(-50%); width: 48px; height: 96px; }
    #viewer .prev { left: 8px; } #viewer .next { right: 8px; }
    #viewer .close { top: 8px; right: 8px; width: 40px; height: 40px; font-size: 20px; }
    </style></head><body>
    <h1>Fretbuzz look catalog</h1>
    <p>Highway stills from the built-in demo chart. Each caption names the passage and what differs from the base
    settings: your own view through the neck, right-handed, low string on top, Les Paul neck, everything switched on
    (the game's defaults, except that a new profile has the low string at the bottom). Close-ups are cut from a
    picture drawn twice as large. Click a still to see it large; the left and right keys go through them all.</p>
    <nav>
    """);
foreach (var g in groups) html.Append($"<a href=\"#{g.Id}\">{WebUtility.HtmlEncode(g.Title)}</a>");
html.Append("</nav>\n");

var count = 0;
foreach (var group in groups)
{
    if (only is not null && group.Id != only) continue;
    html.Append($"<h2 id=\"{group.Id}\">{WebUtility.HtmlEncode(group.Title)}</h2><p>{WebUtility.HtmlEncode(group.About)}</p><div class=\"grid{(group.Wide ? " wide" : "")}\">\n");
    var n = 0;
    foreach (var shot in group.Shots)
    {
        var look = shot.Look;
        if (!charts.TryGetValue((look.Strings, look.Fingers, look.Neck.ScaleLengthMm, look.StringSet), out var chart))
        {
            var song = DemoChart.Build(look.Strings);
            charts[(look.Strings, look.Fingers, look.Neck.ScaleLengthMm, look.StringSet)] = chart = new GuitarChart(song, song.GuitarParts()[0],
                plucking: look.Fingers ? Fretbuzz.Charts.Guitar.Hands.PluckChoice.Fingers : Fretbuzz.Charts.Guitar.Hands.PluckChoice.Pick,
                scaleLength: look.Neck.ScaleLengthMm, strings: look.StringSet);
        }
        look.Apply(options);
        var scene = DemoChart.SceneOf(shot.Scene);
        var time = scene.Still + shot.Offset;
        // The hands and the camera ease toward where they are: run up to the moment as the game would.
        for (var t = time - 1.0; t < time - 1e-6; t += 1 / 60.0) highway.Draw(target, width, height, chart, t);
        // A close-up is cut from a picture drawn twice as large.
        int w = shot.Crop is null ? width : width * 2, h = shot.Crop is null ? height : height * 2;
        highway.Draw(target, w, h, chart, time);
        var pixels = target.ReadPixels();
        if (shot.Crop is { } crop) (pixels, w, h) = Cut(pixels, w, h, crop);
        var name = $"{group.Id}-{++n:00}.png";
        Png.Write(Path.Combine(folder, name), pixels, w, h);
        var differs = look.Describe();
        html.Append($"<figure><a href=\"{name}\"><img loading=\"lazy\" src=\"{name}\" width=\"{w}\" height=\"{h}\" alt=\"\"></a><figcaption><b>{WebUtility.HtmlEncode(shot.Label ?? scene.Name)}</b> <span>{WebUtility.HtmlEncode(differs)}</span></figcaption></figure>\n");
        count++;
    }
    html.Append("</div>\n");
}
html.Append("""
    <div id="viewer" role="dialog" aria-modal="true" aria-label="Still">
      <div class="stage"><img alt=""></div>
      <div class="about"><small></small><b></b> <span></span></div>
      <button class="prev" aria-label="Previous still">&#8249;</button>
      <button class="next" aria-label="Next still">&#8250;</button>
      <button class="close" aria-label="Close">&#10005;</button>
    </div>
    <script>
    // Click a still: it opens large with its caption; left and right (keys or the arrows at the sides) go through
    // all the stills in order, Escape or a click beside the picture closes.
    (function () {
      var figures = Array.prototype.slice.call(document.querySelectorAll('figure'));
      var viewer = document.getElementById('viewer');
      var image = viewer.querySelector('img'), group = viewer.querySelector('small');
      var name = viewer.querySelector('b'), differs = viewer.querySelector('span');
      var at = -1;
      function show(i) {
        at = (i + figures.length) % figures.length;
        var figure = figures[at];
        image.src = figure.querySelector('a').getAttribute('href');
        var heading = figure.parentElement.previousElementSibling;
        while (heading && heading.tagName !== 'H2') heading = heading.previousElementSibling;
        group.textContent = (heading ? heading.textContent + '  \u00b7  ' : '') + (at + 1) + ' / ' + figures.length;
        name.textContent = figure.querySelector('figcaption b').textContent;
        differs.textContent = figure.querySelector('figcaption span').textContent;
        viewer.classList.add('open');
      }
      function close() {
        viewer.classList.remove('open');
        if (at >= 0) figures[at].scrollIntoView({ block: 'nearest' });
        at = -1;
      }
      figures.forEach(function (figure, i) {
        figure.querySelector('a').addEventListener('click', function (e) { e.preventDefault(); show(i); });
      });
      viewer.querySelector('.prev').addEventListener('click', function (e) { e.stopPropagation(); show(at - 1); });
      viewer.querySelector('.next').addEventListener('click', function (e) { e.stopPropagation(); show(at + 1); });
      viewer.querySelector('.close').addEventListener('click', close);
      viewer.addEventListener('click', function (e) { if (e.target !== image) close(); });
      document.addEventListener('keydown', function (e) {
        if (at < 0) return;
        if (e.key === 'ArrowLeft') show(at - 1);
        else if (e.key === 'ArrowRight' || e.key === ' ') show(at + 1);
        else if (e.key === 'Home') show(0);
        else if (e.key === 'End') show(figures.length - 1);
        else if (e.key === 'Escape') close();
        else return;
        e.preventDefault();
      });
    })();
    </script>
    </body></html>

    """);
if (only is null) File.WriteAllText(Path.Combine(folder, "index.html"), html.ToString());
highway.Dispose();
Console.WriteLine($"{count} stills in {folder}" + (only is null ? $"; open {Path.Combine(folder, "index.html")}" : ""));

static (byte[], int, int) Cut(byte[] rgb, int width, int height, Crop crop)
{
    int x0 = (int)(crop.X * width), y0 = (int)(crop.Y * height), w = (int)(crop.W * width), h = (int)(crop.H * height);
    var cut = new byte[w * h * 3];
    for (var y = 0; y < h; y++) Buffer.BlockCopy(rgb, ((y0 + y) * width + x0) * 3, cut, y * w * 3, w * 3);
    return (cut, w, h);
}

/// <summary>A part of the picture, in shares of its width and height.</summary>
internal readonly record struct Crop(float X, float Y, float W, float H);

/// <summary>The look settings of one still. The defaults are the game's, but for the low string on top: the order the
/// ghost hands were made for (with the low string at the bottom the fretting hand lies over the arriving notes, an
/// open point of docs/ghost-hands.md); the facing group shows both orders.</summary>
internal sealed record Look
{
    public NeckFacing Facing { get; init; }
    public bool LeftHanded { get; init; }
    public bool LowStringOnTop { get; init; } = true;
    public bool Hands { get; init; } = true;
    public bool FingerNumbers { get; init; } = true;
    public bool PluckMarks { get; init; }
    /// <summary>The part is played with the fingers (in the game: chosen per song part), not a pick.</summary>
    public bool Fingers { get; init; }
    public bool Ringing { get; init; } = true;
    public bool Bends { get; init; } = true;
    public bool Press { get; init; } = true;
    public bool Scales { get; init; } = true;
    public bool Theory { get; init; } = true;
    public bool Numbers { get; init; } = true;
    public NeckShape Neck { get; init; } = NeckShape.LesPaul;
    public int Frets { get; init; } = 22;
    public int Strings { get; init; } = 6;
    /// <summary>The string set on the neck (Music.Guitar.StringSet's id); null: the instrument's usual.</summary>
    public string? StringSet { get; init; }

    public void Apply(ViewOptions o)
    {
        o.Facing = Facing;
        o.LeftHanded = LeftHanded;
        o.LowStringOnTop = LowStringOnTop;
        o.Hands = Hands;
        o.FingerNumbers = FingerNumbers;
        o.PluckMarks = PluckMarks;
        o.Ringing = Ringing;
        o.StringBends = Bends;
        o.StringPress = Press;
        o.ScalePositions = Scales;
        o.Theory = o.Numerals = Theory;
        o.FretNumbersOnNotes = Numbers;
        o.Neck = Neck;
        o.Frets = Frets;
    }

    /// <summary>What differs from the defaults, in words.</summary>
    public string Describe()
    {
        var d = new Look();
        var parts = new List<string>();
        if (Facing != d.Facing) parts.Add("facing you");
        if (LeftHanded) parts.Add("left-handed");
        if (!LowStringOnTop) parts.Add("low string at the bottom");
        if (!Hands) parts.Add("no hands");
        if (!FingerNumbers) parts.Add("no finger numbers");
        if (PluckMarks) parts.Add("strokes and plucking fingers");
        if (Fingers) parts.Add("played with the fingers");
        if (!Ringing) parts.Add("no ringing");
        if (!Bends) parts.Add("no string bends");
        if (!Press) parts.Add("no pinch-in");
        if (!Scales) parts.Add("no scale outlines");
        if (!Theory) parts.Add("no theory labels");
        if (!Numbers) parts.Add("no fret numbers");
        if (Neck != d.Neck) parts.Add(Neck.Name + (Neck.ArchScale != 4 ? $", curve x{Neck.ArchScale:0.#}" : ""));
        if (Frets != d.Frets) parts.Add($"{Frets} frets");
        if (Strings != d.Strings) parts.Add($"{Strings} strings");
        if (StringSet is not null) parts.Add($"{StringSet} strings");
        return parts.Count == 0 ? "base settings" : string.Join(", ", parts);
    }
}

internal sealed record Shot(string Scene, Look Look, string? Label = null, Crop? Crop = null, double Offset = 0);

internal sealed record Group(string Id, string Title, string About, List<Shot> Shots, bool Wide = false);
