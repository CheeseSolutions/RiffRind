using System.Diagnostics.CodeAnalysis;
using RiffRind.App.Panels;
using RiffRind.App.Panels.Guitar;
using RiffRind.AppCore;
using RiffRind.Charts;
using RiffRind.Charts.Guitar;
using RiffRind.Music;
using RiffRind.Music.Guitar;
using RiffRind.Render;
using RiffRind.Songs.Guitar;
using RiffRind.Ui;
using RiffRind.Views;
using RiffRind.Views.Guitar;

namespace RiffRind.App.Screens.Guitar;

/// <summary>
/// How the highway looks (docs/look-settings.md): on the left a profile's own view (handedness, string order, which
/// way the neck faces, ghost hands, what the strings show) and a gear's neck (a preset or its own measures, its
/// frets); on the right the highway itself, playing a demo that goes through the techniques
/// (<see cref="DemoChart"/>), so every change shows at once. Opened from Profiles (the profile, with the neck of the
/// gear it plays) and from Gear (the gear, with the view of its player).
/// </summary>
[SuppressMessage("Design", "CA1001", Justification = "A screen lets go of what it holds in Leave (IScreen), which disposes _views.")]
internal sealed class LookScreen : IScreen
{
    private const float Inch = 25.4f, MinRadius = NeckSettings.MinRadiusMm / Inch, MaxRadius = NeckSettings.MaxRadiusMm / Inch;

    private readonly ShellContext _shell;
    private readonly string _profileId;
    private readonly string? _gearId, _asked;
    private readonly ChartViewsPanel _views;
    private readonly string[] _facings, _passages, _necks, _hands, _styles, _arms;
    private GuitarChart? _chart;
    private PlayedBy? _played;
    private int _strings, _passage;
    private double _time;
    private static readonly NeckSettings DefaultNeck = new();

    /// <param name="gearId">The gear whose neck is shown and changed; null: the default neck, shown only.</param>
    public LookScreen(ShellContext shell, string profileId, string? gearId)
    {
        _shell = shell;
        _profileId = profileId;
        _asked = gearId;
        _gearId = Panels.InstrumentUi.LookGear(InstrumentKind.Guitar, shell, profileId, gearId);
        _views = new ChartViewsPanel(shell);
        _facings = [shell.T("look.facing.away"), shell.T("look.facing.toward")];
        _hands = [shell.T("look.reach.small"), shell.T("look.reach.medium"), shell.T("look.reach.large")];
        _styles = [.. Music.Guitar.FingeringStyle.All.Select(s => shell.T("look.style." + s.Id))];
        _passages = [shell.T("look.passage.all"), .. DemoChart.Scenes.Select(s => shell.T("look.passage." + s.Id))];
        _arms = [.. TremoloArmShape.All.Select(a => shell.T("look.neck.arm." + a.Id))];
        _necks = [.. NeckShape.Presets.Select(p => shell.T(p.Id == "flat" ? "look.neck.flatboard" : "look.neck." + p.Id)), shell.T("look.neck.custom")];
    }

    public void Leave() => _views.Dispose();

    public void Draw(Gui ui, bool active)
    {
        var settings = _shell.App.Settings;
        var profile = settings.Profiles[0];
        foreach (var p in settings.Profiles)
            if (p.Id == _profileId) profile = p;
        var gear = _gearId is null ? null : settings.Machine.FindGear(_gearId);
        var neck = gear?.Guitar.Neck ?? DefaultNeck;

        // The demo for the gear's instrument, going round; one passage alone when one is chosen.
        var strings = gear is null ? 6 : Math.Clamp(settings.Machine.TuningOf(gear).StringCount, 4, 8);
        var played = Instruments.Of(Instrument.Guitar).PlayedBy(profile, settings.Machine, gear);
        if (_chart is null || strings != _strings || played != _played)
        {
            var song = DemoChart.Build(_strings = strings);
            _chart = (GuitarChart)ChartFactory.Make(song, song.Parts[0], _played = played);
        }
        _time += _shell.Dt;
        double from = 0, to = DemoChart.Length;
        if (_passage > 0)
        {
            from = DemoChart.Scenes[_passage - 1].Start - 1.5;
            to = from + 5.5;
        }
        if (_time < from || _time >= to) _time = from;

        Panels.InstrumentUi.LookHeader(ui, _shell, InstrumentKind.Guitar, _profileId, _asked);
        var content = ui.Page;
        var (side, preview) = ui.Split(0.36f, 340, 480);
        ui.BeginPanel(side);
        ui.BeginScroll("look", ui.Remaining);
        ui.FocusByDefault();
        if (ui.Choice(_shell.T("look.passage"), ref _passage, _passages)) _time = double.NaN;
        ui.Space(8);
        ui.Label(profile.Name, TextStyle.Heading);
        DrawView(ui, settings, profile);
        ui.Space(8);
        ui.BeginGroup(NeckHeading(gear));
        if (gear is null) ui.Note(_shell.T("look.neck.nogear"));
        else DrawNeck(ui, settings, gear);
        ui.EndGroup();
        ui.Space(8);
        ui.EndScroll();
        ui.EndPanel();

        if (double.IsNaN(_time)) _time = _passage > 0 ? DemoChart.Scenes[_passage - 1].Start - 1.5 : 0;
        _views.Draw(ui, ui.Px(preview), _chart, _time, profile.View.Guitar.Mode == ViewMode.Highway ? profile : Shown(profile), gear);

        ui.HintBar(NavHints.Form);
        if (active && ui.Back()) _shell.Screens.Pop();
    }

    // The neck's heading with the gear's name, written once per name (not a string per frame).
    private string? _headingOf, _heading;
    private string NeckHeading(Gear? gear)
    {
        if (gear is null) return _shell.T("look.neck");
        if (_headingOf != gear.Name) _heading = _shell.T("look.neck.of", ("gear", _headingOf = gear.Name));
        return _heading!;
    }

    // A preset's measures as settings, to read on the sliders: worked out once per neck.
    private NeckSettings? _measuredOf, _measured;
    private NeckSettings Measured(NeckSettings neck)
    {
        if (!ReferenceEquals(neck, _measuredOf)) _measured = Necks.Measures(_measuredOf = neck, Necks.Shape(neck));
        return _measured!;
    }

    // The preview is always the highway, whatever the profile's view mode: one stand-in profile, remade only when the
    // profile's view changes (the panel applies settings by reference).
    private Profile? _shownOf, _shown;
    private Profile Shown(Profile profile)
    {
        if (!ReferenceEquals(profile, _shownOf))
        {
            _shownOf = profile;
            _shown = profile with { View = profile.View.WithGuitar(g => g with { Mode = ViewMode.Highway }) };
        }
        return _shown!;
    }

    private void DrawView(Gui ui, SettingsStore settings, Profile p)
    {
        var view = p.View.Guitar;
        void Set(GuitarViewSettings next) => settings.Set(p with { View = p.View with { Guitar = next } });
        ui.BeginGroup(_shell.T("look.group.orientation"));
        var facing = (int)view.Facing;
        if (ui.Choice(_shell.T("look.facing"), ref facing, _facings)) Set(view with { Facing = (AppCore.NeckFacing)facing });
        var left = view.LeftHanded;
        if (ui.Toggle(_shell.T("settings.lefthanded"), ref left)) Set(view with { LeftHanded = left });
        var lowTop = view.LowStringOnTop;
        if (ui.Toggle(_shell.T("settings.lowtop"), ref lowTop)) Set(view with { LowStringOnTop = lowTop });
        ui.EndGroup();
        ui.BeginGroup(_shell.T("look.group.hands"));
        var hands = view.GhostHands;
        if (ui.Toggle(_shell.T("profiles.hands"), ref hands)) Set(view with { GhostHands = hands });
        // What the fingerings and the ghost hands are planned for: the hand's size, the school.
        var reach = (int)(p.Hand ?? Music.HandSize.Medium);
        if (ui.Dropdown(_shell.T("look.reach"), ref reach, _hands)) settings.Set(p with { Hand = (Music.HandSize)reach });
        var style = Math.Max(0, Music.Guitar.FingeringStyle.All.ToList().IndexOf(Music.Guitar.FingeringStyle.Find(p.Guitar.Style)));
        if (ui.Dropdown(_shell.T("look.style"), ref style, _styles)) settings.Set(p with { Guitar = p.Guitar with { Style = Music.Guitar.FingeringStyle.All[style].Id } });
        var fingers = view.FingerNumbers;
        if (ui.Toggle(_shell.T("look.fingernumbers"), ref fingers)) Set(view with { FingerNumbers = fingers });
        var plucks = view.PluckMarks;
        if (ui.Toggle(_shell.T("look.pluckmarks"), ref plucks)) Set(view with { PluckMarks = plucks });
        ui.EndGroup();
        ui.BeginGroup(_shell.T("look.group.strings"));
        var press = view.StringPress;
        if (ui.Toggle(_shell.T("look.press"), ref press)) Set(view with { StringPress = press });
        var bends = view.StringBends;
        if (ui.Toggle(_shell.T("look.bends"), ref bends)) Set(view with { StringBends = bends });
        var ringing = view.RingingStrings;
        if (ui.Toggle(_shell.T("look.ringing"), ref ringing)) Set(view with { RingingStrings = ringing });
        ui.EndGroup();
        ui.BeginGroup(_shell.T("look.group.theory"));
        ui.BeginDisabled(p.View.Theory == TheoryLabels.Off);
        var scales = view.ScalePositions;
        if (ui.Toggle(_shell.T("look.scales"), ref scales)) Set(view with { ScalePositions = scales });
        var degrees = view.ScaleDegrees;
        if (view.ScalePositions && ui.Toggle(_shell.T("look.degrees"), ref degrees)) Set(view with { ScaleDegrees = degrees });
        ui.EndDisabled();
        ui.EndGroup();
        ui.BeginGroup(_shell.T("look.group.notes"));
        var glow = p.View.Glow;
        if (ui.Toggle(_shell.T("look.glow"), ref glow)) settings.Set(p with { View = p.View with { Glow = glow } });
        var numbers = view.ShowFretNumbersOnNotes;
        if (ui.Toggle(_shell.T("settings.fretnumbers"), ref numbers)) Set(view with { ShowFretNumbersOnNotes = numbers });
        var speed = p.View.NoteSpeed;
        if (ui.Slider(_shell.T("settings.notespeed"), ref speed, 4, 20, 0.5f, "0.0")) settings.Set(p with { View = p.View with { NoteSpeed = speed } });
        ui.EndGroup();
    }

    // The string sets that fit the gear, and their names with each set's pull in its tuning on its neck.
    private StringSet[] _sets = [];
    private string[] _setNames = [];
    private (Tuning? Tuning, float Scale) _setsFor;

    private StringSet[] SetsFor(Instrument instrument, int strings)
    {
        if (_sets.Length == 0 || _sets[0].Instrument != instrument || _sets[0].Count != strings) _sets = [.. StringSet.For(instrument, strings)];
        return _sets;
    }

    private void DrawNeck(Gui ui, SettingsStore settings, Gear gear)
    {
        var neck = gear.Guitar.Neck;
        void Set(NeckSettings next) => settings.Set(gear.WithNeck(next));
        var presets = NeckShape.Presets;
        var preset = Necks.PresetIndex(neck); // past the presets: custom
        if (ui.Dropdown(_shell.T("look.neck.shape"), ref preset, _necks))
        {
            // A preset is used as it is, and the gear takes its scale length; "custom" starts from the neck that was showing.
            if (preset < presets.Count) settings.Set(gear.WithNeckPreset(presets[preset].Id, presets[preset].ScaleLengthMm));
            else Set(Measured(neck) with { Preset = NeckSettings.Custom });
        }
        float frets = neck.Frets;
        if (ui.Slider(_shell.T("profiles.frets"), ref frets, NeckSettings.MinFrets, NeckSettings.MaxFrets, 1, "0")) Set(neck with { Frets = (int)MathF.Round(frets) });
        // The neck from nut to bridge (the fingering is planned for it), and how far apart its frets are drawn: as
        // far as they are, or toward the classic highway's wider ones.
        var scaleLength = neck.ScaleLengthMm;
        if (ui.Slider(_shell.T("look.neck.scale"), ref scaleLength, NeckSettings.MinScaleMm, NeckSettings.MaxScaleMm, 1f, "0", " mm")) Set(neck with { ScaleLengthMm = scaleLength });
        // The string set: with the tuning and the scale length it says how hard the strings are to bend and press
        // (the hands are planned and drawn for it). Each with the whole set's pull on this neck.
        var tuning = settings.Machine.TuningOf(gear);
        var sets = SetsFor(gear.Instrument, tuning.StringCount);
        if (sets.Length > 1)
        {
            var set = Math.Max(0, Array.FindIndex(sets, s => s.Id == gear.Guitar.Strings));
            if (_setNames.Length != sets.Length || _setsFor != (tuning, neck.ScaleLengthMm))
            {
                _setsFor = (tuning, neck.ScaleLengthMm);
                _setNames = [.. sets.Select(s => _shell.T("look.neck.strings.set", ("set", s.Id),
                    ("newtons", Math.Round(new StringForces(s, tuning.Strings, neck.ScaleLengthMm).TotalTension))))];
            }
            if (ui.Dropdown(_shell.T("look.neck.strings"), ref set, _setNames)) settings.Set(gear.WithStrings(sets[set].Id));
        }
        var widening = neck.FretWidening * 100;
        if (ui.Slider(_shell.T("look.neck.frets.wide"), ref widening, 0, 100, 25, "0", "%")) Set(neck with { FretWidening = widening / 100 });

        var arm = Necks.ArmIndex(neck);
        if (ui.Dropdown(_shell.T("look.neck.arm"), ref arm, _arms)) Set(neck with { TremoloArm = TremoloArmShape.All[arm].Id });

        // The measures: a preset's own (to read), or the custom neck's (to change).
        ui.EndGroup();
        ui.BeginGroup(_shell.T("look.group.measures"));
        var shown = neck.IsCustom ? neck : Measured(neck);
        ui.BeginDisabled(!neck.IsCustom);
        var flat = shown.NutRadiusMm <= 0 && shown.BridgeRadiusMm <= 0;
        if (ui.Toggle(_shell.T("look.neck.flat"), ref flat)) Set(neck with { NutRadiusMm = flat ? 0 : 12 * Inch, BridgeRadiusMm = flat ? 0 : 12 * Inch });
        ui.BeginDisabled(flat);
        float nut = Inches(shown.NutRadiusMm), bridge = Inches(shown.BridgeRadiusMm);
        if (ui.Slider(_shell.T("look.neck.radius.nut"), ref nut, MinRadius, MaxRadius, 0.5f, "0.0", "\"")) Set(neck with { NutRadiusMm = nut * Inch });
        if (ui.Slider(_shell.T("look.neck.radius.bridge"), ref bridge, MinRadius, MaxRadius, 0.5f, "0.0", "\"")) Set(neck with { BridgeRadiusMm = bridge * Inch });
        var curve = shown.CurveScale;
        if (ui.Slider(_shell.T("look.neck.curve"), ref curve, NeckSettings.MinCurveScale, NeckSettings.MaxCurveScale, 0.5f, "0.0", "x")) Set(neck with { CurveScale = curve });
        ui.EndDisabled();
        float nutGap = shown.NutGapMm, bridgeGap = shown.BridgeGapMm, thick = shown.ThicknessMm;
        if (ui.Slider(_shell.T("look.neck.gap.nut"), ref nutGap, NeckSettings.MinGapMm, NeckSettings.MaxNutGapMm, 0.1f, "0.0", " mm")) Set(neck with { NutGapMm = nutGap });
        if (ui.Slider(_shell.T("look.neck.gap.bridge"), ref bridgeGap, NeckSettings.MinGapMm, NeckSettings.MaxBridgeGapMm, 0.1f, "0.0", " mm")) Set(neck with { BridgeGapMm = bridgeGap });
        if (ui.Slider(_shell.T("look.neck.thickness"), ref thick, NeckSettings.MinThicknessMm, NeckSettings.MaxThicknessMm, 0.5f, "0.0", " mm")) Set(neck with { ThicknessMm = thick });
        ui.EndDisabled();
    }

    /// <summary>A radius for the slider: a flat board's shows as the flattest.</summary>
    private static float Inches(float mm) => mm <= 0 ? MaxRadius : mm / Inch;
}
