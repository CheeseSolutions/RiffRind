namespace Fretbuzz.Views.Tests;

public sealed class NeckShapeTests
{
    private static NeckGeometry LesPaul => new(NeckShape.LesPaul, 0.2f, 0.14f, 6);

    [Fact]
    public void Strings_fan_out_toward_the_bridge_from_the_bottom_row()
    {
        var neck = LesPaul;
        Assert.Equal(0.2f, neck.Gap(0), 4);
        Assert.Equal(0.2f * 10.4f / 7f, neck.Gap(FretScale.Bridge), 4);
        Assert.True(neck.Gap(FretScale.Wire(12)) > neck.Gap(FretScale.Wire(5)));
        Assert.Equal(0.14f, neck.RowY(0, FretScale.Wire(20)), 4); // the bottom row stays put
    }

    [Fact]
    public void The_radius_puts_the_outer_strings_behind_the_middle()
    {
        var neck = LesPaul;
        var along = FretScale.Wire(7);
        var middle = neck.RowY(2.5f, along);
        Assert.Equal(0, neck.ArchZ(middle, along), 5);
        float inner = neck.ArchZ(neck.RowY(2, along), along), outer = neck.ArchZ(neck.RowY(0, along), along);
        Assert.True(outer < inner && inner < 0);
        Assert.Equal(outer, neck.ArchZ(neck.RowY(5, along), along), 5); // symmetric
    }

    [Fact]
    public void A_flat_neck_is_the_old_highway()
    {
        var neck = new NeckGeometry(NeckShape.Flat, 0.2f, 0.14f, 6);
        Assert.Equal(0.2f, neck.Gap(FretScale.Wire(20)), 4);
        Assert.Equal(0, neck.ArchZ(0.14f, FretScale.Wire(20)));
    }
}
