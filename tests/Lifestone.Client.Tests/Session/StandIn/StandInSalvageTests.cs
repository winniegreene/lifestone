using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;
using Lifestone.Net.Session;

namespace Lifestone.Client.Tests.Session.StandIn;

/// <summary>
/// The stand-in's salvage: the Ust and the salvageable weenies granted through the tool path, and GameAction 0x027D answered as ACE's <c>Player.HandleSalvaging</c> does
/// (<c>WorldObjects/Player_Crafting.cs</c>): the items leave the pack (0x0024), a bag per material arrives, and one 0x02B4 per skill carries ACE's units, computed here from the session's own skills.
/// </summary>
public sealed class StandInSalvageTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private static StandInVisit Visit() => new()
    {
        EnterAfter = 0.2,
        UnhideAfter = 1.0,
        Stats = new StandInPlayerStats { Endurance = 240, HealthRanks = 68, Health = 188, Stamina = 240 },
    };

    private static uint Spawn(CastRig rig, uint wcid)
    {
        var spawn = rig.Session.Tools.SpawnItem(wcid, null, ActionSource.Host);
        rig.Run(1.5);
        Assert.True(spawn.IsCompleted, spawn.Summary);
        return spawn.Result!.Guid;
    }

    private static IAcSession Net(CastRig rig) => rig.Session.Reducer.LocalResponder!.Session;

    /// <summary>ACE's units for one item of workmanship 8 over the session's skills (the larger of Salvaging's and the highest trained tinkering skill's, the latter capped at the workmanship).</summary>
    private static (int Units, uint Skill) Expected(CastRig rig)
    {
        var world = rig.World;
        var salvaging = (int)world.SalvageSkillValue(StandInWorld.SalvagingSkill);
        var salvage = StandInWorld.CalcNumUnits(salvaging, 8f, 0);
        uint best = 0;
        var bestSkill = StandInWorld.ArmorTinkeringSkill;
        foreach (var s in AceTinkeringSkills)
        {
            if (world.SalvageSkillValue(s) > best)
            {
                best = world.SalvageSkillValue(s);
                bestSkill = s;
            }
        }

        var trained = rig.Q.TryGetSkill(bestSkill, out var d) && d.AdvancementClass >= SkillRules.TrainedClass;
        var tinker = Math.Min(StandInWorld.CalcNumUnits(trained ? (int)best : 0, 8f, 0), 8);
        return (Math.Max(salvage, tinker), salvage > tinker ? StandInWorld.SalvagingSkill : bestSkill);
    }

    /// <summary>ACE's <c>Player_Crafting.TinkeringSkills</c> as written (<c>Player_Crafting.cs</c> 116-122): Armor 29, Weapon 28, Item 18, Magic Item 30.</summary>
    private static readonly uint[] AceTinkeringSkills = [29, 28, 18, 30];

    [Fact]
    public void The_tinkering_skills_are_read_in_ACE_s_order_so_a_tie_names_Armor_Tinkering()
    {
        Assert.Equal(AceTinkeringSkills, StandInWorld.TinkeringSkillOrder);
    }

    [RequiresDatsFact]
    public void The_salvage_skill_formulas_are_the_dats()
    {
        var skills = SkillTableData.Load(fixture.Dats);
        foreach (var (id, formula) in StandInWorld.SalvageFormulas)
        {
            var e = skills.Skills.First(s => s.Id == id);
            Assert.Equal(e.Formula, formula);
            Assert.Equal(1u, e.MinLevel);
        }
    }

    [Fact]
    public void The_tool_path_grants_the_Ust_and_the_axe_with_the_world_database_s_fields()
    {
        using var rig = new CastRig(Visit());
        var ust = Spawn(rig, StandInWorld.UstWcid);
        var axe = Spawn(rig, 53308);

        Assert.True(rig.Session.State.Objects.TryGet(ust, out var u));
        Assert.Equal(("Ust", SalvageRules.TinkeringToolType), (u.Name, u.ItemType));
        Assert.True(SalvageRules.IsSalvageToolUse(rig.Session.State, ust));
        Assert.True(rig.Session.State.Objects.TryGet(axe, out var a));
        Assert.Equal((75u, 8f, 900u), (a.Weenie.MaterialType, a.Weenie.Workmanship, a.Weenie.Value));
    }

    [Fact]
    public void The_axe_and_the_mace_make_one_oak_bag_of_ACE_s_units_and_one_result_event()
    {
        using var rig = new CastRig(Visit());
        var ust = Spawn(rig, StandInWorld.UstWcid);
        var axe = Spawn(rig, 53308);
        var mace = Spawn(rig, 53312);
        var (units, skill) = Expected(rig);
        rig.Begin();

        var salvage = rig.Session.Actions.Salvage(ust, [mace, axe], ActionSource.Ui);
        rig.Run(2.0);

        Assert.Equal(ActionOutcomeKind.Confirmed, salvage.Outcome!.Value.Kind);
        Assert.False(rig.Session.State.Self.Inventory.Contains(axe));
        Assert.False(rig.Session.State.Self.Inventory.Contains(mace));
        var last = rig.Session.State.LastSalvage!;
        Assert.Equal(skill, last.Skill);
        var line = Assert.Single(last.Results);
        Assert.Equal((75u, 8.0, (uint)(2 * units)), (line.Material, line.Workmanship, line.Units));
        var bag = rig.World.Pack.Single(e => e.Wcid == 20989);
        Assert.Equal("Salvage (" + (2 * units) + ")", bag.Name);
        Assert.True(rig.Session.State.Objects.TryGet(bag.Guid, out var bagObject));
        Assert.Equal((ushort?)(2 * units), bagObject.Weenie.Structure);
        var salvaging = rig.World.SalvageSkillValue(StandInWorld.SalvagingSkill) / 387.0f;
        var value = Math.Min(10 + (int)Math.Round(255 * (1.0f * salvaging)) + (int)Math.Round(900 * (1.0f * salvaging)), StandInWorld.BagValueCap); // ACE's AddSalvage: the bag weenie's Value 10 plus each item's share, the whole capped
        Assert.Equal((uint?)value, bagObject.Weenie.Value);
        Assert.Equal(SalvageRules.TinkeringMaterialType, bagObject.ItemType);
        Assert.True(rig.Session.State.Self.Inventory.Contains(bag.Guid));
    }

    [Fact]
    public void Two_materials_make_two_bags_and_one_event_per_skill()
    {
        using var rig = new CastRig(Visit());
        var ust = Spawn(rig, StandInWorld.UstWcid);
        var axe = Spawn(rig, 53308);
        var legs = Spawn(rig, 24173);

        rig.Session.Actions.Salvage(ust, [legs, axe], ActionSource.Ui);
        rig.Run(2.0);

        Assert.Single(rig.World.Pack, e => e.Wcid == 20989);
        Assert.Single(rig.World.Pack, e => e.Wcid == 20981);
        Assert.Equal([53u, 75u], rig.Session.State.LastSalvage!.Results.Select(static r => r.Material).ToArray());
    }

    [Fact]
    public void A_tool_that_is_not_the_Ust_is_NotASalvageTool_and_nothing_leaves_the_pack()
    {
        using var rig = new CastRig(Visit());
        var axe = Spawn(rig, 53308);
        var mace = Spawn(rig, 53312);

        var salvage = rig.Session.Actions.Salvage(mace, [axe], ActionSource.Ui);
        rig.Run(2.0);

        Assert.Equal((ActionOutcomeKind.ServerError, 0x052Au), (salvage.Outcome!.Value.Kind, salvage.Outcome.Value.Code));
        Assert.True(rig.Session.State.Self.Inventory.Contains(axe));
    }

    [Fact]
    public void An_item_the_stand_in_has_no_row_for_is_skipped_and_nothing_salvaged_sends_no_event()
    {
        using var rig = new CastRig(Visit());
        var ust = Spawn(rig, StandInWorld.UstWcid);
        var other = Spawn(rig, StandInWorld.HealersHeartWcid);

        var salvage = rig.Session.Actions.Salvage(ust, [other], ActionSource.Ui);
        rig.Run(Lifestone.Client.Session.Actions.Trackers.ActionPolicySalvage.Seconds + 1);

        Assert.Equal(ActionOutcomeKind.TimedOut, salvage.Outcome!.Value.Kind);
        Assert.True(rig.Session.State.Self.Inventory.Contains(other));
        Assert.Null(rig.Session.State.LastSalvage);
    }

    [Fact]
    public void ACE_s_units_are_single_precision()
    {
        Assert.Equal(1, StandInWorld.CalcNumUnits(0, 8f, 0));
        Assert.Equal(1 + (int)Math.Floor(100 / 194.0f * 8f), StandInWorld.CalcNumUnits(100, 8f, 0));
        Assert.Equal(1 + (int)Math.Floor(100 / 194.0f * 8f * 1.5f), StandInWorld.CalcNumUnits(100, 8f, 2));
    }
}
