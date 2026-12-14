using System.Numerics;
using RiffRind.App.Keyboard;
using RiffRind.App.Screens;
using RiffRind.AppCore;
using RiffRind.Charts;
using RiffRind.Play;
using RiffRind.Render;
using RiffRind.Ui;
using RiffRind.Ui.Keyboard;
using RiffRind.Views;
using RiffRind.Views.Keyboard;

namespace RiffRind.App.Panels.Keyboard;

/// <summary>
/// A part as a keyboard player sees it: the keyboard's lanes (<see cref="KeyboardView"/>) with the keys they hold
/// down and, played on the computer's keys, each key's letter on the key it plays; or the staff (<see cref="StaffView"/>,
/// sheet music); or the staff as a strip over the lanes (<see cref="KeyboardViewSettings.Mode"/>). Nothing allocates
/// per frame; the views' options change only when the profile's or the gear's do.
/// </summary>
internal sealed class KeyboardViewsPanel : IPartViews
{
    private readonly ShellContext _shell;
    private readonly RenderTarget _target, _staffTarget;
    private readonly KeyboardView _view;
    private readonly StaffView _staff;
    private readonly float _minStaff;
    private readonly KeyboardViewOptions _options = new();
    private readonly string?[] _letters = new string?[128];
    private readonly Func<int, string?> _letterOf;
    private ViewSettings? _settingsOf;
    private Gear? _gearOf;
    private int _baseOf = -1;
    private Music.HandSize? _handOf;

    /// <param name="minStaff">The staff's least height (pixels) when it shares the view with the lanes.</param>
    public KeyboardViewsPanel(ShellContext shell, float minStaff = 120)
    {
        _shell = shell;
        var renderer = shell.Window.Renderer;
        _target = new RenderTarget(renderer, samples: 4);
        _staffTarget = new RenderTarget(renderer, samples: 4);
        _view = new KeyboardView(renderer, shell.Font) { Options = _options, HandsOverFrames = shell.Ui.Animate };
        _staff = new StaffView(renderer, shell.Font) { Options = _options };
        _minStaff = minStaff;
        _letterOf = pitch => (uint)pitch < (uint)_letters.Length ? _letters[pitch] : null;
        var palette = KeyboardPalette.Standard;
        (_options.White, _options.Black, _options.Held, _options.NoteColor) = (palette.White, palette.Black, palette.Pressed, palette.Note);
        _options.Texts = shell.ViewTexts;
    }

    public NoteResults? Results
    {
        set => _view.Results = _staff.Results = value;
    }

    public bool Draw(Gui ui, RectF pixels, Chart chart, double time, Profile profile, Gear? gear)
    {
        _view.Colors = ViewPalettes.Stage(ui.Theme.Variant);
        _staff.Colors = ViewPalettes.Paper(ui.Theme.Variant);
        Apply(profile.View, profile.Hand, gear);
        var staffHeight = profile.View.Keyboard.Mode switch
        {
            KeyboardViewMode.Lane => 0,
            KeyboardViewMode.LaneAndStaff => InstrumentUi.StripHeight(pixels.H, _minStaff),
            _ => pixels.H,
        };
        var staff = new RectF(pixels.X, pixels.Y, pixels.W, staffHeight);
        var lane = new RectF(pixels.X, pixels.Y + staffHeight, pixels.W, pixels.H - staffHeight);
        if (staff.H >= 16)
        {
            _staff.Draw(_staffTarget, (int)staff.W, (int)staff.H, chart, time);
            ui.Draw.Image(_staffTarget.Texture, staff, DrawList.NoTint);
        }
        if (lane.H >= 16)
        {
            _view.Draw(_target, (int)lane.W, (int)lane.H, chart, time);
            ui.Draw.Image(_target.Texture, lane, DrawList.NoTint);
        }
        return lane.H >= 16;
    }

    /// <summary>The player's settings and their gear in the view's terms, when they changed (records are replaced on a change).</summary>
    private void Apply(ViewSettings view, Music.HandSize? hand, Gear? gear)
    {
        var pc = _shell.PcKeys;
        // Whose keys are shown held: the seat's that plays this gear.
        var seat = -1;
        var seats = _shell.App.Settings.Roster.Seats;
        for (var k = 0; gear is not null && k < seats.Count; k++)
            if (seats[k].Gear.Id == gear.Id) seat = seats[k].Index;
        _options.Pressed = seat >= 0 ? _shell.App.Notes.Of(seat).Keys : null;
        var onPc = gear is { Keys.Device: NoteDevices.PcKeyboard };
        var rows = onPc ? pc.Base : -1;
        if (ReferenceEquals(view, _settingsOf) && ReferenceEquals(gear, _gearOf) && rows == _baseOf && hand == _handOf) return;
        (_settingsOf, _gearOf, _baseOf, _handOf) = (view, gear, rows, hand);
        _options.Hands = view.Keyboard.GhostHands;
        _options.FingerNumbers = view.Keyboard.FingerNumbers;
        _options.HandSize = (float)Music.HandSizes.Scale(hand ?? Music.HandSize.Medium);
        _options.NoteSpeed = view.NoteSpeed;
        _options.StaffSpeed = view.Keyboard.StaffSpeed;
        _options.Theory = view.Theory != TheoryLabels.Off;
        _options.HideNotes = view.HideNotes;
        _options.OctaveNames = view.Keyboard.OctaveNames;
        _options.Glow = view.Glow;
        // On the computer's keys: the stretch the rows reach is always in the picture, each key with its letter.
        if (onPc) pc.Letters(_letters);
        _options.Include = onPc ? (rows, rows + PcKeyboard.Reach) : null;
        _options.KeyLabel = onPc && view.Keyboard.KeyLetters ? _letterOf : null;
    }

    public void Dispose()
    {
        _view.Dispose();
        _staff.Dispose();
        _target.Dispose();
        _staffTarget.Dispose();
    }
}
