using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// The one place the ladder's <see cref="Ladder.PlanCastChance"/> is handed to the pure plan rules (docs/automation-engine.md section 8, FightChanceCopies).
/// A caller with the ladder asks these; the rules themselves still take the chance as a number, so a test can vary it.
/// </summary>
public static class LadderPlan
{
    /// <summary>The same spell success threshold for shopping, readiness and the spell plan.</summary>
    internal static double RequiredCastChance(this Ladder ladder) => ladder.PlanCastChance;

    /// <summary><see cref="AutopilotScenario.BoltLevel"/> at the ladder's plan chance.</summary>
    public static int BoltLevel(this Ladder ladder, LadderRung rung, IReadOnlyList<ProfileSpell> line, Func<uint, bool> knows, uint? skill, out int live, out string why) =>
        AutopilotScenario.BoltLevel(rung, line, knows, skill, ladder.RequiredCastChance(), out live, out why);

    /// <summary><see cref="ScrivenerLearnPlan.Needs"/> at the ladder's plan chance, with the ladder as its ladder.</summary>
    public static IReadOnlyList<LearnNeed> LearnNeeds(this Ladder ladder, HuntingGround ground, LadderRung rung, PlayerQualities q, Spellbook book, ScrivenerCatalog catalog, BuffBotProfile? botCovers = null, IReadOnlyList<string>? orderLines = null, CasterGain? casters = null, IReadOnlyList<DailySpell>? dailySpells = null, CharacterRole? role = null) =>
        ScrivenerLearnPlan.Needs(ground, rung, ladder.RequiredCastChance(), q, book, catalog, ladder, botCovers, orderLines, casters, dailySpells, role);

    /// <summary><see cref="ScrollKeepRule.Evaluate"/> at the ladder's plan chance.</summary>
    public static ScrollKeepVerdict KeepVerdict(this Ladder ladder, WorldObject item, IReadOnlyList<ScrollLine> lines, Spellbook book, PlayerQualities q, IReadOnlyDictionary<uint, SpellInfo>? spells = null, CharacterRole? role = null) =>
        ScrollKeepRule.Evaluate(item, lines, book, q, ladder.RequiredCastChance(), spells, role);

    /// <summary>The highest level of the war line a skill casts at the ladder's plan chance (<see cref="SpellPlan.LevelAt(uint, double)"/>).</summary>
    public static int WarLevelAt(this Ladder ladder, uint skill) => SpellPlan.LevelAt(skill, ladder.RequiredCastChance());
}
