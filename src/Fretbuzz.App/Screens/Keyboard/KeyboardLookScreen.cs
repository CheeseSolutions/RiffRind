using Fretbuzz.App.Panels.Keyboard;
using Fretbuzz.AppCore;
using Fretbuzz.Charts;
using Fretbuzz.Charts.Keyboard;
using Fretbuzz.Music;
using Fretbuzz.Render;
using Fretbuzz.Ui;

namespace Fretbuzz.App.Screens.Keyboard;

/// <summary>
/// How a chart looks on the keyboard (docs/keyboard-hands.md): on the left a profile's own choices (ghost hands,
/// finger numbers, the hand's size, what is written on the keys), on the right the keyboard itself playing its demo
/// (<see cref="KeyboardDemo"/>), so every change shows at once. The guitar's <c>LookScreen</c> for keys; opened from
/// Profiles and from a keyboard's page on the Gear screen.
/// </summary>
internal sealed class KeyboardLookScreen : IScreen
{
    private static readonly NavHint[] Hints =
    [
        new(NavAction.Up, "ui.hint.move"), new(NavAction.Left, "ui.hint.change"), new(NavAction.Confirm, "ui.hint.select"), new(NavAction.Back, "ui.hint.back"),
    ];
    /// <summary>A passage alone is shown from this long before it, for this long (seconds).</summary>
    private const double LeadIn = 1.5, Shown = 7.5;

    private readonly ShellContext _shell;
    private readonly string _profileId;
    private readonly string? _gearId;
    private readonly KeyboardViewsPanel _views;
    private readonly string[] _passages, _sizes;
    private Chart? _chart;
    private PlayedBy? _played;
    private int _passage;
    private double _time;

    /// <param name="gearId">The keyboard whose keys are shown (the computer's letters); null: none in particular.</param>
    public KeyboardLookScreen(ShellContext shell, string profileId, string? gearId)
    {
        (_shell, _profileId, _gearId) = (shell, profileId, gearId);
        _views = new KeyboardViewsPanel(shell);
        _passages = [shell.T("look.passage.all"), .. KeyboardDemo.Scenes.Select(s => shell.T("keyslook.passage." + s.Id))];
        _sizes = [shell.T("look.reach.small"), shell.T("look.reach.medium"), shell.T("look.reach.large")];
    }

    public void Leave() => _views.Dispose();

    public void Draw(Gui ui, bool active)
    {
        var settings = _shell.App.Settings;
        var profile = settings.Profiles[0];
        foreach (var p in settings.Profiles)
            if (p.Id == _profileId) profile = p;
        var gear = _gearId is null ? null : settings.Machine.FindGear(_gearId);
        if (gear is { Instrument.Kind: not InstrumentKind.Keyboard }) gear = null;

        // The demo, prepared for this player's hands, going round; one passage alone when one is chosen.
        var played = Instruments.Of(Instrument.Keyboard).PlayedBy(profile, settings.Machine, gear);
        if (_chart is null || played != _played)
        {
            var song = KeyboardDemo.Build();
            _chart = ChartFactory.Make(song, song.Parts[0], _played = played);
        }
        _time += _shell.Dt;
        double from = 0, to = KeyboardDemo.Length;
        if (_passage > 0) (from, to) = (KeyboardDemo.Scenes[_passage - 1].Start - LeadIn, KeyboardDemo.Scenes[_passage - 1].Start - LeadIn + Shown);
        if (double.IsNaN(_time) || _time < from || _time >= to) _time = from;

        var content = ui.Page;
        var leftWidth = MathF.Round(Math.Clamp(content.W * 0.36f, 340, 480));
        ui.BeginPanel(new RectF(content.X, content.Y, leftWidth, content.H));
        ui.Label(_shell.T("keyslook.title"), TextStyle.Title);
        ui.FocusByDefault();
        if (ui.Choice(_shell.T("look.passage"), ref _passage, _passages)) _time = double.NaN;
        ui.Space(8);
        ui.Label(profile.Name, TextStyle.Heading);
        var view = profile.View;
        var keys = view.Keyboard;
        void Set(KeyboardViewSettings changed) => settings.Set(profile with { View = view with { Keyboard = changed } });
        var hands = keys.GhostHands;
        if (ui.Toggle(_shell.T("keyslook.hands"), ref hands)) Set(keys with { GhostHands = hands });
        var numbers = keys.FingerNumbers;
        if (ui.Toggle(_shell.T("look.fingernumbers"), ref numbers)) Set(keys with { FingerNumbers = numbers });
        var size = (int)(profile.Hand ?? HandSize.Medium);
        if (ui.Dropdown(_shell.T("look.reach"), ref size, _sizes)) settings.Set(profile with { Hand = (HandSize)size });
        ui.Paragraph(_shell.T("keyslook.hands.help"), TextStyle.Small, dim: true);
        ui.Space(8);
        var octaves = keys.OctaveNames;
        if (ui.Toggle(_shell.T("keyslook.octaves"), ref octaves)) Set(keys with { OctaveNames = octaves });
        var letters = keys.KeyLetters;
        if (ui.Toggle(_shell.T("keyslook.letters"), ref letters)) Set(keys with { KeyLetters = letters });
        ui.EndPanel();

        var preview = new RectF(content.X + leftWidth + 24, content.Y, content.W - leftWidth - 24, content.H);
        _views.Draw(ui, ui.Px(preview), _chart, _time, profile, gear);

        ui.HintBar(Hints);
        if (active && ui.Back()) _shell.Screens.Pop();
    }
}
