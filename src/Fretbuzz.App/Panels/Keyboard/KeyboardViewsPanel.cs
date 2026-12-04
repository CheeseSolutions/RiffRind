using System.Numerics;
using Fretbuzz.App.Keyboard;
using Fretbuzz.App.Screens;
using Fretbuzz.AppCore;
using Fretbuzz.Charts;
using Fretbuzz.Play;
using Fretbuzz.Render;
using Fretbuzz.Ui;
using Fretbuzz.Ui.Keyboard;
using Fretbuzz.Views;
using Fretbuzz.Views.Keyboard;

namespace Fretbuzz.App.Panels.Keyboard;

/// <summary>
/// A part as a keyboard player sees it: the keyboard's lanes (<see cref="KeyboardView"/>) with the keys they hold
/// down and, played on the computer's keys, each key's letter on the key it plays. Nothing allocates per frame; the
/// view's options change only when the profile's or the gear's do.
/// </summary>
internal sealed class KeyboardViewsPanel : IPartViews
{
    private readonly ShellContext _shell;
    private readonly RenderTarget _target;
    private readonly KeyboardView _view;
    private readonly KeyboardViewOptions _options = new();
    private readonly string?[] _letters = new string?[128];
    private readonly Func<int, string?> _letterOf;
    private ViewSettings? _settingsOf;
    private Gear? _gearOf;
    private int _baseOf = -1;
    private Music.HandSize? _handOf;

    public KeyboardViewsPanel(ShellContext shell)
    {
        _shell = shell;
        var renderer = shell.Window.Renderer;
        _target = new RenderTarget(renderer, samples: 4);
        _view = new KeyboardView(renderer, shell.Font) { Options = _options };
        _letterOf = pitch => (uint)pitch < (uint)_letters.Length ? _letters[pitch] : null;
        var palette = KeyboardPalette.Standard;
        (_options.White, _options.Black, _options.Held, _options.NoteColor) = (palette.White, palette.Black, palette.Pressed, palette.Note);
        _options.Texts = new ViewTexts(shell.T("view.next"), shell.T("view.in"), shell.T("view.seconds"), shell.T("view.firstnote"),
            shell.T("view.streak"), shell.T("view.of"), shell.T("view.miss"), shell.T("view.early"), shell.T("view.late"),
            shell.T("view.downto"), shell.T("view.upto"), shell.T("view.to"), shell.T("view.fret"), shell.T("view.frets"), shell.T("view.arpeggio"));
    }

    public NoteResults? Results
    {
        set => _view.Results = value;
    }

    public void Draw(Gui ui, RectF pixels, Chart chart, double time, Profile profile, Gear? gear)
    {
        Apply(profile.View, profile.Hand, gear);
        if (pixels.H < 16) return;
        _view.Draw(_target, (int)pixels.W, (int)pixels.H, chart, time);
        ui.Draw.Image(_target.Texture, pixels, Vector4.One);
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
        _options.Theory = view.Theory != TheoryLabels.Off;
        _options.HideNotes = view.HideNotes;
        _options.OctaveNames = view.Keyboard.OctaveNames;
        // On the computer's keys: the stretch the rows reach is always in the picture, each key with its letter.
        if (onPc) pc.Letters(_letters);
        _options.Include = onPc ? (rows, rows + PcKeyboard.Reach) : null;
        _options.KeyLabel = onPc && view.Keyboard.KeyLetters ? _letterOf : null;
    }

    public void Dispose()
    {
        _view.Dispose();
        _target.Dispose();
    }
}
