using System.Diagnostics;
using System.Net;
using System.Text;

/// <summary>
/// Stills of the lessons' figures: runs the app with RIFFRIND_STILLS (it opens every lesson step with a figure and
/// saves a PPM of each) and a scratch configuration, turns the frames into PNGs and writes learn.html.
/// </summary>
internal static class LessonStills
{
    public static void Write(string folder, string prefix)
    {
        var into = Path.Combine(folder, "learn");
        var raw = Path.Combine(Path.GetTempPath(), $"riffrind-stills-{Environment.ProcessId}");
        var config = Path.Combine(raw, "config");
        Directory.CreateDirectory(into);
        Directory.CreateDirectory(config);
        var start = new ProcessStartInfo("dotnet", ["run", "-c", "Release", "--project", "src/RiffRind.App", "--", "--config", config])
        {
            Environment = { ["RIFFRIND_STILLS"] = $"{raw};{prefix}" },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        Console.WriteLine("Drawing the lessons' steps in the app...");
        using (var app = Process.Start(start)!)
        {
            app.StandardOutput.ReadToEndAsync();
            app.StandardError.ReadToEndAsync();
            app.WaitForExit();
        }
        var list = Path.Combine(raw, "stills.txt");
        if (!File.Exists(list))
        {
            Console.Error.WriteLine("The app wrote no stills (is there a display? run from the repository).");
            return;
        }
        var html = new StringBuilder("<!doctype html><meta charset=utf-8><title>Lesson stills</title><style>body{background:#15171c;color:#ddd;font:14px sans-serif;margin:16px}" +
            "h2{margin:24px 0 8px}.grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(420px,1fr));gap:12px}figure{margin:0}img{width:100%;border:1px solid #333}</style><h1>Lesson stills</h1>\n");
        string? lesson = null;
        var count = 0;
        foreach (var line in File.ReadLines(list))
        {
            var cells = line.Split('\t');
            if (cells.Length < 3) continue;
            var (file, id, title) = (cells[0], cells[1], cells[2]);
            if (id != lesson)
            {
                html.Append(lesson is null ? "" : "</div>").Append($"<h2>{WebUtility.HtmlEncode(id)}</h2><div class=grid>");
                lesson = id;
            }
            var png = Path.ChangeExtension(file, ".png");
            if (Ppm(Path.Combine(raw, file)) is { } image) Png.Write(Path.Combine(into, png), image.Rgb, image.Width, image.Height);
            html.Append($"<figure><img loading=lazy src=\"learn/{png}\"><figcaption>{WebUtility.HtmlEncode(Path.GetFileNameWithoutExtension(file))} · {WebUtility.HtmlEncode(title)}</figcaption></figure>\n");
            count++;
        }
        html.Append("</div>");
        File.WriteAllText(Path.Combine(folder, "learn.html"), html.ToString());
        Directory.Delete(raw, recursive: true);
        Console.WriteLine($"{count} lesson stills in {into}; open {Path.Combine(folder, "learn.html")}");
    }

    /// <summary>A binary PPM (P6, 8 bits) as RGB bytes.</summary>
    private static (byte[] Rgb, int Width, int Height)? Ppm(string path)
    {
        if (!File.Exists(path)) return null;
        var bytes = File.ReadAllBytes(path);
        var at = 0;
        string Token()
        {
            while (at < bytes.Length && (char.IsWhiteSpace((char)bytes[at]) || bytes[at] == '#'))
            {
                if (bytes[at] == '#') while (at < bytes.Length && bytes[at] != '\n') at++;
                else at++;
            }

            var from = at;
            while (at < bytes.Length && !char.IsWhiteSpace((char)bytes[at])) at++;
            return Encoding.ASCII.GetString(bytes, from, at - from);
        }
        if (Token() != "P6") return null;
        int width = int.Parse(Token()), height = int.Parse(Token());
        _ = Token(); // the maximum value (255)
        at++; // one whitespace before the pixels
        return (bytes[at..(at + width * height * 3)], width, height);
    }
}
