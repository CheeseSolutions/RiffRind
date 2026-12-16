using System.Numerics;
using RiffRind.App.Screens;
using RiffRind.AppCore;
using RiffRind.Music;
using RiffRind.Music.Guitar;
using RiffRind.Ui;

namespace RiffRind.App.Panels.Guitar;

/// <summary>
/// The setup's guitar step: the calibration for note detection (silence for the noise floor, then every string open
/// and fretted), shown on the tuner's neck.
/// </summary>
internal sealed class GuitarSetupStep : ISetupStep
{
    private readonly ShellContext _shell;
    private readonly bool _alone;
    private readonly GuitarCalibrationRun _guitar;
    private readonly TextBuffer _guitarName;
    private string _guitarNote = "", _pick = "", _guitarWarn = "";
    private (int Target, GuitarCalibrationStep Step) _pickOf = (-1, GuitarCalibrationStep.Idle);
    private GuitarFeedback _feedbackOf;

    /// <param name="seat">The seat whose gear is calibrated.</param>
    public GuitarSetupStep(ShellContext shell, int seat, bool alone)
    {
        _shell = shell;
        _alone = alone;
        _guitarName = new TextBuffer(shell.T("setup.guitar.name"), 64);
        _guitar = new GuitarCalibrationRun(shell.App.Engine, shell.App.Settings) { Seat = seat };
    }

    private AppHost App => _shell.App;
    public string Title => "setup.guitar";
    public bool Busy => _guitar.Active;
    public void Cancel() => _guitar.Cancel();
    public void Update() => _guitar.Update();
    public void Dispose() => _guitar.Dispose();

    private void Text(Gui ui, string key) => ui.Label(_shell.T(key), TextStyle.Small, dim: true);

    private static void Note(Gui ui, string text, Vector4 color)
    {
        if (text.Length > 0) ui.TextIn(ui.Reserve(ui.Theme.BodySize * 1.5f), text, color);
    }

    public void Draw(Gui ui)
    {
        var run = _guitar;
        if (run.Feedback != _feedbackOf)
        {
            _feedbackOf = run.Feedback;
            _guitarNote = Describe(run.Feedback);
        }
        switch (run.Step)
        {
            case GuitarCalibrationStep.Idle:
                Text(ui, "setup.guitar.1");
                Text(ui, "setup.guitar.2");
                ui.Space(4);
                if (!App.Engine.IsRunning) { Note(ui, _shell.T(_alone ? "setup.needsaudio.settings" : "setup.needsaudio"), ui.Theme.Warn); return; }
                if (_guitar.Seat >= App.Settings.Roster.Seats.Count) { Note(ui, _shell.T("seats.none.how"), ui.Theme.Warn); return; }
                // How this guitar stands, and the deed beside it.
                var measured = App.Settings.Roster.GearOf(_guitar.Seat)?.Guitar.Calibration is not null;
                ui.BeginGroup(_shell.T("setup.guitar.group"));
                ui.InfoRow(_shell.T("setup.guitar.state"), _shell.T(measured ? "setup.guitar.state.done" : "setup.guitar.state.none"), measured ? ui.Theme.Good : ui.Theme.TextDim);
                ui.FocusByDefault();
                var start = ui.ActionRow(_shell.T("setup.guitar.what"), _shell.T(measured ? "setup.guitar.again" : "setup.guitar.start"));
                ui.EndGroup();
                if (start)
                {
                    _pickOf = (-1, GuitarCalibrationStep.Idle);
                    run.Start(_guitarName.ToString());
                }
                Note(ui, _guitarNote, run.Feedback.IsProblem ? ui.Theme.Warn : ui.Theme.Good);
                break;
            case GuitarCalibrationStep.Silence:
                ui.Label(_shell.T("setup.guitar.mute"));
                ui.Meter("", (float)run.SilenceProgress, warn: 2, bad: 2);
                if (ui.Button(_shell.T("setup.stop"))) run.Cancel();
                break;
            case GuitarCalibrationStep.Plucks:
                if (_pickOf != (run.Target, run.Step))
                {
                    _pickOf = (run.Target, run.Step);
                    var (s, fret) = run.Targets[run.Target];
                    var tuning = run.Tuning;
                    var where = fret == 0 ? _shell.T("setup.guitar.open") : _shell.T("setup.guitar.fret", ("fret", fret));
                    _pick = _shell.T("setup.guitar.pick", ("n", run.Target + 1), ("of", run.Targets.Count), ("string", tuning.StringCount - s), ("open", Notes.Name(tuning.Strings[s], signs: true)), ("where", where), ("note", Notes.Name(tuning.Strings[s] + fret, signs: true)));
                }
                ui.Label(_shell.T("setup.guitar.pick"));
                ui.Label(_pick, TextStyle.Heading);
                DrawPluckNeck(ui, run);
                ui.Meter(_shell.T("settings.level"), Gui.MeterOfDb(run.LevelDb), warn: 0.8f, bad: 0.98f);
                Note(ui, _guitarNote, run.Feedback.IsProblem ? ui.Theme.Warn : ui.Theme.Good);
                ui.BeginRow([0, 0]);
                if (ui.Button(_shell.T("setup.guitar.skip"))) run.Skip();
                if (ui.Button(_shell.T("setup.stop"))) run.Cancel();
                ui.EndRow();
                break;
            default:
                if (_pickOf.Step != GuitarCalibrationStep.Done)
                {
                    _pickOf = (0, GuitarCalibrationStep.Done);
                    var p = run.Profile;
                    _pick = _shell.T("setup.guitar.progress", ("done", p.Plucks.Count), ("total", run.Targets.Count), ("cents", p.TuningOffsetCents), ("noise", 20 * Math.Log10(Math.Max(1e-9, p.NoiseRms))));
                    var off = run.OutOfTuneStrings();
                    _guitarWarn = off.Count > 0 ? _shell.T("setup.guitar.outoftune", ("strings", string.Join(", ", off)))
                        : run.TooQuiet ? _shell.T("setup.guitar.quiet") : "";
                }
                ui.Label(_shell.T("setup.guitar.done"));
                ui.Label(_pick, TextStyle.Small, dim: true);
                Note(ui, _guitarWarn, ui.Theme.Warn);
                if (run.TooFew) Note(ui, _shell.T("setup.guitar.few"), ui.Theme.Warn);
                ui.TextField(_shell.T("setup.guitar.name.label"), _guitarName);
                ui.BeginRow([0, 0]);
                ui.BeginDisabled(_guitarName.Length == 0);
                var save = ui.Button(_shell.T("setup.guitar.save"));
                ui.EndDisabled();
                if (save)
                {
                    run.Save(_guitarName.ToString());
                    _guitarNote = _shell.T("setup.guitar.saved");
                    _feedbackOf = run.Feedback;
                }
                if (ui.Button(_shell.T("setup.guitar.discard"))) run.Discard();
                ui.EndRow();
                break;
        }
    }

    /// <summary>
    /// Where to pick, on the tuner's neck: the string breathes, a dot on the fret to hold (a ring off the nut for the
    /// open string), and a tick on every string that is done.
    /// </summary>
    private static readonly string FrettedLabel = GuitarCalibrationRun.Fretted.ToString();
    private Tuning? _neckTuning;
    private string[] _neckNames = [];

    private void DrawPluckNeck(Gui ui, GuitarCalibrationRun run)
    {
        var tuning = run.Tuning;
        var n = tuning.StringCount;
        if (run.Target >= run.Targets.Count) return;
        if (!ReferenceEquals(tuning, _neckTuning))
        {
            _neckTuning = tuning;
            _neckNames = [.. tuning.Strings.Select(m => Notes.Name(m, tuning.PrefersFlats, signs: true))];
        }
        var (target, fret) = run.Targets[run.Target];
        var view = App.Settings.Roster.ProfileOf(run.Seat).View;
        var theme = ui.Theme;
        var neck = ui.Fretboard(ui.Reserve(Gui.FretboardHeight(n)).Inset(4, 6), n, GuitarCalibrationRun.Fretted + 2, view.Guitar.LeftHanded, view.Guitar.LowStringOnTop);
        var breath = 0.5f + 0.5f * MathF.Sin((float)(Environment.TickCount64 % 1600 / 1600.0 * 2 * Math.PI));
        for (var i = 0; i < n; i++)
        {
            var c = theme.Strings.Color(i, n);
            if (i == target) ui.FretboardString(neck, i, c, 1, breath * 0.6f);
            else ui.FretboardString(neck, i, c with { W = 0.45f });
        }
        for (var i = 0; i < n; i++)
        {
            // Both of a string's picks (open, then fretted) come before the next string's.
            var done = run.Target >= 2 * i + 2;
            ui.FretboardPeg(neck, i, _neckNames[i], theme.Strings.Color(i, n), i == target, done ? "✓" : default, theme.Good);
        }
        ui.FretboardDot(neck, target, fret, theme.Strings.Color(target, n), fret > 0 ? FrettedLabel : default);
    }

    /// <summary>The calibration's last finding in words.</summary>
    private string Describe(GuitarFeedback f) => f.Kind == GuitarFeedbackKind.None ? ""
        : _shell.T("setup.feedback." + f.Kind.ToString().ToLowerInvariant(),
            ("expected", Notes.Name(f.Midi, signs: true)), ("heard", Notes.Name(f.HeardMidi, signs: true)), ("cents", f.Cents), ("db", f.Db));
}
