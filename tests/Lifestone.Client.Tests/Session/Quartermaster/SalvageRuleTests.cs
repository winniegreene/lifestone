using System.Collections.Immutable;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Tests.Session.Mage;

namespace Lifestone.Client.Tests.Session.Quartermaster;

/// <summary>
/// Salvage (docs/session.md, "Salvage"): the units, the count of bags held, banked and stored, the stop at the number, the press's part bags first, and the one step (<see cref="SalvageRun"/>) over the stand-in,
/// whose salvage answers as ACE's <c>Player.HandleSalvaging</c> does. The stand-in serves Oak (75) and Armoredillo Hide (53).
/// </summary>
public sealed class SalvageRuleTests
{
    private const uint Oak = 75, ArmoredilloHide = 53, Peridot = 34;
    private const uint Axe = 53308, Mace = 53312, HideLeggings = 24173, OakBag = 20989;

    private static readonly HuntingGround Ground = GroundCatalog.Get("tusker-abode");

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

    private static SalvageGoals Goals(CastRig rig, SalvageMode mode, uint material = Oak, int minWorkmanship = 8, int bags = 1)
    {
        var goals = SalvageGoals.For(rig.Session.State);
        goals.State(mode, new Dictionary<uint, SalvageWant> { [material] = new(minWorkmanship, bags) });
        return goals;
    }

    private static SalvageRunState Finish(CastRig rig, SalvageRun run)
    {
        var state = SalvageRunState.Running;
        for (var i = 0; i < 300 && state == SalvageRunState.Running; i++)
        {
            state = run.Step(rig.Session, rig.Session.Clock.Now);
            rig.Run(0.1);
        }

        return state;
    }

    private static BankedPiece Bag(int number, string name) =>
        new(number, name, 21066, BankedKind.Salvage, 0x40000000, 0, 0, 100, ImmutableDictionary<uint, int>.Empty, ImmutableDictionary<uint, uint>.Empty, []);

    [Theory]
    [InlineData(116, 8, 0, 5)]
    [InlineData(116, 10, 0, 6)]
    [InlineData(116, 8, 2, 8)]
    [InlineData(0, 8, 0, 1)]
    public void Units_are_ACE_s_by_her_Salvaging(int skill, float workmanship, int augmentations, int units) =>
        Assert.Equal(units, SalvageMaterials.CalcNumUnits(skill, workmanship, augmentations));

    [Theory]
    [InlineData("Salvage (100)", true)]
    [InlineData("Salvage (99)", false)]
    [InlineData("Salvaged Oak", true)]
    public void A_bag_s_name_tells_whether_it_is_full(string name, bool full) => Assert.Equal(full, SalvageGoals.FullByName(name));

    [Fact]
    public void Full_bags_with_the_buff_bot_and_in_the_villa_count_toward_the_number_and_part_bags_do_not()
    {
        using var rig = new CastRig(Visit());
        var state = rig.Session.State;
        BankedPiece[] bank = [Bag(1, "Salvage (100)"), Bag(2, "Salvage (40)")];
        Assert.Equal(1, SalvageGoals.FullBags(state, Peridot, bank));

        VillaChestMemory.For(state).Saw(0x70000001, [new ChestThing(0x80000001, 21066, "Salvage (100)", 1), new ChestThing(0x80000002, 21066, "Salvage (12)", 1)]);
        Assert.Equal(2, SalvageGoals.FullBags(state, Peridot, bank));
    }

    [Fact]
    public void A_material_at_its_number_is_taken_no_more()
    {
        using var rig = new CastRig(Visit());
        var state = rig.Session.State;
        Assert.True(Goals(rig, SalvageMode.On).Takes(state, Oak, 8f));
        Assert.False(Goals(rig, SalvageMode.On).Takes(state, Oak, 7f)); // under its workmanship
        Assert.False(Goals(rig, SalvageMode.On, bags: 0).Takes(state, Oak, 8f)); // at the number
        Assert.False(Goals(rig, SalvageMode.Off).Takes(state, Oak, 8f));
    }

    [Fact]
    public void With_salvage_on_the_sale_keeps_the_items_and_the_run_turns_them_into_a_bag_the_part_bag_first_next_time()
    {
        using var rig = new CastRig(Visit());
        var ust = Spawn(rig, StandInWorld.UstWcid);
        var mace = Spawn(rig, Mace);
        var goals = Goals(rig, SalvageMode.On);
        var lines = new List<string>();

        var run = SalvageRun.Begin(rig.Session.State, Ground, rig.Session.Clock.Now, (line, _) => lines.Add(line), now: true);
        Assert.NotNull(run);
        Assert.Equal(SalvageRunState.Done, Finish(rig, run));
        Assert.False(rig.Session.State.Self.Inventory.Contains(mace));
        Assert.Single(lines, line => line.Contains("status=salvaged", StringComparison.Ordinal) && line.Contains($"item=0x{mace:X8}", StringComparison.Ordinal));
        Assert.Equal(1, goals.Ledger.Counts().SalvagedByMaterial[Oak]);
        Assert.Empty(ArmourSetMemory.For(rig.Session.State).TakeSaid());
        var bag = rig.World.Pack.Single(e => e.Wcid == OakBag);
        Assert.Equal(bag.Guid, Assert.Single(SalvageGoals.HeldBags(rig.Session.State, Oak)).Guid); // done only once the new bag is read, though ACE sends it last

        var axe = Spawn(rig, Axe);
        var press = goals.NextPress(rig.Session.State, SalvageRun.Candidates(rig.Session.State, Ground));
        Assert.NotNull(press);
        Assert.Equal([bag.Guid], press.PartBags);
        Assert.Equal([axe], press.Items);
        Assert.Equal([bag.Guid, axe], press.Listed);
        Assert.Equal(ust, SalvageGoals.HeldUst(rig.Session.State));
    }

    [Fact]
    public void A_late_take_corrects_the_miss_and_makes_the_pack_due_immediately()
    {
        using var rig = new CastRig(Visit());
        _ = Spawn(rig, StandInWorld.UstWcid);
        var mace = Spawn(rig, Mace);
        var state = rig.Session.State;
        var goals = Goals(rig, SalvageMode.On);
        var lines = new List<string>();
        MageLootItem[] items = [new(mace, "Mace", 1, 10, 1, Salvage: SalvageMode.On)];
        goals.Ledger.Plan(state, 1, items, [mace], lines.Add);
        goals.Ledger.Plan(state, 1, items, [mace], lines.Add);
        goals.Ledger.Close(1, "closed", lines.Add);
        Assert.Equal(1, goals.Ledger.Counts().Missed);
        goals.ReadAt = 10;
        Assert.False(goals.Due(11));
        goals.Ledger.PickedUp(state, mace, lines.Add);
        Assert.Equal(0, goals.Ledger.Counts().Missed);
        Assert.Equal(1, goals.Ledger.Counts().Queued);
        Assert.True(goals.Due(11));
        Assert.Equal(["eligible", "planned", "missed", "collected"], lines.Select(line => line.Split("status=")[1].Split(' ')[0]));
        Assert.True(rig.Session.Actions.Drop(mace, ActionSource.Automation).IsCompleted);
        Assert.True(state.Self.Inventory.Contains(mace));
    }

    [Fact]
    public void Field_salvage_uses_the_review_for_one_press_and_rechecks_live_holds()
    {
        using var rig = new CastRig(Visit());
        _ = Spawn(rig, StandInWorld.UstWcid);
        var rejected = Spawn(rig, HideLeggings);
        var upgrade = Spawn(rig, HideLeggings);
        var pinned = Spawn(rig, HideLeggings);
        var state = rig.Session.State;
        _ = Goals(rig, SalvageMode.On, ArmoredilloHide);
        SaleDesk.For(state).Packs.WearReview.UnionWith([rejected, upgrade, pinned]);
        Assert.Empty(SalvageRun.Candidates(state, Ground));
        var releases = new HashSet<uint> { rejected, pinned };
        Wardrobe.For(state).StatePins(new HashSet<uint> { pinned }, 1);
        var lines = new List<string>();
        var press = SalvageRun.Begin(state, Ground, rig.Session.Clock.Now, (line, _) => lines.Add(line), releases);
        Assert.NotNull(press);
        Assert.Equal(SalvageRunState.Done, Finish(rig, press));
        Assert.Empty(ArmourSetMemory.For(state).TakeSaid());
        Assert.False(state.Self.Inventory.Contains(rejected));
        Assert.True(state.Self.Inventory.Contains(upgrade));
        Assert.True(state.Self.Inventory.Contains(pinned));
        Wardrobe.For(state).StatePins(new HashSet<uint>(), 2);
        Assert.Empty(SalvageRun.Candidates(state, Ground));
        Assert.Null(GearKeepMemory.For(state).Plan);
        Assert.Empty(GearKeepMemory.For(state).Weighed);
    }

    [Fact]
    public void Without_an_Ust_or_with_salvage_off_the_sale_takes_the_item_as_before()
    {
        using var rig = new CastRig(Visit());
        var mace = Spawn(rig, Mace);
        var state = rig.Session.State;
        Assert.True(state.Objects.TryGet(mace, out var o));
        SaleAnswer Answer() => SaleVerdict.Of(mace, o!, false, SaleDesk.For(state).BookOn(Ground));

        var goals = Goals(rig, SalvageMode.On);
        Assert.Equal(PackAction.Sell, Answer().Action); // no Ust: nothing is held for her
        Assert.Null(SalvageRun.Begin(state, Ground, rig.Session.Clock.Now, static (_, _) => { }, now: true));
        Assert.True(goals.WantsUst(state));

        _ = Spawn(rig, StandInWorld.UstWcid);
        Assert.Equal((SalvageGoals.HeldRow, PackAction.Keep), (Answer().Rule, Answer().Action));
        Assert.False(goals.WantsUst(state));

        _ = Goals(rig, SalvageMode.Off);
        Assert.Equal(PackAction.Sell, Answer().Action);
    }

    [Fact]
    public void Her_Ust_is_never_sold_whatever_the_word_in_force()
    {
        using var rig = new CastRig(Visit());
        var ust = Spawn(rig, StandInWorld.UstWcid);
        var state = rig.Session.State;
        Assert.True(state.Objects.TryGet(ust, out var o));
        foreach (var mode in new[] { SalvageMode.Off, SalvageMode.Report, SalvageMode.On })
        {
            _ = Goals(rig, mode);
            var answer = SaleVerdict.Of(ust, o!, false, SaleDesk.For(state).BookOn(Ground));
            Assert.Equal(("salvage-ust", PackAction.Keep), (answer.Rule, answer.Action));
        }
    }

    [Theory]
    [InlineData(SalvageMode.On, 40, 39, SalvageMode.Off)]
    [InlineData(SalvageMode.On, 40, 40, SalvageMode.On)]
    [InlineData(SalvageMode.Report, 40, 0, SalvageMode.Off)] // a level not yet read
    [InlineData(SalvageMode.On, 1, 0, SalvageMode.On)]
    public void Salvage_is_in_force_from_her_level(SalvageMode word, int from, int level, SalvageMode inForce) => Assert.Equal(inForce, SalvageGoals.ModeAt(word, from, level));

    [Fact]
    public void In_report_mode_she_says_what_she_would_salvage_once_and_salvages_nothing()
    {
        using var rig = new CastRig(Visit());
        _ = Spawn(rig, StandInWorld.UstWcid);
        var mace = Spawn(rig, Mace);
        _ = Goals(rig, SalvageMode.Report);
        var lines = new List<string>();

        for (var i = 0; i < 2; i++)
        {
            Assert.Null(SalvageRun.Begin(rig.Session.State, Ground, rig.Session.Clock.Now, (line, _) => lines.Add(line), now: true));
        }

        var said = Assert.Single(lines);
        Assert.Contains("(salvage = report: nothing is salvaged)", said, StringComparison.Ordinal);
        Assert.True(rig.Session.State.Self.Inventory.Contains(mace));
    }

    [Fact]
    public void Report_mode_names_each_material_though_the_first_one_s_items_stay()
    {
        using var rig = new CastRig(Visit());
        _ = Spawn(rig, Mace);
        _ = Spawn(rig, HideLeggings);
        var goals = SalvageGoals.For(rig.Session.State);
        goals.State(SalvageMode.Report, new Dictionary<uint, SalvageWant> { [Oak] = new(8, 1), [ArmoredilloHide] = new(8, 1) });
        var lines = new List<string>();

        Assert.Null(SalvageRun.Begin(rig.Session.State, Ground, rig.Session.Clock.Now, (line, _) => lines.Add(line), now: true));

        Assert.Equal(2, lines.Count);
        Assert.Contains(lines, l => l.Contains("salvage: Oak:", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("salvage: Armoredillo Hide:", StringComparison.Ordinal));
    }
}
