using System.Globalization;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// The every-skill floor: each skill she holds trained or specialised gets at least a small share (raised to the first rank at or over it) of the experience earned, so none stays at no ranks. docs/session.md section 67, "Every skill".
/// </summary>
public static class SkillFloor
{
    /// <summary>
    /// The floor in thousandths of the experience earned: 5, so 0.5% for each skill. The owner's ruling of 2026-11-24 (no trained skill stays at no points, Jump and Loyalty named): a policy, not a game fact.
    /// </summary>
    public const int PerThousand = 5;

    /// <summary>The experience the floor asks of each skill at <paramref name="earned"/>: <see cref="PerThousand"/> thousandths of it, rounded down.</summary>
    /// <param name="earned">The experience earned.</param>
    public static ulong FloorXp(ulong earned) => (earned / 1000 * PerThousand) + (earned % 1000 * PerThousand / 1000);

    /// <summary>The floor's percent as the lines print it ("0.5%").</summary>
    public static string PercentText => (PerThousand / 10.0).ToString("0.##", CultureInfo.InvariantCulture) + "%";

    /// <summary>True for a trained skill the floor raises: every one but an ordered quest's own (<see cref="MageTemplate.OrderedQuestOnly"/>: Lockpick), which only that quest's order raises.</summary>
    /// <param name="skill">ACE's skill id.</param>
    public static bool Raises(uint skill) => !MageTemplate.OrderedQuestOnly.Contains(skill);

    /// <summary>
    /// The order the floor buys in: the least experience spent first, then the skill id. The most neglected skill is raised first, so a pool too small for all of them goes to the skills at no ranks before one already part of the way.
    /// </summary>
    /// <param name="skills">The skills held trained or specialised.</param>
    /// <param name="spent">The experience she has spent on a skill (ACE's skill experience spent), 0 when not read.</param>
    public static IReadOnlyList<StatTarget> Order(IEnumerable<StatTarget> skills, Func<uint, ulong> spent)
    {
        ArgumentNullException.ThrowIfNull(skills);
        ArgumentNullException.ThrowIfNull(spent);
        return [.. skills.OrderBy(s => spent(s.Id)).ThenBy(s => s.Id)];
    }
}
