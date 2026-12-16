using RiffRind.Charts;
using RiffRind.Music;
using RiffRind.Play;
using RiffRind.Songs;
using RiffRind.Songs.Guitar;
using RiffRind.Songs.Library;

namespace RiffRind.AppCore;

/// <summary>Guitars and basses: tuned strings on an audio input, listened to.</summary>
public sealed class GuitarSupport : InstrumentSupport
{
    public override RiffRind.Learn.LessonContext LessonContext(SettingsStore settings, int player) => Lessons.GuitarContextOf(settings, player);

    public override bool ListenedTo => true;
    /// <summary>The demo of every technique, so the first look at the songs has one to play.</summary>
    public override void AddSongs(SongLibrary library) => library.AddBuiltIn("guitar-demo", () => Charts.Guitar.DemoChart.Build());
    public override InstrumentKind Kind => InstrumentKind.Guitar;

    public override Gear NewGear(Instrument instrument) =>
        new Gear { Instrument = instrument, Guitar = new GuitarSetup { TuningId = Gear.StandardTuning(instrument).Id } }
            .WithNeckPreset(NeckSettings.DefaultPreset, NeckSettings.DefaultScaleMm); // (as long as that neck is on the instrument)

    public override bool PlaysAsSetUp(MachineSettings machine, Gear gear, PartSummary part) =>
        machine.PlaysAsTuned(gear, part.Instrument, part.Tuning);

    /// <summary>The first bass part for a bass, else the first lead part, else the first part that isn't the bass's.</summary>
    public override int DefaultPart(Gear gear, IReadOnlyList<PartSummary> parts)
    {
        var bass = gear.Instrument == Instrument.Bass;
        var wanted = PartSummary.First(parts, p => bass ? p.Role == PartRole.Bass : p.Role == PartRole.Lead);
        if (wanted < 0 && !bass) wanted = PartSummary.First(parts, p => p.Role != PartRole.Bass);
        return wanted >= 0 ? wanted : parts.Count > 0 ? 0 : -1;
    }

    // (The fingering is planned for the neck the player holds, whichever instrument the part was written for.)
    public override PlayedBy PlayedBy(Profile profile, MachineSettings machine, Gear? gear, string? partKey = null) =>
        new(profile.Hand, new GuitarPlayedBy(Music.Guitar.FingeringStyle.Find(profile.Guitar.Style),
            partKey is not null && machine.PlaysFingerstyle(partKey) ? Charts.Guitar.Hands.PluckChoice.Fingers : Charts.Guitar.Hands.PluckChoice.Pick,
            gear?.Guitar.Neck.ScaleLengthMm, gear is { Guitar.Strings.Length: > 0 } ? gear.Guitar.Strings : null), InstrumentKind.Guitar);

    public override bool PickOrFingers => true;

    /// <summary>The part's tuning, when the gear last passed the tuner in another one (or further off pitch than <see cref="AppCore.TuneUp.ToleranceCents"/>).</summary>
    public override TuneUp? TuneUp(Seat seat, Part part)
    {
        if (part is not GuitarPart { Tuning.Length: > 0 } track) return null;
        var setup = seat.Gear.Guitar;
        var tuned = setup.Tuned is { } t && t.AsSpan().SequenceEqual(track.Tuning) && Math.Abs(setup.TunedCents - track.CentOffset) <= AppCore.TuneUp.ToleranceCents;
        return tuned ? null : new TuneUp(seat.Index, seat.Gear.Id, track.Instrument, track.Tuning, track.CentOffset, track.Capo);
    }

    public override INoteJudge Judge(AppHost app, int seat) =>
        new AudioNoteJudge(app.Engine.Engine, () => app.Engine.Status, app.Settings.AudioJudge(seat));
}
