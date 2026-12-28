using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Fighter;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The owner's ruling of 2026-12-11: a scroll of a scrivener's spell that her book lacks is carried unread, never sold (the keep hook every sale asks) and never banked, and is readable exactly when ACE's CanReadScroll says so, with the
/// power read from the SpellTable: Flame Bolt VI (power 250, so War Magic 200), and the levels I, VII and VIII (powers under 50 or from 300) at any skill.
/// </summary>
public sealed class CarriedScrollsTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint FlameBoltI = 27;
    private const uint FlameBoltVI = 85;
    private const uint FlameBoltVII = 2128;
    private const uint FlameBoltVIII = 2129;
    private const string Outskirts = "holtburg-outskirts";

    private static PlayerQualities Mage(int warRanks)
    {
        var q = new PlayerQualities { IsKnown = true };
        q.Attributes[MageTemplate.Focus] = new AttributeDesc(MageTemplate.Focus, 0, 100, 0);
        q.Attributes[MageTemplate.Self] = new AttributeDesc(MageTemplate.Self, 0, 100, 0);
        q.Skills[MageTemplate.WarMagic] = new SkillDesc(MageTemplate.WarMagic, (ushort)warRanks, 1, 2u, 0, 0u, 0, 0);
        return q;
    }

    private static Spellbook Book(params uint[] spells)
    {
        var book = new Spellbook { IsKnown = true };
        foreach (var spell in spells)
        {
            book.Learn(spell);
        }

        return book;
    }

    [RequiresDatsFact]
    public void A_scroll_unreadable_at_purchase_is_kept_by_the_sale_hook_and_read_once_a_raise_reaches_power_less_50_while_I_VII_and_VIII_read_at_once()
    {
        var spells = SpellTableData.Load(fixture.Dats).Spells;
        var power = spells[FlameBoltVI].Power;
        var need = (int)power - 50;
        var book = Book(FlameBoltI);
        var q = Mage(0);
        var hook = ScrollKeepRule.Hook(LadderLoader.WarMage, Outskirts, spells, () => book, () => q, () => true, () => LadderLoader.WarMage.PlanCastChance);
        var vi = ScrollKeepRuleTests.Scroll(1, "Scroll of Flame Bolt VI", FlameBoltVI);

        Assert.Contains("not readable yet", hook(vi), StringComparison.Ordinal); // bought ahead of the skill: carried, so the sale keeps it
        Assert.Contains("never sold or banked", hook(vi), StringComparison.Ordinal);
        Assert.Equal(LearnReason.SkillShort, CarriedScrolls.Judge(vi, book, q, spells, out _, out var why));
        Assert.Contains($"needs {need}", why, StringComparison.Ordinal);

        q = Mage(need - 1 - 50); // the skill is 50 + ranks: one short of the threshold
        Assert.Equal(LearnReason.SkillShort, CarriedScrolls.Judge(vi, book, q, spells, out _, out _));
        q = Mage(need - 50); // a raise reaches power - 50
        Assert.Equal(LearnReason.None, CarriedScrolls.Judge(vi, book, q, spells, out _, out _));
        Assert.NotNull(hook(vi)); // readable: the plan's own verdict or the carry keeps it for the read
        Assert.Contains("readable now", CarriedScrolls.KeepReason(vi, book, q, spells), StringComparison.Ordinal);

        book = Book(FlameBoltI, FlameBoltVI); // read: the book holds it, and the sale's hook no longer keeps it
        Assert.Null(CarriedScrolls.KeepReason(vi, book, q, spells));

        q = Mage(0);
        book = Book();
        foreach (var id in new[] { FlameBoltI, FlameBoltVII, FlameBoltVIII })
        {
            var info = spells[id];
            Assert.Equal(LearnReason.None, ResupplyRun.CanRead(q, info.School, info.Power, out _)); // power under 50 or from 300 needs no skill (CanReadScroll)
            Assert.True(info.Power < 50 || info.Power >= 300);
        }
    }

    /// <summary>A Creature Enchantment spell of power under 50, which ACE lets anyone read (so only the ruling of 2026-12-12 stops it), sold by a scrivener, and one she casts (so the ruling of 2026-12-17 leaves it be).</summary>
    private static SpellInfo UntrainedScrollSpell(IReadOnlyDictionary<uint, SpellInfo> spells) =>
        spells.Values.Where(s => s.School == DatReaderWriter.Enums.MagicSchool.CreatureEnchantment && s.Power < 50 && ScrivenerCatalog.Default.Stock.Spell(s.Id) is not null && ScrollKeepRule.OutsideKit(s) is null).OrderBy(s => s.Id).First();

    [RequiresDatsFact]
    public void The_owners_ruling_of_2026_12_12_an_untrained_schools_scroll_is_left_on_the_corpse_and_sold_when_held_while_a_trained_schools_unreadable_scroll_is_still_carried()
    {
        var spells = SpellTableData.Load(fixture.Dats).Spells;
        var creature = UntrainedScrollSpell(spells);
        var q = Mage(0); // War Magic trained, Creature Enchantment not
        var book = Book(FlameBoltI);
        var untrained = ScrollKeepRuleTests.Scroll(1, "Scroll of " + creature.Name, creature.Id);
        var trained = ScrollKeepRuleTests.Scroll(2, "Scroll of Flame Bolt VI", FlameBoltVI);
        var hook = ScrollKeepRule.Hook(LadderLoader.WarMage, Outskirts, spells, () => book, () => q, () => true, () => LadderLoader.WarMage.PlanCastChance);
        Assert.Equal(LearnReason.None, ResupplyRun.CanRead(q, creature.School, creature.Power, out _)); // ACE would read it: only the ruling stops it

        // held: the carry and the keep verdict no longer keep the untrained scroll (the sale sells it), the trained one is carried unread
        Assert.Null(CarriedScrolls.KeepReason(untrained, book, q, spells));
        Assert.Null(hook(untrained));
        Assert.Equal(ScrollKeepKind.Untrained, ScrollKeepRule.Evaluate(untrained, [], book, q, 0.5, spells).Kind);
        Assert.Contains("carried unread", hook(trained), StringComparison.Ordinal);

        // the loot caller: a corpse with both
        var thresholds = new MageLootThresholds
        {
            LoadLinePercent = 100,
            KeepScroll = hook,
            UntrainedScroll = item => CarriedScrolls.UntrainedReason(item, q, spells),
        };
        var rules = new MageLootRules(thresholds, spells);
        var items = new[] { rules.ItemFor(untrained, null, false) with { Value = 9_000 }, rules.ItemFor(trained, null, false) with { Value = 9_000 } };
        var plan = rules.Plan("Corpse of Tusker Guard", "Qwinnie", items, burden: 100, 5_000, freeSlots: 50);
        Assert.Equal(MageLootVerdict.UntrainedScroll, plan.VerdictOf(untrained.Guid));
        Assert.Equal(MageLootVerdict.KeepAside, plan.VerdictOf(trained.Guid));
        Assert.Contains(plan.DecisionLines(), l => l.Contains("left", StringComparison.Ordinal) && l.Contains(creature.School.ToString(), StringComparison.Ordinal) && l.Contains("not trained", StringComparison.Ordinal));

        // once the school is trained the same scroll is carried like any other
        q.Skills[MageTemplate.CreatureEnchantment] = new SkillDesc(MageTemplate.CreatureEnchantment, 1, 1, 2u, 0, 0u, 0, 0);
        Assert.NotNull(CarriedScrolls.KeepReason(untrained, book, q, spells));
    }

    [RequiresDatsFact]
    public void The_owners_ruling_of_2026_12_17_a_scroll_of_a_spell_she_never_casts_is_not_kept_and_not_picked_up_below_level_VII_while_every_VII_and_her_own_kinds_are()
    {
        var spells = SpellTableData.Load(fixture.Dats).Spells;
        SpellInfo Named(string name) => spells.Values.Where(s => s.Name == name).OrderBy(s => s.Id).First(); // the dat holds a few names twice: the lowest id, as the debuff rows pick
        var q = Mage(0);
        foreach (var skill in new[] { MageTemplate.CreatureEnchantment, MageTemplate.LifeMagic, MageTemplate.ItemEnchantment })
        {
            q.Skills[skill] = new SkillDesc(skill, 1, 1, 2u, 0, 0u, 0, 0); // the schools the cases below name are trained, so only the new ruling can leave a scroll
        }

        var book = Book();
        ScrollKeepVerdict Evaluate(SpellInfo s) => ScrollKeepRule.Evaluate(ScrollKeepRuleTests.Scroll(1, "Scroll of " + s.Name, s.Id), [], book, q, 0.95, spells);

        // below VII: a spell that only weakens and no debuff her fight scores, and a buff or heal aimed at another character, are outside her kit
        foreach (var name in new[] { "Frost Lure I", "Leaden Weapon I", "Strength Other I", "Heal Other I" })
        {
            var spell = Named(name);
            Assert.True(spell.Power < 300, name);
            Assert.Equal(ScrollKeepKind.NotInKit, Evaluate(spell).Kind);
            Assert.NotNull(ScrollKeepRule.OutsideKit(spell));
        }

        // her own kinds: a debuff her fight scores, an item buff the spell table also flags not self-targeted, her own buff, a war bolt
        foreach (var name in new[] { "Fire Vulnerability Other I", "Flame Bane I", "Strength Self I", "Flame Bolt I" })
        {
            Assert.Equal(ScrollKeepKind.Keep, Evaluate(Named(name)).Kind);
        }

        // level VII is loot only (no vendor sells one): kept whatever it does
        foreach (var name in new[] { "Olthoi Bait", "Might of the 5 Mules" })
        {
            var spell = Named(name);
            Assert.True(spell.Power >= 300, name);
            Assert.Null(ScrollKeepRule.OutsideKit(spell));
            Assert.Equal(ScrollKeepKind.Keep, Evaluate(spell).Kind);
            Assert.Null(ScrollKeepRule.OutsideKit(spell, CharacterRole.Fighter));
        }

        // one who fights with a weapon: his own buffs and heals alone, in both rules that carry a scroll
        foreach (var name in new[] { "Fire Vulnerability Other I", "Weakness Other V", "Martyr's Hecatomb V", "Flame Bolt I", "Creature Enchantment Mastery Self I" })
        {
            var scroll = ScrollKeepRuleTests.Scroll(1, "Scroll of " + name, Named(name).Id);
            Assert.Equal(ScrollKeepKind.NotInKit, ScrollKeepRule.Evaluate(scroll, [], book, q, 0.95, spells, CharacterRole.Fighter).Kind);
            Assert.Null(CarriedScrolls.KeepReason(scroll, book, q, spells, CharacterRole.Fighter));
        }

        foreach (var line in CharacterRole.Fighter.Buffs.Lines.Where(l => !l.IsManaLine))
        {
            Assert.Null(ScrollKeepRule.OutsideKit(spells[line.Spells[0].Id], CharacterRole.Fighter));
        }

        // the loot caller: a corpse with an outside scroll and an own one, both priced high, so only the rule tells them apart
        var hook = ScrollKeepRule.Hook(LadderLoader.WarMage, Outskirts, spells, () => book, () => q, () => true, () => LadderLoader.WarMage.PlanCastChance);
        var outside = ScrollKeepRuleTests.Scroll(2, "Scroll of Frost Lure I", Named("Frost Lure I").Id);
        var own = ScrollKeepRuleTests.Scroll(3, "Scroll of Fire Vulnerability Other I", Named("Fire Vulnerability Other I").Id);
        Assert.Null(hook(outside));
        Assert.NotNull(hook(own));
        var rules = new MageLootRules(new MageLootThresholds { LoadLinePercent = 100, KeepScroll = hook }, spells);
        var items = new[] { rules.ItemFor(outside, null, false) with { Value = 9_000 }, rules.ItemFor(own, null, false) with { Value = 9_000 } };
        var plan = rules.Plan("Corpse of Tusker Guard", "Qwinnie", items, burden: 100, 5_000, freeSlots: 50);
        Assert.Equal(MageLootVerdict.KeepAside, plan.VerdictOf(own.Guid));
        Assert.NotEqual(MageLootVerdict.KeepAside, plan.VerdictOf(outside.Guid)); // priced, it may be taken for its sale: never kept to be read
    }

    [Fact]
    public void A_carried_scroll_is_never_banked()
    {
        var r = new WorldActionRig();
        var item = LootRulesTests.Item(0x2000, 2000, 50, 0x500, "Scroll of Flame Bolt VI", 9400);
        r.H.R.Reducer.OnCreateObject(r.H.R.Context, item.Created with { Weenie = item.Created.Weenie with { SpellId = (ushort)FlameBoltVI, ContainerId = WorldActionRig.Player } }, isUpdate: false);
        r.H.Describe(new PlayerDescriptionMsg { Inventory = [new ContentDesc(0x500, 0)] });
        var lines = new List<string>();

        Assert.Empty(BankBook.Deposits(r.H.State, _ => null, lines.Add));
        Assert.DoesNotContain(lines, l => l.Contains("0x00000500", StringComparison.Ordinal) && !l.Contains("carried to be read", StringComparison.Ordinal));
    }
}
