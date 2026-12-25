using System.Globalization;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// When the ranks of the swordsman's own buffs are asked for (<see cref="OwnBuffRanks"/>; docs/hazzard.md, "How he spends experience"): only for a cast his standing mana holds, only for a line the buff bot has left him for a whole buff
/// cycle, and only while the spell table prices the cast. Beside them what the spend warns of, once a session.
/// </summary>
public sealed class SwordsmanBuffRanksTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private static OwnBuffRanks Own => CharacterRole.Fighter.Split.OwnBuffs!;

    private SpendClimb Climbed(int level, BuffBotProfile? bot, int more = 0)
    {
        var climb = new SpendClimb(fixture.Dats, Policies.Swordsman(), bot, more: more);
        climb.To(level);
        return climb;
    }

    private static List<string> Pushed(SpendClimb climb) => [.. climb.H.Log.Lines.Where(l => l.Contains("xp: push: ", StringComparison.Ordinal))];

    /// <summary>
    /// Impenetrability IV costs its base mana 40 and 8 for each piece of clothing he wears (the spell table's row; <c>CalculateManaUsage</c>, Creature_Magic.cs @95ef426d): 96 by the seven he wears from 27 on, 104 with one more. His maximum
    /// is his Self with the round's Willpower on it, 61 and 40 when the spend of level 30 begins, 63 and 40 at 31. So the seven have its ranks at 30, and with eight they wait for the Self that pays, whatever the experience does.
    /// </summary>
    [RequiresDatsFact]
    public void Ranks_wait_for_the_maximum_mana_that_holds_the_cast()
    {
        var (seven, eight) = (Climbed(30, BuffBotWire.Sword), Climbed(30, BuffBotWire.Sword, more: 1));
        var iv = eight.View.Spell(CharacterRole.Fighter.Buffs.LineNamed("Impenetrability")!.Spells[3].Id)!;
        var self = eight.Qualities.Attributes[MageTemplate.Self];
        Assert.Equal((40u, 8u, 7), (iv.BaseMana, iv.ManaMod, SpendClimb.Pieces(30)));
        Assert.Equal(63u, self.Start + self.Ranks);
        Assert.Contains("brings Impenetrability IV under the bar", Pushed(seven)[^1], StringComparison.Ordinal);
        Assert.DoesNotContain(Pushed(eight), l => l.Contains("brings Impenetrability IV", StringComparison.Ordinal));

        eight.To(31);
        Assert.EndsWith("Impenetrability IV waits: a cast costs up to 104 mana and the maximum with the buffs up is 103", Pushed(eight)[^1], StringComparison.Ordinal);
        eight.To(32);
        Assert.Contains("brings Impenetrability IV under the bar", Pushed(eight)[^1], StringComparison.Ordinal);
    }

    /// <summary>
    /// The Pathwarden Helm (weenie 33607) casts Focus Self II and Willpower Self II on its wearer for as long as it is on: 15 points each, so 7 or 8 of a school's skill and 15 of the maximum mana. Armor Self III needs a skill of 116 and
    /// its part of the experience. With a bare head that is 43 by the attributes, 5 innate and 68 ranks at 22; with the helm 49, 5 and 62 at 21. The same two spells with an end to them are no part of what stands.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(true, 21, 62)]
    [InlineData(false, 22, 68)]
    public void What_a_worn_piece_casts_on_him_stands(bool worn, int level, int ranks)
    {
        Assert.Equal(((uint, double)[])[(MageTemplate.Focus, 15), (MageTemplate.Self, 15)], new uint[] { 1422, 1446 }.Select(id => (BuffStatMods.BySpell[id].Key, BuffStatMods.BySpell[id].Value)));
        var climb = new SpendClimb(fixture.Dats, Policies.Swordsman(), bot: null, helm: worn);
        if (!worn)
        {
            climb.On(1422, 1800);
            climb.On(1446, 1800);
        }

        climb.To(level - 1);
        Assert.DoesNotContain(Pushed(climb), Asked);
        climb.To(level);
        Assert.EndsWith($"(ranks {ranks})", Pushed(climb).Last(Asked), StringComparison.Ordinal);

        static bool Asked(string line) => line.Contains("brings Armor Self III", StringComparison.Ordinal);
    }

    /// <summary>A rank bought is never taken back and the pieces a death leaves on the corpse are fetched, so a level is priced on the whole set. By the five pieces left of eight IV would cost 80 mana, which his 103 hold.</summary>
    [RequiresDatsFact]
    public void Pieces_on_a_corpse_make_no_level_cheaper()
    {
        var climb = Climbed(30, BuffBotWire.Sword, more: 1);
        climb.Lose(3);
        Assert.Equal(SpendClimb.Pieces(30) + 1 - 3, ArmourBuffLedger.For(climb.H.State).PiecesCharged(climb.H.State));
        climb.To(31);
        Assert.EndsWith("Impenetrability IV waits: a cast costs up to 104 mana and the maximum with the buffs up is 103", Pushed(climb)[^1], StringComparison.Ordinal);
    }

    /// <summary>
    /// A stop at the bot that fails turns its cover off until the next one lands. A rank bought is never taken back, so the spend goes on as if the round stood; once a whole buff cycle has passed without it, the round's lines are his own.
    /// </summary>
    [RequiresDatsFact]
    public void One_failed_stop_at_the_bot_buys_no_ranks_and_a_buff_cycle_without_it_does()
    {
        const int Before = 21; // Life Magic is trained and Armor Self III is inside its part of the experience from 22 on
        var (steady, failed) = (Climbed(Before, BuffBotWire.Sword), Climbed(Before, BuffBotWire.Sword));
        BuffBotCover.For(failed.H.State).Set(on: false, "the latest stop at the bot failed", BuffBotWire.Sword);
        steady.To(Before + 2);
        failed.To(Before + 2);
        Assert.Equal(steady.Server.Raised, failed.Server.Raised);
        Assert.Contains(Pushed(failed), l => l.EndsWith("the buff bot's cover is off (the latest stop at the bot failed): its round 'sword' is counted on until a buff cycle has passed without it", StringComparison.Ordinal));
        Assert.DoesNotContain(Pushed(failed), l => l.Contains("Armor Self", StringComparison.Ordinal));

        failed.H.Tick(BuffOptions.OneBuffCycleSeconds);
        failed.To(Before + 3);
        Assert.Contains(Pushed(failed), l => l.Contains("brings Armor Self III", StringComparison.Ordinal));
        Assert.DoesNotContain(Pushed(steady), l => l.Contains("Armor Self", StringComparison.Ordinal));
    }

    [Fact]
    public void A_choice_never_taken_back_counts_on_a_cover_for_one_buff_cycle_after_it_went_off()
    {
        const double Cycle = BuffOptions.OneBuffCycleSeconds;
        var cover = BuffBotCover.For(new ActionHarness().State);
        cover.Set(on: false, "the option is off", BuffBotWire.Sword);
        Assert.Null(cover.CountedOn(0)); // none was ever on

        cover.Set(on: true, "the stop applies", BuffBotWire.Sword);
        Assert.Same(BuffBotWire.Sword, cover.CountedOn(100));
        cover.Set(on: false, "the stop failed", BuffBotWire.Sword);
        Assert.Null(cover.Covering); // what the plans take changes at once
        Assert.Same(BuffBotWire.Sword, cover.CountedOn(1_000));
        Assert.Same(BuffBotWire.Sword, cover.CountedOn(1_000 + Cycle - 1));
        Assert.Null(cover.CountedOn(1_000 + Cycle));

        cover.Set(on: true, "the stop landed", BuffBotWire.Sword);
        cover.Set(on: false, "the stop failed", BuffBotWire.Sword);
        Assert.Same(BuffBotWire.Sword, cover.CountedOn(1_000 + (3 * Cycle))); // counted afresh
        cover.SetSelfBuffs(true);
        Assert.Null(cover.CountedOn(1_000 + (3 * Cycle))); // the character casts every line itself
    }

    [RequiresDatsFact]
    public void Without_the_spell_table_no_cast_is_priced_and_no_ranks_are_asked()
    {
        const int Level = 5; // the first whose experience pays for Impenetrability II
        var rows = new Dictionary<bool, (uint Ranks, List<string> Said)>();
        foreach (var loaded in new[] { true, false })
        {
            var climb = Climbed(Level - 1, BuffBotWire.Sword);
            climb.Server.LevelUp(Level, (long)(climb.Table.XpForLevel(Level) - climb.Table.XpForLevel(Level - 1)), credits: 0);
            var rule = new XpSpendRule(climb.Table, climb.H.R.Log, followLevel: true);
            rule.Begin(loaded ? climb.View : new XpSpendRuleTests.View(climb.H));
            XpSpendRuleTests.Frames(climb.H, climb.Server, rule.Tick);
            rows[loaded] = (climb.Qualities.Skills[FighterTemplate.ItemEnchantment].Ranks, Pushed(climb));
        }

        Assert.Contains(rows[true].Said, l => l.Contains("brings Impenetrability II", StringComparison.Ordinal));
        Assert.True(rows[true].Ranks >= 13, $"{rows[true].Ranks} ranks");
        Assert.True(rows[false].Ranks < 13, $"{rows[false].Ranks} ranks");
        Assert.StartsWith("WARN", Assert.Single(rows[false].Said), StringComparison.Ordinal);
        Assert.Contains("the SpellTable is not loaded", rows[false].Said[0], StringComparison.Ordinal);
    }

    /// <summary>His book gets every level his ranks are bought for: the catalog the spell plan reads lists each, and Holtburg sells it on foot.</summary>
    [Fact]
    public void Every_level_his_ranks_are_bought_for_is_a_scroll_his_home_town_sells()
    {
        var catalog = ScrivenerCatalog.Default;
        foreach (var line in Own.Lines.Select(name => CharacterRole.Fighter.Buffs.LineNamed(name)!))
        {
            foreach (var spell in line.Spells.Take(BuffReach.PushTop).Skip(1))
            {
                var sold = catalog.Spell(spell.Id);
                Assert.True(sold is not null, $"{spell.Name} is in no catalog");
                Assert.Contains("Holtburg", catalog.TownsSelling(sold));
            }
        }
    }

    /// <summary>A gap that stands at every spend is a warning once a session, by its name, and none of them is said of the war mage.</summary>
    [RequiresDatsFact]
    public void The_open_figures_are_warned_of_once_a_session()
    {
        const string Figures = "TODO(fighter-spend-figures)", Worth = "TODO(fighter-spend-worth)";
        var terms = new WearTerms(LadderLoader.WarMage.WearScore, new CasterTerms(LadderLoader.WarMage.CasterScore, new CasterBolt("Ilservian's Flame", 35, 300), CasterAuras.None), 275, null, ArmourLines.None);
        var judge = new SelfEquipJudge([], 0x10, id => CantripRows.Of(id)?.Name, null).WithWear(terms);
        foreach (var policy in new[] { Policies.Swordsman(), Policies.Climber() })
        {
            var climb = new SpendClimb(fixture.Dats, policy, BuffBotWire.Sword);
            climb.To(30);
            climb.H.R.Reducer.OnPrivateUpdate(climb.H.R.Context, new PrivateUpdateMsg(PrivateUpdateKind.PropertyInt, 1, PlayerInventory.EncumbranceProperty, 1_000, default, default, default)); // the run rule reads the load
            for (var spend = 0; spend < 3; spend++)
            {
                new XpSpendRule(
                    climb.Table,
                    climb.H.R.Log,
                    followLevel: true,
                    loreFacts: () => new LoreSpendFacts([new LoreWant(0x80000001, "Gold Ring", 250, SelfEquipKind.Wear, 5, 1)], 100, "100", judge.Context(new QualitiesSkills(climb.Qualities)), terms, 1_000_000, "the test's"),
                    runFacts: () => new RunSpendFacts(new WalkRecord(0.25, 0.5), "the test's", 1_000_000, "the test's", judge, BotApplies: false, static _ => false)).Begin(climb.View);
            }

            string Warned(string what, string todo) => string.Create(CultureInfo.InvariantCulture, $"{climb.H.Log.Lines.Count(l => l.StartsWith("WARN", StringComparison.Ordinal) && l.Contains(what, StringComparison.Ordinal) && l.Contains(todo, StringComparison.Ordinal))} of {climb.H.Log.Lines.Count(l => l.Contains(what, StringComparison.Ordinal) && l.Contains(todo, StringComparison.Ordinal))}");
            var his = !policy.WarLadder;
            Assert.Equal(his ? "1 of 1" : "0 of 0", Warned("xp: ", Figures));
            Assert.Equal(his ? "1 of 3" : "0 of 0", Warned("xp: lore: ", Worth));
            Assert.Equal(his ? "1 of 3" : "0 of 0", Warned("xp: run: ", Worth));
            Assert.Equal(his ? "1 of 1" : "0 of 0", Warned("xp: wield: ", "TODO(fighter-wield-spend)"));
        }
    }
}
