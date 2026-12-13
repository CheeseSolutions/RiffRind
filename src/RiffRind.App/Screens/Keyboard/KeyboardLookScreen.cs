using System.Diagnostics.CodeAnalysis;
using RiffRind.App.Panels.Keyboard;
using RiffRind.AppCore;
using RiffRind.Charts;
using RiffRind.Charts.Keyboard;
using RiffRind.Music;
using RiffRind.Render;
using RiffRind.Ui;

namespace RiffRind.App.Screens.Keyboard;

/// <summary>
/// How a chart looks on the keyboard (docs/keyboard-hands.md): on the left a profile's own choices (the lanes or the
/// staff, ghost hands, finger numbers, the hand's size, what is written on the keys), on the right the keyboard itself playing its demo
/// (<see cref="KeyboardDemo"/>), so every change shows at once. The guitar's <c>LookScreen</c> for keys; opened from
/// Profiles and from a keyboard's page on the Gear screen.
/// </summary>
[SuppressMessage("Design", "CA1001", Justification = "A screen lets go of what it holds in Leave (IScreen), which disposes _views.")]
internal sealed class KeyboardLookScreen : IScreen
{
    /// <summary>A passage alone is shown from this long before it, for this long (seconds).</summary>
    private const double LeadIn = 1.5, Shown = 7.5;

    private readonly ShellContext _shell;
    private readonly string _profileId;
    private readonly string? _gearId, _asked;
    private readonly KeyboardViewsPanel _views;
    private readonly string[] _passages, _sizes, _modes;
    private Chart? _chart;
    private PlayedBy? _played;
    private int _passage;
    private double _time;

    /// <param name="gearId">The keyboard whose keys are shown (the computer's letters); null: none in particular.</param>
    public KeyboardLookScreen(ShellContext shell, string profileId, string? gearId)
    {
        (_shell, _profileId, _asked) = (shell, profileId, gearId);
        _gearId = Panels.InstrumentUi.LookGear(InstrumentKind.Keyboard, shell, profileId, gearId);
        _views = new KeyboardViewsPanel(shell);
        _passages = [shell.T("look.passage.all"), .. KeyboardDemo.Scenes.Select(s => shell.T("keyslook.passage." + s.Id))];
        _sizes = [shell.T("look.reach.small"), shell.T("look.reach.medium"), shell.T("look.reach.large")];
        _modes = ModeNames(shell);
    }

    /// <summary>The names of the keyboard's views, in <see cref="KeyboardViewMode"/>'s order.</summary>
    public static string[] ModeNames(ShellContext shell) => [shell.T("view.keys.lane"), shell.T("view.keys.staff"), shell.T("view.keys.both")];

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

        Panels.InstrumentUi.LookHeader(ui, _shell, InstrumentKind.Keyboard, _profileId, _asked);
        var (side, preview) = ui.Split(0.36f, 340, 480);
        ui.BeginPanel(side);
        ui.FocusByDefault();
        if (ui.Choice(_shell.T("look.passage"), ref _passage, _passages)) _time = double.NaN;
        ui.Space(8);
        ui.Label(profile.Name, TextStyle.Heading);
        var view = profile.View;
        var keys = view.Keyboard;
        void Set(KeyboardViewSettings changed) => settings.Set(profile with { View = view with { Keyboard = changed } });
        ui.BeginGroup(_shell.T("keyslook.group.view"));
        var mode = (int)keys.Mode;
        if (ui.Choice(_shell.T("settings.view"), ref mode, _modes)) Set(keys with { Mode = (KeyboardViewMode)mode });
        var speed = keys.StaffSpeed;
        if (keys.Mode != KeyboardViewMode.Lane && ui.Slider(_shell.T("keyslook.staffspeed"), ref speed, 80, 600, 10, "0")) Set(keys with { StaffSpeed = speed });
        var glow = view.Glow;
        if (keys.Mode != KeyboardViewMode.Staff && ui.Toggle(_shell.T("look.glow"), ref glow)) settings.Set(profile with { View = view with { Glow = glow } });
        ui.EndGroup();
        ui.BeginGroup(_shell.T("keyslook.group.hands"));
        var hands = keys.GhostHands;
        if (ui.Toggle(_shell.T("keyslook.hands"), ref hands)) Set(keys with { GhostHands = hands });
        var numbers = keys.FingerNumbers;
        if (ui.Toggle(_shell.T("look.fingernumbers"), ref numbers)) Set(keys with { FingerNumbers = numbers });
        var size = (int)(profile.Hand ?? HandSize.Medium);
        if (ui.Dropdown(_shell.T("look.reach"), ref size, _sizes)) settings.Set(profile with { Hand = (HandSize)size });
        ui.Note(_shell.T("keyslook.hands.help"));
        ui.EndGroup();
        ui.BeginGroup(_shell.T("keyslook.group.labels"));
        var octaves = keys.OctaveNames;
        if (ui.Toggle(_shell.T("keyslook.octaves"), ref octaves)) Set(keys with { OctaveNames = octaves });
        var letters = keys.KeyLetters;
        if (ui.Toggle(_shell.T("keyslook.letters"), ref letters)) Set(keys with { KeyLetters = letters });
        ui.EndGroup();
        ui.EndPanel();

        _views.Draw(ui, ui.Px(preview), _chart, _time, profile, gear);

        ui.HintBar(NavHints.Form);
        if (active && ui.Back()) _shell.Screens.Pop();
    }
}
