using Fretbuzz.Views.Guitar;

namespace Fretbuzz.Views.Tests;

public sealed class NeckShapeTests
{
    private static readonly FretScale Frets = FretScale.Classic;
    private static NeckGeometry LesPaul => new(NeckShape.LesPaul, 0.2f, 0.14f, 6);

    [Fact]
    public void Strings_fan_out_toward_the_bridge_from_the_bottom_row()
    {
        var neck = LesPaul;
        Assert.Equal(0.2f, neck.Gap(0), 4);
        Assert.Equal(0.2f * 10.4f / 7f, neck.Gap(Frets.Bridge), 4);
        Assert.True(neck.Gap(Frets.Wire(12)) > neck.Gap(Frets.Wire(5)));
        Assert.Equal(0.14f, neck.RowY(0, Frets.Wire(20)), 4); // the bottom row stays put
    }

    [Fact]
    public void The_radius_puts_the_middle_strings_behind_the_outer_ones()
    {
        var neck = LesPaul;
        var along = Frets.Wire(7);
        float middle = neck.ArchZ(neck.RowY(2.5f, along), along), inner = neck.ArchZ(neck.RowY(2, along), along);
        float outer = neck.ArchZ(neck.RowY(0, along), along);
        Assert.Equal(0, outer, 5);
        Assert.True(middle < inner && inner < outer);
        Assert.Equal(outer, neck.ArchZ(neck.RowY(5, along), along), 5); // symmetric
    }

    [Fact]
    public void A_neck_facing_the_player_is_the_mirror_image_in_depth()
    {
        var away = LesPaul;
        var toward = new NeckGeometry(NeckShape.LesPaul, 0.2f, 0.14f, 6, NeckFacing.Toward);
        var along = Frets.Wire(7);
        Assert.Equal(1, away.Face);
        Assert.Equal(-1, toward.Face);
        for (var row = 0f; row <= 5; row += 0.5f)
            Assert.Equal(-away.ArchZ(away.RowY(row, along), along), toward.ArchZ(toward.RowY(row, along), along), 6);
        Assert.True(toward.ArchZ(toward.RowY(2.5f, along), along) > 0);
    }

    [Fact]
    public void A_rounder_board_and_a_stronger_exaggeration_curve_more()
    {
        var along = Frets.Wire(7);
        float Depth(NeckShape shape)
        {
            var neck = new NeckGeometry(shape, 0.2f, 0.14f, 6);
            return -neck.ArchZ(neck.RowY(2.5f, along), along);
        }
        Assert.True(Depth(NeckShape.Strat) > Depth(NeckShape.LesPaul));
        Assert.True(Depth(NeckShape.LesPaul) > Depth(NeckShape.Modern));
        Assert.Equal(0, Depth(NeckShape.Classical));
        Assert.Equal(Depth(NeckShape.LesPaul) / 4, Depth(NeckShape.LesPaul with { ArchScale = 1 }), 5);
        Assert.All(NeckShape.Presets, p => Assert.NotEqual("", p.Id));
        Assert.Equal(NeckShape.Presets.Count, NeckShape.Presets.Select(p => p.Id).Distinct().Count());
    }

    [Fact]
    public void A_flat_neck_is_the_old_highway()
    {
        var neck = new NeckGeometry(NeckShape.Flat, 0.2f, 0.14f, 6);
        Assert.Equal(0.2f, neck.Gap(Frets.Wire(20)), 4);
        Assert.Equal(0, neck.ArchZ(0.14f, Frets.Wire(20)));
    }
}
