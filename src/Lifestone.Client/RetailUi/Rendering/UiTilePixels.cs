namespace Lifestone.Client.RetailUi.Rendering;

/// <summary>
/// Last RGBA8 pixels for one tile of a presentation surface. A dirty rectangle can
/// repaint entirely unchanged pixels. The sink can skip those texture uploads.
/// </summary>
public sealed class UiTilePixels
{
    private byte[]? _pixels;
    private int _width;
    private int _height;

    /// <summary>
    /// Returns the buffer to upload, or null if nothing changed. The caller borrows
    /// the array until the next call and must not write it. A tile begins transparent.
    /// </summary>
    public byte[]? Prepare(int width, int height, ReadOnlySpan<byte> rgba, out bool resize)
    {
        resize = false;
        if (width <= 0 || height <= 0 || rgba.Length != (long)width * height * 4)
        {
            return null;
        }

        if (_pixels is null && !rgba.ContainsAnyExcept((byte)0))
        {
            return null;
        }

        resize = _width != width || _height != height;
        if (!resize && rgba.SequenceEqual(_pixels))
        {
            return null;
        }

        if (_pixels?.Length != rgba.Length)
        {
            _pixels = new byte[rgba.Length];
        }

        _width = width;
        _height = height;
        rgba.CopyTo(_pixels);
        return _pixels;
    }
}
