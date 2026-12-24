using System.Collections.Immutable;
using System.Globalization;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Motion;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// The buffs that stand on her while she hunts and walks, as one enchantment set that both sides of the run-speed rule read (<see cref="RunSpend"/>; docs/session.md section 67, "Run and Quickness"): her worn pieces' lasting spells as they
/// are, and one entry for each line the rule reads, at the strongest of a worn piece's spell of that line, the buff bot's line while its stop applies (counted whether or not it is on her at the read), and the highest level of the line
/// her book holds (her own pass renews it between kills).
/// </summary>
/// <remarks>
/// A worn cantrip has a category of its own and stacks with the line in ACE (<c>EnchantmentManager.GetEnchantments_TopLayer</c>, the strongest of a category, Managers/EnchantmentManager.cs:123-129 @95ef426d), so it stays in the set beside
/// the line. Each line's entry carries a category from <see cref="LineCategoryBase"/> up, above every category ACE names (ACE.Entity/Enum/SpellCategory.cs ends at 733), so it competes with no other entry.
/// </remarks>
public static class StandingBuffs
{
    /// <summary>The first category of the lines' entries.</summary>
    public const ushort LineCategoryBase = 0xF000;

    /// <summary>The lines the rule reads: Run's two (Quickness, Sprint) and those her magic skills' figure reads (Focus, Self, the five masteries).</summary>
    public static IReadOnlyList<string> Lines { get; } =
        ["Quickness Self", "Sprint Self", "Focus Self", "Willpower Self", "War Magic Mastery Self", "Life Magic Mastery Self", "Creature Enchantment Mastery Self", "Item Enchantment Mastery Self", "Mana Mastery Self"];

    /// <summary>
    /// Sprint Self's levels and their Run points (ace_world.spell, read-only SELECT of 2026-11-22: stat_Mod_Type 36880 = 0x9010, key 24): I to VI (982 to 987) 10 to 35, Saladur's Blessing (2301) 40 and the bot's Other spell Saladur's Boon
    /// (2300) 40, the Incantation (4616) 45. Not in <see cref="BuffStatMods"/>, which holds the arena profile's lines only.
    /// </summary>
    public static IReadOnlyList<(uint Spell, int Points)> Sprint { get; } = [(982, 10), (983, 15), (984, 20), (985, 25), (986, 30), (987, 35), (2300, 40), (2301, 40), (4616, 45)];

    /// <summary>The standing set (see the class remarks).</summary>
    /// <param name="q">Her qualities.</param>
    /// <param name="botApplies">True while the stop at the buff bot applies to the run.</param>
    /// <param name="knows">Whether her book holds a spell.</param>
    /// <param name="why">Each line's level and where it comes from, for the log.</param>
    public static ImmutableArray<EnchantmentDesc> Over(PlayerQualities q, bool botApplies, Func<uint, bool> knows, out string why)
    {
        ArgumentNullException.ThrowIfNull(q);
        ArgumentNullException.ThrowIfNull(knows);
        var all = q.Enchantments;
        var lasting = all.IsDefaultOrEmpty ? [] : all.Where(e => e.Duration < 0.0).ToList();
        var set = new List<EnchantmentDesc>();
        var notes = new List<string>();
        var lineIds = new HashSet<uint>();
        for (var i = 0; i < Lines.Count; i++)
        {
            var name = Lines[i];
            var spells = LineSpells(name);
            var bot = BuffBotWire.LineNamed(name);
            if (spells.Count == 0 || Mod(spells[0]) is not { } stat)
            {
                continue;
            }

            lineIds.UnionWith(spells);
            if (bot is not null)
            {
                lineIds.Add(bot.SpellId);
            }

            var worn = lasting.Where(e => lineIds.Contains(e.SpellId) && Mod(e.SpellId) is { } m && m.Key == stat.Key && m.IsAttribute == stat.IsAttribute).Select(e => (double)e.StatModValue).DefaultIfEmpty(0).Max();
            var fromBot = botApplies && bot is not null && Mod(bot.SpellId) is { } b ? b.Value : 0;
            var own = spells.Where(knows).Select(s => Mod(s)?.Value ?? 0).DefaultIfEmpty(0).Max();
            var best = Math.Max(worn, Math.Max(fromBot, own));
            if (best <= 0)
            {
                continue;
            }

            set.Add(new EnchantmentDesc((ushort)spells[^1], 1, (ushort)(LineCategoryBase + i), 0, 300, 0, 3600, 0, 0, 0, 0, stat.Type, stat.Key, (float)best, 0, EnchantmentBucket.Additive));
            var source = best == fromBot ? "the buff bot's" : best == own ? "her own book's" : "a worn piece's";
            notes.Add(string.Create(CultureInfo.InvariantCulture, $"{name} +{best:0} ({source})"));
        }

        set.InsertRange(0, lasting.Where(e => !lineIds.Contains(e.SpellId)));
        why = string.Create(CultureInfo.InvariantCulture, $"standing: {(notes.Count == 0 ? "no line" : string.Join(", ", notes))}{(botApplies ? string.Empty : " (the bot's stop does not apply)")}; worn lasting spells {set.Count - notes.Count}");
        return [.. set];
    }

    /// <summary>A line's spells by id: the arena profile's, or her own cover lines' (Sprint Self).</summary>
    private static List<uint> LineSpells(string name) =>
        ArenaProfile.LineNamed(name) is { } line ? [.. line.Spells.Select(s => s.Id)]
        : OwnCoverLines.Lines.FirstOrDefault(l => l.Name == name) is { } own ? [.. own.Spells.Select(s => s.Id)]
        : [];

    /// <summary>What a spell of a line does: <see cref="BuffStatMods"/>'s row, the Self spell's for the bot's Other spell (one id below it), or <see cref="Sprint"/>'s.</summary>
    private static BuffStatMod? Mod(uint spell)
    {
        if (BuffStatMods.BySpell.TryGetValue(spell, out var row) || BuffStatMods.BySpell.TryGetValue(spell + 1, out row))
        {
            return row;
        }

        foreach (var (id, points) in Sprint)
        {
            if (id == spell)
            {
                return new BuffStatMod(spell, 0x9010, MageTemplate.Run, points);
            }
        }

        return null;
    }
}

/// <summary>
/// The Run skill that stands on her while she walks, and the run rate it gives (<see cref="RunSpend"/>; docs/session.md section 67, "Run and Quickness"). ACE's <c>CreatureSkill.Current</c> (Entity/CreatureSkill.cs:154-195 @95ef426d), as
/// <see cref="SkillRules"/> re-expresses it, over the standing set (<see cref="StandingBuffs.Over"/>): Run's formula is Quickness over 1 (<see cref="CreaturePace.RunFormula"/>, pinned against the dats' SkillTable), plus its start level and
/// ranks and the augmentations, scaled by the multiplicative lines and the vitae, plus the additive lines.
/// </summary>
public static class StandingRun
{
    /// <summary>The Run skill from which ACE runs a player at its top rate: <c>MovementSystem.GetRunRate</c> returns 18 / 4 from 800 up (Physics/Animation/MovementSystem.cs:20-28 @95ef426d).</summary>
    public const int CapSkill = 800;

    /// <summary>The dats' SkillTable <c>_min_level</c> of Run: usable untrained (CreatureBehaviourTests reads it from the dats).</summary>
    private const uint RunMinLevel = SkillRules.UntrainedClass;

    /// <summary>The run rate of <paramref name="skill"/> under <paramref name="load"/>: <see cref="MovementSystem.GetRunRate"/> with the skill held at <see cref="CapSkill"/>, which is ACE's reading from 800 up.</summary>
    /// <param name="load">The burden over the capacity (<see cref="EncumbranceSystem.Load"/>).</param>
    /// <param name="skill">The Run skill.</param>
    public static double Rate(double load, int skill) => MovementSystem.GetRunRate((float)load, Math.Clamp(skill, 0, CapSkill), 1f);

    /// <summary>Her run rate now, as she runs: her current Run skill with every enchantment on her (<see cref="SkillRules.TryCurrent"/>), under her live load (<see cref="Fighter.LootContext.Of"/>); null before her description arrives.</summary>
    /// <param name="state">The read model.</param>
    public static double? LiveRate(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var q = state.Self.Qualities;
        if (!q.IsKnown || !SkillRules.TryCurrent(q, MageTemplate.Run, in CreaturePace.RunFormula, RunMinLevel, out var skill))
        {
            return null;
        }

        var load = Fighter.LootContext.Of(state);
        return Rate(EncumbranceSystem.Load(load.Capacity, load.Burden), (int)Math.Min(skill, int.MaxValue));
    }

    /// <summary>The Run skill that stands on her over <paramref name="standing"/> with <paramref name="quicknessRanks"/> more Quickness ranks and <paramref name="runRanks"/> more Run ranks than she holds, or null when her Quickness is not read.</summary>
    /// <param name="q">Her qualities.</param>
    /// <param name="standing">The standing set (<see cref="StandingBuffs.Over"/>).</param>
    /// <param name="quicknessRanks">Quickness ranks added.</param>
    /// <param name="runRanks">Run ranks added.</param>
    public static int? Skill(PlayerQualities q, ImmutableArray<EnchantmentDesc> standing, int quicknessRanks, int runRanks)
    {
        ArgumentNullException.ThrowIfNull(q);
        if (!q.IsKnown || !q.TryGetAttribute(MageTemplate.Quickness, out var quickness))
        {
            return null;
        }

        _ = q.TryGetSkill(MageTemplate.Run, out var run); // a skill the description lacks is untrained with no ranks, as retail's default
        var quick = EnchantmentRules.EnchantAttribute(standing, MageTemplate.Quickness, quickness.Start + quickness.Ranks + (uint)quicknessRanks);
        uint part = 0;
        if (run.AdvancementClass >= RunMinLevel)
        {
            _ = CreaturePace.RunFormula.TryCalculate(quick, 0, out part);
        }

        SkillRules.Modifiers(standing, MageTemplate.Run, out var product, out var additive);
        var vitae = q.TryGetVitae(out var v) ? v.Enchantment.StatModValue : (double?)null;
        var ranks = run.Init + run.Ranks + (uint)runRanks + SkillRules.AugBonusBase(q, MageTemplate.Run, run.AdvancementClass);
        return (int)SkillRules.Compose(part, ranks, product, vitae, additive + (int)SkillRules.AugBonusCurrent(q, run.AdvancementClass));
    }
}

/// <summary>Her walking as her record holds it, for the run-speed rule (<see cref="RunSpend.MeasuredWalk"/>).</summary>
/// <param name="Share">The share of the window she walked.</param>
/// <param name="RateShare">The same weighted by the rate she walked at (<c>sum of seconds x rate / window</c>): her walking at a rate <c>r</c> takes <c>RateShare / r</c> of her hour.</param>
public readonly record struct WalkRecord(double Share, double RateShare);

/// <summary>What the experience spend reads for the run-speed rule (<see cref="RunSpend.Decide"/>).</summary>
/// <param name="Walk">Her walking from her record (<see cref="RunSpend.MeasuredWalk"/>), or null before enough is measured.</param>
/// <param name="WalkWhy">Where the walking comes from, or why there is none.</param>
/// <param name="XpPerHour">Her measured experience an hour, or null.</param>
/// <param name="Rate">Where the rate comes from, or why there is none.</param>
/// <param name="Judge">The wear pick, whose terms weigh the same experience on her magic skills; null when none is held (nothing is bought).</param>
/// <param name="BotApplies">True while the stop at the buff bot applies to the run.</param>
/// <param name="Knows">Whether her book holds a spell.</param>
public sealed record RunSpendFacts(WalkRecord? Walk, string WalkWhy, double? XpPerHour, string Rate, SelfEquipJudge? Judge, bool BotApplies, Func<uint, bool> Knows);

/// <summary>What the spend decided for Run and Quickness.</summary>
/// <param name="Targets">The Run and Quickness targets the planner buys after the floors and before the shares (<see cref="MageSpendingPlanner.Compute"/>'s <c>beforeShares</c>), each in absolute ranks; empty with none.</param>
/// <param name="Cost">The experience those ranks cost, 0 with none.</param>
/// <param name="Line">The decision's line, every number on it.</param>
/// <param name="Loud">True when the line names a TODO: the spend logs it as a warning.</param>
/// <param name="Note">The raise lines' note, or empty.</param>
/// <param name="Stop">The line's part that says why the next rank is not bought.</param>
public sealed record RunSpendDecision(IReadOnlyList<StatTarget> Targets, long Cost, string Line, bool Loud, string Note, string Stop);

/// <summary>
/// The run-speed rule (docs/autopilot-rules.md, "Run speed is weighed by walking time"; docs/session.md section 67, "Run and Quickness"): Run, and Quickness through Run, are bought by the walking minutes an hour a rank saves, weighed
/// against what the same experience brings her kills through the magic skills.
/// </summary>
/// <remarks>
/// <para><b>One rank's worth.</b> A rank raises her standing Run skill (<see cref="StandingRun.Skill"/>) and so her run rate under her live burden (<see cref="StandingRun.Rate"/>). Her record holds the walking at the rate it was walked
/// (<see cref="WalkRecord.RateShare"/>), so at a rate <c>r</c> it takes <c>RateShare / r</c> of her hour, and a rank from <c>r</c> to <c>r'</c> saves <c>RateShare x (1 / r - 1 / r')</c> (<see cref="Saved"/>). The steps of one decision add up,
/// a decision split over calls or made again at the next spend values each rank the same, and the time saved is hunted at her measured experience an hour.</para>
/// <para><b>Against.</b> The same experience on her magic skills, by the wear pick's own terms (<see cref="LoreSpend.MagicSkillsWorth"/>), pro rata between whole ranks, because one Run or Quickness rank costs a small part of a magic rank.
/// Both sides read one standing set of buffs (<see cref="StandingBuffs.Over"/>). Both are in percent of her hour, so both are experience an hour at her rate.</para>
/// <para><b>The walk.</b> Rank by rank, the one of Run and Quickness that saves more of her hour for its price, while it beats the magic skills and its price fits this allocation less what the floors, the Arcane Lore rule, the caster's points and
/// the roll take first. Quickness stays under its 10% cap (M6 D112): its cost in all against 10% of the experience earned, and what it takes of this allocation against 10% of it, as the spend's account checks every attribute.</para>
/// <para><b>Unmeasured.</b> Until her record holds <see cref="MinWindowSeconds"/>, <c>TODO(m6-run-walk-unmeasured)</c> is logged as a warning and nothing is bought: no share is typed in.</para>
/// </remarks>
public static class RunSpend
{
    /// <summary>
    /// The least of her record a walking share is read from: an hour, the unit the ruling weighs walking in (minutes an hour). Lifestone's own, for the owner to move; the open cycle counts only once it alone holds this much, so a
    /// trip's first minutes do not stand for her hour.
    /// </summary>
    public const double MinWindowSeconds = 3_600;

    private const double Eps = 1e-9;

    /// <summary>The ranks one decision walks at most (Lifestone's own bound on the loop; the XpTable's lists end first).</summary>
    private const int MaxSteps = 1_000;

    /// <summary>The percent of her hour a rise of her run rate from <paramref name="from"/> to <paramref name="to"/> saves, her record's rate-weighted walking being <paramref name="rateShare"/> (see the class remarks).</summary>
    /// <param name="rateShare">Her walking weighted by the rate she walked at (<see cref="WalkRecord.RateShare"/>).</param>
    /// <param name="from">The rate before.</param>
    /// <param name="to">The rate after.</param>
    public static double Saved(double rateShare, double from, double to) => from > 0 && to > 0 ? 100 * rateShare * ((1 / from) - (1 / to)) : 0;

    /// <summary>
    /// Her walking from her record: the walking clock's seconds (the <c>[ladder]</c> lines' <c>walk_s=</c>) and the same weighted by the rate she walked at, over the seconds they were measured in (<c>s=</c>): the closed cycles', with the
    /// open cycle's once it alone holds <see cref="MinWindowSeconds"/>. Null, named <c>TODO(m6-run-walk-unmeasured)</c>, until the window holds <see cref="MinWindowSeconds"/>.
    /// </summary>
    /// <param name="closedWalk">The closed cycles' walking seconds.</param>
    /// <param name="closedRated">The closed cycles' walking seconds times the rate walked.</param>
    /// <param name="closedSeconds">The closed cycles' seconds over which they were measured.</param>
    /// <param name="openWalk">The open cycle's walking seconds.</param>
    /// <param name="openRated">The open cycle's walking seconds times the rate walked.</param>
    /// <param name="openSeconds">The open cycle's seconds.</param>
    /// <param name="why">The source, or why there is none.</param>
    public static WalkRecord? MeasuredWalk(double closedWalk, double closedRated, double closedSeconds, double openWalk, double openRated, double openSeconds, out string why)
    {
        var c = CultureInfo.InvariantCulture;
        var open = openSeconds >= MinWindowSeconds;
        var (walk, rated, seconds) = (Math.Max(0, closedWalk) + (open ? Math.Max(0, openWalk) : 0), Math.Max(0, closedRated) + (open ? Math.Max(0, openRated) : 0), Math.Max(0, closedSeconds) + (open ? openSeconds : 0));
        if (seconds < MinWindowSeconds)
        {
            why = string.Create(c, $"TODO(m6-run-walk-unmeasured): her record holds {seconds:0} s of closed cycles and an open cycle of {Math.Max(0, openSeconds):0} s, under the {MinWindowSeconds:0} s a walking share is read from (RunSpend.MinWindowSeconds)");
            return null;
        }

        var record = new WalkRecord(Math.Clamp(walk / seconds, 0, 1), Math.Max(0, rated / seconds));
        why = string.Create(c, $"her record: {walk:0} s walked in {seconds:0} s ({100 * record.Share:0.0}%){(open ? ", the open cycle's among them" : string.Empty)}, at a mean rate of {(walk > 0 ? rated / walk : 0):0.0000}, the [ladder] lines' walking clock");
        return record;
    }

    /// <summary>The decision (see the class remarks).</summary>
    /// <param name="table">The XpTable.</param>
    /// <param name="q">Her qualities now.</param>
    /// <param name="facts">Her walking, her rate, the wear pick, the bot's stop and her book.</param>
    /// <param name="burden">Her live burden (the server's EncumbranceValue), or null when not read.</param>
    /// <param name="capacity">Her capacity as the inventory page reads it (<see cref="Fighter.LootContext.CapacityOf"/>, buffed), 0 when not read.</param>
    /// <param name="pool">The unassigned experience now.</param>
    /// <param name="owed">The experience the rules before this one take first from the pool.</param>
    /// <param name="cap">The owner's caps, or null.</param>
    /// <param name="allocation">The allocation the account checks Quickness against (the unassigned experience the spend's first call found).</param>
    /// <param name="quicknessHere">What Quickness has taken of this allocation already.</param>
    /// <param name="skills">The skills the spend raises (<see cref="SpendSplit.Skills"/>), which the ranks are weighed against. Null (the default): the war mage's.</param>
    public static RunSpendDecision Decide(XpTableData table, PlayerQualities q, RunSpendFacts facts, int? burden, int capacity, long pool, long owed, StatCap? cap, long allocation, long quicknessHere, IReadOnlyList<uint>? skills = null)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(q);
        ArgumentNullException.ThrowIfNull(facts);
        var c = CultureInfo.InvariantCulture;
        RunSpendDecision None(string line, string stop, bool loud = false) => new([], 0, line + ": no rank is bought", loud, string.Empty, stop);
        if (facts.Walk is not { } walk)
        {
            return None("walking share: " + facts.WalkWhy, facts.WalkWhy, loud: true);
        }

        if (burden is not { } b || capacity <= 0)
        {
            var why = string.Create(c, $"TODO(m6-run-burden-unread): her {(burden is null ? "burden (EncumbranceValue)" : "capacity (her Strength)")} is not read, so her run rate is not known");
            return None(string.Create(c, $"walking {100 * walk.Share:0.0}% of her time ({facts.WalkWhy}), but {why}"), why, loud: true);
        }

        var standing = StandingBuffs.Over(q, facts.BotApplies, facts.Knows, out var buffsWhy);
        if (StandingRun.Skill(q, standing, 0, 0) is not { } now)
        {
            const string Unread = "TODO(m6-run-unread): her Quickness is not in the description";
            return None(Unread, Unread, loud: true);
        }

        if (facts.Judge is not { Wear: { } terms } judge)
        {
            const string NoPick = "no wear pick's terms are held to weigh the same experience on her magic skills";
            return None(string.Create(c, $"walking {100 * walk.Share:0.0}% of her time ({facts.WalkWhy}), but {NoPick}"), NoPick);
        }

        if (LoreSpend.Unweighed(q, skills) is { } unweighed)
        {
            return None(string.Create(c, $"walking {100 * walk.Share:0.0}% of the time ({facts.WalkWhy}), but {unweighed}"), unweighed, loud: true);
        }

        var context = judge.Context(new QualitiesSkills(q, standing)); // the magic side reads the same standing buffs as the Run side
        _ = q.TryGetAttribute(MageTemplate.Quickness, out var quickness);
        var load = EncumbranceSystem.Load(capacity, b);
        var runTrained = q.TryGetSkill(MageTemplate.Run, out var run) && run.AdvancementClass >= SkillRules.TrainedClass;
        var runList = run.AdvancementClass >= SkillRules.SpecializedClass ? table.SpecializedSkillXpList : table.TrainedSkillXpList;
        var attributes = table.AttributeXpList;
        var total = (ulong)Math.Max(0, q.TotalExperience);
        var budget = Math.Max(0, pool - Math.Max(0, owed));
        string Hour(double percent) => facts.XpPerHour is > 0 and var perHour ? string.Create(c, $"{perHour * percent / 100:N0} an hour") : "not priced: " + facts.Rate;
        static long Price(IReadOnlyList<uint> list, uint spent, int ranks) => ranks + 1 < list.Count ? Math.Max(0, (long)list[ranks + 1] - Math.Max(spent, (long)list[ranks])) : -1; // as LoreSpend prices a rank

        var (runAdd, quickAdd, cost, quickTaken) = (0, 0, 0L, Math.Max(0, quicknessHere));
        var rate0 = StandingRun.Rate(load, now);
        string? first = null;
        var stop = string.Empty;
        var held = string.Empty;
        for (var step = 0; step < MaxSteps; step++)
        {
            var skillNow = StandingRun.Skill(q, standing, quickAdd, runAdd)!.Value;
            var rateNow = StandingRun.Rate(load, skillNow);
            var options = new List<(bool IsRun, long Price, double Percent, double Magic, string Text)>();
            void Weigh(string name, bool isRun, long price, int skill)
            {
                var rate = StandingRun.Rate(load, skill);
                var percent = Saved(walk.RateShare, rateNow, rate);
                var (magic, magicWhy) = LoreSpend.MagicSkillsWorth(table, q, price, context, terms, wholeRanks: false, skills);
                options.Add((isRun, price, percent, magic, string.Create(c, $"{name} for {price:N0}: Run {skillNow} -> {skill}, rate {rateNow:0.0000} -> {rate:0.0000}, saves {0.6 * percent:0.000} min an hour ({percent:0.0000}% of her hour, {Hour(percent)}); the same {price:N0} on her magic skills: {magicWhy} ({Hour(magic)})")));
            }

            var r = run.Ranks + runAdd;
            var runPrice = runTrained ? Price(runList, run.Experience, r) : -1;
            if (runPrice >= 0)
            {
                Weigh(string.Create(c, $"Run {r} -> {r + 1}"), true, runPrice, StandingRun.Skill(q, standing, quickAdd, runAdd + 1)!.Value);
            }

            var a = (int)quickness.Ranks + quickAdd;
            var quickPrice = Price(attributes, quickness.Experience, a);
            if (quickPrice >= 0)
            {
                var percentCap = cap?.LimitPercent(MageStatKind.Attribute, MageTemplate.Quickness) ?? 100;
                var limit = cap?.Limit(MageStatKind.Attribute, MageTemplate.Quickness, total) ?? ulong.MaxValue;
                var share = cap is null ? long.MaxValue : (allocation / 100 * percentCap) + (allocation % 100 * percentCap / 100);
                if (attributes[a + 1] > limit)
                {
                    held = string.Create(c, $"Quickness {a} -> {a + 1} is held: its cost would be {attributes[a + 1]:N0}, over its {percentCap}% of the {total:N0} earned ({limit:N0}); the cap wins (D112)");
                }
                else if (quickTaken > 0 && quickTaken + quickPrice > share)
                {
                    held = string.Create(c, $"Quickness {a} -> {a + 1} is held: it has taken {quickTaken:N0} of this allocation's {allocation:N0}, and {quickPrice:N0} more would pass its {percentCap}% of it ({share:N0}); the cap wins (D112)");
                }
                else
                {
                    Weigh(string.Create(c, $"Quickness {a} -> {a + 1}"), false, quickPrice, StandingRun.Skill(q, standing, quickAdd + 1, runAdd)!.Value);
                }
            }

            if (options.Count == 0)
            {
                stop = (runTrained ? "Run is at its rank cap" : "Run is not trained") + (held.Length > 0 ? "; " + held : string.Empty);
                break;
            }

            var best = options.OrderByDescending(o => o.Price > 0 ? o.Percent / o.Price : double.PositiveInfinity).ThenByDescending(o => o.IsRun).First();
            first ??= best.Text;
            if (skillNow >= StandingRun.CapSkill)
            {
                stop = string.Create(c, $"Run {skillNow} is at the run-rate cap (ACE runs every skill from {StandingRun.CapSkill} at 18 / 4): {best.Text}");
                break;
            }

            if (best.Percent <= best.Magic + Eps || best.Percent <= Eps)
            {
                stop = best.Text + ": it does not pay";
                break;
            }

            if (cost + best.Price > budget)
            {
                stop = string.Create(c, $"{best.Text}: it pays, but {budget - cost:N0} of this allocation is left after the rules before it ({budget:N0} of the pool {pool:N0} less {Math.Max(0, owed):N0})");
                break;
            }

            cost += best.Price;
            if (best.IsRun)
            {
                runAdd++;
            }
            else
            {
                quickAdd++;
                quickTaken += best.Price;
            }
        }

        if (stop.Length == 0)
        {
            stop = string.Create(c, $"the rule's bound of {MaxSteps} ranks a decision");
        }

        if (held.Length > 0 && !stop.Contains(held, StringComparison.Ordinal))
        {
            stop += "; " + held;
        }

        var head = string.Create(c, $"walking {100 * walk.Share:0.0}% of her time ({facts.WalkWhy}), {100 * walk.RateShare / rate0:0.0}% at her standing rate; Run {now} standing ({buffsWhy}) at load {100 * load:0}% (burden {b:N0} of capacity {capacity:N0}): run rate {rate0:0.0000}");
        if (runAdd == 0 && quickAdd == 0)
        {
            return None(string.Create(c, $"{head}; the next rank: {stop}"), stop);
        }

        var after = StandingRun.Skill(q, standing, quickAdd, runAdd)!.Value;
        var rate1 = StandingRun.Rate(load, after);
        var saved = Saved(walk.RateShare, rate0, rate1);
        var targets = new List<StatTarget>();
        var bought = new List<string>();
        if (runAdd > 0)
        {
            targets.Add(new StatTarget(MageStatKind.Skill, MageTemplate.Run, MageTemplate.SkillName(MageTemplate.Run), run.AdvancementClass >= SkillRules.SpecializedClass, run.Ranks + runAdd));
            bought.Add(string.Create(c, $"Run ranks {run.Ranks} -> {run.Ranks + runAdd}"));
        }

        if (quickAdd > 0)
        {
            targets.Add(new StatTarget(MageStatKind.Attribute, MageTemplate.Quickness, "Quickness", false, (int)quickness.Ranks + quickAdd));
            bought.Add(string.Create(c, $"Quickness ranks {quickness.Ranks} -> {quickness.Ranks + quickAdd}"));
        }

        var line = string.Create(c, $"buy first: {head}; the first rank: {first}: it pays; bought: {string.Join(", ", bought)} for {cost:N0}: Run {now} -> {after}, rate {rate0:0.0000} -> {rate1:0.0000}, saves {0.6 * saved:0.00} min an hour ({saved:0.000}% of her hour, {Hour(saved)}); the next rank: {stop}; the spend buys them after the floors and before every share");
        var note = string.Create(c, $" (the run-speed rule: walking {100 * walk.Share:0.0}% of her time, Run {now} -> {after}, before the shares)");
        return new RunSpendDecision(targets, cost, line, false, note, stop);
    }
}
