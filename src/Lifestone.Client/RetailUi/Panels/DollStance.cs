using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Animation;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>The pose the gear page's doll picture holds: a motion style, its default substate, and the animation and frame held (<see cref="DollStance"/>).</summary>
/// <param name="Style">The motion style (a <c>MotionStance</c>, <see cref="CombatStances"/>).</param>
/// <param name="Substate">The style's default substate in the motion table (<c>style_defaults</c>; Ready in the human tables).</param>
/// <param name="Animation">The first animation of that substate's cycle.</param>
/// <param name="Frame">The frame held.</param>
public readonly record struct DollPose(uint Style, uint Substate, uint Animation, int Frame);

/// <summary>
/// The doll picture's pose by stance (docs/autopilot-steer-contract.md, "The doll picture"): <c>rest</c> is the paperdoll's own rest pose (<see cref="PaperDollFigure"/>); <c>combat</c> is the ready pose of the combat stance for
/// what she wields, read from her motion table, never typed. A stance the table does not have is refused <see cref="NoStance"/>.
/// </summary>
/// <remarks>
/// The style is <see cref="CombatStances.Of(GameState, out bool)"/>, ACE's <c>Creature.GetCombatStance</c> over the read model (Magic for a caster, a weapon's own stance, HandCombat with nothing in the hands). The pose is that style's
/// default state: <c>style_defaults[style]</c>, then the cycle <c>cycles[(style &lt;&lt; 16) | substate]</c>, as retail's <c>CMotionTable::GetObjectSequence</c> takes the new style's default substate on a style change and
/// <c>CMotionTable::SetDefaultState</c> plays the default style's (<see cref="MotionTableLogic"/>; ACE <c>Source/ACE.Server/Physics/Animation/MotionTable.cs</c>). The held frame is the paperdoll's,
/// <see cref="PaperDollFigure.HeldFrame"/>.
/// </remarks>
public static class DollStance
{
    /// <summary>Her combat stance's ready pose (the default).</summary>
    public const string Combat = "combat";

    /// <summary>The paperdoll's rest pose.</summary>
    public const string Rest = "rest";

    /// <summary>The refusal when her motion table has no ready pose for the stance.</summary>
    public const string NoStance = "no-stance";

    /// <summary>True for a stance the probe takes.</summary>
    /// <param name="stance">The asked stance.</param>
    public static bool IsKnown(string stance) => stance is Combat or Rest;

    /// <summary>
    /// The ready pose of <paramref name="style"/> in <paramref name="table"/>; false with the reason in <paramref name="detail"/> when the table is missing, has no default substate for the style, or no cycle for it.
    /// </summary>
    /// <param name="table">Her motion table, or null when it could not be read.</param>
    /// <param name="style">The motion style.</param>
    /// <param name="pose">The pose, when found.</param>
    /// <param name="detail">Why not, in words; empty when found.</param>
    public static bool TryResolve(MotionTableData? table, uint style, out DollPose pose, out string detail)
    {
        pose = default;
        if (table is null)
        {
            detail = "her motion table could not be read";
            return false;
        }

        if (!table.StyleDefaults.TryGetValue(style, out var substate))
        {
            detail = string.Create(CultureInfo.InvariantCulture, $"motion table 0x{table.Id:X8} has no default state for {CombatStances.Name(style)}");
            return false;
        }

        if (!table.Cycles.TryGetValue(MotionTableData.Key(style, substate), out var cycle) || cycle.Anims.Count == 0 || cycle.Anims[0].AnimId == 0)
        {
            detail = string.Create(CultureInfo.InvariantCulture, $"motion table 0x{table.Id:X8} has no cycle for {CombatStances.Name(style)} 0x{substate:X8}");
            return false;
        }

        pose = new DollPose(style, substate, cycle.Anims[0].AnimId, PaperDollFigure.HeldFrame);
        detail = string.Empty;
        return true;
    }

    /// <summary>
    /// The combat pose for what <paramref name="state"/> says she wields, over her motion table (<paramref name="tables"/> by id; <paramref name="motionTableId"/> is the player's own, the CreateObject's). <paramref name="assumed"/> is
    /// <see cref="CombatStances.Of(GameState, out bool)"/>'s: a launcher taken for a bow.
    /// </summary>
    /// <param name="state">The read model.</param>
    /// <param name="motionTableId">Her motion table.</param>
    /// <param name="tables">Reads a motion table by id; null when it does not exist.</param>
    /// <param name="pose">The pose, when found.</param>
    /// <param name="assumed">True when the stance assumed a launcher is a bow.</param>
    /// <param name="detail">Why not, in words; empty when found.</param>
    public static bool TryCombat(GameState state, uint motionTableId, Func<uint, MotionTableData?> tables, out DollPose pose, out bool assumed, out string detail)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(tables);
        var style = CombatStances.Of(state, out assumed);
        return TryResolve(motionTableId == 0 ? null : tables(motionTableId), style, out pose, out detail);
    }
}
