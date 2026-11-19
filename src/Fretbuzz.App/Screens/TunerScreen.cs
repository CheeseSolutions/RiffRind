using System.Numerics;
using Fretbuzz.AppCore;
using Fretbuzz.Music;
using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens;

/// <summary>
/// The tuner: the note and how far off it is, a needle and a strobe, the strings of the player's tuning (click one
/// to tune to it only), and the tuning itself. Plucked strings press no buttons here.
/// </summary>
internal sealed class TunerScreen : IScreen
{
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back"),
    ];
    private static readonly string[] NeedleLabels = ["-50", "-25", "0", "+25", "+50"];

    private readonly ShellContext _shell;
    private readonly TunerSession _tuner;
    private double _strobe;
    private string _idSeen = "\0";
    private IReadOnlyList<CustomTuningData>? _customSeen;
    private Tuning _tuning = TuningPresets.Default;
    private string _tuningLabel = "";
    private string[] _stringNames = [];

    public TunerScreen(ShellContext shell)
    {
        _shell = shell;
        _tuner = new TunerSession(shell.App.Engine, shell.App.Settings);
    }

    private AppHost App => _shell.App;
    private PlayerProfile P => App.Settings.Player;
    private string T(string key) => _shell.T(key);

    public void Hide() => _tuner.Active = false;
    public void Leave() => _tuner.Dispose();

    public void Draw(Ui.Ui ui, bool active)
    {
        if (active) _shell.GuitarBusy = true; // strings are being tuned, not pressing buttons
        _tuner.Active = true;
        _tuner.Update();
        var p = P;
        if (p.TuningId != _idSeen || !ReferenceEquals(p.CustomTunings, _customSeen)) Retune(p);
        var tuning = _tuning;
        var theme = ui.Theme;

        var content = ui.Content.Inset(24, 20);
        var width = Math.Min(820, content.W);
        ui.BeginPanel(new RectF(content.X + (content.W - width) / 2, content.Y, width, content.H));
        ui.Label(T("tuner.title"), TextStyle.Title);
        ui.BeginScroll("tuner", ui.Remaining);
        if (!App.Engine.IsRunning) ui.TextIn(ui.Reserve(theme.BodySize * 1.5f), T("tuner.audio.off"), theme.Warn);

        var cents = _tuner.Cents;
        var color = !_tuner.Live ? theme.TextDisabled : Math.Abs(cents) <= TunerSession.InTuneCents ? theme.Good : Math.Abs(cents) <= 5 ? theme.Warn : theme.Bad;
        DrawReadout(ui, ui.Reserve(104), tuning, p.Chromatic, color);
        DrawNeedle(ui, ui.Reserve(56), _tuner.Live, cents, color);
        DrawStrobe(ui, ui.Reserve(36), _tuner.Live && _tuner.Reading.Refined, cents);
        ui.Label(T(_tuner.Live && _tuner.Reading.Refined ? "tuner.strobe.on" : "tuner.strobe.off"), TextStyle.Small, dim: true);
        if (!p.Chromatic) DrawStrings(ui, tuning);

        ui.Space(8);
        ui.FocusByDefault();
        if (ui.Button(_tuningLabel)) OpenTunings(p, tuning);
        ui.BeginRow([0, 0, 0]);
        if (ui.Button(T("tuner.custom.new"))) _shell.Screens.Push(new TuningEditScreen(_shell, tuning, editing: false));
        ui.BeginDisabled(!tuning.IsCustom);
        if (ui.Button(T("tuner.custom.edit"))) _shell.Screens.Push(new TuningEditScreen(_shell, tuning, editing: true));
        if (ui.Button(T("tuner.custom.delete")))
        {
            App.Settings.Set(p with { CustomTunings = [.. p.CustomTunings.Where(c => c.Name != tuning.Name)], TuningId = TuningPresets.Default.Id });
            _tuner.LockedString = null;
        }
        ui.EndDisabled();
        ui.EndRow();
        var chromatic = p.Chromatic;
        if (ui.Toggle(T("tuner.chromatic"), ref chromatic)) App.Settings.Set(P with { Chromatic = chromatic });
        var mute = p.TunerMutesOutput;
        if (ui.Toggle(T("tuner.mute"), ref mute))
        {
            App.Settings.Set(P with { TunerMutesOutput = mute });
            _tuner.ApplyMute();
        }
        var a4 = p.ReferenceA;
        if (ui.Slider(T("tuner.a4"), ref a4, 430, 450, 0.1f, "0.0", " Hz")) App.Settings.Set(P with { ReferenceA = MathF.Round(a4, 1) });
        ui.EndScroll();
        ui.EndPanel();
        ui.HintBar(Hints);
        if (active && ui.Back()) _shell.Screens.Pop();
    }

    private void Retune(PlayerProfile p)
    {
        _idSeen = p.TuningId;
        _customSeen = p.CustomTunings;
        _tuning = p.Tuning;
        var flats = _tuning.PrefersFlats;
        _tuningLabel = $"{T("tuner.tuning")}: {_tuning.Name} ({_tuning.Describe(flats, signs: true)})##tuning";
        _stringNames = [.. _tuning.Strings.Select(n => Notes.Name(n, flats, signs: true))];
        if (_tuner.LockedString >= _tuning.StringCount) _tuner.LockedString = null;
    }

    private void OpenTunings(PlayerProfile p, Tuning current)
    {
        var tunings = p.Tunings;
        PickItem[] items = [.. tunings.Select(t => new PickItem(t.Name, $"{(t.IsCustom ? T("tuner.custom") : t.Instrument.ToString())} · {t.Describe(t.PrefersFlats, signs: true)}"))];
        var selected = Math.Max(0, tunings.ToList().FindIndex(t => t.Id == current.Id));
        _shell.Screens.Push(new PickerScreen(_shell, T("tuner.tuning"), items, (i, _) =>
        {
            if (i < 0) return;
            App.Settings.Set(P with { TuningId = tunings[i].Id });
            _tuner.LockedString = null;
        }, selected: selected));
    }

    /// <summary>The note in large type, and beside it the target, the cents and the frequency.</summary>
    private void DrawReadout(Ui.Ui ui, RectF area, Tuning tuning, bool chromatic, Vector4 color)
    {
        var theme = ui.Theme;
        var reading = _tuner.Reading;
        var flats = !chromatic && tuning.PrefersFlats;
        var r = ui.Px(area);
        var px = MathF.Round(84 * ui.Unit);
        ui.Draw.Text(reading.HasPitch ? Notes.PitchClass(_tuner.TargetMidi, flats, signs: true) : "--", r.X, MathF.Round(r.CenterY - px * 0.62f), px, color, 1);
        var side = new RectF(area.X + 150, area.Y, area.W - 150, area.H);
        if (!reading.HasPitch)
        {
            ui.TextIn(side with { Y = side.Y + 22, H = 28 }, T("tuner.play"), theme.TextDim);
            if (reading.Rms is > 0 and < 0.003) ui.TextIn(side with { Y = side.Y + 50, H = 22 }, T("tuner.quiet"), theme.TextDim, TextStyle.Small);
            return;
        }
        Span<char> text = stackalloc char[64];
        var n = 0;
        if (_tuner.String is { } s) text.TryWrite($"{Notes.Name(_tuner.TargetMidi, flats, signs: true)}  ·  {T("tuner.string")} {tuning.StringCount - s} / {tuning.StringCount}", out n);
        else text.TryWrite($"{Notes.Name(_tuner.TargetMidi, flats, signs: true)}", out n);
        ui.TextIn(side with { Y = side.Y + 6, H = 26 }, text[..n], color);
        text.TryWrite($"{_tuner.Cents:+0.0;-0.0;0.0} cents", out n);
        ui.TextIn(side with { Y = side.Y + 34, H = 34 }, text[..n], color, TextStyle.Heading);
        text.TryWrite($"{reading.Frequency:F2} Hz{(reading.Refined ? "" : "  (settling)")}", out n);
        ui.TextIn(side with { Y = side.Y + 72, H = 22 }, text[..n], theme.TextDim, TextStyle.Small);
    }

    /// <summary>A needle on a ±50 cent scale, with the in-tune zone in the middle.</summary>
    private static void DrawNeedle(Ui.Ui ui, RectF r, bool live, double cents, Vector4 color)
    {
        var theme = ui.Theme;
        float X(double c) => r.X + (float)(r.W * (Math.Clamp(c, -50, 50) + 50) / 100);
        ui.Draw.Rect(ui.Px(r), theme.Inset, theme.Radius * ui.Unit);
        var zone = X(-TunerSession.InTuneCents);
        ui.Draw.Rect(ui.Px(new RectF(zone, r.Y, Math.Max(2, X(TunerSession.InTuneCents) - zone), r.H)), theme.Good with { W = 0.3f });
        for (var c = -50; c <= 50; c += 5)
        {
            var length = c % 25 == 0 ? 18 : c % 10 == 0 ? 12 : 7;
            var thick = c == 0 ? 2f : 1f;
            ui.Draw.Rect(ui.Px(new RectF(X(c) - thick / 2, r.Bottom - length, thick, length)), theme.TextDisabled);
            if (c % 25 != 0) continue;
            var label = new RectF(Math.Clamp(X(c) - 20, r.X + 4, r.Right - 44), r.Y + 4, 40, 16);
            ui.TextIn(label, NeedleLabels[(c + 50) / 25], theme.TextDisabled, TextStyle.Small, c == -50 ? Align.Left : c == 50 ? Align.Right : Align.Center);
        }
        if (!live) return;
        ui.Draw.Rect(ui.Px(new RectF(X(cents) - 2, r.Y + 2, 4, r.H - 4)), color, 2 * ui.Unit);
    }

    /// <summary>
    /// The strobe: stripes drift right when sharp and left when flat, faster the further off, and stand still when
    /// in tune. Stopping the drift tunes to a fraction of a cent.
    /// </summary>
    private void DrawStrobe(Ui.Ui ui, RectF r, bool live, double cents)
    {
        const float stripe = 24;
        var theme = ui.Theme;
        if (live) _strobe = (_strobe + Math.Clamp(cents, -50, 50) * 12 * _shell.Dt) % (2 * stripe);
        if (_strobe < 0) _strobe += 2 * stripe;
        ui.Draw.Rect(ui.Px(r), theme.Inset, theme.Radius * ui.Unit);
        var color = !live ? theme.Control : Math.Abs(cents) <= TunerSession.InTuneCents ? theme.Good : theme.Warn;
        ui.Draw.PushClip(ui.Px(r));
        for (var x = r.X - 2 * stripe + (float)_strobe; x < r.Right; x += 2 * stripe)
            ui.Draw.Rect(ui.Px(new RectF(x, r.Y, stripe, r.H)), color with { W = 0.8f });
        ui.Draw.PopClip();
    }

    /// <summary>A button per string, lowest on the left, under a mark in the string's colour: lit for the one being tuned.</summary>
    private void DrawStrings(Ui.Ui ui, Tuning tuning)
    {
        var n = tuning.StringCount;
        var locked = _tuner.LockedString;
        var strip = ui.Reserve(6);
        var gap = ui.Theme.Gap;
        var cell = (strip.W - gap * (n - 1)) / n;
        for (var i = 0; i < n; i++)
        {
            var lit = locked == i || (locked is null && _tuner.Live && _tuner.String == i);
            ui.Draw.Rect(ui.Px(new RectF(strip.X + i * (cell + gap), strip.Y, cell, strip.H)), ui.Theme.Strings.Color(i, n) with { W = lit ? 1 : 0.25f }, 3 * ui.Unit);
        }
        Span<float> widths = stackalloc float[n];
        widths.Clear();
        ui.BeginRow(widths);
        for (var i = 0; i < n; i++)
        {
            ui.PushId(i);
            if (ui.Button(_stringNames[i])) _tuner.LockedString = locked == i ? null : i;
            ui.PopId();
        }
        ui.EndRow();
        ui.Label(T(locked is null ? "tuner.strings.auto" : "tuner.strings.locked"), TextStyle.Small, dim: true);
    }
}

/// <summary>A custom tuning being made or changed: its name, the instrument, 4 to 8 strings and the note of each.</summary>
internal sealed class TuningEditScreen : IScreen
{
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back"),
    ];
    private static readonly int Lowest = Notes.Parse("A0"), Highest = Notes.Parse("E5");
    private static readonly string[] NoteNames = [.. Enumerable.Range(Lowest, Highest - Lowest + 1).Select(m => Notes.Name(m, signs: true))];
    private static readonly string[] Instruments = ["Guitar", "Bass"];

    private readonly ShellContext _shell;
    private readonly TextBuffer _name;
    private readonly string? _original;
    private readonly List<int> _strings;
    private readonly string[] _labels;
    private int _instrument;
    private string _nameSeen = "\0";
    private bool _valid, _clash;

    public TuningEditScreen(ShellContext shell, Tuning start, bool editing)
    {
        _shell = shell;
        _name = new TextBuffer(editing ? start.Name : $"{shell.T("tuner.custom.my")} {start.Name}", 64);
        _original = editing ? start.Name : null;
        _instrument = (int)start.Instrument;
        _strings = [.. start.Strings];
        _labels = [.. Enumerable.Range(1, 8).Select(k => $"{shell.T("tuner.string.label")} {k}")];
    }

    public void Draw(Ui.Ui ui, bool active)
    {
        var player = _shell.App.Settings.Player;
        if (!_name.Span.SequenceEqual(_nameSeen))
        {
            _nameSeen = _name.ToString();
            var name = _nameSeen.Trim();
            _clash = name != _original && player.CustomTunings.Any(c => c.Name == name);
            _valid = name.Length > 0 && !_clash;
        }

        var content = ui.Content.Inset(24, 20);
        var width = Math.Min(760, content.W);
        ui.BeginPanel(new RectF(content.X + (content.W - width) / 2, content.Y, width, content.H));
        ui.Label(_shell.T("tuner.custom.title"), TextStyle.Title);
        ui.BeginScroll("tuning", ui.Remaining);
        ui.FocusByDefault();
        ui.TextField(_shell.T("tuner.custom.name"), _name);
        ui.Choice(_shell.T("tuner.custom.instrument"), ref _instrument, Instruments);
        float count = _strings.Count;
        if (ui.Slider(_shell.T("tuner.custom.strings"), ref count, 4, 8, 1, "0"))
        {
            while (_strings.Count < count) _strings.Insert(0, Math.Max(Lowest, _strings[0] - 5)); // a new low string, a fourth down
            while (_strings.Count > count) _strings.RemoveAt(0);
        }
        ui.Label(_shell.T("tuner.custom.order"), TextStyle.Small, dim: true);
        for (var i = 0; i < _strings.Count; i++)
        {
            ui.PushId(i);
            var note = Math.Clamp(_strings[i], Lowest, Highest) - Lowest;
            if (ui.Choice(_labels[_strings.Count - i - 1], ref note, NoteNames)) _strings[i] = Lowest + note;
            ui.PopId();
        }
        if (_clash) ui.TextIn(ui.Reserve(ui.Theme.BodySize * 1.5f), _shell.T("tuner.custom.clash"), ui.Theme.Warn);
        ui.BeginRow([0, 0]);
        ui.BeginDisabled(!_valid);
        var save = ui.Button(_shell.T("tuner.custom.save"));
        ui.EndDisabled();
        var cancel = ui.Button(_shell.T("tuner.custom.cancel"));
        ui.EndRow();
        ui.EndScroll();
        ui.EndPanel();
        ui.HintBar(Hints);

        if (save)
        {
            var saved = new CustomTuningData(_nameSeen.Trim(), (Instrument)_instrument, string.Join(' ', _strings.Select(n => Notes.Name(n))));
            var others = player.CustomTunings.Where(c => c.Name != saved.Name && c.Name != _original);
            _shell.App.Settings.Set(player with { CustomTunings = [.. others, saved], TuningId = saved.ToTuning()!.Id });
        }
        if (save || cancel || (active && ui.Back())) _shell.Screens.Pop();
    }
}
