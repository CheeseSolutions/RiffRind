using RiffRind.Music;
using RiffRind.Music.Guitar;

namespace RiffRind.Music.Tests;

public class StringForcesTests
{
    private const double Newtons = 4.45, Inch = 25.4;
    private static readonly int[] Standard = TuningPresets.StandardPitches(Instrument.Guitar, 6);

    private static StringForces Guitar(string set = "10-46", int[]? pitches = null, double scale = 25.5 * Inch) =>
        new(StringSet.Find(set, Instrument.Guitar, 6), pitches ?? Standard, scale);

    // D'Addario's chart, pounds at 25.5 inches: PL010 e' 16.2, PL013 b 15.4, PL017 g 16.6, NW026 d 18.4, NW036 A 19.5, NW046 E 17.5.
    [Theory]
    [InlineData(5, 16.2)]
    [InlineData(4, 15.4)]
    [InlineData(3, 16.6)]
    [InlineData(2, 18.4)]
    [InlineData(1, 19.5)]
    [InlineData(0, 17.5)]
    public void Tensions_are_the_published_chart_s(int @string, double pounds) =>
        Assert.Equal(pounds, Guitar().Tension(@string) / (0.45359237 * 9.80665), 1);

    [Fact]
    public void A_bass_string_s_tension_is_the_chart_s()
    {
        // XLB105 at E' on 34 inches: 40.3 pounds in the chart's long-scale table; here from its unit weight.
        var bass = new StringForces(StringSet.Usual(Instrument.Bass, 4), TuningPresets.StandardPitches(Instrument.Bass, 4), 34 * Inch);
        var pounds = 0.00198395 * Math.Pow(2 * 34 * Notes.Frequency(28), 2) / 386.4;
        Assert.Equal(pounds * Newtons, bass.Tension(0), 0);
    }

    [Fact]
    public void A_bend_takes_more_on_heavier_strings_and_less_on_a_slack_or_shorter_one()
    {
        var tens = Guitar().BendForce(5, 12, 2);
        Assert.InRange(tens, 8, 16);
        Assert.True(Guitar("11-49").BendForce(5, 12, 2) > tens);
        Assert.True(Guitar("9-42").BendForce(5, 12, 2) < tens);
        Assert.True(Guitar(pitches: [.. Standard.Select(p => p - 2)]).BendForce(5, 12, 2) < tens);
        Assert.True(Guitar(scale: 24.75 * Inch).BendForce(5, 12, 2) < tens);
    }

    [Fact]
    public void A_bend_is_harder_toward_the_nut_and_wider_bends_take_more()
    {
        var forces = Guitar();
        Assert.True(forces.BendForce(3, 3, 2) > forces.BendForce(3, 12, 2));
        Assert.True(forces.BendForce(3, 12, 2) > forces.BendForce(3, 12, 1));
        Assert.True(forces.BendForce(3, 12, 1) > forces.BendForce(3, 12, 0.5));
        Assert.Equal(0, forces.BendForce(3, 12, 0));
    }

    [Fact]
    public void A_stiff_plain_g_travels_less_than_the_thin_top_string()
    {
        var forces = Guitar();
        Assert.True(forces.BendTravel(3, 12, 2) < forces.BendTravel(5, 12, 2));
        Assert.InRange(forces.BendTravel(5, 12, 1), 8, 18);     // docs/fingering.md's "about 10 mm a half step" was a first guess
    }

    [Fact]
    public void Pressing_is_a_matter_of_a_newton_or_two_and_grows_up_the_neck()
    {
        var forces = Guitar();
        Assert.InRange(forces.PressForce(5, 1), 0.2, 6);
        Assert.True(forces.PressForce(5, 17) > forces.PressForce(5, 5));
        Assert.Equal(0, forces.PressForce(5, 0));
    }

    [Fact]
    public void A_pluck_is_within_what_was_measured()
    {
        var forces = Guitar();
        for (var s = 0; s < 6; s++) Assert.InRange(forces.PluckForce(s), 0.5, 3);
        Assert.True(forces.PluckForce(5, 12, 2) > forces.PluckForce(5, 0, 2));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    public void Every_string_count_has_a_set_with_playable_tensions(int strings)
    {
        foreach (var instrument in Instrument.Of(InstrumentKind.Guitar))
        {
            var pitches = TuningPresets.StandardPitches(instrument, strings);
            var forces = StringForces.Usual(instrument, pitches);
            Assert.Equal(pitches.Length, forces.Set.Count);
            for (var s = 0; s < pitches.Length; s++) Assert.InRange(forces.Tension(s), 20, 320);
        }
    }

    [Fact]
    public void Helpers_and_the_hooked_thumb_come_with_the_force()
    {
        var hand = HandStrength.Medium;
        var forces = Guitar();
        double quarter = forces.BendForce(3, 12, 0.5), whole = forces.BendForce(5, 12, 2);
        Assert.Equal(0, hand.HelpersFor(quarter, 3, 2));
        Assert.Equal(0, hand.Hook(quarter));
        Assert.True(hand.HelpersFor(whole, 3, 2) >= 1);
        Assert.InRange(hand.Hook(forces.BendForce(3, 12, 2)), 0.3, 0.9);
        Assert.Equal(1, hand.Hook(2 * whole));                              // two strings bent together
        Assert.True(hand.BendEffort(whole, 4, 0) > hand.BendEffort(whole, 3, 0));
        Assert.True(hand.BendEffort(whole, 3, 2, hooked: 1) < hand.BendEffort(whole, 3, 2));
        Assert.True(HandStrength.Of(HandSize.Small).BendEffort(whole, 3, 2) > hand.BendEffort(whole, 3, 2));
    }
}
