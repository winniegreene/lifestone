using System.Text.Json;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Credentials;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Tests.Shared.Net;
using static Lifestone.Client.Tests.Session.AllegianceFixtures;

namespace Lifestone.Client.Tests.Session;

// WrenOffice is shared by the host process.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class WrenOfficeCollection
{
    public const string Name = "Wren workshop records";
}

[Collection(WrenOfficeCollection.Name)]
public sealed class WrenWorkshopTests : IDisposable
{
    // ACE RecipeManager, Craft broadcast in one-window.log at 2026-12-23 15:59:19.602 UTC.
    private const string Failure = "Wren the Blurry fails to apply the Peridot Salvage (workmanship 6.93) to the Gold Scalemail Bracers. The target is destroyed.";
    private readonly Records _desk = new();

    private sealed class Records : IWrenOfficeStorage
    {
        private readonly Dictionary<string, string> _values = [];
        public bool HasRun => true;
        public bool Exists(string key) => _values.ContainsKey(key);
        public string? Read(string key) => _values.GetValueOrDefault(key);
        public void Publish(string key, string value) => _values[key] = value;
    }

    public WrenWorkshopTests() => WrenOffice.Supply(_desk);
    public void Dispose() => WrenOffice.Supply(null);

    private static readonly WrenGreen Order = new(1, 2, 101, 31823, 6, 4, 201, 202, 0.99899, 0.99737);

    private static VendorRig PairedMage()
    {
        var rig = new VendorRig();
        rig.State.Self.Name = "Qwinnie";
        rig.State.Self.Qualities.Ints[PlayerQualities.LevelProperty] = 106;
        return rig;
    }

    private static uint FireBaton(VendorRig rig, int bonus, bool imbued = false, bool blunt = false)
    {
        var id = rig.NextGuid();
        rig.Arrive(id, blunt ? "Blunt Baton" : "Fire Baton", blunt ? 31821u : 31823u, SelfEquipJudge.CasterType, 1);
        rig.Put(id);
        rig.R.Server((p, s) => AceVendorWriters.IdentifyResponse(p, s, id, new AceAppraisal
        {
            Success = true,
            Ints = new Dictionary<uint, int> { [45] = blunt ? 4 : 16, [105] = 4, [179] = imbued ? (blunt ? 32 : 512) : 0 },
            Floats = new Dictionary<uint, double> { [AppraisalIds.ElementalDamageMod] = 1 + bonus / 100.0 }
        }));
        rig.Tick();
        return id;
    }

    [Fact]
    public void A_short_roster_does_not_protect_every_caster_in_the_sale()
    {
        var rig = PairedMage();
        var state = rig.State;
        var stored = WrenCasters.Rate(101, 31823, 16, 1, 9, 8, 7, 0)!;
        _desk.Publish("casters", JsonSerializer.Serialize(new[] { stored }));
        var held = Enumerable.Range(1, 45).Select(i => FireBaton(rig, i < 44 ? 4 : 6)).ToArray();
        var book = SaleDesk.For(state).BookOn(GroundCatalog.Get("tusker-armory"));
        Assert.Equal(held[^2..], held.Where(id => state.Objects.TryGet(id, out var item) && book.FireReserve(item)).ToArray());
        var find = WrenCasters.Rate(102, 31823, 16, 2, 7, 0, 0, 0)!;
        Assert.Equal(new[] { stored.Id, find.Id, held[^2] }, WrenCasters.Shortlist(state, [find]).Select(c => c.Id));
        _desk.Publish(WrenCasters.Attempt(VendorRig.Player, find.Id), "started");
        Assert.DoesNotContain(WrenCasters.Shortlist(state, [find]), c => c.Id == find.Id);
    }

    [Fact]
    public void A_workshop_only_pick_can_lose_its_place_at_sale()
    {
        MageLootItem Pick(uint id, string why) => new(id, "Baton", SelfEquipJudge.CasterType, 100, 1, KeepAside: why);
        var plan = new MageLootRules().Plan("Corpse of Tusker", "Qwinnie",
            [Pick(1, MageLootRules.FireReserve), Pick(2, MageLootRules.BludgeonReserve), Pick(3, "cantrip")],
            burden: 0, capacity: 20000, freeSlots: 50);
        Assert.Equal(3, plan.Kept.Count);
        Assert.Equal(3u, Assert.Single(plan.KeptAsideGuids));
    }

    [Fact]
    public void Obsolete_casters_stay_registered_until_each_return_is_confirmed()
    {
        var rig = PairedMage();
        var old = new WrenCasters.Candidate(101, 31823, 8, 2, 9, 8, 0, 2000);
        var other = old with { Id = 102, Work = 5 };
        _desk.Publish("casters", JsonSerializer.Serialize(new[] { old, other }));
        _desk.Publish("caster-pack", "2");
        using var visit = WrenCasters.Deposit(new J3aView(rig.R), 2, GroundCatalog.Get("tusker-armory")).GetEnumerator();
        Assert.True(visit.MoveNext());
        Assert.Equal($"{VendorRig.Player} 101 return", _desk.Read("job"));
        Assert.Equal(2, WrenCasters.Roster().Count);
        rig.Arrive(101, "Fire Baton", 31823, SelfEquipJudge.CasterType, 1);
        rig.Put(101);
        rig.Tick();
        Assert.True(visit.MoveNext());
        Assert.Equal($"{VendorRig.Player} 102 return", _desk.Read("job"));
        rig.Tick(11);
        Assert.False(visit.MoveNext());
        Assert.Equal(other, Assert.Single(WrenCasters.Roster()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Peridot_beats_a_duplicate_rend_but_leaves_first_coverage_first(bool alreadyRends)
    {
        var rig = PairedMage();
        FireBaton(rig, 6, alreadyRends);
        var next = WrenCasters.Rate(101, 31823, 16, 4, 7, 9, 7, 0)!;
        _desk.Publish("casters", JsonSerializer.Serialize(new[] { next }));
        _desk.Publish("fire-next", "101");
        var id = rig.NextGuid();
        rig.Own(id, "Bracers", VendorRig.ArmorType, 1);
        rig.R.Server((p, s) => AceVendorWriters.IdentifyResponse(p, s, id,
            new AceAppraisal { Success = true, Ints = new Dictionary<uint, int> { [AppraisalIds.ArmorLevel] = 20, [AppraisalIds.Workmanship] = 5 } }));
        rig.Tick();
        var piece = new OwnedArmour(new GearCandidate(id, "Bracers", VendorRig.ArmorType, 1, 1, 1, null), ArmourPlace.Pack);
        GearKeepMemory.For(rig.State).Plan = new GearKeepPlan(
            [new GearKeepPiece(piece, true, GearKeepReason.Spare, 1, "", GearLetGo.Worth, 1, "spare") { Peridot = new("now", 2, 5) }], "", [], report: false);
        _desk.Publish("offer", "spare 369 7.05");
        using var visit = WrenWorkshop.Service(new J3aView(rig.R), VendorRig.Thelnoth, true).GetEnumerator();
        Assert.True(visit.MoveNext());
        Assert.Equal(alreadyRends ? $"{VendorRig.Player} {id} spare" : $"{VendorRig.Player} 101 fire", _desk.Read("job"));
    }

    [Fact]
    public void A_new_white_sapphire_delivery_can_get_its_offer_before_a_fire_job_wins_the_visit()
    {
        var rig = new VendorRig();
        var session = new J3aView(rig.R);
        var blunt = WrenCasters.Rate(101, 29260, 4, 3, 4, 9, 7, 0)!;
        var fire = WrenCasters.Rate(102, 31823, 16, 4, 7, 9, 7, 0)!;
        _desk.Publish("casters", System.Text.Json.JsonSerializer.Serialize(new[] { blunt, fire }));
        _desk.Publish("fire-next", "102");
        Assert.Empty(WrenWorkshop.AwaitFirstBludgeonOffer(session, gaveWhite: true));
        foreach (var (wcid, element) in new[] { (31821u, 4), (31823u, 16) })
        {
            var id = rig.NextGuid();
            rig.Arrive(id, "Backup", wcid, SelfEquipJudge.CasterType, 1);
            rig.Put(id);
            rig.R.Server((p, s) => AceVendorWriters.IdentifyResponse(p, s, id, new AceAppraisal
            {
                Success = true, Ints = new Dictionary<uint, int> { [45] = element }
            }));
            rig.Tick();
        }

        Assert.Equal(fire, WrenCasters.Requested(rig.State));
        Assert.Empty(WrenWorkshop.AwaitFirstBludgeonOffer(session, gaveWhite: false));
        using var wait = WrenWorkshop.AwaitFirstBludgeonOffer(session, gaveWhite: true).GetEnumerator();
        Assert.True(wait.MoveNext());
        _desk.Publish("bludgeon-next", "101");
        rig.Tick(0.2);
        Assert.False(wait.MoveNext());
        Assert.Equal(blunt, WrenCasters.Requested(rig.State));
        Assert.Null(_desk.Read("job"));

        _desk.Publish("bludgeon-next", "0");
        _desk.Publish("bags", WrenWorkshop.Manifest([Bag(301, "White Sapphire")]));
        using var timeout = WrenWorkshop.AwaitFirstBludgeonOffer(session, gaveWhite: false).GetEnumerator();
        Assert.True(timeout.MoveNext());
        rig.Tick(2.1);
        Assert.False(timeout.MoveNext());
        _desk.Publish("job", "1 102 fire");
        Assert.Empty(WrenWorkshop.AwaitFirstBludgeonOffer(session, gaveWhite: true));
    }

    [Fact]
    public void Blunt_offers_need_a_blunt_backup_and_never_hijack_a_fire_job()
    {
        var rig = new VendorRig();
        var blunt = WrenCasters.Rate(101, 31821, 4, 5, 4, 6, 7, 0)!;
        var fire = WrenCasters.Rate(102, 31823, 16, 5, 6, 8, 6, 1)!;
        _desk.Publish("casters", System.Text.Json.JsonSerializer.Serialize(new[] { blunt, fire }));
        _desk.Publish("bludgeon-next", "101");
        _desk.Publish("fire-next", "102");
        Assert.Null(WrenCasters.Requested(rig.State));
        void Backup(uint wcid, int element)
        {
            var id = rig.NextGuid();
            rig.Arrive(id, "Spare", wcid, SelfEquipJudge.CasterType, 1);
            rig.Put(id);
            rig.R.Server((p, s) => AceVendorWriters.IdentifyResponse(p, s, id, new AceAppraisal
            {
                Success = true, Ints = new Dictionary<uint, int> { [45] = element }
            }));
            rig.Tick();
        }
        Backup(31823, 16);
        Assert.Equal(fire, WrenCasters.Requested(rig.State));
        Backup(31821, 4);
        Assert.Equal(blunt, WrenCasters.Requested(rig.State));
        _desk.Publish("bludgeon-next", "102");
        _desk.Publish("fire-next", "101");
        Assert.Null(WrenCasters.Requested(rig.State));
        var face = SelfEquipTests.Appraised(101, new() { [45] = 4 });
        Assert.True(WrenCasters.Matches(blunt, 4, face));
        Assert.False(WrenCasters.Matches(blunt, 16, face));
        Assert.False(WrenCasters.Matches(fire, 16, face));
    }

    [Fact]
    public void White_sapphire_needs_bludgeon_rending_and_green_then_verifies_bludgeon_damage()
    {
        static Appraisal Face(int slot, int effect, double mod) => SelfEquipTests.Appraised(101,
            new() { [45] = 4, [105] = 5, [171] = slot, [179] = effect }, new() { [152] = mod });
        var first = new WrenHistory.Roll(DateTimeOffset.UnixEpoch, 101, "Blunt Baton", 5, "White Sapphire",
            7, 420, 0.32, "unconfirmed", AutoWcid: 31821);
        Assert.True(WrenHistory.Begin(1, first));
        WrenHistory.Resolve(1, 101, false, Face(1, 512, 1.04));
        Assert.Equal("unconfirmed", WrenHistory.Read(1)![0].Outcome);
        WrenHistory.Resolve(1, 101, false, Face(1, 32, 1.04));
        Assert.Equal("success", WrenHistory.Read(1)![0].Outcome);
        Assert.False(WrenHistory.CanFollow(1, 101, 5, 2));
        var green = first with { Slot = 2, Material = "Green Garnet", Chance = 0.999, ExpectedBludgeon = 5 };
        Assert.False(WrenHistory.Begin(1, green with { ExpectedBludgeon = null, ExpectedFire = 5 }));
        Assert.True(WrenHistory.Begin(1, green));
        WrenHistory.Resolve(1, 101, false, Face(2, 512, 1.05));
        WrenHistory.Resolve(1, 101, false, Face(2, 32, 1.04));
        Assert.Equal("unconfirmed", WrenHistory.Read(1)![1].Outcome);
        WrenHistory.Resolve(1, 101, false, Face(2, 32, 1.05));
        Assert.Equal("success", WrenHistory.Read(1)![1].Outcome);
    }
    private static WrenStorage.Bag Bag(uint id, string name, float work = 8) =>
        new(id, SalvageMaterials.ByName(name)!, work);

    private static WrenCasterReview Preview(WrenCasters.Candidate c, int skill, WrenStorage.Bag[] bags,
        WrenFollowups.Casting? terms = null, int level = 1, params uint[] others)
    {
        var face = SelfEquipTests.Appraised(c.Id,
            new() { [45] = (int)c.Element, [105] = c.Work, [158] = 7, [160] = level },
            new() { [152] = 1 + c.Bonus / 100.0, [144] = c.Mana / 100.0 });
        terms ??= new WrenFollowups.Casting(VendorRig.Player, c.Id, 250, 30, 250, 1.4, 0.05) { Review = Guid.NewGuid() };
        return WrenCasterReview.Create(terms, c, face, skill, bags, others);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Duplicate_rend_must_beat_the_best_usable_caster_for_its_element_after_safe_tinks(bool blunt)
    {
        var rig = PairedMage();
        var ground = GroundCatalog.Get("tusker-armory");
        var spare = WrenCasters.Rate(101, blunt ? 31821u : 31823u, blunt ? 4 : 16, 4, 6, 0, 0, 0)!;
        WrenStorage.Bag[] two = [Bag(201, "Green Garnet", 5), Bag(202, "Green Garnet")];
        var bare = Preview(spare, 414, []);
        Assert.False(bare.Approve(rig.State, spare, ground, out _)); // still needs a backup
        FireBaton(rig, 10, true, !blunt);
        FireBaton(rig, 7, false, blunt);
        Assert.True(bare.Approve(rig.State, spare, ground, out _)); // missing rend bypasses the score
        FireBaton(rig, 5, true, blunt);
        FireBaton(rig, 7, true, blunt);
        Assert.False(bare.Approve(rig.State, spare, ground, out _));
        Assert.False(Preview(spare, 100, two).Approve(rig.State, spare, ground, out _));
        Assert.False(Preview(spare, 414, [two[0]]).Approve(rig.State, spare, ground, out _)); // tie
        var ready = Preview(spare, 414, two);
        Assert.Equal(2, ready.Green);
        Assert.True(ready.Survival >= 0.95);
        Assert.True(WarFactor.Rends(ready.Project(spare.Element), spare.Element));
        Assert.False(Preview(spare, 414, two, level: 120).Approve(rig.State, spare, ground, out _));
        Assert.True(ready.Approve(rig.State, spare, ground, out var reason), reason);
    }

    [Fact]
    public void Preview_counts_one_worthwhile_opal_and_excludes_reserved_green_bags()
    {
        var c = WrenCasters.Rate(102, 31823, 16, 4, 6, 0, 7, 0)!;
        var available = WrenFollowups.Available([Bag(201, "Green Garnet"), Bag(202, "Green Garnet"),
            Bag(203, "Opal"), Bag(204, "Opal"), Bag(205, "Green Garnet")], Order, [], c.Id);
        var preview = Preview(c, 414, available.ToArray());
        var projected = preview.Project(c.Element);
        Assert.Equal(3, projected.Int(171));
        Assert.Equal(7, WrenGreen.Bonus(projected, CasterFold.None));
        Assert.Equal(8, WrenFollowups.ManaBonus(projected));
    }

    [Fact]
    public void Visit_rejects_a_duplicate_then_authorizes_only_the_fresh_runner_up_preview()
    {
        var rig = PairedMage();
        FireBaton(rig, 8, true);
        var first = WrenCasters.Rate(101, 31823, 16, 4, 7, 9, 0, 0)!;
        var second = WrenCasters.Rate(102, 31823, 16, 4, 9, 0, 0, 0)!;
        _desk.Publish("casters", JsonSerializer.Serialize(new[] { first, second }));
        _desk.Publish("fire-next", "101");
        using var visit = WrenWorkshop.Service(new J3aView(rig.R), VendorRig.Thelnoth, true,
            ground: GroundCatalog.Get("tusker-armory")).GetEnumerator();
        Assert.True(visit.MoveNext());
        var terms = WrenFollowups.ReadCasting(VendorRig.Player, first.Id, first.Element)!;
        var skip = Preview(first, 414, [], terms, 1, second.Id);
        _desk.Publish(WrenCasterReview.Proposal, JsonSerializer.Serialize(skip));
        Assert.Null(WrenCasterReview.Read(Guid.NewGuid(), first.Id));
        Assert.Null(WrenCasterReview.Read(terms.Review, second.Id));
        rig.Tick(2);
        Assert.True(visit.MoveNext());
        Assert.Null(_desk.Read(WrenCasterReview.Approval));
        Assert.Null(_desk.Read(WrenCasters.Attempt(VendorRig.Player, first.Id)));
        Assert.Equal($"{VendorRig.Player} 102 fire", _desk.Read("job"));
        var accept = Preview(second, 414, [], WrenFollowups.ReadCasting(VendorRig.Player, second.Id, second.Element)!);
        _desk.Publish(WrenCasterReview.Proposal, JsonSerializer.Serialize(accept));
        rig.Tick(2);
        Assert.True(visit.MoveNext());
        Assert.Equal(accept.Ticket.ToString(), _desk.Read(WrenCasterReview.Approval));
    }

    [Theory]
    [InlineData(1, 9)]
    [InlineData(3, 5)]
    [InlineData(5, 3)]
    [InlineData(6, 2)]
    [InlineData(8, 1)]
    [InlineData(10, 0)]
    public void Auto_depth_counts_the_imbue_and_compares_every_remaining_slot(int work, int depth)
    {
        var bags = Enumerable.Range(1, 12).Select(i => Bag((uint)i, "Green Garnet"));
        var plan = WrenFollowups.Choose(bags, 411, work, 1, 1, null, 4, 7, null);
        Assert.Equal(depth, plan?.Count ?? 0);
        if (plan != null) Assert.True(plan.Survival >= 0.95 && plan.Expected > 1);
    }

    [Fact]
    public void Five_percent_is_the_total_loss_budget_and_steel_can_justify_more_risk_than_a_damage_point()
    {
        var bags = Enumerable.Range(1, 9).Select(i => Bag((uint)i, "Steel"));
        var steel = WrenFollowups.Choose(bags, 411, 6, 1, 1, 200, null, 0, null)!;
        Assert.Equal(3, steel.Count);
        Assert.InRange(steel.Survival, 0.95, 0.99);
        var chance = WrenFollowups.Chance(411, 6, 8, 3, "Steel");
        var threshold = 0.95 / chance;
        Assert.NotNull(WrenFollowups.Choose(bags, 411, 6, 2, threshold + 1e-8, 220, null, 0, null));
        Assert.Null(WrenFollowups.Choose(bags, 411, 6, 2, threshold - 1e-8, 220, null, 0, null));
    }

    [Fact]
    public void Auto_uses_real_bags_and_the_whole_series_risk_even_after_returning_to_the_planner()
    {
        var first = Bag(201, "Green Garnet", 170f / 21);
        var second = Bag(202, "Green Garnet", 8.25f);
        var plan = WrenFollowups.Choose([second, first, first, Bag(203, "Steel"), Bag(204, "Green Garnet", 3.99f)],
            411, 6, 1, 1, null, 4, 7, null)!;
        Assert.Equal(2, plan.Count);
        Assert.Equal(first, plan.First);
        var last = WrenFollowups.Choose([second], 411, 6, 2, plan.Chance, null, 5, 7, null)!;
        Assert.Equal(1, last.Count);
        Assert.Equal(plan.Survival, last.Survival, 10);
        Assert.NotNull(WrenFollowups.Choose([second], 411, 6, 2, 0.991, null, 5, 7, null));
        Assert.Null(WrenFollowups.Choose([second], 411, 6, 2, 0.951, null, 5, 7, null));
        Assert.Null(WrenFollowups.Choose([second], 411, 6, 1, 1, null, null, 7, null));
        Assert.Null(WrenFollowups.Choose([second], 411, 6, 10, 1, null, 4, 7, null));
        // The risk cap alone is insufficient when the marginal gain is small.
        Assert.Null(WrenFollowups.Choose([first], 335, 6, 1, 1, null, 8, 7, null));
    }

    [Fact]
    public void Paired_collection_reopens_only_the_tier_Wren_consumed()
    {
        var rig = new VendorRig();
        rig.State.Self.Name = "Qwinnie";
        var goals = SalvageGoals.For(rig.State);
        goals.State(SalvageMode.On, new Dictionary<uint, SalvageWant> { [23] = new(8, 1, 1), [47] = new(4, 9) });
        var high = Bag(101, "Green Garnet", 8.01f);
        var low = Bag(102, "Green Garnet", 6.9f);
        _desk.Publish("bags", WrenWorkshop.Manifest([high, low]));
        Assert.False(goals.Open(rig.State, 23));
        Assert.True(goals.Takes(rig.State, 47, 4));
        Assert.False(goals.Takes(rig.State, 47, 3));
        _desk.Publish("bags", WrenWorkshop.Manifest([high]));
        Assert.True(goals.Takes(rig.State, 23, 4));
        Assert.False(goals.Takes(rig.State, 23, 8));
        _desk.Publish("bags", WrenWorkshop.Manifest([low]));
        Assert.False(goals.Takes(rig.State, 23, 7));
        Assert.True(goals.Takes(rig.State, 23, 8));
    }

    [Fact]
    public void Easy_roll_saves_the_premium_bag_but_a_harder_roll_spends_it()
    {
        var lower = Bag(1, "Green Garnet", 4);
        var higher = Bag(2, "Green Garnet", 8);
        var spare = Bag(3, "Green Garnet", 8);
        var plan = WrenFollowups.Choose([higher, spare, lower], 412, 6, 1, 1, null, 4, 0, null)!;
        Assert.Equal(2, plan.Count);
        Assert.Equal(lower, plan.First);
        Assert.InRange(plan.Survival, 0.9947, 0.9949);
        var last = WrenFollowups.Choose([lower, higher], 412, 6, 2, plan.Chance, null, 5, 0, null)!;
        Assert.Equal(higher, last.First);
        Assert.Equal(plan.Survival, last.Survival, 10);
        Assert.Null(WrenFollowups.Choose([lower], 412, 6, 2, 0.955, null, 5, 0, null));
        Assert.Equal(lower, WrenFollowups.Choose([lower], 412, 6, 1, 1, null, 4, 0, null)?.First);
        Assert.Equal(1u, WrenFollowups.Choose([Bag(1, "Steel", 6.5f), Bag(2, "Steel", 9)],
            450, 5, 1, 1, 200, null, 0, null)?.First.Guid);
    }

    [Fact]
    public void An_outstanding_explicit_order_reserves_its_bags_and_one_opal_is_enough_per_caster()
    {
        WrenStorage.Bag[] bags = [Bag(201, "Green Garnet"), Bag(202, "Green Garnet"), Bag(203, "Green Garnet"), Bag(204, "Opal")];
        var opal = new WrenHistory.Roll(DateTimeOffset.UnixEpoch, 102, "Staff", 4, "Opal", 8, 411, 0.999, "success", Slot: 2);
        var last = opal with { Target = Order.Target, Material = "Green Garnet", Slot = 3 };
        Assert.Equal(203u, Assert.Single(WrenFollowups.Available(bags, Order, [opal], 102)).Guid);
        Assert.Equal(2, WrenFollowups.Available(bags, Order, [opal], 103).Count());
        Assert.Equal(3, WrenFollowups.Available(bags, Order, [opal, last], 102).Count());
    }

    [Fact]
    public void Only_one_opal_is_valued_and_only_with_real_cast_savings()
    {
        var spell = new WrenFollowups.Casting(1, 101, 250, 30, 250, 1.4, 0.05);
        WrenStorage.Bag[] bags = [Bag(1, "Opal"), Bag(2, "Opal"), Bag(3, "Steel")];
        Assert.True(spell.OpalFactor(7) > 1);
        Assert.Null(WrenFollowups.Choose([Bag(4, "Opal", 7)], 500, 4, 1, 1, null, null, 7, spell));
        Assert.Null(WrenFollowups.Choose(bags, 500, 4, 1, 1, null, null, 7, null));
        Assert.Null(WrenFollowups.Choose(bags, 500, 4, 1, 1, null, null, 7, spell with { Skill = 0 }));
        var plan = WrenFollowups.Choose(bags, 500, 4, 1, 1, null, null, 7, spell)!;
        Assert.Equal(1, plan.Count);
        Assert.Equal("Opal", plan.First.Material.Name);
        Assert.Equal(2, WrenFollowups.Choose([.. bags, Bag(4, "Green Garnet")], 500, 4, 1, 1, null, 4, 7, spell)?.Count);
        Assert.Equal("Steel", WrenFollowups.Choose(bags, 500, 4, 1, 1, 200, null, 0, null)?.First.Material.Name);
    }

    [Fact]
    public void Steel_requires_enchantable_armor_and_proof_of_the_intrinsic_level_change()
    {
        static Appraisal Armor(int level, int count, int resist = 0) => SelfEquipTests.Appraised(101,
            new() { [28] = level, [105] = 5, [171] = count, [179] = 1024, [36] = resist });
        Assert.True(WrenFollowups.SteelTarget(2, 0, Armor(200, 1)));
        Assert.True(WrenFollowups.SteelTarget(4, 0x20, Armor(200, 1)));
        Assert.False(WrenFollowups.SteelTarget(4, 0x21, Armor(200, 1)));
        Assert.False(WrenFollowups.SteelTarget(2, 0, Armor(200, 1, 9999)));
        var imbue = new WrenHistory.Roll(DateTimeOffset.UnixEpoch, 101, "Sleeves", 5, "Peridot", 7, 401,
            0.31, "unconfirmed", AutoWcid: 42);
        var steel = imbue with { Material = "Steel", BagWork = 8, Slot = 2, ExpectedArmor = 220, Chance = 0.995 };
        Assert.True(WrenHistory.Begin(1, imbue));
        Assert.False(WrenHistory.Begin(1, steel));
        WrenHistory.Resolve(1, 101, false, Armor(200, 1));
        Assert.False(WrenHistory.Begin(1, steel with { AutoWcid = 43 }));
        Assert.False(WrenHistory.Begin(1, steel with { Material = "Green Garnet", ExpectedFire = 5 }));
        Assert.True(WrenHistory.Begin(1, steel));
        WrenHistory.Resolve(1, 101, false, Armor(200, 2));
        Assert.Equal("unconfirmed", WrenHistory.Read(1)![1].Outcome);
        WrenHistory.Resolve(1, 101, false, Armor(220, 2));
        Assert.Equal("success", WrenHistory.Read(1)![1].Outcome);
        Assert.False(WrenHistory.Begin(1, steel with { Slot = 3, ExpectedArmor = 240, Chance = 0.954 }));
        Assert.True(WrenHistory.Begin(1, steel with { Slot = 3, ExpectedArmor = 240, Chance = 0.955 }));
        WrenHistory.Resolve(1, 101, true);
        Assert.False(WrenHistory.Begin(1, steel with { Slot = 4, ExpectedArmor = 260, Chance = 0.999 }));
    }

    [Fact]
    public void Mixed_caster_history_is_replay_safe_and_legacy_and_worn_jobs_are_excluded()
    {
        var original = new WrenHistory.Roll(DateTimeOffset.UnixEpoch, 101, "Baton", 6, "Red Garnet", 7, 449,
            0.33, "success", AutoWcid: 31823);
        Assert.Equal(1, WrenHistory.Survival([original], 31823, 6, 1, true));
        Assert.Equal(0, WrenHistory.Survival([original with { AutoWcid = 0 }], 31823, 6, 1, true));
        Assert.Equal(0, WrenHistory.Survival([original with { Material = "Foolproof Peridot" }], 31823, 6, 1, false));
        Assert.True(WrenHistory.Begin(1, original));
        var opal = original with { Material = "Opal", Outcome = "unconfirmed", Slot = 2, ExpectedMana = 8, Chance = 0.998 };
        Assert.True(WrenHistory.Begin(1, opal));
        WrenHistory.Resolve(1, 101, false, Baton(2, 1.04));
        Assert.Equal("unconfirmed", WrenHistory.Read(1)![1].Outcome);
        WrenHistory.Resolve(1, 101, false, SelfEquipTests.Appraised(101,
            new() { [105] = 6, [171] = 2, [179] = 512 }, new() { [144] = 0.08 }));
        Assert.Equal("success", WrenHistory.Read(1)![1].Outcome);
        Assert.False(WrenHistory.Begin(1, opal with { Slot = 3, ExpectedMana = 9 }));
        var green = opal with { Slot = 3, Material = "Green Garnet", ExpectedFire = 5, ExpectedMana = null };
        Assert.True(WrenHistory.Begin(1, green));
        WrenHistory.Resolve(1, 101, false, Baton(3, 1.05));
        Assert.False(WrenHistory.Begin(1, green));
        Assert.True(WrenHistory.Begin(1, green with { Slot = 4, ExpectedFire = 6 }));
    }
    private static Appraisal Baton(int count, double bonus, int effect = 512) =>
        SelfEquipTests.Appraised(101, new() { [45] = 16, [105] = 6, [171] = count, [179] = effect },
            new() { [AppraisalIds.ElementalDamageMod] = bonus });

    [Fact]
    public void Green_order_is_bound_to_the_pair_and_exact_bags_in_sequence()
    {
        void Publish(WrenGreen order) => _desk.Publish("green-1", System.Text.Json.JsonSerializer.Serialize(order));
        Assert.Null(WrenGreen.Read(1, 2));
        _desk.Publish("green-1", "{");
        Assert.Null(WrenGreen.Read(1, 2));
        Publish(Order with { SecondBag = 201 });
        Assert.Null(WrenGreen.Read(1, 2));
        Publish(Order with { FirstFloor = 0 });
        Assert.Null(WrenGreen.Read(1, 2));
        Publish(Order);
        Assert.Equal(Order, WrenGreen.Read(1, 2));
        Assert.Null(WrenGreen.Read(1, 3));
        Assert.Null(WrenGreen.Read(2, 2));
        Assert.False(Order.Supplied("23 201\n33 202", 2));
        Assert.False(Order.Supplied("23 202", 2));
        Assert.True(Order.Supplied("23 202\n23 201", 2));
        Assert.True(Order.Supplied("23 202", 3));
        Assert.True(Order.Supplied("23 201 8.1\n23 202 8.25", 2));
        Assert.False(Order.Supplied("23 202", 4));
    }

    [Fact]
    public void Qwinnie_passes_the_named_imbued_caster_to_her_patron_and_reappraises_the_return()
    {
        var rig = new VendorRig();
        var session = new J3aView(rig.R);
        var id = rig.NextGuid();
        rig.State.Self.Name = "Qwinnie";
        rig.State.Allegiance = Profile(new AllegianceProfileMsg(2, 0, Hierarchy("",
            new AllegianceNodeRecord(0, Record(MonarchId, TestAccounts.WrenCharacter)),
            new AllegianceNodeRecord(MonarchId, Record(VendorRig.Player, "Qwinnie")))));
        rig.Place(MonarchId, TestAccounts.WrenCharacter, 12, 20);
        void Receive()
        {
            rig.Arrive(id, "Fire Baton", Order.Wcid, SelfEquipJudge.CasterType, 1);
            rig.Put(id);
            rig.Tick();
        }
        Receive();
        var order = Order with { Owner = VendorRig.Player, Wren = MonarchId, Target = id };
        _desk.Publish($"green-{order.Owner}", System.Text.Json.JsonSerializer.Serialize(order));
        _desk.Publish("bags", "23 201\n23 202");
        Assert.True(WrenHistory.Begin(order.Owner, new(DateTimeOffset.UnixEpoch, id, "Baton", 6, "Red Garnet", 7, 449, 0.33, "success")));
        _desk.Publish(WrenCasters.Attempt(order.Owner, id), "started");
        using var visit = WrenWorkshop.Service(session, MonarchId, true).GetEnumerator();
        Assert.True(visit.MoveNext());
        Assert.Equal(ActionKind.Identify, visit.Current?.Kind);
        rig.Tick();
        rig.R.Server((p, s) => AceVendorWriters.IdentifyResponse(p, s, id, new AceAppraisal
        {
            Success = true,
            Ints = new Dictionary<uint, int> { [45] = 16, [105] = 6, [171] = 1, [179] = 512 },
            Floats = new Dictionary<uint, double> { [AppraisalIds.ElementalDamageMod] = 1.04 },
        }));
        rig.Tick();
        Assert.True(visit.MoveNext());
        Assert.Equal(ActionKind.Give, visit.Current?.Kind);
        Assert.Equal($"{order.Owner} {id} green", _desk.Read("job"));
        rig.Remove(id);
        rig.Tick();
        Assert.True(visit.MoveNext());
        Assert.Null(visit.Current);
        Receive();
        Assert.True(visit.MoveNext());
        Assert.Equal(ActionKind.Identify, visit.Current?.Kind);
        Assert.False(visit.MoveNext());
        Assert.Equal("", _desk.Read("job"));
    }

    [Fact]
    public void Green_odds_use_ACE_ordinary_rolls_and_the_imbue_already_counts()
    {
        // RecipeManager.GetTinkerChance, recipe 5202. Difficulty 181, then 213.
        Assert.Equal(0.998993, WrenGreen.Chance(411, 6, 170f / 21, 2), 6);
        Assert.Equal(0.997375, WrenGreen.Chance(411, 6, 8.25f, 3), 6);
        Assert.True(WrenGreen.Chance(410, 6, 170f / 21, 2) < Order.FirstFloor);
        Assert.True(WrenGreen.Chance(410, 6, 8.25f, 3) < Order.SecondFloor);
        Assert.Equal(0, WrenGreen.Chance(500, 6, 9, 4));
        Assert.Equal(0, WrenGreen.Chance(500, 6, float.NaN, 2));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_a_confirmed_bonus_and_tink_count_unlock_the_next_green_after_resume(bool destroyed)
    {
        var initial = Baton(1, 1.04);
        Assert.Equal(0, Order.Next(initial, CasterFold.None));
        // The pre-upgrade history has no slot field.
        _desk.Publish("tinkers-1", """[{"target":101,"item":"Baton","item_work":6,"material":"Red Garnet","outcome":"success"}]""");
        Assert.Equal(2, Order.Next(initial, CasterFold.None));
        Assert.Equal(0, Order.Next(Baton(1, 1.04, 0), CasterFold.None));
        Assert.Equal(0, Order.Next(Baton(1, 1.05), CasterFold.None));
        Assert.Equal(0, Order.Next(Baton(2, 1.05), CasterFold.None));
        Assert.Equal(0, (Order with { Target = 102 }).Next(initial, CasterFold.None));
        var second = new WrenHistory.Roll(DateTimeOffset.UnixEpoch, 101, "Baton", 6, "Green Garnet", 8.1f,
            411, 0.999, "unconfirmed", Slot: 2, ExpectedFire: 5);
        var third = second with { Slot = 3, ExpectedFire = 6 };
        Assert.False(WrenHistory.Begin(1, third));
        Assert.True(WrenHistory.Begin(1, second));
        WrenOffice.Supply(null);
        WrenOffice.Supply(_desk);
        Assert.False(WrenHistory.Begin(1, second));
        Assert.Equal(0, Order.Next(initial, CasterFold.None));
        WrenHistory.Resolve(1, 101, false, initial);
        WrenHistory.Resolve(1, 101, false, Baton(2, 1.04));
        WrenHistory.Resolve(1, 101, false, Baton(2, 1.05, 0));
        Assert.False(WrenHistory.Begin(1, third));
        WrenHistory.Resolve(1, 101, destroyed, Baton(2, 1.05));
        if (destroyed)
        {
            Assert.False(WrenHistory.Begin(1, third));
            Assert.Equal(["success", "destroyed"], WrenHistory.Read(1)!.Select(r => r.Outcome));
            return;
        }
        Assert.Equal(3, Order.Next(Baton(2, 1.05), CasterFold.None));
        Assert.True(WrenHistory.Begin(1, third));
        WrenHistory.Resolve(1, 101, false, Baton(3, 1.06));
        Assert.False(WrenHistory.Begin(1, third));
        Assert.False(WrenHistory.Begin(1, third with { Slot = 4 }));
        Assert.Equal(0, Order.Next(Baton(3, 1.06), CasterFold.None));
        Assert.Equal([1, 2, 3], WrenHistory.Read(1)!.Select(r => r.Slot));
        Assert.All(WrenHistory.Read(1)!, r => Assert.Equal("success", r.Outcome));
    }

    [Theory]
    [InlineData("Peridot", 0x400)]
    [InlineData("Foolproof Peridot", 0x400)]
    [InlineData("Red Garnet", 0x200)]
    public void History_survives_resume_and_needs_evidence_of_the_right_imbue(string material, int effect)
    {
        var roll = new WrenHistory.Roll(DateTimeOffset.UnixEpoch, 101, "Item", 6, material, 7.05f, 414, 0.32, "unconfirmed");
        Assert.True(WrenHistory.Begin(1, roll));
        WrenOffice.Supply(null);
        WrenOffice.Supply(_desk);
        Assert.False(WrenHistory.Begin(1, roll));
        Assert.Empty(WrenHistory.Read(2)!);
        WrenHistory.Resolve(1, 101, false, SelfEquipTests.Appraised(102, new() { [179] = effect }));
        WrenHistory.Resolve(1, 101, false, SelfEquipTests.Appraised(101, new() { [179] = 0 }));
        Assert.Equal(roll, Assert.Single(WrenHistory.Read(1)!));
        WrenHistory.Resolve(1, 101, false, SelfEquipTests.Appraised(101, new() { [179] = effect }));
        WrenHistory.Resolve(1, 101, true);
        Assert.True(WrenHistory.Begin(1, roll with { Target = 102 }));
        WrenHistory.Resolve(1, 102, true);
        Assert.Equal(["success", "destroyed"], WrenHistory.Read(1)!.Select(r => r.Outcome));
        using var stream = new MemoryStream();
        using (var writer = new System.Text.Json.Utf8JsonWriter(stream)) WrenHistory.WriteStatus(writer, 1);
        using var doc = System.Text.Json.JsonDocument.Parse(stream.ToArray());
        var first = doc.RootElement[0];
        Assert.Equal(414, first.GetProperty("skill").GetInt32());
        Assert.Equal(0.32, first.GetProperty("chance").GetDouble());
        Assert.Equal(7.05f, first.GetProperty("bag_work").GetSingle());
    }

    [Fact]
    public void An_unreadable_history_is_preserved()
    {
        _desk.Publish("tinkers-1", "{");
        Assert.False(WrenHistory.Begin(1, new(DateTimeOffset.UnixEpoch, 101, "Helm", 6, "Peridot", 7, 415, 0.32, "unconfirmed")));
        Assert.Equal("{", _desk.Read("tinkers-1"));
    }

    [Theory]
    [InlineData("bank wins")]
    [InlineData("pack wins")]
    [InlineData("no receipt")]
    [InlineData("wrong item")]
    [InlineData("changed stats")]
    [InlineData("attempted")]
    [InlineData("job changed")]
    [InlineData("released")]
    [InlineData("reach only")]
    [InlineData("high work")]
    [InlineData("dark")]
    public void Only_the_winning_verified_bank_spare_goes_to_Wren(string scenario)
    {
        var rig = PairedMage();
        var state = rig.State;
        state.Policy = Policies.Climber();
        state.Allegiance = Profile(new AllegianceProfileMsg(2, 0, Hierarchy("",
            new AllegianceNodeRecord(0, Record(MonarchId, TestAccounts.WrenCharacter)),
            new AllegianceNodeRecord(MonarchId, Record(VendorRig.Player, "Qwinnie")))));
        rig.Place(MonarchId, TestAccounts.WrenCharacter, 12, 20);
        _desk.Publish("ready", $"{MonarchId}");
        _desk.Publish("offer", "spare 409 7.41");
        OutfitScoreDesk.For(state).Arm(GearJudgeMode.On, NullLogSink.Instance, () => 0, GearJudgeMode.On, GearJudgeMode.On);
        var id = rig.NextGuid();
        var local = rig.NextGuid();
        void Receive(uint guid, uint wcid)
        {
            rig.Arrive(guid, "Bracers", wcid, VendorRig.ArmorType, 1, validLocations: 1, priority: 1);
            rig.Put(guid);
            rig.Tick();
        }
        void Identify(uint guid, int armor)
        {
            rig.R.Server((p, s) => AceVendorWriters.IdentifyResponse(p, s, guid, new AceAppraisal
            {
                Success = true,
                Ints = new Dictionary<uint, int>
                {
                    [AppraisalIds.ArmorLevel] = armor,
                    [AppraisalIds.Workmanship] = guid == id && scenario == "high work" ? 9 : 4,
                    [AppraisalIds.ArcaneLore] = guid == id && scenario == "dark" ? 320 : 0,
                    [AppraisalIds.ManaCurrent] = 100,
                    [AppraisalIds.ManaMax] = 100
                },
                SpellBook = guid == id && scenario == "dark" ? [2525u] : []
            }));
            rig.Tick();
        }
        Receive(id, 123);
        Identify(id, 100);
        var bank = BankBook.Record(state, id, 37, BankedKind.Kept)!;
        rig.Remove(id);
        rig.Tick();
        Receive(local, 124);
        Identify(local, 100);
        Assert.True(state.Objects.TryGet(local, out var carried));
        static GearKeepPiece Spare(OwnedArmour item, int gain) =>
            new(item, true, GearKeepReason.Spare, 1, "", GearLetGo.Worth, 1, "spare") { Peridot = new("now", gain, 4) };
        var stored = Spare(new(bank.Candidate(), ArmourPlace.Koji, bank.Number), 5);
        if (scenario == "reach only") stored = stored with { Peridot = new("reach", 50, 4) };
        if (scenario == "high work") stored = stored with { Peridot = new("now", 50, 9) };
        var packed = Spare(new(SelfEquipJudge.CandidateOf(state, carried), ArmourPlace.Pack), scenario == "pack wins" ? 6 : 2);
        var plan = new GearKeepPlan([stored, packed], "", [], report: false);
        GearKeepMemory.For(state).Plan = plan;
        GearKeepMemory.For(state).Weighed.Add(id);
        if (scenario == "released") GearKeepMemory.For(state).Released.Add(stored.Guid);
        var calls = 0;
        IEnumerable<ActionHandle?> Retrieve(int number, Action<uint> received)
        {
            calls++;
            Assert.Equal(bank.Number, number);
            Assert.Null(_desk.Read("job"));
            if (scenario == "no receipt") yield break;
            BankBook.Shared.Remove(number);
            Receive(id, scenario == "wrong item" ? 125u : 123u);
            received(id);
        }

        BankBook.Shared.Add(bank);
        try
        {
            var unavailable = scenario is "released" or "reach only" or "high work" or "dark";
            Assert.Equal(!unavailable, WrenWorkshop.BankUpgradeDue(state, plan));
            using var visit = WrenWorkshop.Service(new J3aView(rig.R), MonarchId, true, retrieve: Retrieve).GetEnumerator();
            var active = visit.MoveNext();
            if (scenario == "pack wins" || unavailable)
            {
                Assert.Equal(0, calls);
                Assert.True(active);
                Assert.Equal(ActionKind.Give, visit.Current?.Kind);
                Assert.Equal($"{VendorRig.Player} {local} spare", _desk.Read("job"));
                return;
            }
            Assert.Equal(1, calls);
            if (scenario != "no receipt")
            {
                Assert.True(active);
                Assert.Equal(ActionKind.Identify, visit.Current?.Kind);
                rig.Tick();
                Assert.NotNull(GearKeepMemory.For(state).Unweighed(id));
                Identify(id, scenario == "changed stats" ? 90 : 100);
                if (scenario == "attempted") _desk.Publish(WrenCasters.Attempt(VendorRig.Player, id), "started");
                if (scenario == "job changed") _desk.Publish("job", "another job");
                active = visit.MoveNext();
            }
            if (scenario == "bank wins")
            {
                Assert.True(active);
                Assert.Equal(ActionKind.Give, visit.Current?.Kind);
                Assert.Equal($"{VendorRig.Player} {id} spare", _desk.Read("job"));
            }
            else
            {
                Assert.False(active);
                Assert.Equal(scenario == "job changed" ? "another job" : null, _desk.Read("job"));
            }
        }
        finally { BankBook.Shared.Remove(bank.Number); }
    }

    [Fact]
    public void Armor_orders_use_expected_improvement_and_skip_unavailable_targets()
    {
        static GearKeepPiece Spare(uint id, int work, double gain) => new(
            new OwnedArmour(new GearCandidate(id, "helm", VendorRig.ArmorType, 1, 1, 1, null), ArmourPlace.Pack),
            true, GearKeepReason.Spare, id, "", GearLetGo.Spare, 1, "spare") { Peridot = new("now", gain, work) };
        var easy = Spare(1, 4, 5);
        var hard = Spare(2, 5, 6);
        GearKeepPiece[] pool = [hard, easy, Spare(3, 2, 100) with { Peridot = null }, Spare(4, 1, 0)];
        Assert.Equal(1u, WrenWorkshop.BestSpare(pool, "spare 220 7.05", _ => true, null));
        Assert.Equal(0u, WrenWorkshop.BestSpare([Spare(5, 6, 100), Spare(6, 9, 100),
            Spare(7, 4, 100) with { Peridot = new("reach", 100, 4) }], "spare 550 10", _ => true, null));
        Assert.Equal(2u, WrenWorkshop.BestSpare(pool, "spare 550 7.05", _ => true, null));
        Assert.Equal(1u, WrenWorkshop.BestSpare(pool, "spare 550 7.05", p => p.Guid != 2, null));
        Assert.Equal(0u, WrenWorkshop.BestSpare(pool, "spare 369 0", _ => true, null));
        Assert.Equal(0u, WrenWorkshop.BestSpare(pool, "spare", _ => true, null));
        var notes = new List<string>();
        Assert.Equal(0u, WrenWorkshop.BestSpare(pool, "spare 369 7", _ => false, notes.Add));
        Assert.Contains("4 kept spares, 2 projected outfit upgrades", Assert.Single(notes));
    }

    [Fact]
    public void Only_the_current_verified_patron_shares_her_own_inventory_equipment_and_stats()
    {
        var rig = new VendorRig();
        var session = new J3aView(rig.R);
        var cap = rig.NextGuid();
        rig.Arrive(cap, "Work cap", 9301, VendorRig.ArmorType, 100, validLocations: 1, priority: 1);
        rig.Put(cap);
        rig.R.Server((p, s) => AceM3Writers.WieldObject(p, s, cap, 1));
        var bag = rig.NextGuid();
        rig.Arrive(bag, "Tools", 136, 0x200, 65, itemsCapacity: 8);
        rig.Put(bag, containerType: 1);
        var ring = rig.NextGuid();
        rig.Arrive(ring, "Gold ring", 9302, 8, 10);
        rig.Put(ring, bag);
        rig.Tick();
        rig.State.Self.Name = TestAccounts.WrenCharacter;
        rig.State.Self.Guid = MonarchId;
        WrenOffice.PublishWorkshop(session, "workshop", null);
        _desk.Publish("ready", FormattableString.Invariant($"{MonarchId}"));

        var q = new VendorRig();
        var view = new J3aView(q.R);
        q.State.Self.Name = "Qwinnie";
        q.State.Self.Guid = Player;
        q.State.Phase = SessionPhase.InWorld;
        JsonElement Read() => JsonSerializer.Deserialize<JsonElement>(SteerPicture.Sheet("wren", view, null)).GetProperty("wren");
        Assert.Equal(JsonValueKind.Null, Read().ValueKind);
        q.State.Allegiance = Profile(new AllegianceProfileMsg(2, 0, Hierarchy("",
            new AllegianceNodeRecord(0, Record(MonarchId, TestAccounts.WrenCharacter)),
            new AllegianceNodeRecord(MonarchId, Record(Player, "Qwinnie")))));
        var row = Read();
        Assert.Equal(TestAccounts.WrenCharacter, row.GetProperty("name").GetString());
        Assert.Equal("Work cap", row.GetProperty("equipped")[0].GetProperty("name").GetString());
        Assert.Equal("Gold ring", row.GetProperty("side_packs")[0].GetProperty("items")[0].GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Array, row.GetProperty("skills").ValueKind);
        Assert.Equal(JsonValueKind.Array, row.GetProperty("attributes").ValueKind);
        _desk.Publish("workshop-sheet", SteerPicture.WrenSheet(session, session.Clock.Time.GetUtcNow().AddMinutes(-1)));
        Assert.Equal(JsonValueKind.Null, Read().ValueKind);
        _desk.Publish("workshop-sheet", "{");
        Assert.Equal(JsonValueKind.Null, Read().ValueKind);
    }

    [Fact]
    public void The_roll_must_match_Wren_and_both_items_must_be_gone()
    {
        var log = new ChatLog();
        var failure = new ChatLine(0, ChatKind.System, 0x18, null, 0, Failure);
        log.Add(failure);
        var mark = log.Total;
        log.Add(failure with { Text = Failure.Replace("Wren the Blurry", "Another crafter", StringComparison.Ordinal) });
        log.Add(failure with { Kind = ChatKind.Tell, Sender = "Another crafter" });
        log.Add(failure with { Text = "Wren the Blurry successfully applies the Peridot Salvage to the Gold Scalemail Bracers." });
        Assert.False(WrenWorkshop.ConfirmedLoss(log, mark, false, false));
        log.Add(failure);
        Assert.False(WrenWorkshop.ConfirmedLoss(log, mark, true, false));
        Assert.False(WrenWorkshop.ConfirmedLoss(log, mark, false, true));
        Assert.True(WrenWorkshop.ConfirmedLoss(log, mark, false, false));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_the_original_visit_waits_and_a_loss_releases_it_at_the_next_poll(bool lossConfirmed)
    {
        var rig = new VendorRig();
        var session = new J3aView(rig.R);
        var id = rig.NextGuid();
        const string name = "Scalemail Bracers";
        rig.Own(id, name, VendorRig.ArmorType, 1);
        rig.R.Server((p, s) => AceVendorWriters.IdentifyResponse(p, s, id,
            new AceAppraisal { Success = true, Ints = new Dictionary<uint, int> { [AppraisalIds.ArmorLevel] = 20, [AppraisalIds.Workmanship] = 5 } }));
        rig.Tick();
        var piece = new OwnedArmour(new GearCandidate(id, name, VendorRig.ArmorType, 1, 1, 1, null), ArmourPlace.Pack);
        GearKeepMemory.For(rig.State).Plan = new GearKeepPlan(
            [new GearKeepPiece(piece, true, GearKeepReason.Spare, 1, "", GearLetGo.Worth, 1, "spare") { Peridot = new("now", 2, 5) }], "", [], report: false);
        _desk.Publish("offer", "spare 369 7.05");
        using var visit = WrenWorkshop.Service(session, VendorRig.Thelnoth, true).GetEnumerator();
        Assert.True(visit.MoveNext());
        Assert.Equal(ActionKind.Give, visit.Current?.Kind);
        var job = FormattableString.Invariant($"{VendorRig.Player} {id} spare");
        Assert.Equal(job, _desk.Read("job"));
        rig.Remove(id);
        rig.Tick();
        Assert.True(visit.MoveNext());
        Assert.Null(visit.Current);
        if (lossConfirmed) _desk.Publish("lost", job);
        rig.Tick(lossConfirmed ? 1.1 : 101);
        Assert.False(visit.MoveNext());
        Assert.Equal(lossConfirmed ? "" : job, _desk.Read("job"));
        using var next = WrenWorkshop.Service(session, VendorRig.Thelnoth, true).GetEnumerator();
        Assert.False(next.MoveNext());
    }

    [Theory]
    [InlineData("spare")]
    [InlineData("fire")]
    [InlineData("bludgeon")]
    [InlineData("green")]
    [InlineData("green-worn")]
    public void A_missing_item_never_restarts_the_wait_or_replays_the_attempt(string kind)
    {
        var rig = new VendorRig();
        var session = new J3aView(rig.R);
        var job = FormattableString.Invariant($"{VendorRig.Player} 101 {kind}");
        var attempt = WrenCasters.Attempt(VendorRig.Player, 101);
        _desk.Publish("job", job);
        _desk.Publish(attempt, "started");
        _desk.Publish("lost", FormattableString.Invariant($"{VendorRig.Player} 102 {kind}"));
        using var unresolved = WrenWorkshop.Service(session, 2, true).GetEnumerator();
        Assert.False(unresolved.MoveNext());
        Assert.Equal(job, _desk.Read("job"));

        _desk.Publish("lost", job);
        using var resolved = WrenWorkshop.Service(session, 2, true).GetEnumerator();
        Assert.False(resolved.MoveNext());
        Assert.Equal("", _desk.Read("job"));
        Assert.Equal("started", _desk.Read(attempt));
    }

    [Fact]
    public void A_late_return_is_still_inspected_on_the_next_visit()
    {
        var rig = new VendorRig();
        var session = new J3aView(rig.R);
        var item = rig.NextGuid();
        _desk.Publish("job", FormattableString.Invariant($"{VendorRig.Player} {item} armor-return"));
        using var pending = WrenWorkshop.Service(session, 2, true).GetEnumerator();
        Assert.False(pending.MoveNext());
        rig.Own(item, "Scalemail Bracers", VendorRig.ArmorType, 1);
        rig.Tick();
        using var visit = WrenWorkshop.Service(session, 2, true).GetEnumerator();
        Assert.True(visit.MoveNext());
        Assert.Equal(ActionKind.Identify, visit.Current?.Kind);
        Assert.False(visit.MoveNext());
        Assert.Equal("", _desk.Read("job"));
    }
}
