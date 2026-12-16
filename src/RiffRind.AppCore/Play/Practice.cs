using System.Diagnostics.CodeAnalysis;
using RiffRind.Play;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;

namespace RiffRind.AppCore;

/// <summary>
/// What practice mode repeats and how fast (docs/flows.md): sections of the chart, from one to another, at 50 to
/// 100 % of the recorded speed; a round played well can make the next one faster. One thread (the UI's).
/// </summary>
[SuppressMessage("Design", "CA1051", Justification = "The pause screen's immediate-mode widgets edit these settings by ref.")]
public sealed class Practice
{
    public const float MinSpeed = 50, MaxSpeed = 100, SpeedStep = 5;
    /// <summary>The share of the notes a round must hit for the next one to be faster.</summary>
    public const double SpeedUpAccuracy = 0.9;
    /// <summary>A section played at least this well is getting there (and from <see cref="SpeedUpAccuracy"/> on, done).</summary>
    public const double FairAccuracy = 0.7;
    /// <summary>A player with fewer judged notes in a round neither speeds it up nor holds it back.</summary>
    private const int CountsFrom = 4;

    private readonly int[] _roundHits = new int[Audio.Engine.EngineAbi.MaxInputs], _roundJudged = new int[Audio.Engine.EngineAbi.MaxInputs];
    private double _lastTime = double.NaN;

    /// <param name="part">The first player's part: its sections (<see cref="Song.SectionsOf"/>).</param>
    /// <param name="progress">How the first player has done on the part before (<see cref="Best"/>).</param>
    public Practice(Song song, Part? part, PartProgress? progress = null)
    {
        var sections = song.SectionsOf(part);
        Sections = sections.Count > 0 ? sections : [new Section("Song", 0, song.Length)];
        Best = [.. Sections.Select(s => progress?.Sections.GetValueOrDefault(ProgressStore.SectionKey(s)) is { } done ? done.Best : -1)];
        To = Sections.Count - 1;
    }

    public IReadOnlyList<Section> Sections { get; }
    /// <summary>The first player's best accuracy per section (0 to 1), −1 where it was never played.</summary>
    public IReadOnlyList<double> Best { get; }

    /// <summary>How section <paramref name="k"/> went at best: <see cref="BestGrade.None"/> when it was never played.</summary>
    public BestGrade GradeOf(int k) => Grade(Best[k]);

    /// <summary>What an accuracy (0 to 1) is worth: the one rule for a section's mark and a song's result; below 0: never played.</summary>
    public static BestGrade Grade(double accuracy) => accuracy switch
    {
        < 0 => BestGrade.None,
        >= SpeedUpAccuracy => BestGrade.Good,
        >= FairAccuracy => BestGrade.Fair,
        _ => BestGrade.Poor,
    };
    /// <summary>The stretch: sections <see cref="From"/> to <see cref="To"/> (either way round); the whole song at first.</summary>
    public int From, To;
    /// <summary>Which end of the stretch the menu's strip moves (0: the start, 1: the end).</summary>
    public int Handle;
    public bool Loop = true;
    /// <summary>A missed note stops the song until it is played.</summary>
    public bool Wait;
    /// <summary>A round played well (see <see cref="SpeedUpAccuracy"/>) makes the next one faster.</summary>
    public bool SpeedUp;
    /// <summary>Percent of the recorded speed.</summary>
    public float Speed = MaxSpeed;

    public int First => Math.Min(From, To);
    public int Last => Math.Max(From, To);
    public bool Whole => First == 0 && Last == Sections.Count - 1;

    /// <summary>
    /// Where the stretch starts. From the first section on it is the song's very top: charts mark their first section
    /// at the first note, and a run of the whole song must not skip what the band plays before it.
    /// </summary>
    public double Start => First == 0 ? Math.Min(0, Sections[0].Start) : Sections[First].Start;
    public double End => Sections[Last].End;
    /// <summary>Where section <paramref name="k"/> starts on the menu's strip: the first reaches back to the song's top.</summary>
    public double StartOf(int k) => k == 0 ? 0 : Sections[k].Start;

    /// <summary>The whole song again.</summary>
    public void All() => (From, To) = (0, Sections.Count - 1);

    /// <summary>Puts the choice on the session.</summary>
    public void Apply(SongSession session)
    {
        session.Speed = Speed / 100;
        session.Loop = Loop ? (Start, End) : null;
    }

    /// <summary>A step slower or faster (<paramref name="steps"/> may be negative), within the limits.</summary>
    public void Step(SongSession session, int steps)
    {
        var speed = Math.Clamp(Speed + steps * SpeedStep, MinSpeed, MaxSpeed);
        if (speed == Speed) return;
        Speed = speed;
        Apply(session);
    }

    /// <summary>The round starts over with an empty score.</summary>
    public void NewRound()
    {
        Array.Clear(_roundHits);
        Array.Clear(_roundJudged);
        _lastTime = double.NaN;
    }

    /// <summary>
    /// Every frame while the song plays: when a round of the repeating stretch ends and everyone listening played it
    /// well, the next round is a step faster (with <see cref="SpeedUp"/> on). True when it got faster.
    /// </summary>
    public bool Update(SongSession session, ReadOnlySpan<PlayDetection> players)
    {
        var time = session.ChartTime;
        var last = _lastTime;
        _lastTime = session.Clock is { IsPlaying: true } ? time : double.NaN;
        // The loop jumped back from its end: a round is over.
        if (session.Loop is not { } loop || double.IsNaN(last) || !(last >= loop.End - 0.5 && time < last - 1)) return false;
        var good = true;
        var anyone = false;
        for (var k = 0; k < players.Length && k < _roundHits.Length; k++)
        {
            var d = players[k];
            int hits = d.Hits - _roundHits[k], judged = d.Judged - _roundJudged[k];
            (_roundHits[k], _roundJudged[k]) = (d.Hits, d.Judged);
            if (!d.Listening) continue;
            anyone |= judged >= CountsFrom;
            good &= judged < CountsFrom || hits >= judged * SpeedUpAccuracy;
        }
        if (!SpeedUp || !anyone || !good || Speed >= MaxSpeed) return false;
        Step(session, 1);
        return true;
    }
}

/// <summary>How a section of a part went (<paramref name="Index"/>: in <see cref="Song.SectionsOf"/>).</summary>
public readonly record struct SectionResult(int Index, Section Section, NoteScore Score)
{
    /// <summary>Enough of its notes were judged to say something.</summary>
    public bool Counts => Score.Judged >= ProgressStore.MinNotes;
    public BestGrade Grade => Practice.Grade(Counts ? Score.Accuracy : -1);

    /// <summary>Every section of the part <paramref name="results"/> are about, in order.</summary>
    public static SectionResult[] Of(Song song, NoteResults results) =>
        [.. song.SectionsOf(results.Chart.Part).Select((s, i) => new SectionResult(i, s, results.Score(s.Start, s.End)))];

    /// <summary>The section to practice first: the lowest share of notes hit, unless every section went well (null).</summary>
    public static SectionResult? Weakest(IReadOnlyList<SectionResult> sections)
    {
        SectionResult? weakest = null;
        foreach (var s in sections)
            if (s.Counts && s.Grade != BestGrade.Good && (weakest is not { } w || s.Score.Accuracy < w.Score.Accuracy)) weakest = s;
        return weakest;
    }
}

/// <summary>A section's best round in practice (<see cref="Practice.GradeOf"/>).</summary>
public enum BestGrade { None, Poor, Fair, Good }
