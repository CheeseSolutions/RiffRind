using Fretbuzz.Songs;

namespace Fretbuzz.Learn;

/// <summary>
/// What a lesson's content is written with: its texts (a key per text, the English words given right there and
/// known to the app as soon as they are written, <see cref="Curriculum.Words"/>, and all of them collected for the
/// tests and translations, <see cref="Curriculum.English"/>), its steps, charts and figures, for one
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
        Register(key, words);
        return new Text(key, args.Length > 0 ? args : null);
    }

    /// <summary>A text many lessons share (an interval's name, "Higher"): key <c>learn.common.&lt;name&gt;</c>.</summary>
    public Text Shared(string name, string words, params TextArg[] args)
    {
        var key = $"learn.common.{name}";
        Register(key, words);
        return new Text(key, args.Length > 0 ? args : null);
    }

    /// <summary>One key, one wording: two steps named alike (or a shared text worded twice) would show the first one's words for both.</summary>
    private void Register(string key, string words)
    {
        Curriculum.Written.TryAdd(key, words);
        if (english is null) return;
        if (english.TryGetValue(key, out var had) && had != words)
            throw new InvalidOperationException($"Text {key} is worded twice: \"{had}\" and \"{words}\".");
        english.TryAdd(key, words);
    }

    /// <summary>A question's words, with the lesson's placeholders too.</summary>
    public Text Ask(string name, string words, params TextArg[] args) => T("q." + name, words, With(args));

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

    /// <summary>
    /// The right way and its usual mistakes, to hear one after the other: <paramref name="examples"/> are (name, label,
    /// sound); the first is the right one.
    /// </summary>
    public ListenStep Listen(string name, string title, string body, IEnumerable<(string Name, string Label, Song Sound)> examples, Figure? figure = null, params TextArg[] args) =>
        new(T(name + ".title", title, With(args)), T(name + ".body", body, With(args)),
            [.. examples.Select((e, i) => new Example(T($"{name}.{e.Name}", e.Label, With(args)), e.Sound, i == 0))], figure);

    /// <summary>A sound: <paramref name="chart"/> (made without a count-in) as a song.</summary>
    public Song Sound(ChartBuilder chart) => chart.Build(lessonId, "");

    /// <summary>A chart for a sound: no count-in.</summary>
    public ChartBuilder Phrase(double bpm, int beatsPerBar = 4) => new(context, bpm, beatsPerBar, countInBars: 0);

    /// <summary>A quiz of <paramref name="count"/> questions made by <paramref name="ask"/> (texts in it come from <see cref="T"/> as everywhere).</summary>
    public QuizStep Quiz(string name, string title, string body, int count, Func<Random, int, Question> ask, params TextArg[] args) =>
        new(T(name + ".title", title, With(args)), T(name + ".body", body, With(args)), new Quiz(count, ask));

    /// <summary>The last step of a lesson with song links: "Check it out in your songs".</summary>
    public CheckOutStep CheckOut(LessonView? view, double plain, params Index.LinkQuery[] queries) =>
        new(Shared("checkout.title", "In your songs"),
            Shared("checkout.body", "Places in your songs that use what this lesson is about. Choose one to practise that section; leave the song to come back here."),
            queries, view ?? LessonView.None, plain);

    public ToolStep Tool(string name, string title, string body, LessonTool tool, params TextArg[] args) =>
        new(T(name + ".title", title, With(args)), T(name + ".body", body, With(args)), tool);

    /// <summary>A chart at <paramref name="bpm"/>, with a bar of count-in.</summary>
    public ChartBuilder Chart(double bpm, int beatsPerBar = 4) => new(context, bpm, beatsPerBar);

    /// <summary>A figure's sound: chords one after the other, each <paramref name="beats"/> long, strummed down.</summary>
    /// On a bass the chords are played on a standard guitar (a bass would sound only their roots).
    public Song Sound(IReadOnlyList<Music.ChordSymbol> chords, double bpm = 80, double beats = 2)
    {
        var chart = new ChartBuilder(Lessons.Common.SoundContext(context), bpm, countInBars: 0);
        for (var i = 0; i < chords.Count; i++) chart.Chord(i * beats, chords[i], beats);
        return chart.Build(lessonId, "");
    }

    /// <summary>A figure's sound: notes struck together (a chord from (string, fret) pairs), ringing <paramref name="beats"/>.</summary>
    public Song Together(ReadOnlySpan<(int String, int Fret)> notes, double bpm = 80, double beats = 3)
    {
        var chart = new ChartBuilder(context, bpm, countInBars: 0);
        foreach (var (s, f) in notes) chart.Note(0, s, f, beats);
        return chart.Build(lessonId, "");
    }

    /// <summary>A figure's sound: <paramref name="notes"/> one after the other, each <paramref name="beats"/> long at <paramref name="bpm"/>, without a count-in.</summary>
    public Song Sound(ReadOnlySpan<(int String, int Fret)> notes, double bpm = 100, double beats = 1)
    {
        var chart = new ChartBuilder(context, bpm, countInBars: 0);
        chart.Run(0, beats, notes);
        return chart.Build(lessonId, "");
    }

    /// <summary>The exercise <paramref name="chart"/> builds, shown as <paramref name="view"/> says.</summary>
    public Exercise Exercise(ChartBuilder chart, LessonView? view = null) => new(chart.Build(lessonId, ""), view ?? LessonView.None, chart.BuildBacking());
}
