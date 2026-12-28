using System.Globalization;
using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Dat;
using Lifestone.Data.Tests;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>What a swordsman holds on a quest's walk to the stone of a cave (<see cref="StoneCave.Guards"/>).</summary>
public sealed class QuestStationCaveHandsTests
{
    private const uint Floor = 0x800097E7;

    /// <summary>
    /// A Gout stands in the Smoldering Stone's cave and takes nothing from fire (weenie_properties_float 67 of 21164 is 0), so he goes there with his dirk, whatever his ground asks for, and his ground counts again after the run. To any
    /// other thing he goes with the sword he holds.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(6320, "Academy Dirk", "Flaming Broad Sword")]
    [InlineData(6353, "Flaming Broad Sword", null)]
    public void He_walks_to_a_caves_stone_with_a_weapon_that_hurts_its_guard(uint stone, string atTheStone, string? after)
    {
        using var dats = DatSet.Open();
        var rig = new QuestRig { Dats = dats, SkillTable = SkillTableData.Load(dats) };
        var state = rig.R.H.State;
        rig.R.H.Describe(SwordsmanSheet.At(60));
        state.Policy = Policies.Swordsman();
        var hands = new HandsServer(rig.R);
        hands.Wear(new HandItem("Flaming Broad Sword", 31115, 0x1, EquipMask.MeleeWeapon, 100, 60, 50, 44) { DamageType = 0x10, Value = 10, Ints = new Dictionary<uint, int> { [47] = 6, [353] = 2 } });
        hands.Give(SwordsmanSheet.Dirk);
        WeaponWorth.For(state).On(GroundCatalog.Get("tusker-barracks"), dats, rig.SkillTable);
        var audit = new HandsRun(); // as a run's start reads what he holds
        while (audit.Step(rig.Session, rig.Now) == HandsStatus.Running)
        {
            rig.R.Tick(0.25);
            hands.Pump();
            rig.R.Tick();
        }

        Assert.Equal("Flaming Broad Sword", hands.Hands);
        Assert.True(RoleHands.OnlyPackHurts(rig.Session, 21164)); // so the cave is open to him, though what he holds beats no Gout
        var thing = new QuestThing(stone, "Stone");
        rig.Npc(Floor, thing.Name, stone, QuestRig.HomeCell, new Vector3(90.5f, 10, 94));
        var quest = QuestRig.Quest(
            "test-cave-hands",
            new QuestDone(null, null, thing),
            3600,
            QuestRig.Step(0, QuestStepKind.Go, "to the stone", place: new QuestPlace(QuestRig.HomeCell, new Vector3(90, 10, 94), "where the stone lies"), target: thing),
            QuestRig.Step(1, QuestStepKind.PickUp, "the stone from the floor", item: thing));
        string? held = null;

        var (_, status) = rig.Run(new QuestRun(rig.Context(), quest, JourneyPlans.FromHome, null), pump: () =>
        {
            hands.Pump();
            held ??= rig.Events.Contains("pick-up:" + Floor.ToString("X8", CultureInfo.InvariantCulture)) ? hands.Hands : null;
        });

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.Lines("quest")));
        Assert.Equal(atTheStone, held);
        Assert.Equal(after, RoleHands.BetterInPack(state)?.Name);
    }
}
