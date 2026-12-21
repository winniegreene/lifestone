using Lifestone.Client.RetailUi.Rendering;

namespace Lifestone.Client.Tests.RetailUi.Rendering;

public sealed class UiTilePixelsTests
{
    [Fact]
    public void A_clear_erases_old_pixels_once_and_a_reshaped_edge_tile_recreates_the_texture()
    {
        var tile = new UiTilePixels();
        var scratch = new byte[8];
        Assert.Null(tile.Prepare(2, 1, scratch, out _));
        scratch[7] = 255;
        var buffer = tile.Prepare(2, 1, scratch, out var resize);
        Assert.True(resize);
        Assert.NotNull(buffer);
        Assert.NotSame(scratch, buffer);
        Assert.Null(tile.Prepare(2, 1, scratch, out _));
        Assert.Same(buffer, tile.Prepare(1, 2, scratch, out resize));
        Assert.True(resize);
        scratch[7] = 0;
        Assert.Same(buffer, tile.Prepare(1, 2, scratch, out resize));
        Assert.False(resize);
        Assert.Equal(0, buffer[7]);
        Assert.Null(tile.Prepare(1, 2, scratch, out _));
        scratch[7] = 255;
        Assert.Same(buffer, tile.Prepare(1, 2, scratch, out _));
        Assert.Equal(255, buffer[7]);
    }

    [Fact]
    public void Repainting_an_unchanged_full_tile_needs_no_upload_or_allocation()
    {
        var tile = new UiTilePixels();
        const int size = UiTileGrid.TileSize;
        var scratch = new byte[size * size * 4];
        scratch[^1] = 255;
        Assert.NotNull(tile.Prepare(size, size, scratch, out _));
        Assert.Null(tile.Prepare(size, size, scratch, out _));
        var before = GC.GetAllocatedBytesForCurrentThread();
        var uploads = 0;
        for (var i = 0; i < 1000; i++)
        {
            uploads += tile.Prepare(size, size, scratch, out _) is null ? 0 : 1;
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, uploads);
        Assert.Equal(0, allocated);
    }
}
