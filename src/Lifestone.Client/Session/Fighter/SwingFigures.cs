using Lifestone.Client.Session.Autopilot;

namespace Lifestone.Client.Session.Fighter;

/// <summary>What a character's settings file may say of how it swings (docs/hazzard.md, "How he fights").</summary>
/// <param name="Margin">The margin of <see cref="SwingChoice"/>: a swing that costs less stamina is taken while the best takes less than this many times what it takes a second.</param>
/// <param name="SearchMetres">How far off a creature may stand for him to walk to it.</param>
public sealed record SwingFigures(double Margin, double SearchMetres)
{
    /// <summary>The figures of a file that says nothing of them.</summary>
    public static SwingFigures Defaults { get; } = Of(new AutopilotSettings());

    /// <summary>The figures of a file's values.</summary>
    public static SwingFigures Of(AutopilotSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new SwingFigures(1 + (settings.CheaperSwingPercent / 100.0), settings.SwingSearchMetres);
    }
}
