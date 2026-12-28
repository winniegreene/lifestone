using Lifestone.Client.Session.Autopilot;

namespace Lifestone.Client.Session.Fighter;

/// <summary>What a character's settings file may say of how it swings (docs/hazzard.md, "How he fights").</summary>
/// <param name="Margin">The margin of <see cref="SwingChoice"/>: a swing that costs less stamina is taken while the best takes less than this many times what it takes a second.</param>
/// <param name="SearchMetres">How far off a creature may stand for him to walk to it.</param>
/// <param name="AsksGroupRule">Whether he asks the group rule before he goes to a creature (<see cref="Scenarios.FightScenario.GroupRule"/>).</param>
/// <param name="KeepsToRatedPulls">Whether a ground is rated by the pulls he survives and his hunt there keeps to them (<see cref="Grounds.Maps.SpotHer.Calls"/>).</param>
/// <param name="StaminaFromHealth">Whether he turns health into stamina and heals himself (<see cref="SecondWind"/>).</param>
/// <param name="TakesFoundWeapons">Whether a weapon on a corpse is weighed for his hands and taken up in the field (<see cref="Mage.RoleHands.JudgeFound"/>).</param>
public sealed record SwingFigures(double Margin, double SearchMetres, bool AsksGroupRule, bool KeepsToRatedPulls, bool StaminaFromHealth, bool TakesFoundWeapons)
{
    /// <summary>The figures of a file that says nothing of them.</summary>
    public static SwingFigures Defaults { get; } = Of(new AutopilotSettings());

    /// <summary>The figures of a file's values.</summary>
    public static SwingFigures Of(AutopilotSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new SwingFigures(1 + (settings.CheaperSwingPercent / 100.0), settings.SwingSearchMetres, settings.FightGroupRule, settings.FightRatedPulls, settings.StaminaFromHealth, settings.FoundWeapons);
    }
}
