using RiffRind.Music;
using RiffRind.Music.Guitar;

namespace RiffRind.AppCore;

/// <summary>What a seat has to tune to before a song: its part's tuning, how far off pitch the recording is, a capo.</summary>
public sealed record TuneUp(int Seat, string Gear, Instrument Instrument, int[] Strings, double Cents, int Capo)
{
    /// <summary>A gear last tuned this close to the part's cent offset needs no tuning again.</summary>
    public const double ToleranceCents = 3;

    /// <summary>The same tuning of the same gear: skipping it once keeps it quiet until the app restarts.</summary>
    public string Key => $"{Gear}|{string.Join(',', Strings)}|{Cents:0}";

    public string TuningName => TuningPresets.NameOf(Instrument, Strings);
}
