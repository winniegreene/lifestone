namespace Lifestone.Client.Session.Autopilot.Instructions.Kinds;

/// <summary>
/// The risks an errand item runs past at its take (the owner's ruling 5: a model's order may order anything; a check that refuses only for risk warns instead). The take reads it after <see cref="IErrandKind.Before"/>
/// passed, logs each warning and puts it on the item's result (<see cref="ErrandItemResult.Warnings"/>). Facts stay <see cref="IErrandKind.Before"/>'s refusals.
/// </summary>
public interface IErrandWarnings
{
    /// <summary>Each risk the item runs past, as <c>&lt;token&gt;: &lt;detail&gt;</c>; empty when there is none.</summary>
    /// <param name="turn">The take's read view.</param>
    /// <param name="item">The item.</param>
    IReadOnlyList<string> Warnings(OrderTurn turn, ErrandItem item);
}
