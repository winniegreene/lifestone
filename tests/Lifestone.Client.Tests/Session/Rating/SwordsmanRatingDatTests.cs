using System.Reflection;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Fighter;
using Lifestone.Data.Dat;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;
using Xunit;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>
/// What the rating says to one who swings, on his own sheets (<see cref="SwordsmanSheet"/>). The simulator's figures are <c>tools/fight-sim.ps1</c>'s with that sheet's command line, <c>kills --wcid-list</c> and
/// <c>matchup &lt;wcid&gt;</c>. It fights with the swing that does the most a second, so the margin of a cheaper one is 1 where the two are compared.
/// </summary>
public sealed class SwordsmanRatingDatTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint DrudgeSkulker = 7, TuskerGuard = 1629, VirindiDirector = 5497, ViamontianFootman = 32767, RedPhyntosWasp = 19435, BoundCrystalGolem = 19426;

    private CreatureAttackTimes Times => CreatureAttackTimes.For(fixture.Dats);

    private CreaturePaces Paces => CreaturePaces.For(fixture.Dats);

    private HerTables Tables => HerTables.FromDats(fixture.Dats, string.Empty);

    private HerSheet Him(int level) => SwordsmanSheet.At(level, fixture.Dats);

    /// <summary>No verdict of a fight of his is told in a mage's words, and hers are told as they stand.</summary>
    [RequiresDatsFact]
    public void The_reason_of_a_fight_of_his_names_no_bolt_and_no_mana()
    {
        var him = Him(20);
        var reasons = typeof(GroupRating).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral && f.Name.EndsWith("Reason", StringComparison.Ordinal)).Select(f => (string)f.GetRawConstantValue()!).ToList();

        Assert.Contains(GroupRating.TailReason, reasons);
        Assert.All(reasons, reason =>
        {
            var fight = default(GroupRating) with { Reason = reason };
            Assert.Equal(reason, fight.ReasonFor(him with { Swing = null }));
            if (reason != GroupRating.ManaReason) // no kill of his takes any
            {
                Assert.DoesNotMatch("mana|bolt|press", fight.ReasonFor(him));
            }
        });
    }

    /// <summary>Him as the simulator plays him.</summary>
    private HerSheet Simulated(int level) => With(Him(level), s => s with { Margin = 1 });

    private HerSheet With(HerSheet him, Func<SheetSwing, SheetSwing> change) => (him with { Swing = change(him.Swing!) }).Over(Tables);

    private static CreatureCapabilities Kind(uint wcid) => Bestiary.Find(wcid) ?? throw new InvalidOperationException($"weenie {wcid} is not in the bestiary");

    private GroupMember[] Pack(HerSheet him, uint wcid, int count) => [GroupMember.Of(him, Kind(wcid), Times, Paces, count)];

    private Incoming On(HerSheet him, uint wcid, bool spent = false) => Incoming.Of(him, Kind(wcid), Times, Paces, null, spent);

    /// <summary>
    /// The land chance, the seconds, the stamina and, where nothing the two read apart weighs, the health a kill takes: a creature whose body parts differ, that casts or that drains is read harder than the
    /// simulator plays it (docs/rating.md, "A swing"), and 0 stands for its health here.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(12, 200u, 0.999, 1.82, 3.3, 0)] // Mud Golem
    [InlineData(12, 235u, 0.992, 7.04, 5.5, 3.42)] // Goldenback Tusker
    [InlineData(12, 5497u, 0.659, 10.80, 11.3, 0)] // Virindi Director
    [InlineData(12, 11981u, 0.980, 4.17, 5.4, 0)] // Master of the Herd
    [InlineData(12, 19435u, 0.999, 0.37, 2.0, 0)] // Red Phyntos Wasp
    [InlineData(12, 29053u, 0.530, 35.16, 32.9, 0)] // Ruschk Fledgling
    [InlineData(12, 70370u, 0.774, 14.29, 14.4, 0)] // Caged Dread Mattekar
    [InlineData(20, 4251u, 0.983, 2.91, 4.4, 0)] // Olthoi Grub
    [InlineData(20, 6014u, 0.976, 4.33, 5.7, 0)] // Tumerok Officer
    [InlineData(20, 14429u, 0.843, 9.64, 10.7, 0)] // Hollow Minion
    [InlineData(20, 28670u, 0.128, 118.84, 113.1, 0)] // Ruschk Fiend
    [InlineData(30, 201u, 0.967, 11.75, 10.5, 6.26)] // Obsidian Golem
    [InlineData(30, 214u, 0.977, 7.58, 7.1, 0)] // Olthoi Soldier
    [InlineData(30, 7979u, 0.997, 2.90, 4.7, 0)] // Virulent Grievver
    [InlineData(30, 11616u, 0.928, 14.16, 16.1, 15.08)] // Tumideon Hollow Minion
    [InlineData(40, 5752u, 0.888, 13.10, 12.3, 0)] // Olthoi Noble
    [InlineData(40, 10947u, 0.950, 13.31, 15.9, 2.72)] // Sahkurea
    [InlineData(40, 26005u, 0.530, 29.04, 32.6, 13.49)] // Baron Nuvillus
    [InlineData(40, 29305u, 0.248, 12.44, 11.7, 16.69)] // Dee Dee
    [InlineData(40, 32767u, 0.907, 21.48, 24.5, 9.36)] // Viamontian Footman
    [InlineData(60, 9397u, 0.973, 24.34, 28.3, 0)] // Gotrok Montok Commander
    [InlineData(60, 21526u, 0.763, 20.34, 19.2, 11.73)] // Rampager
    [InlineData(60, 23616u, 0.973, 8.28, 10.8, 0)] // Crystal Shard
    [InlineData(60, 29399u, 0.537, 81.64, 90.8, 103.93)] // Silver Legion Bodyguard
    [InlineData(60, 35256u, 0.813, 3.48, 5.5, 0)] // Strife Wisp
    public void A_kill_is_the_simulator_s(int level, uint wcid, double lands, double seconds, double stamina, double health)
    {
        var him = Simulated(level);
        var pack = Pack(him, wcid, 1);
        var best = KindRating.Of(him, Kind(wcid)).Best;

        Assert.Equal(lands, best.LandChance, 0.002);
        Assert.InRange((best.SecondsPerKill - best.AfterSeconds) / seconds, 0.97, 1.03); // the simulator's kill ends at the strike that kills it
        Assert.InRange(best.StaminaPerKill / stamina, 0.97, 1.03);
        Assert.Equal(0, best.ManaPerKill);
        RatedSpotHer.ForFight(him, pack, Times, Paces);
        var lost = GroupRating.Of(him, pack, FightStart.Full(him, 0), GroundPickBar).HealthLost;
        Assert.InRange(health > 0 ? lost / health : 1, 0.88, 1.12);
    }

    /// <summary>
    /// The chance he dies of several on him from full bars with no heal, where his stamina decides it: past its end nothing on him is evaded and his swings have no power, and the kills it lasts for spread.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(40, 32767u, 3, 0.0)] // Viamontian Footman: out of stamina in 3.6 % of the simulator's fights
    [InlineData(40, 32767u, 4, 0.096)] // in 85.6 %
    [InlineData(40, 32767u, 5, 0.978)]
    [InlineData(40, 26005u, 3, 0.001)] // Baron Nuvillus
    [InlineData(40, 26005u, 4, 0.104)]
    [InlineData(40, 37405u, 3, 0.0)] // Blighted Miry Moarsman
    [InlineData(40, 37405u, 4, 0.047)]
    [InlineData(40, 37405u, 5, 0.952)]
    [InlineData(60, 27857u, 5, 0.0)] // Muck Glutton
    [InlineData(60, 27857u, 6, 0.034)] // in 94.1 %
    [InlineData(60, 25850u, 5, 0.004)] // Mangy Carenzi
    [InlineData(60, 25850u, 6, 0.978)]
    public void A_pack_kills_him_as_often_as_in_the_simulator(int level, uint wcid, int count, double dies)
    {
        var him = Simulated(level);
        var pack = Pack(him, wcid, count);
        RatedSpotHer.ForFight(him, pack, Times, Paces);

        Assert.Equal(dies, GroupRating.Of(him, pack, FightStart.Full(him, 0), GroundPickBar).DeathTail, 0.1);
    }

    /// <summary>
    /// The chance he dies with kits beside his swings, held against 4,000 lives played of each fight: the hits and the swings are the rating's own, a kit's motion, chance and roll are ACE's (Healer.cs:118-300 @95ef426d), and his
    /// stamina comes back in heartbeats of 5 s. The lost ones are lost to his stamina, which his kits take a share of. No creature casts an enchantment on itself in them, so none does here.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(30, 19309u, 2, 0.0025)] // Bronze Statue of a Skeleton: 10.1 kits a fight
    [InlineData(40, 8469u, 9, 0.0048)] // Sulthis Tentacle
    [InlineData(60, 28643u, 4, 0.0060)] // Deranged Fiun
    [InlineData(60, 30902u, 6, 0.0008)] // Banished Mu-miyah
    [InlineData(60, 30902u, 9, 0.8790)] // out of stamina in 97.9 % of them, after 21 kits
    [InlineData(12, 196u, 9, 0.1120)] // Ice Golem: in 43.3 %
    [InlineData(20, 12237u, 7, 0.1025)] // Singular Doll: in 14.1 %
    [InlineData(20, 12237u, 9, 0.7468)] // in 68.5 %
    [InlineData(30, 7619u, 8, 0.8553)] // Granite Golem: in 97.9 %
    [InlineData(40, 35436u, 9, 0.2282)] // Drudge Ravener: in 57.0 %
    public void With_kits_he_dies_as_often_as_in_a_played_fight(int level, uint wcid, int count, double dies)
    {
        var him = With(Him(level), s => s with { Remedies = [new Remedy(0, "kit", true, Remedies.Health, level < 20 ? 50 : 100, 1, 100)] });
        var pack = Pack(him, wcid, count);
        var healed = pack[0].Magic with { BuffsPerSecond = 0 };
        pack[0] = pack[0] with { Magic = healed, Rating = KindRating.With(him, pack[0].Kind, in healed) };
        RatedSpotHer.ForFight(him, pack, Times, Paces);

        var fight = GroupRating.Of(him, pack, FightStart.Full(him, 0), GroundPickBar);

        Assert.Equal(dies, fight.DeathTailHealed, 0.03);
        Assert.Equal(dies > GroundPickBar ? (FightVerdict.Lose, GroupRating.StaminaReason) : (FightVerdict.WinWithHeals, GroupRating.HealsReason), (fight.Verdict, fight.Reason));
        Assert.Equal(1, fight.DeathTail, 0.001); // with none of them he dies
    }

    /// <summary>With stamina to spare his fight is the plain sum: each creature hits him until the strike that kills it, one kill after another, and its first swing beside it.</summary>
    [RequiresDatsFact]
    public void With_stamina_to_spare_a_fight_is_the_sum_of_its_kills()
    {
        var him = Him(40) with { StaminaMax = 100_000 };
        var pack = Pack(him, ViamontianFootman, 4);
        var (best, on) = (pack[0].Rating.Best, pack[0].Incoming);

        var fight = GroupRating.Of(him, pack, FightStart.Full(him, 0), GroundPickBar);

        var strikes = Enumerable.Range(1, 4).Sum(k => (k * best.SecondsPerKill) - best.AfterSeconds);
        Assert.Equal((on.PerSecond * strikes) + (4 * on.OpeningLoss), fight.HealthLost, 6);
        Assert.Equal(4 * best.SecondsPerKill, fight.Seconds, 6);
        Assert.InRange(fight.StaminaLeft, 99_000, 100_000);
        Assert.True(GroupRating.Of(Him(40), pack, FightStart.Full(Him(40), 0), GroundPickBar).HealthLost > fight.HealthLost); // his own 218 end in it
    }

    /// <summary>ACE reads his defences as 0 at no stamina (<c>Player.GetEffectiveDefenseSkill</c>): every strike lands. Before it he evades most, and each attack takes some of it. None of it is a mage's.</summary>
    [RequiresDatsFact]
    public void Without_stamina_nothing_on_him_is_evaded()
    {
        var him = Him(40);
        var (fresh, spent) = (On(him, ViamontianFootman), On(him, ViamontianFootman, spent: true));

        Assert.Equal(1, spent.Melee.HitsPerSecond / spent.AttacksPerSecond, 0.001);
        Assert.InRange(fresh.Melee.HitsPerSecond / fresh.AttacksPerSecond, 0.01, 0.6);
        Assert.Equal(spent.PerSecond, fresh.SpentPerSecond, 9);
        Assert.InRange(fresh.StaminaPerSecond / fresh.AttacksPerSecond, 0.8, 1); // the share his Endurance spares

        var her = On(RatingFixtures.Level81(fixture.Dats), ViamontianFootman);
        Assert.Equal((0.0, 0.0), (her.SpentPerSecond, her.StaminaPerSecond));
    }

    /// <summary>
    /// His shield multiplies a strike by ACE's armour curve of its level (<c>GetShieldMod</c>): the whole of it, capped at half his Shield. It is nothing to a spell, and without it a blow is what it would be from behind him.
    /// </summary>
    [RequiresDatsFact]
    public void His_shield_takes_its_part_of_a_strike_and_none_of_a_spell()
    {
        var him = Him(40);
        var bare = With(him, s => s with { Shield = [] });
        var bludgeon = RatingElements.IndexOf("bludgeon");
        Assert.Equal((173.0, 144.0), (him.Swing!.ShieldLevel(bludgeon, bare: false), him.Swing.ShieldLevel(bludgeon, bare: true)));

        var (with, without) = (On(him, TuskerGuard), On(bare, TuskerGuard));
        Assert.Equal(without.LargestHit * ArmorReport.FactorOf(173), with.LargestHit, 1.0); // both are whole points
        Assert.Equal(with.Melee.HitsPerSecond, without.Melee.HitsPerSecond);
        Assert.InRange(with.PerSecond, 0.01, without.PerSecond * 0.5);

        var (wasp, bareWasp) = (On(him, RedPhyntosWasp), On(bare, RedPhyntosWasp));
        Assert.Equal((wasp.Spells, true), (bareWasp.Spells, wasp.Spells.PerSecond > 0));
        Assert.Contains(SheetSwing.BehindTodo, him.Todos);
    }

    /// <summary>A kit's chance falls with the health missing (<c>Healer.DoSkillCheck</c>), so his heal is read at the line he heals at, which a hard hit lifts.</summary>
    [RequiresDatsFact]
    public void A_heal_is_read_at_the_line_he_heals_at()
    {
        var him = Him(12);
        var his = him.Swing!;
        var (easy, hard) = (GroupRating.LineOf(0.5, 2.33, him.HealthMax, 5), GroupRating.LineOf(2, 2.33, him.HealthMax, 25));

        Assert.Equal((0.6, true), (easy / him.HealthMax, hard > easy));
        Assert.Equal(his.Heals!.At(hard), his.HealAgainst(2, 0, 25, him.HealthMax));
        Assert.Equal(his.Heals!.At(easy), his.HealAgainst(0.5, 0, 5, him.HealthMax));
        Assert.Equal(his.Heals!.At(hard - 6), his.HealAgainst(2, 2 * 12, 25, him.HealthMax)); // hits of 12 take him 6 under it on the average
        Assert.True(his.Heals!.At(1).CastChance < his.Heals!.At(easy).CastChance);
        Assert.Equal(default, With(him, s => s with { Remedies = [] }).Swing!.HealAgainst(2, 0, 25, him.HealthMax));
    }

    /// <summary>What a walk asks of the creatures on its way: a wall to him only if one alone beats him.</summary>
    [RequiresDatsTheory]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(12)]
    public void No_drudge_is_a_wall_to_him(int level)
    {
        var him = Him(level);
        foreach (var wcid in new uint[] { DrudgeSkulker, 192, 193, 940, 1468 })
        {
            Assert.False(RatedSpotHer.Walls(RatedSpotHer.Unbeatable(him, Pack(him, wcid, 1), Times, Paces)), $"{Kind(wcid).Identity.Name} at {level}");
        }

        Assert.True(RatedSpotHer.Walls(RatedSpotHer.Unbeatable(him, Pack(him, TuskerGuard, 1), Times, Paces)));
    }

    /// <summary>
    /// The race on a leg (<see cref="AsTheyCome"/>, <see cref="PullOnPurpose"/>) on his numbers. He stands for three drudges and pulls them. A Tusker Guard outlasts his stamina, and one hit of a Virindi Director is more than
    /// his health.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(6)]
    [InlineData(12)]
    public void He_stands_for_drudges_on_a_leg_and_goes_round_what_would_kill_him(int level)
    {
        var him = Him(level);
        var drudges = Enumerable.Range(1, 3).Select(i => Coming(him, DrudgeSkulker, (uint)i)).ToList();
        var heal = him.Swing!.HealAgainst(1, 0, 5, him.HealthMax);
        var race = new LosingRaceInput(him.HealthMax, 0, 0, heal.PerSecond, heal.CastSeconds, him.Swing.WayHomeSeconds)
        {
            HealPaid = true,
            WayOutBinds = true,
            Stamina = new RaceStamina(him.StaminaMax, him.StaminaMax, him.StaminaRegen, default),
        };

        Assert.Equal([1u, 2u, 3u], AsTheyCome.Decide(in race, drudges).Stand);
        Assert.True(PullOnPurpose.Decide(race, drudges, him.HealthMax).Pulls);
        Assert.Null(PullOnPurpose.Unbeatable(in race, drudges, him.HealthMax));
        Assert.False(AsTheyCome.Decide(in race, [Coming(him, TuskerGuard, 9)]).Stops);
        Assert.Equal(PullCall.TooMany, PullOnPurpose.Decide(race, [Coming(him, TuskerGuard, 9)], him.HealthMax).Call);
        Assert.Equal(PullCall.Deadly, PullOnPurpose.Unbeatable(in race, [Coming(him, VirindiDirector, 9)], him.HealthMax)?.Call);
    }

    private ComingCreature Coming(HerSheet him, uint wcid, uint guid)
    {
        var one = Pack(him, wcid, 1)[0];
        var best = one.Rating.Best;
        return new ComingCreature(guid, one.Kind.Identity.Name, 5, false, one.Incoming.PerSecond, one.Incoming.LargestHit, one.Rating.Health, one.Rating.Rated ? best.SecondsPerKill : double.PositiveInfinity, "rated")
        {
            Stamina = new StaminaCost(best.StaminaPerKill, one.Incoming.StaminaPerSecond, one.Incoming.SpentPerSecond, best.SpentPerSecond > 0 ? one.Rating.Health / best.SpentPerSecond : double.PositiveInfinity),
        };
    }

    /// <summary>An early daily asks his swing what it asks a mage's bolt: that it lands often enough, and that two of the hunt's creature, and the other kind of a mixed hunt, do not kill him.</summary>
    [RequiresDatsTheory]
    [InlineData(40, 235u, 0u, null)]
    [InlineData(30, TuskerGuard, 0u, null)]
    [InlineData(20, TuskerGuard, 0u, "a swing lands on the Tusker Guard 28.3 % of the time, too rarely for the hunt")]
    [InlineData(40, 11499u, 0u, "no figure is known of a swing at the Bandit")] // it may hold armour
    [InlineData(40, 35389u, 0u, null)] // the Mosswart Townsfolk's weapons cast on its own blows alone
    [InlineData(60, 22506u, 22747u, "the hunt's group carries a 37.3 % chance of death even with healing")] // two Iron Spined Chitticks and a Reaper
    public void An_early_daily_is_judged_by_his_swing(int level, uint target, uint companion, string? refused)
    {
        Assert.Equal(refused, DailyHuntReadiness.SwingRefusal(Him(level), Kind(target), companion == 0 ? null : Kind(companion), RatingTables.FromDats(fixture.Dats, string.Empty)));
    }

    /// <summary>The whole question, as the pass at home asks it: no protection is asked of him by name, and what stands on him lasts the hunt, the bot's round and his own line on his armour alike.</summary>
    [RequiresDatsFact]
    public void An_early_daily_takes_him_while_what_stands_on_him_lasts_it()
    {
        var rig = new SwingRig(fixture.Dats);
        rig.IsWhole(35);
        var (state, spells, ledger) = (rig.State, SpellTableData.Load(fixture.Dats).Spells, new ArmourBuffLedger());
        var desk = new RatingDesk(fixture.Dats, null, string.Empty, NullLogSink.Instance, (_, _) => throw new InvalidOperationException("no search here"), TimeProvider.System, (_, work) => { work(); return Task.CompletedTask; });
        desk.MakeTables();
        OutfitScoreDesk.For(state).Rating = desk;
        var impenetrability = BuffProfiles.Swordsman.LineNamed("Impenetrability")!;
        var cast = impenetrability.Spells[2].Id; // his plate holds II of itself, with no end
        state.Self.Spellbook.IsKnown = true;
        state.Self.Spellbook.Learn(cast);
        state.Self.Qualities.Skills[MageTemplate.ItemEnchantment] = new SkillDesc(MageTemplate.ItemEnchantment, 100, 1, SkillRules.TrainedClass, 0, 0, 0, 0);
        var cycle = new BuffCycle(new WorldActionRig().Api, state, spells, new BuffOptions(), NullLogSink.Instance, ledger, null, BuffProfiles.Swordsman);
        var hunt = QuestCatalog.Get("massein-mosswart-kill-task").Level!.EarlyHunt! with { Health = 150 };
        string? Refusal(double now) => DailyHuntReadiness.Refusal(hunt, state, cycle, now, spells, 0.9, DrudgeSkulker);
        void OnHisArmour(double left)
        {
            foreach (var piece in state.Self.Inventory.Equipped.Where(e => e.Guid is not SwingRig.Sword))
            {
                ledger.RecordRemaining(piece.Guid, impenetrability.Name, cast, left, 0);
            }
        }

        Assert.Null(Refusal(0));
        Assert.Equal("she needs Strength Self to last another 22 minutes", Refusal(3600 - 1319));
        OnHisArmour(1319);
        Assert.Equal("she needs Impenetrability to last another 22 minutes", Refusal(0));
        OnHisArmour(1320);
        Assert.Null(Refusal(0));
    }

    /// <summary>An outfit's fast score rests one who swings by his stamina, which comes back six times as fast lying down (<c>GetStanceMod</c>: 3 in place of 0.5), and by his kit for the health the fight left missing.</summary>
    [RequiresDatsFact]
    public void An_outfit_is_scored_with_his_rests()
    {
        var him = Him(40);
        var pack = Pack(him, TuskerGuard, 3);
        RatedSpotHer.ForFight(him, pack, Times, Paces);
        var start = FightStart.Full(him, 0);
        var fight = GroupRating.Of(him, pack, start, GroundPickBar);

        var score = OutfitScore.Fast(him, pack, start);

        var kit = him.Swing!.HealAgainst(fight.HealthLost / fight.Seconds, fight.HealthLostVariance / fight.Seconds, 0, him.HealthMax);
        var rest = ((him.StaminaMax - fight.StaminaLeft) / (6 * him.StaminaRegen)) + (fight.HealthLost / kit.PerSecond);
        Assert.Equal((FightVerdict.WinClean, true), (fight.Verdict, score.Survives));
        Assert.Equal(3 * pack[0].Rating.Best.XpPerKill * 3600 / (fight.Seconds + rest), score.XpPerHour, 3);
        Assert.Contains(" stamina and ", score.Why, StringComparison.Ordinal);
    }

    /// <summary>A build that may hold armour or a shield has no figure, only a ceiling (<c>SwingAnswer.DamagePerSecond</c>): it is rated as a creature he does not beat, by name.</summary>
    [RequiresDatsFact]
    public void A_creature_in_armour_is_named_and_not_beaten()
    {
        var him = Him(40);
        var guardsman = Bestiary.All.Where(k => KindRating.Of(him, k).Unrated is { } why && why.StartsWith(SwingLine.GearTodo, StringComparison.Ordinal)).MaxBy(k => Incoming.Of(him, k, Times, Paces).PerSecond)!;
        var fight = RatedSpotHer.Unbeatable(him, Pack(him, guardsman.Wcid, 1), Times, Paces);

        Assert.Equal((FightVerdict.Lose, 1.0, true), (fight.Verdict, fight.DeathTailHealed, RatedSpotHer.Walls(fight)));
    }

    /// <summary>A creature that takes nothing from what his weapon deals is a wall to him. With another weapon in his hand it is not.</summary>
    [RequiresDatsFact]
    public void A_creature_his_weapon_cannot_hurt_is_a_wall()
    {
        const uint gout = 21164, fire = 0x10;
        var him = Him(40);
        var burning = With(him, s => s with { Sheet = s.Sheet! with { Weapon = s.Sheet.Weapon with { DamageType = fire } } });

        Assert.True(RatedSpotHer.Walls(RatedSpotHer.Unbeatable(burning, Pack(burning, gout, 1), Times, Paces)));
        Assert.False(RatedSpotHer.Walls(RatedSpotHer.Unbeatable(him, Pack(him, gout, 1), Times, Paces)));
    }

    /// <summary>
    /// The most that can be on him together in a stone's cave is nothing he falls to at 60 under the buff bot's round; at 40 the rats with the Mosswarts outlast his stamina. On his own lines at 60 he beats each creature of three of the
    /// caves alone, and the pack of none.
    /// </summary>
    [RequiresDatsFact]
    public void The_packs_of_the_stone_caves_are_his_under_the_round_and_not_on_his_own_lines()
    {
        Assert.Empty(Shut(Him(60)));
        Assert.Equal(["minor-stinging-stone"], Shut(Him(40)));

        var alone = SwordsmanSheet.Alone(fixture.Dats, 60).Sheet;
        Assert.Equal(["minor-shivering-stone", "minor-stinging-stone", "minor-sparking-stone"], WritFacts.Caves.Where(c => c.Guards.All(g => !TooMuch(alone, [(g, 1)]))).Select(c => c.QuestKey));
        Assert.Equal(WritFacts.Caves.Select(c => c.QuestKey), Shut(alone));

        string[] Shut(HerSheet him) => [.. WritFacts.Caves.Where(c => TooMuch(him, c.Together)).Select(c => c.QuestKey)];
        bool TooMuch(HerSheet him, IReadOnlyList<(uint Wcid, int Count)> pack) =>
            RatedSpotHer.Walls(RatedSpotHer.Unbeatable(him, pack.Select(p => GroupMember.Of(him, Kind(p.Wcid), Times, Paces, p.Count)).ToArray(), Times, Paces));
    }

    /// <summary>
    /// Of the kinds with no figure of a kill for a ground's pick, only one that may take his health is a wall: in the longest fight its shield and its weapon make of it, or, where it may wear armour, before his stamina is gone.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(5, 11499, false)] // Bandit
    [InlineData(12, 11499, false)]
    [InlineData(12, 1759, false)] // Skeleton
    [InlineData(12, 234, false)] // Tumerok Worker
    [InlineData(12, 9145, true)] // Tumerok North Vanguard Leader
    public void A_kind_with_no_kill_figure_is_a_wall_only_when_it_may_wear_him_down(int level, uint wcid, bool wall)
    {
        var him = Him(level);
        var pack = Pack(him, wcid, 1);
        var fight = RatedSpotHer.Unbeatable(him, pack, Times, Paces);

        Assert.StartsWith(SwingLine.GearTodo, pack[0].Rating.Unrated!, StringComparison.Ordinal);
        Assert.Equal((wall, Bestiary.ArmourOf(wcid)!.Held is not null), (RatedSpotHer.Walls(fight), double.IsFinite(fight.Seconds)));
    }

    /// <summary>A strike meets the armour, the Melee Defense, the Quickness and the Coordination a creature casts on itself, and a bolt its Magic Defense, Focus and Self. Each value is the spell's in the dats.</summary>
    [RequiresDatsTheory]
    [InlineData(BoundCrystalGolem, 200, 0, 35)] // Armor Self VI and Magic Resistance Self VI
    [InlineData(23u, 0, 20, 0)] // Virindi Servant, Invulnerability Self III
    [InlineData(183u, 0, 10 / 3.0, 0)] // Banderling Raver, Coordination or Quickness Self I: a third of 10
    public void A_strike_meets_another_set_of_a_creatures_own_enchantments_than_a_bolt(uint wcid, double armour, double meleeDefence, double magicDefence)
    {
        var (strike, bolt) = (TargetMagic.Of(Kind(wcid), Times, strike: true), TargetMagic.Of(Kind(wcid), Times));
        Assert.Equal((armour, 0.0), (strike.ArmourAdd, strike.MagicDefenceAdd));
        Assert.Equal(meleeDefence, strike.MeleeDefenceAdd, 9);
        Assert.Equal((0.0, 0.0, magicDefence), (bolt.ArmourAdd, bolt.MeleeDefenceAdd, bolt.MagicDefenceAdd));
        Assert.Equal(strike, GroupMember.Of(Him(40), Kind(wcid), Times, Paces).Magic);
    }

    /// <summary>His strikes meet a creature's own armour as ACE reads it (<c>SkillFormula.CalcArmorMod</c>): the golem's body is at -250, and at -50 with Armor Self VI on it.</summary>
    [RequiresDatsFact]
    public void Its_own_armour_and_protection_take_their_part_of_his_hits()
    {
        var him = Him(40);
        var (plain, warded) = (KindRating.Of(him, Kind(BoundCrystalGolem)).Best, Pack(him, BoundCrystalGolem, 1)[0]);
        var through = (1 + (50 / 66.6666)) / (1 + (250 / 66.6666)) * warded.Magic.Protection(plain.Bolt.Element);

        Assert.InRange(warded.Rating.Best.MeanHit / plain.MeanHit / through, 0.98, 1.02); // each hit is a whole number
        Assert.Equal(plain.LandChance, warded.Rating.Best.LandChance);
        Assert.InRange(warded.Rating.Best.SpentPerSecond / plain.SpentPerSecond, 0.5 * through, 1.02 * through); // the same share of a swing without stamina, less what it regains
    }

    /// <summary>
    /// A creature that wards itself falls at one pace until its first cast and at another after it. The mean over the moment of that cast is his kill of one. Each of a pack casts from the fight's start, so the later it falls the longer it
    /// takes.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(1, 0.001)]
    [InlineData(2, 0.1)]
    [InlineData(3, 0.1)]
    public void A_creatures_own_enchantments_stand_from_its_first_cast_in_the_fight(int count, double within)
    {
        var him = Him(40);
        var pack = Pack(him, BoundCrystalGolem, count);
        var (plain, warded) = (KindRating.Of(him, pack[0].Kind).Best.SecondsPerKill, pack[0].Rating.Best.SecondsPerKill);
        var perSecond = pack[0].Magic.BuffsPerSecondOn(pack[0].Rating.Best.Bolt.Element);
        RatedSpotHer.ForFight(him, pack, Times, Paces);

        var (start, sum) = (0.0, 0.0);
        for (var n = 0; n < count; n++)
        {
            const int Steps = 20_000;
            var step = plain / Steps;
            var seconds = Math.Exp(-perSecond * (start + plain)) * plain; // no cast before it falls
            for (var i = 0; i < Steps; i++)
            {
                var at = (i + 0.5) * step;
                seconds += perSecond * Math.Exp(-perSecond * (start + at)) * step * (at + ((1 - (at / plain)) * warded));
            }

            seconds += (1 - Math.Exp(-perSecond * start)) * warded; // cast while he was at another
            (start, sum) = (start + seconds, sum + seconds);
        }

        Assert.InRange(pack[0].Rating.Best.SecondsPerKill / (sum / count), 1 - within, 1 + within);
    }

    /// <summary>He rates the bestiary, his packs and their fights on the heap no more than she does: not at all, once each kind's swing is chosen.</summary>
    [RequiresDatsFact]
    public void Rating_him_allocates_nothing()
    {
        var him = Him(40);
        var (times, paces) = (Times, Paces);
        var kinds = Bestiary.All.Take(400).Select(k => (Kind: k, Timing: times.Of(k.Wcid, k.Identity.Name))).ToArray();
        var pack = Pack(him, ViamontianFootman, 3);
        double Round()
        {
            var sum = 0.0;
            foreach (var (kind, _) in kinds)
            {
                sum += KindRating.Of(him, kind).Best.SecondsPerKill;
            }

            var fight = GroupRating.Of(him, pack, SessionStart.AtPullLines(him, pack, RatedSpotHer.RetreatShare), GroundPickBar);
            return sum + fight.HealthLost;
        }

        _ = Round(); // the choice of each swing is kept (SwingBook)
        var before = GC.GetAllocatedBytesForCurrentThread();
        _ = Round();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private const double GroundPickBar = GroundPickRule.DeathBar;
}
