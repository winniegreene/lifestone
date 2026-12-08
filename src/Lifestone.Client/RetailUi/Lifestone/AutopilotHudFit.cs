namespace Lifestone.Client.RetailUi.LifestonePanels;

/// <summary>How many lines of each section a fit keeps, the height they take, and whether even the last step left them taller than the room.</summary>
/// <param name="Kept">Lines kept a section, in <see cref="AutopilotHudFit"/>'s order; 0 hides the section and its heading.</param>
/// <param name="Height">The height the kept sections take, headings and gaps included.</param>
/// <param name="Clipped">True when the last step still does not fit: the window clips.</param>
public readonly record struct HudFitResult(IReadOnlyList<int> Kept, int Height, bool Clipped);

/// <summary>
/// Which lines of the HUD's six sections a panel of a given height shows (docs/session.md section 212), with no engine. Each section's lines come in priority order, so a section keeps its first lines. The cuts
/// take one line at a time in a fixed order until everything fits, so more room never keeps fewer lines of any section.
/// </summary>
public static class AutopilotHudFit
{
    /// <summary>The section indices, in the window's order.</summary>
    public const int Now = 0, Why = 1, Next = 2, Progress = 3, Supplies = 4, Story = 5;

    /// <summary>The number of sections.</summary>
    public const int Sections = 6;

    /// <summary>The cuts, in order: the section that loses its last line, one line at a time, and the fewest lines it keeps at that cut. Why is never cut, and right now and up next are never hidden.</summary>
    private static readonly (int Section, int Floor)[] Cuts =
    [
        (Story, 3), (Supplies, 2), (Progress, 2), (Next, 2), (Story, 1), (Now, 1), (Story, 0), (Supplies, 0), (Progress, 0),
    ];

    /// <summary>The lines each section keeps in <paramref name="room"/>.</summary>
    /// <param name="lineHeights">Each section's line heights, in <see cref="Now"/>-<see cref="Story"/> order and each section's priority order.</param>
    /// <param name="heading">A heading's height.</param>
    /// <param name="gap">The space between one section and the next heading.</param>
    /// <param name="room">The height the sections have.</param>
    public static HudFitResult Keep(IReadOnlyList<IReadOnlyList<int>> lineHeights, int heading, int gap, int room)
    {
        ArgumentNullException.ThrowIfNull(lineHeights);
        if (lineHeights.Count != Sections)
        {
            throw new ArgumentException($"the HUD has {Sections} sections, not {lineHeights.Count}", nameof(lineHeights));
        }

        var kept = new int[Sections];
        for (var s = 0; s < Sections; s++)
        {
            kept[s] = lineHeights[s].Count;
        }

        var height = Height(lineHeights, kept, heading, gap);
        foreach (var (section, floor) in Cuts)
        {
            while (height > room && kept[section] > floor)
            {
                kept[section]--;
                height = Height(lineHeights, kept, heading, gap);
            }
        }

        return new HudFitResult(kept, height, Clipped: height > room);
    }

    /// <summary>The height <paramref name="kept"/> lines of each section take: each shown section's heading and lines, and a gap between shown sections.</summary>
    /// <param name="lineHeights">Each section's line heights.</param>
    /// <param name="kept">The lines kept a section.</param>
    /// <param name="heading">A heading's height.</param>
    /// <param name="gap">The gap between sections.</param>
    public static int Height(IReadOnlyList<IReadOnlyList<int>> lineHeights, IReadOnlyList<int> kept, int heading, int gap)
    {
        ArgumentNullException.ThrowIfNull(lineHeights);
        ArgumentNullException.ThrowIfNull(kept);
        var height = 0;
        var shown = 0;
        for (var s = 0; s < Sections; s++)
        {
            if (kept[s] <= 0 && !AlwaysShown(s))
            {
                continue;
            }

            shown++;
            height += heading;
            for (var l = 0; l < kept[s]; l++)
            {
                height += lineHeights[s][l];
            }
        }

        return height + (gap * Math.Max(0, shown - 1));
    }

    /// <summary>True for a section whose heading shows even with no lines: right now, why and up next are never hidden.</summary>
    /// <param name="section">The section.</param>
    public static bool AlwaysShown(int section) => section is Now or Why or Next;
}
