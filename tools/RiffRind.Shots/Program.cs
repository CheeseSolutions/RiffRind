using System.Globalization;
using System.Net;
using System.Text;
using RiffRind.Charts;
using RiffRind.Charts.Guitar;
using RiffRind.Music.Guitar;
using RiffRind.Render;
using RiffRind.Songs.Guitar;
using RiffRind.Songs.Library;
using RiffRind.Ui;
using RiffRind.Ui.Guitar;
using RiffRind.Views;
using RiffRind.Views.Guitar;

// Draws a catalog of highway stills across the look settings and writes them with an index.html to look through
// (docs/look-settings.md): the demo chart (RiffRind.Charts.DemoChart) at fixed moments, one group per question
// ("does every facing work with every handedness?"), each still captioned with what differs from the defaults.
//
//   dotnet run -c Release --project tools/RiffRind.Shots -- [folder] [--only <group>] [--size 1280x720]
//   dotnet run -c Release --project tools/RiffRind.Shots -- [folder] --song <file> [--track <name>] --at 57.2,57.4 [--low-bottom] [--toward] [--widening 0..1]
//     stills of a song of the player's at those moments (seconds, as played), with the base look: song-<time>.png.
//     --check instead of --at: the whole part drawn, listing where a ghost finger was bent out of shape.
//     --at 57:59:0.1 is a run from 57 to 59 s every 0.1 s; --close cuts the strings at the hand from a larger picture (--close picking: at the picking hand);
//     --tab draws the technical tab instead (tab-<time>.png).
//   dotnet run -c Release --project tools/RiffRind.Shots -- [folder] --only keys
//     the keyboard's view of its demo song (RiffRind.Charts.Keyboard.KeyboardDemo), plain, judged, with keys held and
//     waited for: keys-<scene>.png and keys.html.
//   dotnet run -c Release --project tools/RiffRind.Shots -- [folder] --only learn [--lesson T8]
//     every lesson step with a figure (docs/learn.md §8), drawn by the app itself (RIFFRIND_STILLS) with a scratch
//     configuration (a guitar in standard tuning): learn/<lesson>-<step>.png and learn.html. Run from the repository.
//
// Needs a display (a hidden window gives the graphics context). Default folder: ~/.cache/riffrind/shots.

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
// The folder comes first or not at all: anything later that isn't a flag is a flag's value (a number after --from
// was once taken for the folder and created).
// (A still is the same every time: the ring that leaves a waited-for note stands.)
ViewStills.RingPhase = 0.5f;
var folder = args.Length > 0 && !args[0].StartsWith("--") ? args[0]
    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "riffrind", "shots");
var only = Value("--only");
var size = (Value("--size") ?? "1280x720").Split('x');
int width = int.Parse(size[0]), height = int.Parse(size[1]);
Directory.CreateDirectory(folder);

string? Value(string name)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

if (only == "learn")
{
    LessonStills.Write(folder, Value("--lesson") ?? "");
    return;
}

static RiffRind.Songs.Song LessonSong(string what)
{
    var parts = what.Split(':');
    var lesson = RiffRind.Learn.Curriculum.Find(parts[1]) ?? throw new ArgumentException($"no lesson {parts[1]}");
    var steps = lesson.Build(RiffRind.Learn.Guitar.GuitarContext.Standard).Steps;
    var step = parts.Length > 2 ? steps[int.Parse(parts[2])] : steps.First(x => x is RiffRind.Learn.WatchStep);
    return step switch
    {
        RiffRind.Learn.WatchStep w => w.Exercise.Song,
        RiffRind.Learn.TryStep t => t.Exercise.Song,
        _ => throw new ArgumentException("not a Watch or Try step"),
    };
}

var groups = Catalog.Groups();
using var window = new GameWindow("RiffRind shots", 320, 200, vsync: false, hidden: true);
using var font = new Font();
using var target = new RenderTarget(window.Renderer, samples: 4);
var options = new ViewOptions { StringColor = StringPalette.Standard.Color };
if (only == "anatomy")
{
    // A hand by itself: every posture from every side, and one row stretched as over the classic highway's frets.
    using var study = new RiffRind.Views.Body.HandStudy(window.Renderer);
    var page = new StringBuilder("<!doctype html><meta charset=utf-8><title>RiffRind hand</title><body style='background:#14141a;color:#e6e6ee;font:14px system-ui'>");
    foreach (var posture in RiffRind.Views.Body.HandStudy.Postures)
    {
        page.Append($"<h3>{posture}</h3>");
        foreach (var side in RiffRind.Views.Body.HandStudy.Sides)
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
    // (--song <file> --at 3,12.5: a song of the player's in the keyboard's view at those moments, keys-song-<time>.png;
    // with --staff in the staff view, staff-song-<time>.png.)
    // (--check [--song <file>]: the demo's or the song's ghost hands measured, each hand by itself.)
    if (args.Contains("--check"))
    {
        var checkedSong = Value("--song") is { } file ? RiffRind.Formats.All.StandardFormats.Songs(RiffRind.Formats.Rocksmith.RocksmithKeys.DefaultPath).OpenAsPlayed(file) : RiffRind.Charts.Keyboard.KeyboardDemo.Build();
        KeyStills.Check(args, window.Renderer, font, target, checkedSong, Value("--track"));
        return;
    }
    // (--jumps [--song <file>] --at 30,60: what a frame costs before and after a step of 5 s, Jumps.)
    if (args.Contains("--jumps"))
    {
        var jumpSong = Value("--song") is { } jumpFile ? RiffRind.Formats.All.StandardFormats.Songs(RiffRind.Formats.Rocksmith.RocksmithKeys.DefaultPath).OpenAsPlayed(jumpFile) : RiffRind.Charts.Keyboard.KeyboardDemo.Build();
        KeyStills.Jumps(window.Renderer, font, target, width, height, jumpSong, Value("--track"), [.. (Value("--at") ?? "5").Split(',').Select(t => double.Parse(t, CultureInfo.InvariantCulture))]);
        return;
    }
    // (--at alone: the demo at those moments.)
    if (Value("--song") is not null || Value("--at") is not null)
    {
        KeyStills.WriteSong(folder, window.Renderer, font, target, width, height,
            Value("--song") is { } keysSong ? RiffRind.Formats.All.StandardFormats.Songs(RiffRind.Formats.Rocksmith.RocksmithKeys.DefaultPath).OpenAsPlayed(keysSong) : RiffRind.Charts.Keyboard.KeyboardDemo.Build(), Value("--track"),
            [.. (Value("--at") ?? "5").Split(',').Select(t => double.Parse(t, CultureInfo.InvariantCulture))], staff: args.Contains("--staff"));
    }
    else
    {
        KeyStills.Write(folder, window.Renderer, font, target, width, height);
    }

    return;
}
var highway = new HighwayView(window.Renderer, font) { Options = options };
var charts = new Dictionary<(int Strings, bool Fingers, float Scale, string? Set), GuitarChart>();

if (Value("--song") is { } songPath)
{
    // (lesson:<id>[:<step>]: a lesson's exercise, its first Watch step or step number <step>, on a standard guitar.)
    // (demo: the look screen's demo, RiffRind.Charts.DemoChart.)
    var song = songPath == "demo" ? DemoChart.Build() : songPath.StartsWith("lesson:") ? LessonSong(songPath)
        : RiffRind.Formats.All.StandardFormats.Songs(RiffRind.Formats.Rocksmith.RocksmithKeys.DefaultPath).OpenAsPlayed(songPath);
    var track = song.GuitarParts().FirstOrDefault(t => t.Name == Value("--track")) ?? song.GuitarParts()[0];
    // (--toward: the neck facing the player, the mirror image in depth: the hands are in front of the strings.)
    var look = new Look() with { LowStringOnTop = !args.Contains("--low-bottom"), Facing = args.Contains("--toward") ? NeckFacing.Toward : default };
    // --widening 0..1: how far the frets are drawn wider than the neck's own (1 the classic highway, 0 a real neck, the default).
    if (Value("--widening") is { } widening) look = look with { Neck = look.Neck with { FretWidening = float.Parse(widening) } };
    look.Apply(options);
    // (--floyd: a Floyd Rose's tremolo arm instead of a Stratocaster's.)
    if (args.Contains("--floyd")) options.TremoloArm = RiffRind.Views.Guitar.TremoloArmShape.Floyd;
    // (Fingered for the neck that is drawn, as the game does for a gear's.)
    // (--fingers: the part played with the fingers, as chosen under "Played with" on the Songs screen.)
    // (Through the game's own way to a chart, so that what a player's gear changes is in what is measured here.)
    var played = RiffRind.Charts.ChartFactory.Make(song, track, new RiffRind.Charts.PlayedBy(Guitar: new(
        Plucking: args.Contains("--fingers") ? RiffRind.Charts.Guitar.Hands.PluckChoice.Fingers : RiffRind.Charts.Guitar.Hands.PluckChoice.Pick,
        ScaleMm: look.Neck.ScaleLengthMm)));
    var moments = new List<double>();
    foreach (var part in (Value("--at") ?? "0").Split(','))
    {
        var run = part.Split(':').Select(double.Parse).ToArray();
        if (run.Length == 3) for (var t = run[0]; t <= run[1] + 1e-6; t += run[2]) moments.Add(t);
        else moments.Add(run[0]);
    }
    // --flicks [count] [--steps count] [--page]: where the fretting hand leaves its path and is back within a few frames,
    // the worst first, with films of them to look at (Flicks).
    if (args.Contains("--flicks"))
    {
        RiffRind.Shots.Flicks.Run(args, folder, highway, (w, h, t) => highway.Draw(target, w, h, played, t), target, t => RiffRind.Shots.GuitarFlicks.Playing(played, t), RiffRind.Shots.GuitarFlicks.Trace(played, highway), $"{song.Info.Title} / {track.Name}", song.Length, width, height, RiffRind.Shots.HandCheck.Words.Guitar);
        highway.Dispose();
        return;
    }
    if (args.Contains("--check"))
    {
        RiffRind.Shots.HandCheck.Run(args, highway, highway, t => highway.Draw(target, 320, 180, played, t), $"{song.Info.Title} / {track.Name}", song.Length, RiffRind.Shots.HandCheck.Words.Guitar);
        highway.Dispose();
        return;
    }
    // --tab: the technical tab at those moments instead (tab-<time>.png).
    if (args.Contains("--tab"))
    {
        var tab = new TabView(window.Renderer, font) { Options = options };
        foreach (var time in moments)
        {
            tab.Draw(target, width, height, played, time, technical: true);
            var file = Path.Combine(folder, $"tab-{time:000.00}.png");
            Png.Write(file, target.ReadPixels(), width, height);
            Console.WriteLine(file);
        }
        highway.Dispose();
        return;
    }
    // --jumps: what a frame costs the processor while the song plays on, and in the frames after a step (--at: from where).
    if (args.Contains("--jumps"))
    {
        // (--no-hands: without the ghost hands. --at-once: the hands worked out in the frame of the step, as for a still.)
        if (args.Contains("--no-hands")) options.Hands = false;
        highway.HandsOverFrames = !args.Contains("--at-once");
        RiffRind.Shots.Jumps.Run(t => highway.Draw(target, width, height, played, t), moments);
        highway.Dispose();
        return;
    }
    // (--no-hands: the stills without the ghost hands, to see what they cost with --gpu.)
    if (args.Contains("--no-hands")) options.Hands = false;
    var close = args.Contains("--close");
    var last = double.NegativeInfinity;
    foreach (var time in moments)
    {
        // Run up to the moment as the game would (the hands and the camera ease); on from the still before when it is near.
        for (var t = Math.Max(time - 1.5, last + 1 / 60.0); t < time - 1e-6; t += 1 / 60.0) highway.Draw(target, width, height, played, t);
        int w = close ? width * 2 : width, h = close ? height * 2 : height;
        highway.Draw(target, w, h, played, time);
        last = time;
        // (--gpu: how long the graphics card takes over this picture, the average of 20 draws of it.)
        if (args.Contains("--gpu"))
        {
            GpuTime.Measure = true;
            var sum = 0.0;
            for (var k = 0; k < 20; k++)
            {
                highway.Draw(target, w, h, played, time);
                sum += target.LastGpuMs();
            }
            GpuTime.Measure = false;
            Console.WriteLine($"{sum / 20:0.00} ms on the graphics card ({w} x {h}, on this machine)");
        }
        var pixels = target.ReadPixels();
        // (--close picking: the picking hand's end of the picture, on the side the bridge is.)
        var bridgeLeft = args.Contains("--left");
        if (close) (pixels, w, h) = Cut(pixels, w, h, args.Contains("picking") ? new Crop(bridgeLeft ? 0f : 0.5f, 0.4f, 0.5f, 0.6f) : new Crop(0.1f, 0.4f, 0.6f, 0.6f));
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
    <title>RiffRind look catalog</title>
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
    <h1>RiffRind look catalog</h1>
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
            charts[(look.Strings, look.Fingers, look.Neck.ScaleLengthMm, look.StringSet)] = chart = RiffRind.Charts.ChartFactory.Make(song, song.GuitarParts()[0], new RiffRind.Charts.PlayedBy(Guitar: new(
                Plucking: look.Fingers ? RiffRind.Charts.Guitar.Hands.PluckChoice.Fingers : RiffRind.Charts.Guitar.Hands.PluckChoice.Pick,
                ScaleMm: look.Neck.ScaleLengthMm, Strings: look.StringSet)));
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
