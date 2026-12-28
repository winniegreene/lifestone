using System.Globalization;

namespace Lifestone.Client.Preferences;

/// <summary>One display mode the adapter offers.</summary>
/// <param name="Width">Width in pixels.</param>
/// <param name="Height">Height in pixels.</param>
/// <param name="BitsPerPixel">Colour depth.</param>
/// <param name="RefreshRate">Refresh rate in hertz (0: the adapter's default).</param>
public readonly record struct AdapterMode(int Width, int Height, int BitsPerPixel, int RefreshRate);

/// <summary>
/// The display resolution's choices (<c>Display.Resolution</c>; docs/retail-ui.md section 21.8.1): one <c>%ix%i</c> string each, whose value is the mode's width and height packed <c>w &lt;&lt; 16 | h</c> (the packing of
/// <c>gmConfigUI::InitOptions</c>'s default 0x03200258 = 800x600).
/// </summary>
public static class DisplayModes
{
    /// <summary>The smallest width retail lists (<c>Device::InitializeDisplayPreferences</c> skips a narrower mode).</summary>
    public const int MinWidth = 800;

    /// <summary>The smallest height retail lists.</summary>
    public const int MinHeight = 600;

    /// <summary>The fewest bits per pixel retail lists (the mode's pixel format, <c>PixelFormatDesc::SetFormat</c>).</summary>
    public const int MinBitsPerPixel = 32;

    /// <summary>The size retail always adds after the adapter's modes, and its start value (<c>DefaultResolution</c>).</summary>
    public static readonly (int Width, int Height) Always = (1024, 768);

    /// <summary>
    /// <c>Device::InitializeDisplayPreferences</c> (11.6096 0x0043B2D0): the adapter's modes at least 800x600 and 32 bits per pixel, one entry per size (the refresh rates go to their own list), then
    /// 1024x768 when it is not there yet, sorted by pixel count. Retail's sort (an STL introsort on the count alone) leaves equal counts in no set order; Lifestone puts the narrower first.
    /// <paramref name="current"/>, when given and missing, is added too: Lifestone's window starts at Godot's own size, which need not be a mode, and the menu must show it.
    /// </summary>
    public static IReadOnlyList<(int Width, int Height)> FromAdapter(IEnumerable<AdapterMode> modes, (int Width, int Height)? current = null)
    {
        ArgumentNullException.ThrowIfNull(modes);
        var sizes = new HashSet<(int, int)>();
        foreach (var mode in modes)
        {
            if (mode.Width >= MinWidth && mode.Height >= MinHeight && mode.BitsPerPixel >= MinBitsPerPixel && mode.Width <= 0xFFFF && mode.Height <= 0xFFFF)
            {
                sizes.Add((mode.Width, mode.Height));
            }
        }

        sizes.Add(Always);
        if (current is { Width: > 0 and <= 0xFFFF, Height: > 0 and <= 0xFFFF } size)
        {
            sizes.Add(size);
        }

        return [.. sizes.OrderBy(static s => (long)s.Item1 * s.Item2).ThenBy(static s => s.Item1)];
    }

    /// <summary>
    /// True when the process was started with a window size or mode of its own (Godot's <c>--resolution</c>, <c>--fullscreen</c>, <c>--windowed</c>, <c>--maximized</c>). Give it the process's
    /// arguments: <c>OS.GetCmdlineArgs()</c> holds none that the engine took. The game's own follow <c>--</c>.
    /// </summary>
    public static bool AskedFor(IEnumerable<string> processArgs) => processArgs.TakeWhile(static a => a != "--")
        .Any(static a => a is "--fullscreen" or "-f" or "--windowed" or "-w" or "--maximized" or "-m" || a.StartsWith("--resolution", StringComparison.Ordinal));

    /// <summary>The packed value of a size.</summary>
    public static uint Pack(int width, int height) => ((uint)(width & 0xFFFF) << 16) | (uint)(height & 0xFFFF);

    /// <summary>The size of a packed value.</summary>
    public static (int Width, int Height) Unpack(uint value) => ((int)(value >> 16), (int)(value & 0xFFFF));

    /// <summary>The choice string (<c>%ix%i</c>).</summary>
    public static string Text((int Width, int Height) size) => string.Create(CultureInfo.InvariantCulture, $"{size.Width}x{size.Height}");

    /// <summary>Reads a choice string.</summary>
    public static bool TryParse(string text, out (int Width, int Height) size)
    {
        size = default;
        var x = text.IndexOf('x', StringComparison.OrdinalIgnoreCase);
        if (x <= 0
            || !int.TryParse(text.AsSpan(0, x), NumberStyles.Integer, CultureInfo.InvariantCulture, out var w)
            || !int.TryParse(text.AsSpan(x + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out var h)
            || w <= 0 || h <= 0 || w > 0xFFFF || h > 0xFFFF)
        {
            return false;
        }

        size = (w, h);
        return true;
    }
}
