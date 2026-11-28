using Fretbuzz.Songs;

namespace Fretbuzz.Learn;

/// <summary>
/// What a lesson's content is written with: its texts (a key per text, the English words given right there and
/// collected into the string table, <see cref="Curriculum.English"/>), its steps, charts and figures, for one
/// player's instrument (<see cref="Context"/>).
/// </summary>
public sealed class LessonBuilder(string lessonId, LessonContext context, IDictionary<string, string>? english = null)
{
    public LessonContext Context => context;
    public string LessonId => lessonId;

    public static TextArg Arg(string name, string value) => new(name, value);
    public static TextArg Arg(string name, int value) => new(name, value.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>A text of this lesson: key <c>learn.&lt;lesson&gt;.&lt;name&gt;</c>, English <paramref name="words"/>, placeholders from <paramref name="args"/>.</summary>
    public Text T(string name, string words, params TextArg[] args)
    {
        var key = $"learn.{lessonId}.{name}";
        english?.TryAdd(key, words);
        return new Text(key, args.Length > 0 ? args : null);
    }

    /// <summary>Placeholders every text of a lesson may use: the strings' names from low to high ({s0}…), the
    /// lowest and highest ({low}, {high}), the instrument ({instrument}), how many strings ({strings}).</summary>
    public TextArg[] Common()
    {
        var args = new List<TextArg>
        {
            Arg("low", context.StringName(0)), Arg("high", context.StringName(context.Highest)),
            Arg("instrument", context.InstrumentWord), Arg("strings", context.Strings),
            Arg("names", string.Join(' ', Enumerable.Range(0, context.Strings).Select(context.StringName))),
        };
        for (var s = 0; s < context.Strings; s++) args.Add(Arg("s" + s, context.StringName(s)));
        return [.. args];
    }

    private TextArg[] With(TextArg[] args) => [.. Common(), .. args];

    public ReadStep Read(string name, string title, string body, Figure? figure = null, params TextArg[] args) =>
        new(T(name + ".title", title, With(args)), T(name + ".body", body, With(args)), figure);

    public WatchStep Watch(string name, string title, string body, Exercise exercise, params TextArg[] args) =>
        new(T(name + ".title", title, With(args)), T(name + ".body", body, With(args)), exercise);

    /// <summary>A chart to play, passed at 80 % of its notes.</summary>
    public TryStep Try(string name, string title, string body, Exercise exercise, params TextArg[] args) =>
        new(T(name + ".title", title, With(args)), T(name + ".body", body, With(args)), exercise);

    public ToolStep Tool(string name, string title, string body, LessonTool tool, params TextArg[] args) =>
        new(T(name + ".title", title, With(args)), T(name + ".body", body, With(args)), tool);

    /// <summary>A chart at <paramref name="bpm"/>, with a bar of count-in.</summary>
    public ChartBuilder Chart(double bpm, int beatsPerBar = 4) => new(context, bpm, beatsPerBar);

    /// <summary>A figure's sound: <paramref name="notes"/> one after the other, each <paramref name="beats"/> long at <paramref name="bpm"/>, without a count-in.</summary>
    public Song Sound(ReadOnlySpan<(int String, int Fret)> notes, double bpm = 100, double beats = 1)
    {
        var chart = new ChartBuilder(context, bpm, countInBars: 0);
        chart.Run(0, beats, notes);
        return chart.Build(lessonId, "");
    }

    /// <summary>The exercise <paramref name="chart"/> builds, shown as <paramref name="view"/> says.</summary>
    public Exercise Exercise(ChartBuilder chart, LessonView? view = null) => new(chart.Build(lessonId, ""), view ?? LessonView.None);
}
