using RiffRind.Render;
using Xunit;

namespace RiffRind.Ui.Tests;

public class DdsTests
{
    /// <summary>A DDS file of one 4×4 block: the header's size and format, then the block.</summary>
    private static byte[] File(string format, params byte[] block)
    {
        var file = new byte[128 + block.Length];
        "DDS "u8.CopyTo(file);
        file[12] = 4; // height
        file[16] = 4; // width
        System.Text.Encoding.ASCII.GetBytes(format).CopyTo(file, 84);
        block.CopyTo(file, 128);
        return file;
    }

    [Fact]
    public void A_dxt1_block_gives_its_two_colours_by_the_choices()
    {
        // Red (0xF800) and blue (0x001F); the first row chooses red, the others blue.
        var picture = Picture.Decode(File("DXT1", 0x00, 0xF8, 0x1F, 0x00, 0x00, 0x55, 0x55, 0x55))!;
        Assert.Equal((4, 4, 4), (picture.Width, picture.Height, picture.Channels));
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, picture.Pixels[..4]);
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, picture.Pixels[16..20]);
    }

    [Fact]
    public void A_dxt5_block_reads_its_alpha_before_the_colour()
    {
        // Alpha 255 and 0, every pixel choosing the first; then a block of red.
        var picture = Picture.Decode(File("DXT5", 255, 0, 0, 0, 0, 0, 0, 0, 0x00, 0xF8, 0x00, 0xF8, 0, 0, 0, 0))!;
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, picture.Pixels[^4..]);
    }

    [Fact]
    public void A_file_cut_short_or_of_another_format_is_no_picture()
    {
        Assert.Null(Picture.Decode(File("DXT1", 0, 0)));
        Assert.Null(Picture.Decode(File("ATI2", new byte[16])));
    }
}
