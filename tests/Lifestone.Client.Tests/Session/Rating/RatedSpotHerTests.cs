using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Animation;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Xunit;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>
/// The spot ranking fed by the rating (docs/rating.md, "The ground rating"): <see cref="RatedSpotHer"/> hands <see cref="SpotRanking"/> the rating's numbers in the record it already reads. The sheet is synthetic: none of its
/// numbers is a game fact, and each expectation is worked out from the rating's own functions.
/// </summary>
public sealed class RatedSpotHerTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const double Bar = 0.01;
    private const uint Guard = 1629; // Tusker Guard
    private const uint NoKind = 4_000_000_000;

    private static readonly HerTables NoTables = new(_ => null);
    private static readonly RatedBody Body = new("synthetic", 50) { RunSkill = 200, JumpSkill = 150, WarInitPlusRanks = 150 };
    private static readonly CreatureAttackTimes Times = CreatureAttackTimes.For(null);
    private static readonly CreaturePaces Paces = CreaturePaces.For(null);

    /// <summary>A sheet that loses every fight: no mana for a bolt.</summary>
    private static HerSheet Frail() => RatingFixtures.Synthetic() with { ManaMax = 0, ManaRegen = 0 };

    private static SpotHer Rated(HerSheet her, RatedSpotOptions? options = null, params uint[] wcids) => RatedSpotHer.Of(her, Body, wcids, Times, Paces, NoTables, Bar, options);

    private static GroupMember Member(HerSheet her, uint wcid, int count = 1)
    {
        var kind = Bestiary.Find(wcid)!;
        return new GroupMember(kind, count, KindRating.Of(her, kind), Incoming.Of(her, kind, Times, Paces));
    }

    [Theory]
    [InlineData(RatingFixtures.Golem)]
    [InlineData(Guard)]
    public void A_kind_s_numbers_are_the_rating_s(uint wcid)
    {
        var her = RatingFixtures.Synthetic();
        var kill = Rated(her, null, wcid).Kills[wcid];
        var member = Member(her, wcid);
        Assert.True(member.Rating.Rated);
        Assert.True(kill.Attackable);
        Assert.Equal(member.Kind.Identity.Name, kill.Name);
        Assert.Equal(member.Rating.Best.XpPerKill, kill.Xp);
        var release = member.Rating.Best.SecondsPerKill - CastGesturePlanner.RecoilSeconds;
        Assert.Equal(release, kill.SecondsPerKill);
        Assert.Equal(member.Rating.Best.Bolt.Name + (member.Rating.Best.Vulnerable ? " after her vulnerability" : string.Empty), kill.RatedSpell);
        Assert.Equal(member.Rating.Best.LandChance, kill.RatedLandChance);
        Assert.Equal(member.Rating.Best.ManaPerKill, kill.ManaPerKill);
        Assert.Equal(member.Incoming.PerSecond * release, kill.LossPerKill!.Value, 9);
        Assert.Equal(her.Heal.PerSecond, kill.HealthPerSecond);
        Assert.Equal(her.Heal.ManaPerHealth, kill.ManaPerHealth);
        Assert.Equal(her.RestManaPerSecond, kill.ManaPerSecond);
        Assert.Null(kill.ReachMetres); // no SpellTable at hand: the kind is out of reach rather than guessed in
        Assert.Null(kill.DeathAnimSeconds);
        Assert.Equal(RatedSpotHer.MostOfOneKind, kill.Death.Count);
    }

    /// <summary>The six death chances are the group rating's with one to six on her, and the ranking's most-at-once follows them, on a sheet that wins and on one that cannot.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_death_chances_with_one_to_six_on_her_are_the_group_rating_s(bool frail)
    {
        // a ranked fight starts at the pull's lines (SessionStart), so the sheet that wins holds the presses that pay its heals from there
        var her = frail ? Frail() : RatingFixtures.Synthetic() with { Presses = [new FillLevel(0, 6, 60, 250, 3.0, BuffStatMods.StaminaToMana[5])], Revitalizes = [new BoostLevel(0, 6, 70, 250, 3.0, BuffStatMods.Revitalize[5])] };
        var kill = Rated(her, null, Guard).Kills[Guard];
        var most = 0;
        var still = true;
        for (var n = 1; n <= RatedSpotHer.MostOfOneKind; n++)
        {
            GroupMember[] pack = [Member(her, Guard, n)];
            var fight = GroupRating.Of(her, pack, SessionStart.AtPullLines(her, pack, RatedSpotHer.RetreatShare), Bar);
            Assert.Equal(RatedSpotHer.Death(in fight, Bar), kill.Death[n - 1]);
            Assert.Equal(fight.Won, kill.Death[n - 1] <= Bar); // a fight the rating calls lost is never under the bar
            still &= fight.Won;
            most += still ? 1 : 0;
        }

        Assert.Equal(most, SpotRanking.MostAtOnce(kill, Bar));
        Assert.Equal(most >= 1, SpotRanking.IsTarget(kill, Bar));
        if (frail)
        {
            Assert.Equal(0, most);
        }
        else
        {
            // from full bars the synthetic sheet wins one Tusker Guard; at the pull's lines, with no stamina counted, it wins no more than that
            GroupMember[] one = [Member(her, Guard, 1)];
            Assert.True(GroupRating.Of(her, one, FightStart.Full(her, RatedSpotHer.RetreatShare), Bar).Won);
            Assert.InRange(most, 0, RatedSpotHer.MostOfOneKind);
        }
    }

    /// <summary>
    /// A ranked fight starts at the pull's lines with no stamina counted (<see cref="SessionStart.AtPullLines"/>), so the mana its kills take past her bar is paid by the dance: Revitalize Self refills her
    /// stamina for the press after it, as the fight's vitals policy and the simulator's fights cast it (docs/rating.md, "A group"). One rule for the planner's wall (<see cref="RatedSpotHer.Unbeatable"/>)
    /// and the fight's target rating (<see cref="RatedSpotHer.Of"/>'s death chances, read by <see cref="RatedTargets.Choose"/>); with no Revitalize Self the same fight is lost for her mana.
    /// </summary>
    [Fact]
    public void Past_her_stamina_bar_the_dance_pays_the_kills_for_the_walls_and_the_targets_alike()
    {
        var dancer = RatingFixtures.Synthetic() with { Presses = [new FillLevel(0, 6, 60, 250, 3.0, BuffStatMods.StaminaToMana[5])], Revitalizes = [new BoostLevel(0, 6, 70, 250, 3.0, BuffStatMods.Revitalize[5])] };
        var bare = dancer with { Revitalizes = [] };
        var golem = RatingFixtures.Golem;

        (GroupRating Wall, double Target, bool Hunted) Both(HerSheet her)
        {
            Span<GroupMember> pack = [GroupMember.Of(her, Bestiary.Find(golem)!, Times, Paces)];
            var wall = RatedSpotHer.Unbeatable(her, pack, Times, Paces);
            var kill = Rated(her, null, golem).Kills[golem];
            var hunted = RatedTargets.Choose([new RatedTargetKind(golem, 1, kill.Xp, kill.SecondsPerKill, kill.Death[0])], 0, 0, Bar)[golem].Target;
            return (wall, kill.Death[0], hunted);
        }

        var (wall, target, hunted) = Both(dancer);
        Assert.True(SessionStart.AtPullLines(dancer, [Member(dancer, golem)], RatedSpotHer.RetreatShare).Mana < wall.ManaForKills); // her bar at the pull does not hold the kill
        Assert.True(wall.Won && !RatedSpotHer.Walls(in wall), wall.Reason);
        Assert.Equal(RatedSpotHer.Death(in wall, Bar), target);
        Assert.True(hunted);

        var (lost, lostTarget, lostHunted) = Both(bare);
        Assert.Equal((FightVerdict.Lose, GroupRating.ManaReason), (lost.Verdict, lost.Reason));
        Assert.True(RatedSpotHer.Walls(in lost));
        Assert.True(lostTarget > Bar && !lostHunted);
    }

    /// <summary>
    /// Two kinds ACE lets nobody attack (SELECT value FROM weenie_properties_bool WHERE type = 19, PropertyBool.Attackable: 0 for both): Orcud the Beggar has no TargetingTactic and never fights; the Cow 5755 has one
    /// (weenie_properties_int type 68: 5), so ACE wakes it and it fights her unharmed.
    /// </summary>
    [Theory]
    [InlineData(2223u, false)]
    [InlineData(5755u, true)]
    public void A_kind_ACE_lets_nobody_attack_has_no_fight_numbers(uint wcid, bool fightsUnharmed)
    {
        var her = RatingFixtures.Synthetic();
        Assert.False(Bestiary.Find(wcid)!.Defence.Attackable);
        var rated = Rated(her, null, wcid, RatingFixtures.Golem);
        var shut = rated.Kills[wcid];
        Assert.False(shut.Attackable);
        Assert.Null(shut.SecondsPerKill);
        Assert.Empty(shut.Death);
        Assert.Equal(fightsUnharmed, shut.FightsUnharmed);
        Assert.True(Bestiary.Find(RatingFixtures.Golem)!.Defence.Attackable);
        Assert.True(rated.Kills[RatingFixtures.Golem].Attackable);

        // a group with it: one that fights her is never killed, so the fight is lost; one that never fights changes nothing
        var golem = Member(her, RatingFixtures.Golem);
        var alone = GroupRating.Of(her, [golem], FightStart.Full(her, RatedSpotHer.RetreatShare), Bar);
        var with = GroupRating.Of(her, [golem, Member(her, wcid)], FightStart.Full(her, RatedSpotHer.RetreatShare), Bar);
        if (fightsUnharmed)
        {
            Assert.Equal((FightVerdict.Lose, GroupRating.UnkillableReason), (with.Verdict, with.Reason));
        }
        else
        {
            Assert.Equal(alone, with);
        }
    }

    [Fact]
    public void A_kind_the_bestiary_does_not_hold_is_never_judged_safe()
    {
        Assert.Null(Bestiary.Find(NoKind));
        var rated = Rated(RatingFixtures.Synthetic(), null, NoKind, Guard);
        Assert.False(rated.Kills.ContainsKey(NoKind));
        Assert.NotNull(SpotRanking.Judge([NoKind], rated));
        Assert.NotNull(SpotRanking.Judge([Guard, NoKind], rated));
        Assert.False(rated.PackDeaths.TryGetValue(SpotRanking.PackKey([Guard, NoKind]), out _));
    }

    /// <summary>A mixed pack, and more of one kind than the six chances reach, are rated as the ranking asks: its verdict is the group rating's, with no pack left to ask the simulator about.</summary>
    [Theory]
    [InlineData(false, new[] { Guard, RatingFixtures.Golem })]
    [InlineData(false, new[] { Guard, Guard, RatingFixtures.Golem, RatingFixtures.Golem, RatingFixtures.Golem })]
    [InlineData(false, new[] { Guard, Guard, Guard, Guard, Guard, Guard, Guard })]
    [InlineData(true, new[] { Guard, RatingFixtures.Golem })]
    [InlineData(true, new[] { Guard, Guard, Guard, Guard, Guard, Guard, Guard })]
    public void A_pack_is_rated_as_the_ranking_asks_about_it(bool frail, uint[] pack)
    {
        var her = frail ? Frail() : RatingFixtures.Synthetic();
        var rated = Rated(her, null, Guard, RatingFixtures.Golem);
        var key = SpotRanking.PackKey(pack);
        GroupMember[] members = [.. pack.GroupBy(w => w).OrderBy(g => g.Key).Select(g => Member(her, g.Key, g.Count()))];
        var fight = GroupRating.Of(her, members, FightStart.Full(her, RatedSpotHer.RetreatShare), Bar);

        Assert.True(rated.PackDeaths.TryGetValue(key, out var death));
        Assert.Equal(RatedSpotHer.Death(in fight, Bar), death);
        Assert.Equal(death, rated.PackDeaths[key]);
        var asked = new List<string>();
        Assert.Equal(fight.Won, SpotRanking.Judge(pack, rated, asked) is null);
        Assert.Empty(asked);
        if (frail)
        {
            Assert.False(fight.Won);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("junk")]
    [InlineData("1629xtwo")]
    [InlineData("4000000000x1")]
    public void A_key_that_names_no_rated_pack_has_no_verdict(string key)
    {
        var rated = Rated(RatingFixtures.Synthetic(), null, Guard);
        Assert.False(rated.PackDeaths.TryGetValue(key, out _));
        Assert.False(rated.PackDeaths.ContainsKey(key));
        Assert.DoesNotContain(key, rated.PackDeaths.Keys);
    }

    /// <summary>A lost fight reads as certain death unless the rating's own chance is over the bar; a won one reads as its chance.</summary>
    [Theory]
    [InlineData(FightVerdict.WinClean, 0.002, 0.002)]
    [InlineData(FightVerdict.WinWithHeals, 0.01, 0.01)]
    [InlineData(FightVerdict.Lose, 0.4, 0.4)]
    [InlineData(FightVerdict.Lose, 0.0, 1.0)] // lost for its mana, with a tail under the bar: never read as safe
    public void A_lost_fight_never_reads_as_under_the_bar(FightVerdict verdict, double healedTail, double expected)
    {
        var fight = new GroupRating(verdict, 10, 5, 1, healedTail, healedTail, 0, 10, 100, false, default, "made up");
        Assert.Equal(expected, RatedSpotHer.Death(in fight, Bar));
    }

    [Fact]
    public void Her_mana_at_rest_is_her_sheets_unless_the_caller_gives_it()
    {
        var her = RatingFixtures.Synthetic();
        Assert.Equal(her.ManaRegen, her.RestManaPerSecond); // the synthetic sheet holds no press
        Assert.Equal(her.RestManaPerSecond, Rated(her, null, Guard).Kills[Guard].ManaPerSecond);
        Assert.Contains(HerSheet.ManaDrinksTodo, Rated(her, null, Guard).Source, StringComparison.Ordinal);
        var given = Rated(her, new RatedSpotOptions { RestManaPerSecond = 12.5 }, Guard);
        Assert.Equal(12.5, given.Kills[Guard].ManaPerSecond);
        Assert.DoesNotContain(HerSheet.ManaDrinksTodo, given.Source, StringComparison.Ordinal);
        Assert.True(given.Kills[Guard].RestSeconds() < Rated(her, null, Guard).Kills[Guard].RestSeconds());
    }

    [Fact]
    public void Her_body_is_read_from_a_sheet_file()
    {
        const string sheet = """
            {
              "character": "Made Up", "level": 61, "portal_quests": ["QuestA", "questb"],
              "skills": [ { "name": "Run", "current": 240 }, { "name": "Jump", "current": 180 }, { "name": "WarMagic", "current": 300 } ],
              "save": { "tables": { "biota_properties_skill": [ { "type": 33, "init_Level": 10, "level_From_P_P": 90 }, { "type": 34, "init_Level": 10, "level_From_P_P": 150 } ] } }
            }
            """;
        var body = RatedBody.FromSheetJson(sheet);
        Assert.Equal(("Made Up", 61, 240, 180, 160u), (body.Character, body.Level, body.RunSkill, body.JumpSkill, body.WarInitPlusRanks));
        Assert.True(body.Quests!.Contains("questA") && body.Quests.Contains("QUESTB")); // ACE's QuestManager compares names without case

        var bare = RatedBody.FromSheetJson("""{ "character": "Bare", "level": 1, "skills": [] }""");
        Assert.Equal((null, null, null, null), (bare.RunSkill, bare.JumpSkill, bare.WarInitPlusRanks, bare.Quests));

        var rated = RatedSpotHer.Of(RatingFixtures.Synthetic(), body, [Guard], Times, Paces, NoTables, Bar);
        Assert.Equal((61, 240, 180), (rated.Level, rated.RunSkill, rated.JumpSkill));
        Assert.NotNull(rated.JumpFlightMetres);
        Assert.Equal(RatingFixtures.Synthetic().RunSpeed, rated.RunMetresPerSecond);
        Assert.Equal(RatingFixtures.Synthetic().HealthMax, rated.MaxHealth);
        Assert.Null(RatedSpotHer.Of(RatingFixtures.Synthetic(), bare, [Guard], Times, Paces, NoTables, Bar).JumpFlightMetres);
    }

    /// <summary>With the dats: her reach with the bolt that kills fastest is ACE's cast range at her War Magic's start level plus ranks, the bolt flies at its row's speed, and the kind's death animation is read.</summary>
    [RequiresDatsFact]
    public void With_the_dats_a_kind_has_her_reach_the_bolt_s_speed_and_its_death_animation()
    {
        var her = RatingFixtures.Synthetic();
        var tables = HerTables.FromDats(fixture.Dats, string.Empty);
        var options = new RatedSpotOptions { DeathAnimSeconds = RatedSpotHer.DeathAnimations(new DatAnimationSource(fixture.Dats)) };
        var kill = RatedSpotHer.Of(her, Body, [Guard], CreatureAttackTimes.For(fixture.Dats), CreaturePaces.For(fixture.Dats), tables, Bar, options).Kills[Guard];
        var best = KindRating.Of(her, Bestiary.Find(Guard)!).Best;

        Assert.Equal(FightScenario.CastRange(tables.Spell(best.Bolt.SpellId)!, Body.WarInitPlusRanks!.Value), kill.ReachMetres!.Value, 6);
        Assert.True(WarSpellData.TryGet(best.Bolt.SpellId, out var row));
        Assert.Equal(row.SpeedMetresPerSecond, kill.BoltMetresPerSecond);
        Assert.True(kill.DeathAnimSeconds > 0, "the Tusker Guard's motion table holds its death");
        Assert.Null(RatedSpotHer.Of(her, Body with { WarInitPlusRanks = null }, [Guard], Times, Paces, tables, Bar).Kills[Guard].ReachMetres);
    }
}
