using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;

namespace Lifestone.Client.RetailUi.Chat;

/// <summary>
/// The main chat's own place in Lifestone: <see cref="HeightOfWindow"/> of the window's height (400 at 1080; four times the layout's own 100) with its bottom edge kept, and as wide as it can be short of
/// the player. The chase camera draws her at the middle of the window, so the chat's right edge is half the window's width less <see cref="ClearanceOfHeight"/> of its height: 755 at 1920x1080, where her
/// shoulder pads start near 790 in the default view (review frames of the live game, 2026-11-18). It is the default (the owner's ruling of 2026-12-07) while the chat stands at the layout's own place and
/// the window is wide enough for it to be no narrower than the layout's; a place the player chose stays. <c>--retail-chat-size</c> keeps the layout's own, and <c>--video-chat</c> sets it over any saved
/// place. Not a retail behaviour.
/// </summary>
public static class VideoChatPlace
{
    /// <summary>The share of the window's height kept clear between the chat's right edge and the middle of the window.</summary>
    public const double ClearanceOfHeight = 0.19;

    /// <summary>The chat's height as a share of the window's height: 400 at 1080.</summary>
    public const double HeightOfWindow = 0.37;

    /// <summary>The narrowest the chat is made, so a small window still has a usable chat.</summary>
    public const int MinWidth = 200;

    /// <summary>True when the run asked for it over any saved place (<c>--video-chat</c>).</summary>
    public static bool Enabled { get; set; }

    /// <summary>False keeps the layout's own chat box as the default (<c>--retail-chat-size</c>).</summary>
    public static bool ByDefault { get; set; } = true;

    /// <summary>The chat's new box: <see cref="HeightOfWindow"/> of the window's height (never shorter than the layout's) with the bottom kept (never above the window's top), the right edge short of the player, at least <see cref="MinWidth"/> wide.</summary>
    /// <param name="rootWidth">The window's width in UI pixels.</param>
    /// <param name="rootHeight">The window's height in UI pixels.</param>
    /// <param name="x">The chat's left edge.</param>
    /// <param name="y">The chat's top edge.</param>
    /// <param name="width">The chat's width.</param>
    /// <param name="height">The chat's height.</param>
    public static (int X, int Y, int Width, int Height) Target(int rootWidth, int rootHeight, int x, int y, int width, int height)
    {
        var bottom = y + height;
        var newHeight = Math.Min(Math.Max(height, (int)Math.Round(rootHeight * HeightOfWindow)), bottom);
        var right = (rootWidth / 2) - (int)Math.Round(rootHeight * ClearanceOfHeight);
        var newWidth = Math.Max(MinWidth, right - x);
        return (x, bottom - newHeight, newWidth, newHeight);
    }

    /// <summary>
    /// Resizes, then moves, the main chat from <paramref name="layoutBox"/>: the chat's place in the gameplay layout itself, read before any saved layout. With <see cref="Enabled"/> it does so always. A
    /// saved layout file keeps the larger chat at log-off, so working from the box the file restored would enlarge it again at each login (seen 2026-11-18: 200, 400, 800, then the window's full height).
    /// Else, with <see cref="ByDefault"/>, only while the chat still stands at the layout's own place (no saved layout, or one that saved the layout's place) and the new box is no narrower than the
    /// layout's (a small window keeps the layout's). Logs where it was and where it is.
    /// </summary>
    /// <param name="root">The game screen's root.</param>
    /// <param name="chat">The main chat window, or null (nothing to do).</param>
    /// <param name="layoutBox">The chat's box in the gameplay layout (X, Y, width, height), before any saved layout was read.</param>
    /// <param name="log">The log.</param>
    public static void Apply(UiElement? root, UiElement? chat, (int X, int Y, int Width, int Height)? layoutBox, ILogSink log) => Apply(root, chat, layoutBox, log, Enabled, ByDefault);

    /// <summary><see cref="Apply(UiElement?, UiElement?, ValueTuple{int, int, int, int}?, ILogSink)"/> with the two switches given.</summary>
    internal static void Apply(UiElement? root, UiElement? chat, (int X, int Y, int Width, int Height)? layoutBox, ILogSink log, bool forced, bool byDefault)
    {
        ArgumentNullException.ThrowIfNull(log);
        if (root is null || chat is null || layoutBox is not { } layout)
        {
            return;
        }

        var target = Target(root.Box.Width, root.Box.Height, layout.X, layout.Y, layout.Width, layout.Height);
        if (!forced && (!byDefault || target.Width < layout.Width || (chat.Box.X0, chat.Box.Y0, chat.Box.Width, chat.Box.Height) != layout))
        {
            return;
        }

        var before = chat.Box;
        chat.ResizeTo(target.Width, target.Height);
        chat.MoveTo(target.X, target.Y);
        var after = chat.Box;
        log.Info(
            "retailui",
            string.Create(
                CultureInfo.InvariantCulture,
                $"{(forced ? "--video-chat" : "the chat's default place")}: the main chat went from ({before.X0}, {before.Y0}) {before.Width}x{before.Height} (the layout's own place: ({layout.X}, {layout.Y}) {layout.Width}x{layout.Height}) to ({after.X0}, {after.Y0}) {after.Width}x{after.Height} in a {root.Box.Width}x{root.Box.Height} window (asked {target.Width}x{target.Height})"));
    }
}
