using Fretbuzz.Views.Guitar;

namespace Fretbuzz.Views.Tests;

public sealed class StringPressTests
{
    [Fact]
    public void Fret_positions_can_be_read_back_from_the_neck()
    {
        for (var fret = 0f; fret <= 24; fret += 0.5f)
            Assert.Equal(fret, FretScale.FretAt(FretScale.Wire(fret)), 3);
    }

    [Fact]
    public void Every_string_clears_the_fret_wires_on_every_neck_in_both_facings()
    {
        foreach (var shape in NeckShape.Presets)
            foreach (var facing in new[] { NeckFacing.Away, NeckFacing.Toward })
                foreach (var strings in new[] { 4, 6, 8 })
                {
                    var neck = new NeckGeometry(shape, 0.2f, 0.14f, strings, facing);
                    for (var fret = 1; fret <= 24; fret++)
                        for (var s = 0; s < strings; s++)
                        {
                            float along = FretScale.Wire(fret), y = neck.RowY(s, along);
                            // Toward the board from the string's middle: its own surface, then air, then the wire's crown.
                            var gap = (neck.CrownZ(y, along) - neck.ArchZ(y, along)) * neck.Face - NeckGeometry.StringHalf(s, strings);
                            Assert.True(gap > 0.03f, $"{shape.Name} {facing} string {s} fret {fret}: {gap}");
                            // The wire stands on the board, its crown toward the strings.
                            Assert.True((neck.BoardZ(y, along) - neck.CrownZ(y, along)) * neck.Face > 0);
                        }
                }
    }

    [Fact]
    public void A_pressed_string_lies_on_the_board_at_the_finger_and_on_the_crown_of_the_wire_it_sounds_from()
    {
        // The middle of the seventh fret, on the lowest of six strings.
        var press = new StringPress(FretScale.Middle(7), 1);
        Assert.Equal(FretScale.Wire(6), press.Behind, 4);
        Assert.Equal(FretScale.Wire(7), press.Ahead, 4);
        Assert.Equal(0, press.Depth(0, 0, 6));
        Assert.Equal(NeckGeometry.BoardDepth(0, 6, press.Along), press.Depth(press.Along, 0, 6), 5);
        Assert.Equal(NeckGeometry.CrownDepth(0, 6, press.Ahead), press.Depth(press.Ahead, 0, 6), 5);
        Assert.Equal(NeckGeometry.CrownDepth(0, 6, press.Behind), press.Depth(press.Behind, 0, 6), 5);
        Assert.Equal(0, press.Depth(FretScale.Bridge, 0, 6));
        // Between the nut and the finger it never dips below a wire's crown; past the wire it rises steadily to the bridge.
        for (var fret = 1; fret <= 6; fret++)
            Assert.True(press.Depth(FretScale.Wire(fret), 0, 6) <= NeckGeometry.CrownDepth(0, 6, FretScale.Wire(fret)) + 1e-5f);
        Assert.True(press.Depth(FretScale.Wire(12), 0, 6) < press.Depth(FretScale.Wire(8), 0, 6));
    }

    [Fact]
    public void A_light_press_goes_part_of_the_way_and_the_first_fret_starts_at_the_nut()
    {
        var full = new StringPress(FretScale.Middle(1), 1);
        var half = full with { Amount = 0.5f };
        Assert.Equal(0, full.Behind);
        Assert.Equal(full.Depth(full.Along, 3, 6) / 2, half.Depth(half.Along, 3, 6), 5);
        Assert.Equal(0, new StringPress(FretScale.Middle(3), 0).Depth(FretScale.Middle(3), 3, 6));
        // A thinner string has further to go to the board.
        Assert.True(full.Depth(full.Along, 5, 6) > full.Depth(full.Along, 0, 6));
    }
}
