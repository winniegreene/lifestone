using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// Salvage in the field (the owner, 2026-12-15: she salvages in combat): the press at the fight's choice is made with a hostile in reach and an attacker on her, and waits only while her health is under the heal line.
/// The scripted ACE records the press and answers none, so these tests read the press's first line and the send.
/// </summary>
public sealed partial class FightScenarioTests
{
    private const uint OakMaterial = 75, OakMace = 53312, UstItem = 0x8C100301, MaceItem = 0x8C100302;

    private static Rig SalvageRig()
    {
        var r = new Rig(fight: LootRetryFight(kills: 1) with { Kills = FightOptions.UnlimitedKills }) { Corpses = true };
        HoldItem(r, UstItem, SalvageMaterials.UstWcid, "Ust", SalvageRules.TinkeringToolType, null, null);
        HoldItem(r, MaceItem, OakMace, "Mace", 0x1, OakMaterial, 8f);
        SalvageGoals.For(r.R.H.State).State(SalvageMode.On, new Dictionary<uint, SalvageWant> { [OakMaterial] = new(8, 1) });
        return r;
    }

    private static void HoldItem(Rig r, uint guid, uint wcid, string name, uint itemType, uint? material, float? workmanship)
    {
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: name);
        var header = WeenieHeaderFlags.Container | WeenieHeaderFlags.Value;
        r.R.H.R.Reducer.OnCreateObject(r.R.H.R.Context, basis with { Weenie = basis.Weenie with { Header = header, WeenieClassId = wcid, ContainerId = WorldActionRig.Player, ItemType = itemType, Value = 500, MaterialType = material, Workmanship = workmanship } }, isUpdate: false);
        r.R.Server((p, s) => AceM3Writers.PutObjInContainer(p, s, guid, WorldActionRig.Player, 0, 0));
    }

    [Fact]
    public void A_press_is_made_in_a_fight_with_a_hostile_in_reach()
    {
        var r = SalvageRig();
        r.Add(TuskerGuid, TuskerSlave, FloorCell, 10, hitsToKill: 1000); // a living hostile within the awake reach the whole time
        var scenario = r.Scenario(new FakeWalk());
        for (var i = 0; i < 400 && r.Salvaged.Count == 0; i++)
        {
            r.Frame(scenario);
        }

        Assert.Equal([MaceItem], Assert.Single(r.Salvaged));
        Assert.Equal(1, LinesWith(r, "salvage: Oak: 0 of 1 full bags held, banked or stored; 1 item(s)"));
        Assert.Equal(0, LinesWith(r, "left for a quieter moment"));
    }

    [Fact]
    public void A_press_under_way_gives_way_when_her_health_falls_under_the_heal_line()
    {
        var r = SalvageRig();
        r.HealPerCast = 0;
        r.Add(TuskerGuid, TuskerSlave, FloorCell, 10, hitsToKill: 1000);
        var scenario = r.Scenario(new FakeWalk());
        for (var i = 0; i < 400 && r.Salvaged.Count == 0; i++)
        {
            r.Frame(scenario);
        }

        Assert.Single(r.Salvaged); // the press is sent and its answer is waited for
        r.SetHealth(20);
        for (var i = 0; i < 20 && LinesWith(r, "salvage: her health is under the heal line: left for the heal") == 0; i++)
        {
            r.Frame(scenario);
        }

        Assert.Equal(1, LinesWith(r, "salvage: her health is under the heal line: left for the heal, back to the fight"));
    }

    [Fact]
    public void No_press_is_begun_while_her_health_is_under_the_heal_line()
    {
        var r = SalvageRig();
        r.HealPerCast = 0; // the heals do not raise it: the health stays under the line the whole time
        r.Add(TuskerGuid, TuskerSlave, FloorCell, 10, hitsToKill: 1000);
        r.SetHealth(20);
        var scenario = r.Scenario(new FakeWalk());
        for (var i = 0; i < 400; i++)
        {
            r.Frame(scenario);
        }

        Assert.Empty(r.Salvaged);
        Assert.Equal(0, LinesWith(r, "salvage: Oak:"));
    }
}
