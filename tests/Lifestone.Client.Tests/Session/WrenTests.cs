using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Credentials;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;
using static Lifestone.Client.Tests.Session.AllegianceFixtures;

namespace Lifestone.Client.Tests.Session;

public sealed class WrenTests
{
    [Fact]
    public void Only_the_dedicated_account_can_create_Wren()
    {
        foreach (var account in TestAccounts.Keys)
            Assert.Equal(account == TestAccounts.Wren, AutomatedAccountRule.TryCharacters(account,
                TestAccounts.WrenCharacter, TestAccounts.WrenCharacter, out _));
        Assert.False(AutomatedAccountRule.TryCharacters("wren", "Qwinnie", null, out _));
    }

    [Fact]
    public void Only_a_direct_oath_to_this_Wren_unlocks_leveling()
    {
        var state = new GameState();
        state.Self.Guid = Player;
        Assert.False(WrenOffice.Verified(state, MonarchId));
        state.Allegiance = Profile(Full());
        Assert.False(WrenOffice.Verified(state, MonarchId));
        state.Allegiance = Profile(UnderMonarch());
        Assert.False(WrenOffice.Verified(state, MonarchId));
        state.Allegiance = Profile(new AllegianceProfileMsg(2, 0, Hierarchy("",
            new AllegianceNodeRecord(0, Record(MonarchId, TestAccounts.WrenCharacter)),
            new AllegianceNodeRecord(MonarchId, Record(Player, "Qwinnie")))));
        Assert.True(WrenOffice.Verified(state, MonarchId));
        Assert.False(WrenOffice.Verified(state, Stranger));
    }

    [Fact]
    public void Workshop_snapshots_expire_and_belong_to_the_ready_character()
    {
        var now = DateTimeOffset.UnixEpoch;
        var snapshot = new WrenOffice.WorkshopSnapshot(MonarchId, now, 1, "workshop",
            null, null, null, null, null, 0, 0, null, "");
        Assert.True(WrenOffice.IsCurrent(snapshot, MonarchId, now.AddSeconds(14)));
        Assert.False(WrenOffice.IsCurrent(snapshot, MonarchId, now.AddSeconds(16)));
        Assert.False(WrenOffice.IsCurrent(snapshot, MonarchId, now.AddSeconds(-1)));
        Assert.False(WrenOffice.IsCurrent(snapshot, Stranger, now));
        Assert.Equal("fire", WrenOffice.JobFor(FormattableString.Invariant($"{Player} 1 fire"), Player));
        Assert.Null(WrenOffice.JobFor(FormattableString.Invariant($"{Player} 1 fire"), Stranger));
    }

    [Fact]
    public void Only_Wren_gets_the_waiver_for_workshop_and_sword_rounds()
    {
        var wren = new BuffBotCaller(MonarchId, TestAccounts.WrenCharacter, BuffBotWire.FeeLevel);
        foreach (var word in new[] { "leadership", "armor-tinkering", "weapon-tinkering", "sword", "melee", "all", "tusker", "wasp" })
        {
            Assert.True(BotTells.TryHook(word, out var hook, out _));
            var profile = hook.Profile;
            Assert.NotNull(profile);
            foreach (var caller in new[] { wren, wren with { Name = "Other" } })
            {
                var desk = new BuffBotDesk(BuffBotLedger.Outfit());
                desk.Hear(caller, new BuffBotHook(BuffBotHookKind.Word, profile), 1);
                var free = caller == wren && word is "leadership" or "armor-tinkering" or "weapon-tinkering" or "sword" or "melee";
                Assert.Equal(free, desk.Round != null);
                if (free) Assert.False(desk.Round!.Charged);
            }
        }
        Assert.Equal(["Focus Self", "Endurance Self", "Armor Tinkering Expertise Self"],
            BuffBotWire.ArmorTinkering.Lines.Select(l => l.Line));
        Assert.Equal(["Focus Self", "Strength Self", "Weapon Tinkering Expertise Self"],
            BuffBotWire.WeaponTinkering.Lines.Select(l => l.Line));
    }

    [Fact]
    public void A_queued_sword_round_keeps_Wrens_existing_credit_even_if_interrupted()
    {
        var desk = new BuffBotDesk(BuffBotLedger.Outfit());
        var wren = new BuffBotCaller(MonarchId, TestAccounts.WrenCharacter, BuffBotWire.FeeLevel);
        desk.Hear(wren, new BuffBotHook(BuffBotHookKind.Give), 0);
        var ask = new BuffBotHook(BuffBotHookKind.Word, BuffBotWire.Sword);
        desk.Hear(new BuffBotCaller(Stranger, "Other", 10), ask, 1);
        desk.Hear(wren, ask, 2);
        desk.RoundEnded(BuffBotRoundEnd.Completed, null, 100);
        Assert.Equal(wren, desk.Round!.Caller);
        Assert.Same(BuffBotWire.Sword, desk.Round.Profile);
        Assert.False(desk.Round.Charged);
        Assert.Equal(1, desk.Ledger.CreditsOf(MonarchId));
        desk.RoundEnded(BuffBotRoundEnd.OutOfReach, "40 m", 101);
        Assert.Equal(1, desk.Ledger.CreditsOf(MonarchId));
    }

    [Fact]
    public void Each_helper_has_a_separate_spot_with_the_same_heading_in_buff_range()
    {
        var koji = BotBrainScenario.Post;
        var wren = WrenScenario.Post;
        Assert.True(Lifestone.Client.Session.Scenarios.Journey.BuffBotRule.AtPost(wren));
        Assert.False(BotPost.Wren.Contains(koji));
        Assert.False(BotPost.Koji.Contains(wren));
        Assert.Equal(2.5f, Vector3.Distance(wren.Origin, koji.Origin));
        Assert.Equal(koji.HeadingDegrees, wren.HeadingDegrees);
        foreach (var post in new[] { BotPost.Koji, BotPost.Wren })
        {
            Assert.True(post.Contains(post.Frame));
            Assert.False(post.Contains(post.Frame with { CellId = post.Frame.CellId + 0x10000 }));
            Assert.Equal(post.Frame.Origin, post.Destination.Location.Position.Local);
            Assert.Equal(50, post.Frame.HeadingDegrees, 3);
            Assert.Equal(50, post.Destination.Location.HeadingDegrees);
        }

        var forward = Vector3.Transform(Vector3.UnitY, koji.Orientation);
        var side = Vector3.Transform(Vector3.UnitX, koji.Orientation);
        Assert.True(Vector3.Dot(wren.Origin - koji.Origin, forward) < 0);
        foreach (var direction in new[] { side, -side })
        {
            var gateway = koji.Origin + direction * BotPortals.GatewayFrontMetres;
            Assert.True(Vector3.Distance(wren.Origin, gateway) > BotPortals.GatewayMatchMetres + BotPost.Radius);
        }
    }

    [Fact]
    public void Leadership_renews_hourly_and_retries_a_missed_round()
    {
        Assert.False(WrenBuffs.Due(3599, 3600, 0, 1));
        Assert.True(WrenBuffs.Due(3600, 3600, 0, 10));
        Assert.False(WrenBuffs.Due(10, 3600, 0, -1));
        Assert.True(WrenBuffs.Due(30, 3600, 0, -1));
    }

    [Fact]
    public void A_bag_in_flight_counts_once_and_consumption_reopens_the_target()
    {
        Assert.Equal(2, WrenOffice.CountBags([1, 2], 64, null));
        Assert.Equal(2, WrenOffice.CountBags([1, 2], 64, "64 2\n34 3"));
        Assert.Equal(2, WrenOffice.CountBags([1], 64, "64 2\n34 3"));
        Assert.Equal(1, WrenOffice.CountBags([1], 64, "34 3"));
    }

    [Fact]
    public void Ordinary_materials_never_count_as_guaranteed()
    {
        var peridot = SalvageMaterials.ByName("peridot")!.BagWcid;
        Assert.False(WrenWorkshop.Allowed(peridot, false));
        Assert.True(WrenWorkshop.Allowed(peridot, true));
        Assert.False(WrenWorkshop.Allowed(SalvageMaterials.ByName("steel")!.BagWcid, false));
        Assert.True(WrenWorkshop.Allowed(WrenWorkshop.FoolproofPeridot, false));
        Assert.False(WrenWorkshop.Allowed(0, true));
    }
}

public sealed class WrenDatTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    [RequiresDatsFact]
    public void Wren_fits_the_retail_credits_and_keeps_the_free_skills()
    {
        var gen = CharGenData.Load(fixture.Dats);
        var table = SkillTableData.Load(fixture.Dats);
        var retail = HeadlessCharacter.RetailSkillClasses(fixture.Dats);
        var intent = WrenScenario.Build(retail);
        Assert.True(intent.TryValidate(out var problem), problem);
        Assert.Equal(TestAccounts.WrenCharacter, intent.Name);
        Assert.Equal(2u, intent.Gender);
        Assert.Equal((100u, 100u, 10u, 10u, 100u, 10u),
            (intent.Strength, intent.Endurance, intent.Coordination, intent.Quickness, intent.Focus, intent.Self));
        var cost = 0;
        for (uint id = 0; id < retail.Length; id++)
        {
            var actual = intent.SkillAdvancementClasses[(int)id];
            if (id is 18 or 28 or 29 or 30)
            {
                Assert.Equal(HeadlessCharacter.TrainedSkill, actual);
                cost += gen.GetSkillTrainedCost(id, intent.Heritage, table);
            }
            else if (id == 35)
            {
                Assert.Equal(HeadlessCharacter.SpecializedSkill, actual);
                cost += gen.GetSkillSpecializedCost(id, intent.Heritage, table);
            }
            else Assert.Equal(retail[id], actual);
        }
        Assert.InRange(cost, 1, (int)gen.GetHeritage(intent.Heritage).SkillCredits);
    }
}
