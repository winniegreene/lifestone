using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.Magic;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The owner's ruling of 2026-11-23 (docs/autopilot-rules.md, "Buffs and spells"): once she casts every spell the buff bot casts on her, she buffs herself. <see cref="SelfBuffRule"/> is the one owner of that
/// question; these rows prove each of its reads on the scripted ACE of <see cref="ScriptedCaster"/>, whose table holds her own lines of the bot's 28 and the bot's Other spells in their categories. The
/// last test runs her pass on the same character and proves it casts every line of the set in place.
/// </summary>
public sealed class SelfBuffRuleTests
{
    /// <summary>Her lines that stand under the bot's lines of <c>all</c>, one each.</summary>
    private static IReadOnlyList<ProfileLine> Hers { get; } = [.. BuffBotWire.All.Lines.Select(l => BuffProfiles.Climber.LineNamed(l.Line) ?? throw new InvalidOperationException("her profile has no " + l.Line))];

    private sealed class Rig
    {
        public Rig(Func<ProfileLine, IEnumerable<ProfileSpell>>? known = null, uint mana = 400, bool salvaging = false, bool fealtyVII = true)
        {
            R = new WorldActionRig();
            var lines = Hers.Concat(ArenaProfile.Lines.Where(l => l.IsManaLine)).DistinctBy(l => l.Name).ToList();
            if (salvaging)
            {
                lines.Add(BuffProfiles.Climber.LineNamed("Arcanum Salvaging Self")!);
                lines.Add(BuffProfiles.Climber.LineNamed("Fealty Self")!);
            }
            Known = [.. Hers.SelectMany(l => known?.Invoke(l) ?? [l.Spells[6]]).Select(s => s.Id),
                .. salvaging ? new uint[] { 3503, 951 } : [], .. salvaging && fealtyVII ? new uint[] { 2233 } : []];
            Caster = new ScriptedCaster(R, mana, 200, lines: lines, known: Known) { ManaRegenPerSecond = 40 };
            Table = new Dictionary<uint, SpellInfo>(Caster.Table);
            foreach (var bot in BuffBotWire.All.Lines)
            {
                var her = Table[BuffProfiles.Climber.LineNamed(bot.Line)!.Spells[6].Id];
                Table[bot.SpellId] = her with { Id = bot.SpellId, Name = bot.Spell, Flags = her.Flags & ~SpellFlags.SelfTargeted }; // the bot's Other spell: the line's category, level VII (power 300)
            }

            R.Tick();
        }

        public WorldActionRig R { get; }

        public uint[] Known { get; }

        public ScriptedCaster Caster { get; }

        public Dictionary<uint, SpellInfo> Table { get; }

        public GameState State => R.H.State;

        public string? Account { get; set; }

        public Func<uint, bool> Buyable { get; set; } = _ => false;

        public SelfBuffVerdict Read() => SelfBuffRule.Read(new SelfBuffInput(BuffBotWire.All, State, Table, BuffProfiles.Climber, Lifestone.Client.Session.Grounds.LadderLoader.WarMage.PlanBuffChance, Account, Buyable));
    }

    private static SelfBuffLine Line(SelfBuffVerdict v, string name) => v.Lines.Single(l => l.Bot.Line == name);

    [Fact]
    public void Every_line_covered_holds_and_each_way_short_does_not()
    {
        // All covered: her level VII of each of the 28 lines, landed on the scripted mage's skills.
        var all = new Rig().Read();
        Assert.Null(all.Doubt);
        Assert.True(all.Holds, all.Missing);
        Assert.Equal((28, 28), (all.Covered, all.Total));
        Assert.All(all.Lines, l => Assert.Equal(BuffProfiles.Climber.LineNamed(l.Bot.Line)!.Spells[6].Id, l.CoveredBy));
        Assert.Equal("buff: she casts every spell the bot does (28 of 28): the bot is no longer visited for buffs", SelfBuffRule.OnLine(all));

        // One spell a level short: Focus Self at VI, where the bot casts VII.
        var shortOne = new Rig(l => l.Name == "Focus Self" ? [l.Spells[5]] : [l.Spells[6]]).Read();
        Assert.False(shortOne.Holds);
        Assert.Equal(27, shortOne.Covered);
        var focus = Line(shortOne, "Focus Self");
        Assert.Equal(SelfBuffMiss.LevelShort, focus.Miss);
        Assert.Contains("her book's highest of its family is " + BuffProfiles.Climber.LineNamed("Focus Self")!.Spells[5].Name + ", level VI; the bot casts level VII", focus.Why, StringComparison.Ordinal);
        Assert.StartsWith("buff: she does not cast every spell the bot does (27 of 28): the stop at the bot stays as before; missing: Focus Self (Calming Gaze): level-short: ", SelfBuffRule.NotLine(shortOne), StringComparison.Ordinal);

        // A spell she knows but cannot land: Life Magic with no ranks, so her own skill in it misses power 300 at the bar; her Creature lines stand.
        var weak = new Rig();
        var q = weak.State.Self.Qualities;
        Assert.True(q.TryGetSkill(MageTemplate.LifeMagic, out var life));
        q.Skills[MageTemplate.LifeMagic] = life with { Ranks = 0 };
        var cannot = weak.Read();
        Assert.False(cannot.Holds);
        var armor = Line(cannot, "Armor Self");
        Assert.Equal(SelfBuffMiss.CannotLand, armor.Miss);
        Assert.Contains("under the bar 0.75", armor.Why, StringComparison.Ordinal);
        Assert.All(cannot.Lines.Where(l => !l.Covered), l => Assert.Equal(MageTemplate.LifeMagic, Lifestone.Client.Session.Scenarios.GearCasts.SkillOf(BuffProfiles.Climber.LineNamed(l.Bot.Line)!.School)));
        Assert.Equal(SelfBuffMiss.None, Line(cannot, "Focus Self").Miss);

        // No components and none buyable: her Focus Self VII burns a Platinum Scarab (component 112, weenie 8897) the pack does not hold; a shop that sells it makes the line hers again.
        var poor = new Rig { Account = "account" };
        var vii = BuffProfiles.Climber.LineNamed("Focus Self")!.Spells[6].Id;
        poor.Table[vii] = poor.Table[vii] with { Formula = [112], FormulaVersion = 0 };
        var none = poor.Read();
        Assert.False(none.Holds);
        var paid = Line(none, "Focus Self");
        Assert.Equal(SelfBuffMiss.NoComponents, paid.Miss);
        Assert.Contains("needs Platinum Scarab 8897, which the pack does not hold, and no shop of her ground sells it", paid.Why, StringComparison.Ordinal);
        Assert.Equal(27, none.Covered);
        poor.Buyable = w => w == 8897;
        Assert.True(poor.Read().Holds);
    }

    /// <summary>
    /// The owner's ruling of 2026-11-27 (<see cref="SelfBuffRule.CutOverShare"/>): she is past the cut-over with at least 21 of the bot's 28 lines hers at level VII. Each row holds the first <c>short</c> lines of the
    /// profile at level VI only; the last row's mage then loses her Life Magic (a drain, a lost skill) and falls short again.
    /// </summary>
    /// <summary>The same book, skills and pack in a role that casts nothing in the field: the bot is not given up for a pass that is passed over.</summary>
    [Fact]
    public void A_role_with_no_pass_of_its_own_covers_no_line_whatever_it_knows()
    {
        var rig = new Rig();
        Assert.True(rig.Read() is { Holds: true, CutsOver: true });

        rig.State.Policy = Policies.Swordsman();
        var verdict = rig.Read();

        Assert.Null(verdict.Doubt);
        Assert.Equal((0, BuffBotWire.All.Lines.Count, false, false), (verdict.Covered, verdict.Total, verdict.Holds, verdict.CutsOver));
        Assert.Equal("every line: no-pass: TODO(fighter-own-buffs): no buff pass of its own: the swordsman casts nothing in the field", verdict.Missing);
    }

    [Theory]
    [InlineData(0, 28, true, true)]
    [InlineData(7, 21, true, false)]
    [InlineData(8, 20, false, false)]
    public void The_cut_over_needs_three_quarters_of_the_bots_lines_at_its_level(int shortLines, int covered, bool cutsOver, bool holds)
    {
        var names = Hers.Take(shortLines).Select(l => l.Name).ToHashSet();
        var t = new Rig(l => names.Contains(l.Name) ? [l.Spells[5]] : [l.Spells[6]]);
        var v = t.Read();
        Assert.Null(v.Doubt);
        Assert.Equal((covered, 28, 21), (v.Covered, v.Total, v.CutOverNeed));
        Assert.Equal((cutsOver, holds), (v.CutsOver, v.Holds));
        Assert.Equal(names.Order(StringComparer.Ordinal), v.NotCovered.Order(StringComparer.Ordinal));
        var line = SelfBuffRule.CutOverLine(v, SelfBuffCutover.Report, "a buff cycle");
        Assert.StartsWith($"buff: cut-over judge (report, a buff cycle): she casts {covered} of the bot's 28 lines at level VII on her own skills (the cut-over needs 21, 75%): {(cutsOver ? "past" : "short of")} the cut-over; not at VII: ", line, StringComparison.Ordinal);

        var q = t.State.Self.Qualities;
        Assert.True(q.TryGetSkill(MageTemplate.LifeMagic, out var life));
        q.Skills[MageTemplate.LifeMagic] = life with { Ranks = 0 };
        var lost = t.Read();
        Assert.False(lost.CutsOver, $"{lost.Covered} of {lost.Total} with no Life Magic");
        Assert.All(lost.Lines.Where(l => !l.Covered && !names.Contains(l.Bot.Line)), l => Assert.Equal(SelfBuffMiss.CannotLand, l.Miss));
    }

    [Fact]
    public void The_cut_over_need_rounds_up()
    {
        Assert.Equal([0, 1, 2, 3, 15, 21],new[] { 0, 1, 2, 4, 19, 28 }.Select(SelfBuffRule.NeedFor));
    }

    [Fact]
    public void The_bots_own_spells_on_her_are_not_counted_in_her_skill()
    {
        // The bot's Creature Enchantment Mastery VII (Adja's Boon) on her: her own skill is read without it, and with her own mastery VII added as her pass would cast it.
        var t = new Rig();
        var mastery = BuffProfiles.Climber.LineNamed("Creature Enchantment Mastery Self")!;
        var boon = BuffBotWire.All.Lines.Single(l => l.Line == mastery.Name);
        var mod = BuffStatMods.BySpell[mastery.Spells[6].Id];
        var category = (ushort)t.Table[boon.SpellId].Category;
        t.R.Server((p, s) => AceM3Writers.MagicUpdateEnchantment(p, s, new AceEnchantment((ushort)boon.SpellId, 1, category, 0, 300, 0.0, 3600, BotTestId.Guid, 0f, 0f, 0.0, mod.Type, mod.Key, (float)mod.Value, 0)));
        t.R.Tick();
        var q = t.State.Self.Qualities;
        Assert.Contains(q.Enchantments, e => e.SpellId == boon.SpellId);
        var input = new SelfBuffInput(BuffBotWire.All, t.State, t.Table, BuffProfiles.Climber, 0.75, null, _ => false);
        var own = SelfBuffRule.OwnEnchantments(input);
        Assert.DoesNotContain(own, e => BuffBotWire.All.Lines.Any(l => l.SpellId == e.SpellId));
        Assert.Contains(own, e => e.SpellId == mastery.Spells[6].Id);
        Assert.True(Lifestone.Client.Session.Scenarios.GearCasts.TryCurrentSkillOver(q, MageTemplate.CreatureEnchantment, [], out var bare, out _));
        Assert.True(Lifestone.Client.Session.Scenarios.GearCasts.TryCurrentSkillOver(q, MageTemplate.CreatureEnchantment, own, out var withHers, out _));
        Assert.True(withHers > bare, $"{withHers} over {bare}");
    }

    [Theory]
    [InlineData("Qwinnie", true, 7)]
    [InlineData("Qwinnie", false, 6)]
    [InlineData("Another climber", true, 0)]
    public void When_the_rule_holds_her_own_pass_casts_every_line_of_the_set_where_she_stands(string character, bool fealtyVII, int loyaltyLevel)
    {
        var t = new Rig(salvaging: true, fealtyVII: fealtyVII);
        t.State.Self.Name = character;
        Assert.True(t.Read().Holds);

        var ledger = new ArmourBuffLedger();
        ledger.MarkSeeded();
        var cycle = new BuffCycle(t.R.Api, t.State, t.Caster.Table, new BuffOptions(), t.R.H.Log, ledger, null, BuffProfiles.Climber);
        Assert.Null(cycle.LeftToBot); // no round to leave lines to
        Assert.True(cycle.Start(t.R.H.R.Clock.Now));
        var status = BuffStatus.Running;
        var end = t.R.H.R.Clock.Now + 1800; // a named bound: 28 casts and their mana at 40 a second
        while (status == BuffStatus.Running && t.R.H.R.Clock.Now < end)
        {
            t.R.Tick(0.25);
            t.Caster.Pump();
            t.R.Tick();
            status = cycle.Step(t.R.H.R.Clock.Now);
        }

        Assert.Equal(BuffStatus.Done, status);
        var landed = t.Caster.Landed.ToHashSet();
        Assert.Contains(3503u, landed); // The climber has learned Arcanum Salvaging Self V.
        Assert.Equal(loyaltyLevel == 7 ? 1 : 0, t.Caster.Landed.Count(id => id == 2233u));
        Assert.Equal(loyaltyLevel == 6 ? 1 : 0, t.Caster.Landed.Count(id => id == 951u));
        Assert.Equal(loyaltyLevel, cycle.ActiveLevel("Fealty Self", t.R.H.R.Clock.Now));
        Assert.All(Hers, l => Assert.Contains(l.Spells[6].Id, landed));
        var now = t.R.H.R.Clock.Now;
        Assert.All(Hers, l => Assert.Equal(7, cycle.ActiveLevel(l.Name, now)));
    }
}
