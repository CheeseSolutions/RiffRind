using RiffRind.Music.Guitar;
using RiffRind.Views.Guitar;

namespace RiffRind.Views.Tests;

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
        var outer = neck.ArchZ(neck.RowY(0, along), along);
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

    [Fact]
    public void The_necks_back_is_a_surface_behind_the_board_that_grows_thicker_up_the_neck()
    {
        foreach (var facing in new[] { NeckFacing.Away, NeckFacing.Toward })
        {
            foreach (var shape in NeckShape.Presets)
            {
                var neck = new NeckGeometry(shape, 0.2f, 0.14f, 6, facing);
                float first = neck.Frets.Wire(1), twelfth = neck.Frets.Wire(12);
                Assert.Equal(shape.ThicknessMm * neck.UnitsPerMm, neck.Thickness(first), 4);
                Assert.Equal((shape.ThicknessMm + shape.ThickerAtTwelfthMm) * neck.UnitsPerMm, neck.Thickness(twelfth), 4);
                // The middle of the back is the neck's thickness behind the board, facing straight away from it.
                var (y, z, away) = neck.Back(first, 0);
                Assert.Equal(neck.MiddleY(first), y, 4);
                Assert.Equal(neck.Thickness(first), (z - neck.BoardZ(y, first)) * neck.Face, 4);
                Assert.Equal(neck.Face, away.Y, 3);
                // Every point on it is on the wood's surface; a step out of it is outside, a step in is inside.
                for (var side = -0.95f; side <= 0.95f; side += 0.1f)
                {
                    (y, z, away) = neck.Back(first, side);
                    Assert.Equal(0, neck.Within(y, z, first), 3);
                    var step = 2 * neck.UnitsPerMm;
                    Assert.True(neck.Within(y + away.X * step, z + away.Y * step, first) < 0);
                    Assert.True(neck.Within(y - away.X * step, z - away.Y * step, first) > 0);
                }
                // The strings' side of the board is never inside the neck.
                Assert.True(neck.Within(neck.MiddleY(first), neck.BoardZ(neck.MiddleY(first), first) - neck.Face * 0.01f, first) < 0);
            }
        }
    }

    [Fact]
    public void Beside_the_neck_a_point_is_as_far_from_the_wood_as_from_its_edge()
    {
        var neck = LesPaul;
        var along = Frets.Wire(5);
        float middle = neck.MiddleY(along), half = neck.HalfWidth(along), face = neck.BoardZ(middle, along);
        // Level with the board's face, a hand's breadth past the edge: that far, not "on the face".
        Assert.Equal(-0.3f, neck.Within(middle + half + 0.3f, face, along), 2);
        Assert.Equal(-0.3f, neck.Within(middle - half - 0.3f, face, along), 2);
        // In front of the face and past the edge: the corner's distance.
        Assert.Equal(-0.5f, neck.Within(middle + half + 0.3f, face - neck.Face * 0.4f, along), 2);
        // In front of the face over the board: the face's.
        Assert.Equal(-0.4f, neck.Within(middle, face - neck.Face * 0.4f, along), 2);
    }

    [Fact]
    public void A_fuller_profile_has_more_wood_at_its_shoulders()
    {
        static float Shoulder(NeckProfile profile)
        {
            var neck = new NeckGeometry(NeckShape.LesPaul with { Profile = profile }, 0.2f, 0.14f, 6);
            var along = FretScale.Classic.Middle(5);
            var (y, z, _) = neck.Back(along, 0.7f);
            return (z - neck.BoardZ(neck.MiddleY(along), along)) * neck.Face;
        }
        Assert.True(Shoulder(NeckProfile.V) < Shoulder(NeckProfile.C));
        Assert.True(Shoulder(NeckProfile.C) < Shoulder(NeckProfile.D));
        Assert.True(Shoulder(NeckProfile.D) < Shoulder(NeckProfile.U));
    }

    [Fact]
    public void A_real_necks_frets_are_where_the_fingering_is_planned_for()
    {
        // The view's frets (floats, with the classic highway's widening as an option) and the plan's
        // (HandReach.Wire, millimetres) are one rule: without widening they agree to a hundredth of a millimetre.
        const float scale = 648, unitsPerMm = 0.2f / 7f;
        var frets = FretScale.Of(scale, unitsPerMm, widening: 0);
        for (var fret = 0f; fret <= 24; fret += 0.5f)
            Assert.Equal(RiffRind.Music.Guitar.HandReach.Wire(scale, fret), frets.Wire(fret) / unitsPerMm, 2);
        Assert.Equal(scale, frets.Bridge / unitsPerMm, 1);
    }
}
