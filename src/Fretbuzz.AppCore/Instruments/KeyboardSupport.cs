using Fretbuzz.Charts;
using Fretbuzz.Learn.Keyboard;
using Fretbuzz.Music;
using Fretbuzz.Play;
using Fretbuzz.Play.Keyboard;
using Fretbuzz.Songs;
using Fretbuzz.Songs.Library;

namespace Fretbuzz.AppCore;

/// <summary>Keyboards: keys that report themselves through a note device, compared with the chart as they come.</summary>
public sealed class KeyboardSupport : InstrumentSupport
{
    public override Fretbuzz.Learn.LessonContext LessonContext(SettingsStore settings, int player) => KeyboardContext.Standard;

    public override bool ListenedTo => false;
    public override void AddSongs(Songs.Library.SongLibrary library) => library.AddBuiltIn("keyboard-demo", Charts.Keyboard.KeyboardDemo.Build);
    public override InstrumentKind Kind => InstrumentKind.Keyboard;

    /// <summary>Played on the computer's keys until another device is chosen.</summary>
    public override Gear NewGear(Instrument instrument) =>
        new() { Instrument = instrument, Keys = new KeysInput { Device = NoteDevices.PcKeyboard } };

    /// <summary>A keyboard's part needs nothing set up on a keyboard.</summary>
    public override bool PlaysAsSetUp(MachineSettings machine, Gear gear, PartSummary part) => part.Instrument.Kind == InstrumentKind.Keyboard;

    /// <summary>The first keyboard part; a song without one has nothing for a keyboard to start on.</summary>
    public override int DefaultPart(Gear gear, IReadOnlyList<PartRole> roles)
    {
        for (var i = 0; i < roles.Count; i++) if (roles[i] == PartRole.Keys) return i;
        return roles.Count > 0 ? 0 : -1;
    }

    /// <summary>The hands on the keys are planned for the player's hand size (<see cref="Charts.Keyboard.KeyHands"/>).</summary>
    public override PlayedBy PlayedBy(Profile profile, MachineSettings machine, Gear? gear, string? partKey = null) => new(profile.Hand, On: InstrumentKind.Keyboard);
    public override bool PickOrFingers => false;
    public override TuneUp? TuneUp(Seat seat, Part part) => null;
    public override INoteJudge Judge(AppHost app, int seat) => new KeyEventJudge(app.Notes.Of(seat));
}
