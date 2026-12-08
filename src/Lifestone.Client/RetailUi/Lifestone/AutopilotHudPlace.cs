namespace Lifestone.Client.RetailUi.LifestonePanels;

/// <summary>
/// Where the autopilot HUD sits (docs/session.md section 212): the band down the left of the window under the indicators and the video timer, down to the main chat. In a window <see cref="WideFrom"/> wide or more it is
/// <see cref="MaxWidth"/> wide; under that it is as wide as the indicators, never narrower than the timer, within <see cref="MinWidth"/>-<see cref="MaxWidth"/>. All in UI pixels.
/// </summary>
public static class AutopilotHudPlace
{
    /// <summary>The window width from which the panel takes <see cref="MaxWidth"/>.</summary>
    public const int WideFrom = 1280;

    /// <summary>The narrowest the panel is made.</summary>
    public const int MinWidth = 180;

    /// <summary>The widest the panel is made.</summary>
    public const int MaxWidth = 240;

    /// <summary>The space kept between the panel and the windows above and below it.</summary>
    public const int Gap = 4;

    /// <summary>The shortest band the panel is shown in; below this it hides.</summary>
    public const int MinHeight = 120;

    /// <summary>
    /// The video timer's bottom edge in UI pixels, or null when it is not shown. The timer (a Godot label drawn over the retail UI) sets it each frame.
    /// </summary>
    public static int? TimerBottom { get; set; }

    /// <summary>The video timer's width in UI pixels, or 0 when it is not shown.</summary>
    public static int TimerWidth { get; set; }

    /// <summary>The panel's box, or null when the band is shorter than <see cref="MinHeight"/>.</summary>
    /// <param name="rootWidth">The window's width.</param>
    /// <param name="rootHeight">The window's height.</param>
    /// <param name="indicators">The indicators window's box (left, top, width, height), or null when it is not shown.</param>
    /// <param name="chat">The main chat's box, or null when it is not shown.</param>
    /// <param name="timerBottom">The timer's bottom edge, or null when it is not shown.</param>
    /// <param name="timerWidth">The timer's width, or 0.</param>
    public static (int X, int Y, int Width, int Height)? Band(int rootWidth, int rootHeight, (int X, int Y, int Width, int Height)? indicators, (int X, int Y, int Width, int Height)? chat, int? timerBottom, int timerWidth)
    {
        var x = indicators?.X ?? Gap;
        var width = rootWidth >= WideFrom ? MaxWidth : Math.Clamp(Math.Max(indicators?.Width ?? 0, timerWidth), MinWidth, MaxWidth);
        width = Math.Min(width, rootWidth - x);
        var top = (timerBottom ?? (indicators is { } i ? i.Y + i.Height : 0)) + Gap;
        var bottom = rootHeight - Gap;
        if (chat is { } c && c.X < x + width && c.X + c.Width > x && c.Y > top)
        {
            bottom = c.Y - Gap;
        }

        var height = bottom - top;
        return height < MinHeight || width <= 0 ? null : (x, top, width, height);
    }
}
