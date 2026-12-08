using System.Net;
using System.Text;
using Fretbuzz.Charts;
using Fretbuzz.Charts.Keyboard;
using Fretbuzz.Music;
using Fretbuzz.Play;
using Fretbuzz.Play.Keyboard;
using Fretbuzz.Render;
using Fretbuzz.Songs.Keyboard;
using Fretbuzz.Ui.Keyboard;
using Fretbuzz.Views.Keyboard;

/// <summary>
/// Stills of the keyboard's view (docs/keyboard.md): every passage of its demo song as it comes, then the same view
/// with what playing adds: verdicts, keys held down with the computer keys' letters, a note the song waits for, the
/// notes hidden, a grand piano's 88 keys; and the staff view (sheet music) of the same moments.
/// </summary>
internal static class KeyStills
{
    private static KeyboardViewOptions Options()
    {
        var palette = KeyboardPalette.Standard;
        return new() { White = palette.White, Black = palette.Black, Held = palette.Pressed, NoteColor = palette.Note };
    }

    /// <summary>A song's part (by name, else its first) in the keyboard's view at <paramref name="times"/>: a guitar's part is shown by its pitches.</summary>
    /// <remarks>With <paramref name="staff"/>, the staff view instead (staff-song-&lt;time&gt;.png).</remarks>
    public static void WriteSong(string folder, Renderer renderer, Font font, RenderTarget target, int width, int height, Fretbuzz.Songs.Song song, string? partName, double[] times, bool staff = false)
    {
        using Fretbuzz.Views.IChartView view = staff ? new StaffView(renderer, font) { Options = Options() } : new KeyboardView(renderer, font) { Options = Options() };
        var part = song.Parts.FirstOrDefault(p => p.Name == partName) ?? song.Parts[0];
        var chart = ChartFactory.Make(song, part);
        foreach (var time in times)
        {
            view.Draw(target, width, height, chart, time);
            var name = Path.Combine(folder, FormattableString.Invariant($"{(staff ? "staff" : "keys")}-song-{time:0.00}.png"));
            Png.Write(name, target.ReadPixels(), width, height);
            Console.WriteLine(name);
        }
    }

    /// <summary>What a frame of a part costs before and after a step in the song (<see cref="Fretbuzz.Shots.Jumps"/>).</summary>
    public static void Jumps(Renderer renderer, Font font, RenderTarget target, int width, int height, Fretbuzz.Songs.Song song, string? partName, double[] times)
    {
        using var view = new KeyboardView(renderer, font) { Options = Options(), HandsOverFrames = true };
        var part = song.Parts.FirstOrDefault(p => p.Name == partName) ?? song.Parts[0];
        var chart = ChartFactory.Make(song, part);
        Fretbuzz.Shots.Jumps.Run(t => view.Draw(target, width, height, chart, t), times);
    }

    /// <summary>A part's ghost hands measured over the whole song, the left hand then the right (<see cref="Fretbuzz.Shots.HandCheck"/>).</summary>
    public static void Check(string[] args, Renderer renderer, Font font, RenderTarget target, Fretbuzz.Songs.Song song, string? partName)
    {
        using var view = new KeyboardView(renderer, font) { Options = Options() };
        var part = song.Parts.FirstOrDefault(p => p.Name == partName) ?? song.Parts[0];
        var chart = ChartFactory.Make(song, part);
        var length = Math.Max(song.Length, chart.Sounds.Length > 0 ? chart.Sounds[^1].End + 2 : 0);
        foreach (var hand in new[] { KeyHand.Left, KeyHand.Right })
        {
            if (!KeyHands.Of(chart).Motion.Plays(hand)) continue;
            view.ProbeHand = hand;
            var name = hand == KeyHand.Left ? "left" : "right";
            Console.WriteLine($"== the {name} hand ==");
            Fretbuzz.Shots.HandCheck.Run(args, view, null, t => view.Draw(target, 320, 180, chart, t), $"{song.Info.Title} / {part.Name}", length, Fretbuzz.Shots.HandCheck.Words.Keyboard(name));
        }
    }

    public static void Write(string folder, Renderer renderer, Font font, RenderTarget target, int width, int height)
    {
        using var lane = new KeyboardView(renderer, font);
        using var staff = new StaffView(renderer, font);
        var song = KeyboardDemo.Build();
        var chart = ChartFactory.Make(song, song.Parts[0]);
        var page = new StringBuilder("<!doctype html><meta charset=utf-8><title>Fretbuzz keyboard</title><body style='background:#14141a;color:#e6e6ee;font:14px system-ui'>");
        var count = 0;

        // Each moment in the lane, and (unless it shows only what the lane has) in the staff view, staff-<name>.png.
        void Shoot(string name, string caption, double time, Chart of, KeyboardViewOptions options, NoteResults? results = null, bool withStaff = true)
        {
            (lane.Options, lane.Results) = (options, results);
            Picture(lane, $"keys-{name}", caption, width, height);
            if (!withStaff) return;
            (staff.Options, staff.Results) = (options, results);
            Picture(staff, $"staff-{name}", $"Staff: {caption}", width, height);

            void Picture(Fretbuzz.Views.IChartView view, string file, string text, int w, int h)
            {
                view.Draw(target, w, h, of, time);
                Png.Write(Path.Combine(folder, $"{file}.png"), target.ReadPixels(), w, h);
                page.Append($"<figure style='display:inline-block;margin:6px'><a href='{file}.png'><img src='{file}.png' width={w / 2}></a><figcaption>{WebUtility.HtmlEncode(text)}</figcaption></figure>");
                count++;
            }
        }

        foreach (var scene in KeyboardDemo.Scenes) Shoot(scene.Id, scene.Name, scene.Still, chart, Options());

        // The staff as a strip over the lane (a third of the view, as the split draws it).
        {
            var stripHeight = Math.Max(120, height * 36 / 100);
            staff.Options = Options();
            staff.Results = null;
            staff.Draw(target, width, stripHeight, chart, KeyboardDemo.SceneOf("hands").Still);
            Png.Write(Path.Combine(folder, "staff-strip.png"), target.ReadPixels(), width, stripHeight);
            page.Append($"<figure style='display:inline-block;margin:6px'><a href='staff-strip.png'><img src='staff-strip.png' width={width / 2}></a><figcaption>Staff as a strip</figcaption></figure>");
            count++;
        }

        // Played: every note before the moment judged, every fifth one missed, the latest a little late.
        {
            var time = KeyboardDemo.SceneOf("hands").Still;
            var results = new NoteResults(chart);
            for (var i = 0; i < chart.Sounds.Length && chart.Sounds[i].Time <= time; i++)
            {
                var hit = i % 5 != 3;
                results.Set(i, hit, 0.05, chart.Sounds[i].Time);
                results.Count(hit, 0.05, chart.Sounds[i].Time);
            }
            Shoot("judged", "Judged: hits, a miss, the latest verdict", time + 0.06, chart, Options(), results);
        }

        // Keys held down on the computer's rows, with their letters.
        {
            var time = KeyboardDemo.SceneOf("chords").Still;
            var keys = new KeyState();
            foreach (var pitch in new[] { 60, 64, 67 }) keys.Take(NoteEvent.Down(pitch, 100, 0));
            keys.Take(NoteEvent.Down(49, 40, 0));
            var letters = new string?[128];
            string[] lower = ["Z", "S", "X", "D", "C", "V", "G", "B", "H", "N", "J", "M"], upper = ["Q", "2", "W", "3", "E", "R", "5", "T", "6", "Y", "7", "U", "I", "9", "O", "0", "P"];
            for (var k = 0; k < lower.Length; k++) letters[48 + k] = lower[k];
            for (var k = 0; k < upper.Length; k++) letters[60 + k] = upper[k];
            var options = Options();
            (options.Pressed, options.KeyLabel, options.Include) = (keys, pitch => letters[pitch], (48, 76));
            Shoot("held", "Keys held (a chord and a soft wrong key), the computer keys' letters", time, chart, options, withStaff: false);
        }

        // Waiting for a chord, one key of it struck wrong a moment ago.
        {
            var time = KeyboardDemo.SceneOf("chords").Start;
            var results = new NoteResults(chart);
            var group = Array.FindIndex(chart.Groups, g => g.Time >= time - 0.01);
            (results.Next, results.Waiting) = (group, true);
            Shoot("waiting", "Wait mode: the song stands at the chord to play", time, chart, Options(), results);
        }

        {
            var options = Options();
            options.HideNotes = true;
            Shoot("hidden", "Notes hidden (by ear)", KeyboardDemo.SceneOf("scale").Still, chart, options);
        }

        // A grand piano's whole range: the lowest and the highest key and a few between.
        {
            var part = new KeyboardPart { Name = "Piano" };
            for (var k = 0; k < 30; k++) part.Notes.Add(new KeyboardNote(1 + k * 0.25, 0.4, 21 + k * 3, Hand: k < 15 ? KeyHand.Left : KeyHand.Right));
            var wide = Fretbuzz.Songs.Song.Steady(new Fretbuzz.Songs.SongInfo { Title = "88 keys", Length = 10 }, part, 120, 4, 20);
            Shoot("piano", "88 keys", 2.2, ChartFactory.Make(wide, part), Options());
        }

        File.WriteAllText(Path.Combine(folder, "keys.html"), page.ToString());
        Console.WriteLine($"{count} keyboard stills in {folder}; open {Path.Combine(folder, "keys.html")}");
    }
}
