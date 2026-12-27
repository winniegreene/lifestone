using System.Collections.Immutable;
using System.Globalization;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Data.CharacterCreation;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// M6 14 (<c>m6-lore-spend</c>): the Arcane Lore a wield will read. ACE checks a piece's ItemDifficulty against the CURRENT Arcane Lore (<c>CheckUseRequirements</c>, WorldObject_Use.cs:203-210 @95ef426d: <c>GetCreatureSkill(Skill.ArcaneLore).Current</c>,
/// the buffs on her in, Focus's through the formula Focus / 3) once, at the wield (<c>TryActivateSpells</c>, Player_Inventory.cs:313-335), and spells lit stay lit until the piece runs dry or comes off (ManaConsumersTick, Player_Tick.cs:681-699).
/// So the number to reach is the lore at the next visit's gear pick, buffed: her ranks and Focus, the worn pieces' lasting spells (an Arcane Prowess cantrip, a Focus cantrip), and the buff bot's lines while the stop at the bot applies
/// (Aliester's Boon +40 and its Focus line: the bot renews them at each visit, the gear phase runs before its stop, and the trip home is called before they run out, so they stand at the pick). Her own passes' buffs lapse and are not
/// counted; a bot line that has lapsed now is not counted either (the ranks bought are then more than the pick needs, never fewer).
/// </summary>
public static class StandingLore
{
    /// <summary>Every spell the buff bot casts, by id (every profile's lines: <see cref="BuffBotWire.Profiles"/>).</summary>
    public static IReadOnlySet<uint> BotSpells { get; } = BuffBotWire.Profiles.SelectMany(p => p.Lines).Select(l => l.SpellId).ToHashSet();

    /// <summary>The Arcane Lore that stands at a wield (see the class remarks), or null when it is not read; <paramref name="why"/> names the reading: <c>Arcane Lore 222 now, 222 standing (base 164; ...)</c>.</summary>
    /// <param name="q">Her qualities.</param>
    /// <param name="botApplies">True while the stop at the buff bot applies to the run.</param>
    /// <param name="why">The reading, for the lines.</param>
    public static int? Of(PlayerQualities q, bool botApplies, out string why)
    {
        ArgumentNullException.ThrowIfNull(q);
        var formula = FighterGearCheck.ArcaneLoreFormula;
        if (!q.IsKnown || !SkillRules.TryCurrent(q, MageTemplate.ArcaneLore, in formula, SkillRules.TrainedClass, out var now) || !SkillRules.TryBase(q, MageTemplate.ArcaneLore, in formula, SkillRules.TrainedClass, out var baseLore))
        {
            why = "TODO(m6-lore-unread): her Arcane Lore or Focus is not in the description";
            return null;
        }

        var all = q.Enchantments;
        var standing = all.IsDefaultOrEmpty ? ImmutableArray<EnchantmentDesc>.Empty : [.. all.Where(e => e.Duration < 0.0 || (botApplies && BotSpells.Contains(e.SpellId)))];
        _ = SkillRules.TryCurrentOver(q, MageTemplate.ArcaneLore, in formula, SkillRules.TrainedClass, standing, out var stands);
        var lasting = all.IsDefaultOrEmpty ? 0 : all.Count(e => e.Duration < 0.0);
        var bot = botApplies && !all.IsDefaultOrEmpty ? all.Count(e => e.Duration >= 0.0 && BotSpells.Contains(e.SpellId)) : 0;
        why = string.Create(
            CultureInfo.InvariantCulture,
            $"Arcane Lore {now} now, {stands} standing at the wield (base {baseLore}; ACE reads the current lore at the wield: counted, the worn pieces' {lasting} lasting spell(s) and {(botApplies ? $"the buff bot's {bot} line(s) on her" : "no line of the buff bot (its stop does not apply)")}; not counted, her own buffs)");
        return (int)Math.Min(stands, int.MaxValue);
    }

    /// <summary>The Arcane Enlightenment Self line, by the shop's name.</summary>
    public const string EnlightenmentLine = "Arcane Enlightenment Self";

    /// <summary>
    /// The points her own Arcane Lore buff gives (the owner's ruling, 2026-11-17: so many of her buffs had fallen that she could no longer activate the shoes): the largest additive Arcane Lore bonus (skill key 14, <c>Skill | Additive</c>) among
    /// the spells her book holds, read from <see cref="BuffStatMods.BySpell"/>, which holds ACE's <c>stat_Mod_Val</c> of every Arcane Enlightenment Self level (the creature-arms spell facts hold only spells of creatures' books). 0 when none.
    /// </summary>
    /// <param name="book">The spell ids her book holds.</param>
    /// <param name="modOf">The spell table's stat mod of a spell; null reads <see cref="BuffStatMods.BySpell"/>.</param>
    public static int OwnEnlightenmentPoints(IEnumerable<uint> book, Func<uint, BuffStatMod?>? modOf = null)
    {
        ArgumentNullException.ThrowIfNull(book);
        modOf ??= id => BuffStatMods.BySpell.TryGetValue(id, out var m) ? m : null;
        var best = 0.0;
        foreach (var id in book)
        {
            if (modOf(id) is { IsSkill: true, IsAdditive: true, IsMultiplicative: false } m && m.Key == MageTemplate.ArcaneLore && m.Value > best)
            {
                best = m.Value;
            }
        }

        return (int)best;
    }

    /// <summary>
    /// M6 14 own lore: the Arcane Lore she stands at on her OWN: her ranks and Focus, the worn pieces' lasting spells, and her own Arcane Enlightenment Self at the highest level her book holds (<see cref="OwnEnlightenmentPoints"/>), never
    /// the buff bot's lines (its Aliester's Boon, +40, and Calming Gaze, +40 Focus, lapse after 3,600 s and her gear then reads her own lore at its next wield). The lore the experience spend raises her gear's needs toward. Null when unread.
    /// </summary>
    /// <param name="q">Her qualities.</param>
    /// <param name="book">The spell ids her book holds.</param>
    /// <param name="why">The reading, for the lines.</param>
    /// <param name="modOf">The spell table's stat mod of a spell; null reads <see cref="BuffStatMods.BySpell"/>.</param>
    public static int? OwnOf(PlayerQualities q, IEnumerable<uint> book, out string why, Func<uint, BuffStatMod?>? modOf = null)
    {
        ArgumentNullException.ThrowIfNull(q);
        ArgumentNullException.ThrowIfNull(book);
        var lasting = Of(q, botApplies: false, out var lastingWhy);
        if (lasting is not { } l)
        {
            why = lastingWhy;
            return null;
        }

        var own = OwnEnlightenmentPoints(book, modOf);
        var withBot = Of(q, botApplies: true, out _);
        why = string.Create(
            CultureInfo.InvariantCulture,
            $"Arcane Lore {l + own} on her own ({lastingWhy}; her own {EnlightenmentLine}: {(own > 0 ? "+" + own.ToString(CultureInfo.InvariantCulture) : "no level in her book")}; with the buff bot's lines on her now {withBot?.ToString(CultureInfo.InvariantCulture) ?? "unread"}, not counted: they lapse)");
        return l + own;
    }
}

/// <summary>M6 14 (<c>m6-lore-spend</c>): a piece she holds whose spells her Arcane Lore alone keeps off, with the wear pick's verdict at its ItemDifficulty (<see cref="WearPick.LoreNeed"/>).</summary>
/// <param name="Guid">The piece.</param>
/// <param name="Name">Its name.</param>
/// <param name="Difficulty">Its ItemDifficulty.</param>
/// <param name="Kind">What the pick would do at that lore: Wear or Replace.</param>
/// <param name="Gain">The pick's gain at that lore, in percent of her hour.</param>
/// <param name="Margin">The margin it beat.</param>
public sealed record LoreWant(uint Guid, string Name, int Difficulty, SelfEquipKind Kind, double Gain, double Margin)
{
    /// <summary>M6 14 own lore: a piece she wears whose spells are off (her Arcane Lore was under its ItemDifficulty at its wield): lit by a re-wield at that lore (<see cref="LoreSpend.WornWants"/>).</summary>
    public bool Worn { get; init; }

    internal bool EquipmentPoints { get; init; }
    private string Unit => EquipmentPoints ? " equipment points" : "% of her hour";

    /// <summary>
    /// True for the lore a set out of the robe waits on (<see cref="Quartermaster.ArmourSetKind.Lore"/>): docs/autopilot-rules.md, "Armour: out of the robe at three lit great lines", makes the switch a rule, so the
    /// ranks are bought whenever they are in reach, whatever the same experience would bring her magic skills.
    /// </summary>
    public bool Ruled { get; init; }

    /// <summary>The pick's verdict as the lines print it.</summary>
    public string Verdict => Worn
        ? string.Create(CultureInfo.InvariantCulture, $"she wears it with its spells off: a re-wield at that lore lights them, gain {Gain:0.###}{Unit}")
        : string.Create(CultureInfo.InvariantCulture, $"the wear pick would {(Kind == SelfEquipKind.Wear ? "wear" : "replace with")} it at that lore, gain {Gain:0.###}{Unit} over the margin {Margin:0.##}");
}

/// <summary>M6 14 (<c>m6-lore-spend</c>): what the experience spend reads for the Arcane Lore rule (<see cref="LoreSpend.Decide"/>).</summary>
/// <param name="Wants">The pieces she holds that wait on her Arcane Lore (<see cref="LoreSpend.Wants"/>).</param>
/// <param name="Standing">Her Arcane Lore at a wield (<see cref="StandingLore"/>), or null when unread.</param>
/// <param name="Lore">The lore's reading, for the lines.</param>
/// <param name="Context">The wear pick's context of her (her numbers and the ground), which weighs the same experience on her magic skills; null when no pick is held (nothing is bought).</param>
/// <param name="Terms">The wear pick's terms, likewise.</param>
/// <param name="XpPerHour">Her measured experience an hour, or null.</param>
/// <param name="Rate">Where the rate comes from, or why there is none.</param>
public sealed record LoreSpendFacts(IReadOnlyList<LoreWant> Wants, int? Standing, string Lore, GearContext? Context, WearTerms? Terms, double? XpPerHour, string Rate);

/// <summary>M6 14 (<c>m6-lore-spend</c>): what the spend decided for Arcane Lore.</summary>
/// <param name="Chosen">The piece the lore is raised toward, or null.</param>
/// <param name="Target">The Arcane Lore target the planner buys after the floors and before the shares (<see cref="MageSpendingPlanner.Compute"/>'s <c>beforeShares</c>), or null.</param>
/// <param name="Cost">The experience those ranks cost from what she has spent on Arcane Lore, 0 with none chosen.</param>
/// <param name="Line">The decision's line.</param>
/// <param name="Others">Every other piece's line, each with its numbers and reason.</param>
public sealed record LoreSpendDecision(LoreWant? Chosen, StatTarget? Target, long Cost, string Line, IReadOnlyList<string> Others)
{
    /// <summary>True when the line names a TODO: the spend logs it as a warning.</summary>
    public bool Loud { get; init; }
}

/// <summary>
/// M6 14 (<c>m6-lore-spend</c>; the owner, 2026-11-14: Arcane Lore is trained and rises with experience; the climber's spend raises it when gear she holds needs it). Live: Qwinnie at level 66, Arcane Lore 222, looted pieces of ItemDifficulty 225 to 291 whose
/// spells never lit (<c>gear: no gain from 'Studded Leather Shirt' ... activation: Arcane Lore 222 &lt; 260</c>).
/// </summary>
/// <remarks>
/// <para><b>The pieces.</b> Every armour, clothing or jewellery piece in her packs the wear pick keeps for the review because her Arcane Lore alone keeps its spells off, with the pick's own verdict at its ItemDifficulty
/// (<see cref="WearScore.Judge"/>: the piece judged again with her lore there, every term in, the armour, the burden and the load among them): only one the pick would then wear (<see cref="LoreWant"/>).</para>
/// <para><b>The price.</b> The points are the difficulty less her standing lore (<see cref="StandingLore"/>: the lore ACE reads at the wield); one rank is one point (Arcane Lore is Focus / 3 plus its start and its ranks), priced from the XpTable's list of
/// its class against what she has spent on it, and in hours at her measured rate.</para>
/// <para><b>It pays</b> when the piece's gain beats what the same experience brings her on her magic skills, by the pick's own terms (<see cref="WearScore.SkillPoints"/>: the ranks it buys of each of War Magic, Life Magic, Item and Creature Enchantment
/// and Mana Conversion from where she stands, the best of them): the experience the lore takes is the experience those skills do not get. <b>In reach</b> as the caster's points are (<see cref="CasterSpend.Allocations"/>,
/// <see cref="CasterSpend.ReachedBy"/>: this allocation less the floors, the next level-up's and the one after). No constant of its own.</para>
/// <para><b>The choice.</b> Of the pieces that pay and are in reach (M6 14 own lore: the worn pieces whose spells are off among them, <see cref="WornWants"/>), the highest ItemDifficulty (the owner, 2026-11-17: her ranks toward it light every
/// piece below it too), then the larger gain. The ranks go to the planner as a target after the
/// floors and before every share; the walk buys them first while the pool covers their next rank and otherwise goes on to the shares, as with the caster's points.</para>
/// <para><b>The wear.</b> The next visit's gear phase releases the review pieces and judges every held piece again on her lore then (<c>ResupplyRun.SelfEquip</c>): with the lore there, its spells count and the pick wears it.</para>
/// </remarks>
public static class LoreSpend
{
    private const double Eps = 1e-6;

    /// <summary>The pieces of <paramref name="held"/> the wear pick keeps for the review because her Arcane Lore alone keeps their spells off, and that it would wear with the lore there (see the class remarks).</summary>
    /// <param name="judge">The wear pick (its <see cref="SelfEquipJudge.Wear"/> terms set).</param>
    /// <param name="held">The pieces in her packs.</param>
    /// <param name="worn">The pieces she wears.</param>
    /// <param name="skills">Her numbers.</param>
    public static IReadOnlyList<LoreWant> Wants(SelfEquipJudge judge, IReadOnlyList<GearCandidate> held, IReadOnlyList<WornPiece> worn, IGearSkills skills)
    {
        ArgumentNullException.ThrowIfNull(judge);
        ArgumentNullException.ThrowIfNull(held);
        ArgumentNullException.ThrowIfNull(worn);
        ArgumentNullException.ThrowIfNull(skills);
        var wants = new List<LoreWant>();
        if (judge.Wear is null)
        {
            return wants;
        }

        foreach (var c in held)
        {
            if ((c.ItemType & SelfEquipJudge.CasterType) != 0 || c.Appraisal is not { IsNotFound: false })
            {
                continue;
            }

            // WearScore.LoreReview requires a lore shortfall. Avoid scoring every already usable
            // piece against the whole outfit during the spend, especially after a shopping trip.
            if (SelfEquipJudge.LoreShort(c.Appraisal, skills, out _, out _) is null)
            {
                continue;
            }

            var choice = judge.Judge(c, worn, skills);
            if (choice is { Kind: SelfEquipKind.Review, LoreNeed: { } need, LoreKind: SelfEquipKind.Wear or SelfEquipKind.Replace })
            {
                wants.Add(new LoreWant(c.Guid, c.Name, need, choice.LoreKind, choice.LoreGain, choice.LoreMargin) { EquipmentPoints = judge.Outfit is { Mode: Quartermaster.GearJudgeMode.On, Gear: not null } });
            }
        }

        return wants;
    }

    /// <summary>
    /// M6 14 own lore (the owner, 2026-11-17: the worn shoes' spells stayed off at Arcane Lore 273 against 275): every piece she wears (not the caster) whose spells are off for her Arcane Lore alone (not lit on her, <see cref="GearContext.LitBy"/>; every
    /// other activation requirement met with her lore at its ItemDifficulty), with what lighting it brings her (<see cref="WearScore.LitGain"/>): a want of its own, the gear phase re-wields it once her lore is there.
    /// </summary>
    /// <param name="judge">The wear pick (its <see cref="SelfEquipJudge.Wear"/> terms set).</param>
    /// <param name="worn">The pieces she wears.</param>
    /// <param name="skills">Her numbers.</param>
    public static IReadOnlyList<LoreWant> WornWants(SelfEquipJudge judge, IReadOnlyList<WornPiece> worn, IGearSkills skills)
    {
        ArgumentNullException.ThrowIfNull(judge);
        ArgumentNullException.ThrowIfNull(worn);
        ArgumentNullException.ThrowIfNull(skills);
        var wants = new List<LoreWant>();
        if (judge.Wear is not { } terms)
        {
            return wants;
        }

        var context = judge.Context(skills);
        foreach (var w in worn)
        {
            if (WornWant(context, terms, worn, w, skills) is { } want)
            {
                wants.Add(want);
            }
        }

        return wants;
    }

    /// <summary>
    /// Whether the worn <paramref name="piece"/> waits on her Arcane Lore (see <see cref="WornWants"/>), and its want; null when it does not. The one reading of it: the loot step asks the spend on it, and the spend's facts list it.
    /// </summary>
    /// <param name="judge">The wear pick (its <see cref="SelfEquipJudge.Wear"/> terms set; none: null).</param>
    /// <param name="worn">The pieces she wears.</param>
    /// <param name="piece">The worn piece read.</param>
    /// <param name="skills">Her numbers.</param>
    public static LoreWant? WornWant(SelfEquipJudge judge, IReadOnlyList<WornPiece> worn, WornPiece piece, IGearSkills skills)
    {
        ArgumentNullException.ThrowIfNull(judge);
        ArgumentNullException.ThrowIfNull(skills);
        return judge.Wear is { } terms ? WornWant(judge.Context(skills), terms, worn, piece, skills) : null;
    }

    private static LoreWant? WornWant(GearContext context, WearTerms terms, IReadOnlyList<WornPiece> worn, WornPiece w, IGearSkills skills)
    {
        if ((w.ItemType & SelfEquipJudge.CasterType) != 0 || w.Appraisal is not { IsNotFound: false } a || context.LitBy?.Invoke(w.Guid) == true
            || SelfEquipJudge.LoreShort(a, skills, out var lore, out var difficulty) is null || WearScore.SpellsOff(a, SelfEquipJudge.WithLore(skills, lore, difficulty)) is not null)
        {
            return null;
        }

        var gain = WearScore.LitGain(worn, context, terms, lore, difficulty);
        return gain > Eps ? new LoreWant(w.Guid, w.Name, difficulty, SelfEquipKind.Wear, gain, 0) { Worn = true, EquipmentPoints = context.Outfit is { Mode: Quartermaster.GearJudgeMode.On, Gear: not null } } : null;
    }

    /// <summary>
    /// The planned armour set's want (docs/session.md section 65, "The cantrip set"): a set the wardrobe wants with pieces dark for her Arcane Lore alone wants the highest of their ItemDifficulties, all within the lore she can
    /// reach, with what lighting them adds to the set (<see cref="Quartermaster.ArmourSetPlan.LoreGain"/>) as the want's gain. The spend weighs it by its own rules beside the single pieces. Null for a plan with no dark piece.
    /// </summary>
    /// <param name="plan">The plan.</param>
    public static LoreWant? SetWant(Quartermaster.ArmourSetPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!(plan.Wanted || plan.Kind == Quartermaster.ArmourSetKind.Lore) || plan.LoreWanted <= 0 || plan.Dark.Count == 0 || plan.LoreGain <= Eps)
        {
            return null;
        }

        var top = plan.Dark.OrderByDescending(p => p.Piece.Appraisal?.Int(AppraisalIds.ArcaneLore) ?? 0).ThenBy(p => p.Guid).First();
        return new LoreWant(top.Guid, string.Create(CultureInfo.InvariantCulture, $"the armour set's {top.Piece.Name} ({plan.Pieces.Count} pieces, {plan.Dark.Count} dark)"), plan.LoreWanted, plan.Kind == Quartermaster.ArmourSetKind.Wear ? SelfEquipKind.Wear : SelfEquipKind.Replace, plan.LoreGain, 0)
        {
            Ruled = plan.Kind == Quartermaster.ArmourSetKind.Lore,
            EquipmentPoints = plan.EquipmentPoints,
        };
    }

    /// <summary>
    /// What the experience spend reads for the Arcane Lore rule: the held pieces (<see cref="Wants"/>) and the worn ones (<see cref="WornWants"/>) that wait on her lore, judged by the trip's last wear pick, or, before a visit has made one
    /// this run, by the session's wear judge on the ground with the terms of her now (<see cref="Quartermaster.Wardrobe.JudgeWithTerms"/>, the loot step's own), so a worn piece the loot step asks the spend on is a want here too;
    /// her lore on her own (<see cref="StandingLore.OwnOf"/>); her rate.
    /// </summary>
    /// <param name="q">Her qualities.</param>
    /// <param name="book">The spell ids her book holds.</param>
    /// <param name="tripPick">The trip's last wear pick, or null when no visit made one this run.</param>
    /// <param name="sessionJudge">The session's wear judge with terms, made only when no trip's pick is held, or the held one was made while the outfit score had none (<see cref="SelfEquipJudge.OutfitAbsent"/>).</param>
    /// <param name="held">The pieces in her packs and the bank (<see cref="HeldPieces"/>).</param>
    /// <param name="worn">The pieces she wears.</param>
    /// <param name="rate">Her measured experience an hour, or null.</param>
    /// <param name="rateWhy">Where the rate comes from.</param>
    /// <param name="set">The armour set the wardrobe plans (<see cref="SetWant"/>), or null.</param>
    public static LoreSpendFacts Facts(PlayerQualities q, IEnumerable<uint> book, SelfEquipJudge? tripPick, Func<SelfEquipJudge> sessionJudge, IReadOnlyList<GearCandidate> held, IReadOnlyList<WornPiece> worn, double? rate, string rateWhy, Quartermaster.ArmourSetPlan? set = null)
    {
        ArgumentNullException.ThrowIfNull(q);
        ArgumentNullException.ThrowIfNull(sessionJudge);
        var standing = StandingLore.OwnOf(q, book, out var loreWhy); // her gear's lore is read on her own buffs: the bot's lines lapse
        // a trip's pick made while the outfit score had no terms (its ground's reference pack was still being worked out) is the judge of before: it is read again on the session's judge, which asks the desk afresh
        var staleTrip = tripPick is { OutfitAbsent: not null };
        var judge = tripPick is { Wear: not null } && !staleTrip ? tripPick : sessionJudge();
        if (judge.Wear is not { } terms)
        {
            return new LoreSpendFacts([], standing, loreWhy + "; the wear judge holds no terms: no piece is read", null, null, rate, rateWhy);
        }

        var skills = new QualitiesSkills(q);
        var wants = Wants(judge, held, worn, skills).Concat(WornWants(judge, worn, skills)).ToList();
        if (set is not null && SetWant(set) is { } whole)
        {
            wants.Add(whole);
        }
        var by = ReferenceEquals(judge, tripPick)
            ? "the trip's last wear pick"
            : "the session's wear judge on the ground (" + (staleTrip ? "the trip's last pick was made before the outfit score had its terms: " + tripPick!.OutfitAbsent : "no visit has made a pick this run") + ")";
        if (judge.OutfitAbsent is { } absent && !staleTrip)
        {
            by += "; " + absent;
        }

        return new LoreSpendFacts(wants, standing, loreWhy + "; judged by " + by, judge.Context(skills), terms, rate, rateWhy);
    }

    /// <summary>
    /// The armour, clothing and jewellery pieces in her packs (not worn), with the appraisals the session holds, and the great pieces the real bot holds for her (M6 item 17 R5: <see cref="BuffBot.BankBook"/>, each with the appraisal she
    /// read before the give, so a banked piece still waits on her Arcane Lore): what <see cref="Wants"/> reads.
    /// </summary>
    /// <param name="state">The read model.</param>
    public static List<GearCandidate> HeldPieces(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var list = new List<GearCandidate>();
        foreach (var item in PackLayout.Items(state))
        {
            if (state.Objects.TryGet(item.Guid, out var o) && (o.ItemType & KeepAsideRule.WearableTypes) != 0 && state.Self.Inventory.Find(item.Guid).Kind != InventoryPlaceKind.Equipped)
            {
                list.Add(SelfEquipJudge.CandidateOf(state, o));
            }
        }

        list.AddRange(BuffBot.BankBook.Shared.Candidates());
        return list;
    }

    /// <summary>The decision (see the class remarks).</summary>
    /// <param name="table">The XpTable.</param>
    /// <param name="q">Her qualities now.</param>
    /// <param name="facts">The pieces, her lore, the pick's terms and her rate.</param>
    /// <param name="pool">The unassigned experience now.</param>
    /// <param name="floorsOwed">The experience the floors take first from the pool.</param>
    /// <param name="skills">The skills they are weighed against (<see cref="SpendSplit.Weighed"/>). Null (the default): the war mage's.</param>
    public static LoreSpendDecision Decide(XpTableData table, PlayerQualities q, LoreSpendFacts facts, long pool, long floorsOwed, IReadOnlyList<uint>? skills = null)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(q);
        ArgumentNullException.ThrowIfNull(facts);
        var c = CultureInfo.InvariantCulture;
        if (facts.Wants.Count == 0)
        {
            return new LoreSpendDecision(null, null, 0, $"no piece she holds waits on her Arcane Lore ({facts.Lore}): no rank is bought", []);
        }

        if (facts.Standing is not { } standing)
        {
            return new LoreSpendDecision(null, null, 0, string.Create(c, $"{facts.Wants.Count} piece(s) wait on her Arcane Lore, but {facts.Lore}: no rank is bought"), []);
        }

        if (!q.TryGetSkill(MageTemplate.ArcaneLore, out var skill) || skill.AdvancementClass < SkillRules.TrainedClass)
        {
            return new LoreSpendDecision(null, null, 0, string.Create(c, $"{facts.Wants.Count} piece(s) wait on her Arcane Lore, but it is not trained: no rank of it can be bought"), []);
        }

        if (facts.Context is not { } context || facts.Terms is not { } terms)
        {
            return new LoreSpendDecision(null, null, 0, string.Create(c, $"{facts.Wants.Count} piece(s) wait on her Arcane Lore, but no wear pick's terms are held to weigh the same experience on her magic skills: no rank is bought"), []);
        }

        if (Unweighed(q, skills) is { } unweighed && !facts.Wants.Any(w => w.Ruled))
        {
            return new LoreSpendDecision(null, null, 0, string.Create(c, $"{facts.Wants.Count} piece(s) wait on the character's Arcane Lore, but {unweighed}: no rank is bought"), []) { Loud = true };
        }

        var specialized = skill.AdvancementClass >= SkillRules.SpecializedClass;
        var list = specialized ? table.SpecializedSkillXpList : table.TrainedSkillXpList;
        var from = (int)skill.Ranks;
        var spent = (long)skill.Experience;
        var allocations = CasterSpend.Allocations(table, q, pool, floorsOwed, out var reach);
        var others = new List<string>();
        var fits = new List<(LoreWant Want, int To, long Cost, int By, string Line)>();
        foreach (var want in facts.Wants.OrderBy(w => w.Difficulty).ThenByDescending(w => w.Gain).ThenBy(w => w.Guid))
        {
            var head = string.Create(c, $"'{want.Name}' 0x{want.Guid:X8}: ItemDifficulty {want.Difficulty} against her Arcane Lore {standing}");
            var points = want.Difficulty - standing;
            if (points <= 0)
            {
                others.Add(head + ": met at the wield: the next visit's gear pick lights it, no rank is bought");
                continue;
            }

            var to = from + points;
            if (to >= list.Count)
            {
                others.Add(string.Create(c, $"{head}: {points} point(s), Arcane Lore ranks {from} -> {to} is past its rank cap {list.Count - 1}: no rank is bought"));
                continue;
            }

            var prices = new List<long>();
            for (var r = from; r < to; r++)
            {
                prices.Add(Math.Max(0, (long)list[r + 1] - Math.Max(spent, (long)list[r])));
            }

            var cost = Math.Max(0, (long)list[to] - spent);
            var (alternative, alternativeWhy) = Alternative(table, q, cost, context, terms, skills);
            if (want.EquipmentPoints && double.IsFinite(alternative))
            {
                alternative = Quartermaster.OutfitScore.PointsForRateGain(alternative);
                alternativeWhy += string.Create(c, $" ({alternative:0.###} equipment points)");
            }

            var pays = want.Ruled || want.Gain > alternative + Eps;
            var by = CasterSpend.ReachedBy(prices, allocations);
            var time = facts.XpPerHour is > 0 and var rate ? string.Create(c, $"{cost / rate:0.0} h of her play at {rate:N0} an hour ({facts.Rate})") : $"the time is not priced: {facts.Rate}";
            var perMillion = cost > 0 ? want.Gain / (cost / 1_000_000.0) : double.PositiveInfinity;
            var line = string.Create(
                c,
                $"{head}: {points} point(s), Arcane Lore ranks {from} -> {to} for {cost:N0} ({time}); {want.Verdict} ({(double.IsPositiveInfinity(perMillion) ? "free" : perMillion.ToString("0.###", c) + " a million")}); the same experience on her magic skills: {alternativeWhy}: {(pays ? "it pays" : "it does not pay")}; {(by >= 0 ? "in reach by " + (by switch { 0 => "this allocation", 1 => "the next level-up's", _ => "the level-up after it" }) : "out of reach")} of {reach}");
            if (want.Ruled)
            {
                line += ": the robe's rule buys it whatever the comparison (out of the robe at three lit great lines)";
            }

            if (!pays || by < 0)
            {
                others.Add(line + ": no rank is bought");
                continue;
            }

            fits.Add((want, to, cost, by, line));
        }

        if (fits.Count == 0)
        {
            return new LoreSpendDecision(null, null, 0, string.Create(c, $"none of the {facts.Wants.Count} piece(s) that wait on her Arcane Lore ({facts.Lore}) pays and is in reach: no rank is bought"), others);
        }

        // M6 14 own lore (the owner, 2026-11-17): the highest activation among the pieces that pay and are in reach: its ranks light every one below it too
        var best = fits.OrderByDescending(f => f.Want.Difficulty).ThenByDescending(f => f.Want.Gain).ThenBy(f => f.Want.Guid).First();
        foreach (var f in fits.Where(f => f.Want != best.Want))
        {
            others.Add(f.Line + string.Create(c, $": it pays, and the ranks toward '{best.Want.Name}' 0x{best.Want.Guid:X8} ({best.Want.Difficulty}) light it too"));
        }

        var target = new StatTarget(MageStatKind.Skill, MageTemplate.ArcaneLore, MageTemplate.SkillName(MageTemplate.ArcaneLore), specialized, best.To);
        return new LoreSpendDecision(best.Want, target, best.Cost, string.Create(c, $"buy first: {best.Line}; {facts.Lore}; the spend buys them after the floors and before every share, and the next visit's gear pick wears it"), others);
    }

    private static (double Gain, string Why) Alternative(XpTableData table, PlayerQualities q, long xp, GearContext context, WearTerms terms, IReadOnlyList<uint>? skills) => MagicSkillsWorth(table, q, xp, context, terms, wholeRanks: true, skills);

    /// <summary>
    /// Why the same experience on the skills the spend raises cannot be weighed, or null when it can: the pick has a term for the five magic skills alone (<see cref="WearScore.SkillPoints"/>), so what a rank of any other trained one
    /// is worth is not known.
    /// </summary>
    /// <param name="q">The player's qualities.</param>
    /// <param name="skills">The skills the spend raises. Null: the war mage's.</param>
    public static string? Unweighed(PlayerQualities q, IReadOnlyList<uint>? skills)
    {
        ArgumentNullException.ThrowIfNull(q);
        var names = (skills ?? MageTemplate.ClimberMagicSkills).Where(id => !MageTemplate.IsMagicPlanSkill(id) && q.TryGetSkill(id, out var s) && s.AdvancementClass >= SkillRules.TrainedClass).Select(MageTemplate.SkillName).ToArray();
        return names.Length == 0 ? null : $"TODO(fighter-spend-worth): no term of the wear pick weighs {string.Join(", ", names)}, so what the same experience is worth on them is not known";
    }

    /// <summary>
    /// What <paramref name="xp"/> experience brings her on her magic skills by the pick's terms (<see cref="WearScore.SkillPoints"/>): for each of the skills her spend raises (<paramref name="skills"/>) she has trained, the ranks it buys
    /// from where she stands; the best of them, named. Infinite, so that nothing is bought against it, while a skill of them has no term (<see cref="Unweighed"/>). With <paramref name="wholeRanks"/> false the part of the next rank it pays for counts pro rata (<see cref="RunSpend"/>: a rank of Run costs a small part of a magic rank).
    /// </summary>
    /// <param name="table">The XpTable.</param>
    /// <param name="q">Her qualities.</param>
    /// <param name="xp">The experience weighed.</param>
    /// <param name="context">The pick's context of her.</param>
    /// <param name="terms">The pick's terms.</param>
    /// <param name="wholeRanks">True: only the whole ranks it buys count (the Arcane Lore rule).</param>
    /// <param name="skills">The skills they are weighed against (<see cref="SpendSplit.Weighed"/>). Null (the default): the war mage's.</param>
    public static (double Gain, string Why) MagicSkillsWorth(XpTableData table, PlayerQualities q, long xp, GearContext context, WearTerms terms, bool wholeRanks, IReadOnlyList<uint>? skills = null)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(q);
        var c = CultureInfo.InvariantCulture;
        if (Unweighed(q, skills) is { } unweighed)
        {
            return (double.PositiveInfinity, unweighed);
        }

        var best = (Gain: 0.0, Why: string.Create(c, $"{xp:N0} buys no rank of a magic skill she has trained that the pick weighs: 0% of her hour"));
        foreach (var id in skills ?? MageTemplate.ClimberMagicSkills)
        {
            if (!q.TryGetSkill(id, out var s) || s.AdvancementClass < SkillRules.TrainedClass)
            {
                continue;
            }

            var list = s.AdvancementClass >= SkillRules.SpecializedClass ? table.SpecializedSkillXpList : table.TrainedSkillXpList;
            var from = (int)s.Ranks;
            var to = from;
            while (to + 1 < list.Count && (long)list[to + 1] - s.Experience <= xp)
            {
                to++;
            }

            var whole = to - from;
            var next = to + 1 < list.Count ? (long)list[to + 1] - Math.Max(s.Experience, (long)list[to]) : 0;
            var fraction = !wholeRanks && next > 0 ? (double)Math.Max(0, xp - Math.Max(0, (long)list[to] - s.Experience)) / next : 0;
            if (whole == 0 && fraction <= 0)
            {
                continue;
            }

            var part = WearScore.SkillPoints(id, whole, context, terms);
            var gain = part.Value;
            if (fraction > 0)
            {
                // between whole ranks, pro rata: a term that rounds the skill (Mana Conversion's cost a cast) reads a part of a point as nothing, or as a whole one
                var upper = WearScore.SkillPoints(id, whole + 1, context, terms);
                gain += fraction * (upper.Value - part.Value);
                part = upper;
            }

            if (gain > best.Gain)
            {
                best = (gain, wholeRanks
                    ? string.Create(c, $"{whole} rank(s) of {MageTemplate.SkillName(id)} ({from} -> {to}), {gain:0.###}% of her hour ({part})")
                    : string.Create(c, $"{whole + fraction:0.#####} rank(s) of {MageTemplate.SkillName(id)} at {from} ({next:N0} its next rank), {gain:0.#####}% of her hour, pro rata between {whole} and {whole + 1} (at {whole + 1}: {part})"));
            }
        }

        return best;
    }
}
