using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>Every reader of the plan cast chance in a run with her settings file takes the file's value (<c>plan_cast_chance</c>), not <see cref="AutopilotSettings.DefaultPlanCastChance"/>.</summary>
public sealed class PlanCastChanceReadersTests
{
    [Fact]
    public void Every_reader_sees_the_settings_files_chance()
    {
        var read = AutopilotSettingsFile.Parse("[Settings]\nplan_cast_chance = 80");
        var state = new GameState { OwnerFigures = OwnerFigures.Of(read.Settings) };
        var ground = GroundCatalog.All.First();
        var everySpell = EverySpellKeep.InputOf(state, ground, new Dictionary<uint, SpellInfo>(), new SaleMemory(), [], new HashSet<uint>(), false);

        var readers = new (string Reader, double Chance)[]
        {
            ("OwnerFigures: CasterTerms, HealTopOff, QuestRun.RecipeSkill", state.OwnerFigures.PlanCastChance),
            ("Wardrobe.KeepCastChance: WarBoltPick.FightChance, the gear keeps, HerSheetLive and OutfitSheet fight cap", Wardrobe.For(state).KeepCastChance),
            ("LadderLoader.For: BuyTripRule.PlanLevel (AutopilotScenario, BuyTripStation, LogisticsStation), ResupplyStation.Learn keep", LadderLoader.For(state).PlanCastChance),
            ("LogisticsCounters learn needs", LadderLoader.WarMage.WithPlanCastChance(state.OwnerFigures.PlanCastChance).PlanCastChance),
            ("EverySpellKeep.InputOf", everySpell.CastChance),
            ("AutopilotGroundRules.Ladder", AutopilotGroundRules.Of("Autopilot-test.ini", read.Settings).Ladder.PlanCastChance),
        };

        foreach (var (reader, chance) in readers)
        {
            Assert.True(chance == 0.80, $"{reader} read {chance}, not 0.80");
        }
    }
}
