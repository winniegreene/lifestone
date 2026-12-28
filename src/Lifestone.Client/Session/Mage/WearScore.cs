using System.Globalization;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Session.Mage;

/// <summary>One cantrip's row: its tier and family (the spell's name is "&lt;tier&gt; &lt;family&gt;") and what it does (<see cref="BuffStatMod"/>).</summary>
/// <param name="Id">The spell id.</param>
/// <param name="Tier">Minor, Major, Epic or Legendary.</param>
/// <param name="Family">The family ("War Magic Aptitude").</param>
/// <param name="Mod">The spell table's row.</param>
public readonly record struct CantripRow(uint Id, string Tier, string Family, BuffStatMod Mod)
{
    /// <summary>The spell's name as the world names it.</summary>
    public string Name => Tier + " " + Family;
}

/// <summary>
/// M6 14 (<c>m6-armour</c>): the cantrips the armour and jewellery pick reads, by spell id, from a read-only SELECT of the world's spell table (2026-11-13: <c>SELECT id, name, stat_Mod_Type, stat_Mod_Key, stat_Mod_Val FROM spell</c>
/// for the Minor, Major, Epic and Legendary rows of each family below): never assumed from the name. A skill or attribute row adds (0x9010 skill, 0x9001 attribute: 5, 15, 25, 35); a regeneration row multiplies (0x5008, keys 3 health,
/// 4 stamina, 5 mana: 1.15, 1.3, 1.45, 1.6). The armour cantrips (Impenetrability, Armor) are <see cref="GearScore.StatOf"/>'s.
/// </summary>
public static class CantripRows
{
    private const uint Skill = 0x9010, Attribute = 0x9001, Regen = 0x5008;
    private static readonly string[] Tiers = ["Minor", "Major", "Epic", "Legendary"];

    /// <summary>The rows by spell id.</summary>
    public static IReadOnlyDictionary<uint, CantripRow> BySpell { get; } = Build();

    /// <summary>The row of <paramref name="spell"/>, or null when it is no cantrip the pick reads.</summary>
    /// <param name="spell">The spell id.</param>
    public static CantripRow? Of(uint spell) => BySpell.TryGetValue(spell, out var row) ? row : null;

    private static Dictionary<uint, CantripRow> Build()
    {
        var rows = new Dictionary<uint, CantripRow>();
        void Add(string family, uint type, uint key, uint[] ids, double[] values)
        {
            for (var i = 0; i < ids.Length; i++)
            {
                rows[ids[i]] = new CantripRow(ids[i], Tiers[i], family, new BuffStatMod(ids[i], type, key, values[i]));
            }
        }

        double[] points = [5, 15, 25, 35];
        double[] rates = [1.15, 1.3, 1.45, 1.6];
        Add("War Magic Aptitude", Skill, MageTemplate.WarMagic, [2569, 2534, 4715, 6075], points);
        Add("Life Magic Aptitude", Skill, MageTemplate.LifeMagic, [2555, 2520, 4700, 6060], points);
        Add("Creature Enchantment Aptitude", Skill, MageTemplate.CreatureEnchantment, [2542, 2507, 4689, 6046], points);
        Add("Item Enchantment Aptitude", Skill, MageTemplate.ItemEnchantment, [2551, 2516, 4697, 6056], points);
        Add("Mana Conversion Prowess", Skill, MageTemplate.ManaConversion, [2560, 2525, 4705, 6064], points);
        Add("Arcane Prowess", Skill, MageTemplate.ArcaneLore, [2537, 2502, 4684, 6041], points);
        Add("Magic Resistance", Skill, MageTemplate.MagicDefense, [2559, 2524, 4704, 6063], points);
        Add("Invulnerability", Skill, MageTemplate.MeleeDefense, [2550, 2515, 4696, 6055], points);
        Add("Focus", Attribute, MageTemplate.Focus, [2581, 2574, 3964, 6105], points);
        Add("Willpower", Attribute, MageTemplate.Self, [2584, 2577, 4227, 6101], points);
        Add("Strength", Attribute, 1, [2583, 2576, 3965, 6107], points);
        Add("Endurance", Attribute, 2, [2580, 2573, 4226, 6104], points);
        Add("Mana Gain", Regen, 5, [2627, 2624, 4681, 6078], rates);
        Add("Health Gain", Regen, 3, [2626, 2623, 4680, 6077], rates);
        Add("Stamina Gain", Regen, 4, [2628, 2625, 4682, 6076], rates);
        return rows;
    }
}

/// <summary>M6 14 (<c>m6-armour</c>): the levels of her four armour lines the armour term reads (0: none): Armor Self and her protection on her, Impenetrability and the bane on every worn piece of armour.</summary>
/// <param name="ArmorSelf">Armor Self's level.</param>
/// <param name="Protection">The protection's level.</param>
/// <param name="Impenetrability">Impenetrability's level.</param>
/// <param name="Bane">The bane's level.</param>
public sealed record ArmourLines(int ArmorSelf, int Protection, int Impenetrability, int Bane)
{
    /// <summary>No line.</summary>
    public static ArmourLines None { get; } = new(0, 0, 0, 0);

    /// <summary>The lines a rung's gate holds her to (<see cref="RungGate"/>: Armor Self, Bludgeon Protection Self, Impenetrability, Bludgeon Bane), or <see cref="None"/>.</summary>
    /// <param name="gate">The gate, or null.</param>
    public static ArmourLines Of(RungGate? gate)
    {
        int At(string line) => gate?.Lines.FirstOrDefault(l => string.Equals(l.Line, line, StringComparison.Ordinal))?.Level ?? 0;
        return gate is null ? None : new ArmourLines(At("Armor Self"), At("Bludgeon Protection Self"), At("Impenetrability"), At("Bludgeon Bane"));
    }

    /// <inheritdoc/>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"Armor Self {ArmorSelf}, protection {Protection}, Impenetrability {Impenetrability}, bane {Bane}");
}

/// <summary>
/// M6 14 (<c>m6-armour</c>): what the armour and jewellery pick reads besides the pieces and her skills: the ladder's weights, the caster terms (the plan's bolt, the damage and mana weights), the ground's Magic Defense, the rung's hitter,
/// her armour lines, and her load (the capacity, the burden she keeps after a sale, whether the ground has jumps).
/// </summary>
/// <param name="Weights">The ladder's weights.</param>
/// <param name="Caster">The caster score's terms (its weights, its bolt).</param>
/// <param name="TargetMagicDefence">The ground's targets' Magic Defense (the resist roll's difficulty), 0 when not known.</param>
/// <param name="Hitter">The rung's hardest hitter, or null.</param>
/// <param name="Lines">Her armour lines.</param>
public sealed record WearTerms(LadderWearScore Weights, CasterTerms Caster, int TargetMagicDefence, LadderHitter? Hitter, ArmourLines Lines)
{
    /// <summary>Terms of no ground: the default weights, no bolt, no hitter, no line.</summary>
    public static WearTerms Default { get; } = new(LadderWearScore.Default, CasterTerms.Default, 0, null, ArmourLines.None);

    /// <summary>Her burden capacity now (150 x her current Strength), or null.</summary>
    public int? Capacity { get; init; }

    /// <summary>The burden she keeps after a sale: the worn set and the kept pack, no held gear and no loot; null when not read.</summary>
    public int? KeptBurden { get; init; }

    /// <summary>
    /// M6 16 Q10d: true for a worn piece that stays in her pack once it is taken off, because the sale keeps it (a great-cantrip piece, a noted or review piece, rotation gear, a leather-set
    /// piece, a caster her gear rules need): its burden is not saved by the swap. Null: none stays (an attuned piece still stays, by its own rule).
    /// </summary>
    public Func<WornPiece, bool>? StaysInPack { get; init; }

    /// <summary>True on a ground whose walk takes a running jump (<see cref="HuntingGround.Jumps"/>): the hard stop of the load.</summary>
    public bool Jumps { get; init; }

    /// <summary>M6 14 capacity: the burden she carries now (her live load, the loot in), or null (the kept burden stands in).</summary>
    public int? Carried { get; init; }

    /// <summary>M6 14 capacity: the loot's load line in percent of the capacity (<see cref="MageLootThresholds.LoadLinePercent"/>).</summary>
    public int LoadLinePercent { get; init; } = MageLootThresholds.DefaultLoadLinePercent;

    /// <summary>M6 14 capacity: her load as the capacity term reads it (<see cref="GearScore.CapacityPart"/>), or null while the capacity or every burden is unread.</summary>
    public CapacityLoad? Load => Capacity is > 0 && (Carried ?? KeptBurden) is { } carried ? new CapacityLoad(Capacity.Value, carried, LoadLinePercent, Weights.Burden) : null;

    /// <summary>True for one who swings: the weights price a mage's casts, so his fights judge a piece (<see cref="GearContext.Outfit"/>) and with no terms of them he keeps what he wears.</summary>
    public bool FightsAlone { get; init; }

    /// <summary>Where the hitter and the lines came from, for the log.</summary>
    public string Source { get; init; } = "no ground";

    /// <summary>The terms as the log prints them.</summary>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"weights {Weights}; target Magic Defense {TargetMagicDefence}; hitter {(Hitter is { } h ? $"{h.Name} (hit {h.Hit})" : "none")}; lines {Lines}; capacity {Capacity?.ToString(CultureInfo.InvariantCulture) ?? "unread"}, carried {Carried?.ToString(CultureInfo.InvariantCulture) ?? "unread"} (load line {LoadLinePercent}%), kept burden {KeptBurden?.ToString(CultureInfo.InvariantCulture) ?? "unread"}, jumps {(Jumps ? "yes" : "no")}; {Source}");
}

/// <summary>The pick's verdict on a whole armour set put on at once (<see cref="WearScore.JudgeSet"/>).</summary>
/// <param name="Better">True when the set beats what it takes off.</param>
/// <param name="Gain">The worn set's score with it on, less the score now, in percent of the hour.</param>
/// <param name="Displaced">The worn pieces it takes off.</param>
/// <param name="Why">The decision's reason with the numbers.</param>
public sealed record ArmourSetPick(bool Better, double Gain, IReadOnlyList<WornPiece> Displaced, string Why)
{
    /// <summary>The great cantrips lit on her with the set on: the tier of each family of the judge's priority in its order, then the sum of the rest's tiers (empty when the set was refused before the terms).</summary>
    public IReadOnlyList<int> Great { get; init; } = [];

    /// <summary>The core cantrips' part of the gain, in percent of the hour.</summary>
    public double Cantrips { get; init; }

    /// <summary>
    /// Orders two sets as the wear pick orders a swap: the one the judge calls better first; then the great cantrips lit, family by family down the judge's priority, then the rest; then the core cantrips; then the gain.
    /// </summary>
    /// <param name="other">The other set's verdict.</param>
    public int CompareTo(ArmourSetPick other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (Better != other.Better)
        {
            return Better ? 1 : -1;
        }

        var great = CompareGreat(Great, other.Great);
        if (great != 0)
        {
            return great;
        }

        return Math.Abs(Cantrips - other.Cantrips) > 1e-6 ? Cantrips.CompareTo(other.Cantrips) : Gain.CompareTo(other.Gain);
    }

    /// <summary>Orders two <see cref="Great"/> keys family by family down the judge's priority, then the rest: positive when <paramref name="a"/> lights more.</summary>
    /// <param name="a">One key.</param>
    /// <param name="b">The other.</param>
    public static int CompareGreat(IReadOnlyList<int>? a, IReadOnlyList<int>? b)
    {
        a ??= [];
        b ??= [];
        for (var i = 0; i < Math.Max(a.Count, b.Count); i++)
        {
            var (x, y) = (i < a.Count ? a[i] : 0, i < b.Count ? b[i] : 0);
            if (x != y)
            {
                return x.CompareTo(y);
            }
        }

        return 0;
    }
}

/// <summary>The pick's verdict on one piece: what to do, the pieces it displaces, the gain and its parts, and the two sides' own numbers for the log.</summary>
/// <param name="Kind">Wear (a free slot), Replace (displaces <see cref="Displaced"/>), Review (kept for the next visit) or None.</param>
/// <param name="Candidate">The piece.</param>
/// <param name="Location">Where it goes on.</param>
/// <param name="Displaced">The worn pieces it takes off.</param>
/// <param name="Gain">The change in the active outfit score.</param>
/// <param name="Parts">The gain's terms.</param>
/// <param name="Why">The decision's reason with the numbers.</param>
public sealed record WearPick(SelfEquipKind Kind, GearCandidate Candidate, uint Location, IReadOnlyList<WornPiece> Displaced, double Gain, IReadOnlyList<GearScorePart> Parts, string Why)
{
    /// <summary>The gain of its cantrips alone (requirements aside: what it would add were its spells on).</summary>
    public double CantripsAsIf { get; init; }

    internal bool PendingSwap { get; init; }
    internal bool IsUpgrade => PendingSwap || Kind is SelfEquipKind.Wear or SelfEquipKind.Replace;

    /// <summary>The candidate's own number: the set with it on, less the set with it off (its displaced pieces off too).</summary>
    public double Own { get; init; }

    /// <summary>The displaced pieces' own number: the set now, less the set with them off.</summary>
    public double DisplacedOwn { get; init; }

    /// <summary>
    /// M6 14 (<c>m6-lore-spend</c>): for a <see cref="SelfEquipKind.Review"/> whose spells stay off for her Arcane Lore alone: the piece's ItemDifficulty, the Arcane Lore that would light them; null otherwise. With it, <see cref="LoreKind"/>,
    /// <see cref="LoreGain"/> and <see cref="LoreMargin"/> are the pick's own verdict at that lore (the experience spend reads them: <see cref="LoreSpend"/>).
    /// </summary>
    public int? LoreNeed { get; init; }

    /// <summary>M6 14 (<c>m6-lore-spend</c>): what the pick would do with her Arcane Lore at <see cref="LoreNeed"/> (Wear or Replace).</summary>
    public SelfEquipKind LoreKind { get; init; }

    /// <summary>M6 14 (<c>m6-lore-spend</c>): the pick's gain at that lore, in percent of her hour.</summary>
    public double LoreGain { get; init; }

    /// <summary>M6 14 (<c>m6-lore-spend</c>): the margin that gain beat (0 in a free slot, the swap margin over a displaced piece).</summary>
    public double LoreMargin { get; init; }

    /// <summary>The value of one term by name, or 0.</summary>
    /// <param name="name">The term's name.</param>
    public double Part(string name) => Parts.FirstOrDefault(p => p.Name == name).Value;

    /// <summary>As the self-equip's choice (the first displaced piece is <see cref="SelfEquipChoice.Replaces"/>, all of them <see cref="SelfEquipChoice.Displaced"/>).</summary>
    public SelfEquipChoice ToChoice() =>
        new(Kind, Candidate.Guid, Candidate.Name, Location, Displaced.Count == 0 ? 0 : Displaced[0].Guid, "wear pick: " + Why)
        {
            UpgradeGain = IsUpgrade ? Gain : null,
            Displaced = [.. Displaced.Select(d => d.Guid)],
            LoreNeed = LoreNeed,
            LoreKind = LoreKind,
            LoreGain = LoreGain,
            LoreMargin = LoreMargin,
        };
}

/// <summary>
/// Armour and jewellery use the same <see cref="Quartermaster.OutfitTerms"/> as the town search. Each comparison
/// scores the entire outfit left by the swap. What it displaces comes off (retail's layering: a worn piece
/// whose ClothingPriority overlaps its own, Creature_Equipment.cs:50-58, 93-101 @95ef426d; a ring or bracelet takes a free side, a necklace or trinket its one slot), and the difference is the gain.
/// </summary>
/// <remarks>
/// <para><b>Which spells count.</b> ACE activates a worn piece's spells only when its item mana is above 0 (<c>TryEquipObjectWithNetworking</c>, Player_Inventory.cs:313-315), its activation requirements are met
/// (<c>CheckUseRequirements</c>: Arcane Lore against ItemDifficulty, the skill, level, attribute and heritage limits, WorldObject_Use.cs:191-324; <see cref="SelfEquipJudge.ActivationUnmet"/>) and its mana is not exactly 1 (ACE zeroes it
/// and casts nothing, :338-342); a piece out of mana loses them (ManaConsumersTick, Player_Tick.cs:681-699). Of the cantrips of one family only the strongest counts: ACE reads the top layer of a spell category
/// (<c>GetEnchantments_TopLayer</c>, EnchantmentManager.cs:123-129, the layers by <c>Add</c>, :134-175), and the cantrip families are their own categories, apart from the buffs (the bot's War Magic Mastery Other VII stacks with an
/// aptitude). A piece whose wield requirement is unmet is never worn (<c>CheckWieldRequirement</c>, Player_Inventory.cs:2126-2229).</para>
/// <para><b>Fallback when the outfit score is off or unavailable</b> (the ladder's <see cref="LadderWearScore"/>, each reason in <c>sources.wear_score</c>): War Magic on the landed share of the plan's bolts (the cast chance at its power, factor 0.07, times the resist roll against
/// the ground's Magic Defense, factor 0.03: <c>SkillCheck.GetSkillChance</c>, SkillCheck.cs:9-22) by the caster score's damage weight; Mana Conversion on the mana model's bolts a mana bar
/// (<see cref="ManaConversionModel.ExpectedCost"/>) by its mana weight; Life, Creature and Item Enchantment by a weight a point; Focus and Willpower through the formulas ((Focus + Self) / 4 to each magic skill, / 6 to Mana Conversion,
/// Self to the maximum mana); mana regeneration by the seconds of presses it saves; armour by the share of the hour her health costs on the rung, cut by the drop in her damage factor (<see cref="ArmorReport"/>'s ACE reading over the
/// ground's damage types); the burden as a cost on her capacity, and a hard stop where her kept load would pass the jump's line (<see cref="MageLootThresholds.JumpLoadLinePercent"/>) on a ground with jumps.</para>
/// </remarks>
public static class WearScore
{
    private const double Eps = 1e-6;
    private const uint MaxManaVital = MageTemplate.MaxMana;

    /// <summary>Judges <paramref name="candidate"/> against the worn set (see the class remarks).</summary>
    /// <param name="candidate">The piece, with its appraisal.</param>
    /// <param name="worn">The pieces worn now, with their appraisals.</param>
    /// <param name="context">Her numbers and the ground (<see cref="SelfEquipJudge.Context(IGearSkills)"/>).</param>
    /// <param name="terms">The pick's terms.</param>
    public static WearPick Judge(GearCandidate candidate, IReadOnlyList<WornPiece> worn, GearContext context, WearTerms terms)
    {
        ArgumentNullException.ThrowIfNull(context);

        // the outfit score (docs/rating.md, "An outfit's score"): on, its verdict is the one acted on and the robe guard is not asked (the outfit search owns the robe); report, it is written beside the old verdict
        if (context.Outfit is { Mode: Quartermaster.GearJudgeMode.On })
        {
            return JudgeOne(candidate, worn, context, terms);
        }

        ArgumentNullException.ThrowIfNull(terms);
        var old = terms.FightsAlone
            ? new WearPick(SelfEquipKind.None, candidate, 0, [], 0, [], Unrated)
            : JudgeOld(candidate, worn, context with { Outfit = null, OutfitAbsent = null }, terms);
        if (context.Outfit is { Mode: Quartermaster.GearJudgeMode.Report } report)
        {
            var would = JudgeOne(candidate, worn, context with { Outfit = report with { Mode = Quartermaster.GearJudgeMode.On } }, terms);
            return old with { Why = old.Why + "; outfit score (report): would " + Verb(would.Kind) + ": " + would.Why };
        }

        // the option on or in report with no terms at hand: the reason beside the verdict of before, so every judgment shows one or the other
        return context.OutfitAbsent is { } absent ? old with { Why = old.Why + "; " + absent } : old;
    }

    private const string Unrated = "his fights are not rated now, so he keeps what he wears";

    private static string Verb(SelfEquipKind kind) => kind switch
    {
        SelfEquipKind.Wear => "wear",
        SelfEquipKind.Replace => "replace",
        SelfEquipKind.Review => "keep for the review",
        _ => "leave",
    };

    private static WearPick JudgeOld(GearCandidate candidate, IReadOnlyList<WornPiece> worn, GearContext context, WearTerms terms)
    {
        var pick = JudgeOne(candidate, worn, context, terms);

        // the owner's armour rule (docs/autopilot-rules.md, "Gear and supplies"): her robe comes off only for a whole set (Quartermaster.ArmourSetRule), never for one piece that would leave a part it covers bare; the
        // cantrips-first and gain branches below the great-cantrip guard would take it off. Such a piece is kept for the review, so it is saved for a set
        if (pick.Kind is SelfEquipKind.Wear or SelfEquipKind.Replace && pick.Displaced.FirstOrDefault(d => (d.ItemType & SelfEquipJudge.CasterType) == 0 && (GearCoverage.OfWorn(d.Coverage, d.Location) & Quartermaster.ArmourSetRule.RobeCoverage) == Quartermaster.ArmourSetRule.RobeCoverage) is { } robe
            && ArmourLost(worn, [.. worn.Where(w => !pick.Displaced.Contains(w)), new WornPiece(candidate.Guid, candidate.Name, candidate.ItemType, pick.Location, candidate.Coverage, candidate.Appraisal)]) is { } bare)
        {
            return pick with { Kind = SelfEquipKind.Review, Why = string.Create(CultureInfo.InvariantCulture, $"kept for a whole set: '{robe.Name}' comes off only for a full set of cantrip armour, and this piece alone would leave her body unarmoured where it covers 0x{bare:X} now (the pick alone: {pick.Why})") };
        }

        return pick;
    }

    private static WearPick JudgeOne(GearCandidate candidate, IReadOnlyList<WornPiece> worn, GearContext context, WearTerms terms)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(worn);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(terms);
        WearPick None(string why) => new(SelfEquipKind.None, candidate, 0, [], 0, [], why);
        if (candidate.Appraisal is not { IsNotFound: false } a)
        {
            return None("no appraisal of it is held: not judged on a guess");
        }

        var slot = GearScore.SlotOf(candidate.ItemType, candidate.Coverage, candidate.ValidLocations);
        if (slot is not (GearSlot.Armour or GearSlot.Jewellery))
        {
            return None("not armour, clothing or jewellery");
        }

        if (worn.FirstOrDefault(w => w.Appraisal is not { IsNotFound: false } && (w.ItemType & SelfEquipJudge.CasterType) == 0) is { } unread)
        {
            return None(string.Create(CultureInfo.InvariantCulture, $"the worn '{unread.Name}' 0x{unread.Guid:X8} is not appraised: the set is not read whole, nothing is swapped on a guess"));
        }

        var (location, displaced, slotWhy) = Displaces(candidate, worn, context, terms);
        if (location == 0)
        {
            return None(slotWhy);
        }

        // a pinned piece is never displaced (docs/instructions.md section 4, "Pins and keeps"); when the great-cantrip guard holds for it too, the guard's words come first
        if (displaced.FirstOrDefault(d => context.IsPinned(d.Guid)) is { } pinnedPiece)
        {
            var kept = context.UsefulGreat is null ? null : GreatOnBody.KeepsOn(pinnedPiece, context.GreatOn(pinnedPiece.Guid, pinnedPiece.Appraisal), context.GreatOn(candidate.Guid, a));
            return None(kept is null
                ? SelfEquipJudge.PinnedLine("worn", pinnedPiece.Name, pinnedPiece.Guid, candidate.Name, "never taken off")
                : $"{kept}, and it is pinned (policy): never taken off; '{candidate.Name}' not worn");
        }

        var after = worn.Where(w => !displaced.Contains(w)).Append(new WornPiece(candidate.Guid, candidate.Name, candidate.ItemType, location, candidate.Coverage, a)).ToList();
        var wield = SelfEquipJudge.WieldUnmet(a, context.Skills);
        var spellsOff = SpellsOff(a, context.Skills);
        if (context.Outfit is { Mode: Quartermaster.GearJudgeMode.On } rating)
        {
            if (wield is not null)
            {
                return None("not worn: " + wield);
            }

            var burden = Burden(worn, after, terms, out var refused);
            if (refused is { } load)
            {
                return None("refused by the load: " + load.Note);
            }

            var (improvement, part) = OutfitGain(worn, after, context, rating, exact: false);
            WearPick Rated(SelfEquipKind kind, string why) => new(kind, candidate, location, displaced, improvement, [part, burden],
                string.Create(CultureInfo.InvariantCulture, $"outfit score: {why}, gain {improvement:0.###} {rating.Unit} = {part}"));

            var threshold = displaced.Count == 0 ? 0 : terms.Weights.SwapMargin;
            if (improvement <= threshold + Eps)
            {
                return LoreReview(string.Empty, Rated)
                    ?? Rated(SelfEquipKind.None, string.Create(CultureInfo.InvariantCulture, $"no gain over the margin {threshold:0.##}"));
            }

            // Loot can reserve a replacement now. Only the complete outfit plan can take a piece off.
            return displaced.Count == 0
                ? Rated(SelfEquipKind.Wear, "an upgrade in a free slot")
                : Rated(SelfEquipKind.Review, string.Create(CultureInfo.InvariantCulture, $"beats what it displaces by more than the swap margin {threshold:0.##}: no swap piece by piece; the outfit swap will decide it")) with { PendingSwap = true };
        }

        var parts = Delta(worn, after, context, terms, out var cantripNames);
        var asIf = Delta(worn, after, context, terms, out _, candidateAsIf: candidate.Guid);
        var cantripsAsIf = CantripTotal(asIf);
        var gain = parts.Sum(p => p.Name == "load" ? 0 : p.Value);
        var withoutCandidate = worn.Where(w => !displaced.Contains(w)).ToList();
        var own = Delta(withoutCandidate, after, context, terms, out _).Sum(p => p.Name == "load" ? 0 : p.Value);
        var displacedOwn = displaced.Count == 0 ? 0 : Delta(withoutCandidate, worn, context, terms, out _).Sum(p => p.Name == "load" ? 0 : p.Value);

        // M6 16 E5e5 (the owner's decision of 2026-11-18: an unusable great-cantrip piece is kept, and she wears what works): of the worn pieces this one would take off, the keepers whose great cantrip can never light
        // for her (GreatOnBody). They hold no slot by the guard below; the terms already score them on what they give (Tops and DamageFactor read a piece's spells only when they are on); every verdict names them
        var deadNote = string.Empty;
        if (context.UsefulGreat is not null)
        {
            foreach (var d in displaced)
            {
                if (context.GreatOn(d.Guid, d.Appraisal) is { Kind: GreatOnBodyKind.Never } never)
                {
                    deadNote += "; " + GreatOnBody.NoSlot(d, never);
                }
            }
        }

        var numbers = string.Create(
            CultureInfo.InvariantCulture,
            $"gain {gain:0.###}% of the hour = {string.Join(", ", parts)}; '{candidate.Name}' 0x{candidate.Guid:X8} own {own:0.###}{(cantripNames.Count == 0 ? string.Empty : " (" + string.Join(", ", cantripNames) + ")")} [armour level {ArmourBase.Level(a)}{(a.ArmorLevel is { } appraisedLevel && appraisedLevel != ArmourBase.Level(a) ? string.Create(CultureInfo.InvariantCulture, $" of its own (appraised {appraisedLevel} with the enchantments on it)") : string.Empty)}, burden {a.Burden ?? candidate.Burden}, coverage 0x{candidate.Coverage:X}, ItemDifficulty {a.Int(AppraisalIds.ArcaneLore)?.ToString(CultureInfo.InvariantCulture) ?? "none"} against Arcane Lore {context.Skills.Current(MageTemplate.ArcaneLore)?.ToString(CultureInfo.InvariantCulture) ?? "unread"}, item mana {a.ItemMana?.ToString(CultureInfo.InvariantCulture) ?? "none"}{(GearScore.Attuned(a) ? ", attuned" : string.Empty)}{(GearScore.Bonded(a) ? ", bonded" : string.Empty)}{(spellsOff is null ? string.Empty : ", spells off")}] against {(displaced.Count == 0 ? "a free slot" : string.Join(" + ", displaced.Select(d => $"'{d.Name}' 0x{d.Guid:X8}")) + string.Create(CultureInfo.InvariantCulture, $" own {displacedOwn:0.###}"))}{deadNote}");
        WearPick Pick(SelfEquipKind kind, string why) => new(kind, candidate, location, displaced, gain, parts, why + ": " + numbers) { CantripsAsIf = cantripsAsIf, Own = own, DisplacedOwn = displacedOwn };

        if (wield is not null)
        {
            return cantripsAsIf > terms.Weights.SwapMargin + Eps
                ? Pick(SelfEquipKind.Review, "its cantrips would be worth wearing but " + wield + ": kept for the review at the next visit")
                : Pick(SelfEquipKind.None, "not worn: " + wield);
        }

        if (parts.FirstOrDefault(p => p.Name == "load") is { Value: < 0, Note: { } stop })
        {
            return Pick(SelfEquipKind.None, "refused by the load: " + stop);
        }

        // M6 14 (m6-lore-spend; the owner, 2026-11-14: her experience spend raises Arcane Lore when gear she holds needs it): a piece whose spells stay off for her Arcane Lore alone is judged again as the pick would judge it with her lore at
        // its ItemDifficulty (every term, the armour, the burden and the load among them, not the cantrips alone); when the pick would then wear it, it is kept for the review with that verdict, which the experience spend reads (LoreSpend).
        WearPick? LoreReview(string lead, Func<SelfEquipKind, string, WearPick> reviewPick)
        {
            if (spellsOff is null || SelfEquipJudge.LoreShort(a, context.Skills, out var lore, out var difficulty) is null)
            {
                return null;
            }

            var lifted = SelfEquipJudge.WithLore(context.Skills, lore, difficulty);
            if (SpellsOff(a, lifted) is not null || JudgeOne(candidate, worn, context with { Skills = lifted }, terms) is not { IsUpgrade: true } at)
            {
                return null;
            }

            var atMargin = at.Displaced.Count == 0 ? 0 : terms.Weights.SwapMargin;
            var unit = context.Outfit?.Gear is null ? "% of the hour" : " equipment points";
            return reviewPick(SelfEquipKind.Review, lead + string.Create(CultureInfo.InvariantCulture, $"its spells would stay off ({spellsOff}); with Arcane Lore {difficulty} (its ItemDifficulty) the wear pick would {(at.Kind == SelfEquipKind.Wear ? "wear" : "replace with")} it, gain {at.Gain:0.###}{unit} over the margin {atMargin:0.##}: kept for the review at the next visit while the experience spend raises Arcane Lore"))
                with { LoreNeed = difficulty, LoreKind = at.Kind == SelfEquipKind.Wear ? SelfEquipKind.Wear : SelfEquipKind.Replace, LoreGain = at.Gain, LoreMargin = atMargin };
        }

        // M6 16 E5e2 (the owner's standing rule, asked of the pieces themselves): a worn piece that casts a great cantrip useful to her is never taken off for a piece that casts none. The terms below score her core cantrips
        // alone, so a worn piece whose great cantrip they do not score (a Major Invulnerability the keep-aside list names, a Major Endurance) is worth nothing to them and any gain would displace it; with every site
        // reading the keep-aside in force, the restore wears such pieces on every ground, and the next visit's pick must not take them off for plain armour
        // M6 16 E5e5: the guard asks the second question of both sides, "does its great cantrip count for her on her body": a worn keeper ACE can never light does not hold its slot (she wears what works), and a
        // candidate whose own great cantrip can never light is no reason to take a working one off
        // M6 sprint (m6-gear-lore; run 10, 2026-11-21 08:26:02): nor is a candidate whose own great cantrip cannot light now (ACE's activation refuses it at the wield): a working great cantrip is never put out for one that
        // stays dark. The lore spend's want stays: such a piece is kept for the review with the lore it waits on when the pick would wear it there (GreatOnBody.KeepsOn, the guards' one rule)
        if (displaced.Count > 0 && context.UsefulGreat is not null)
        {
            var itsOwn = context.GreatOn(candidate.Guid, a);
            foreach (var d in displaced)
            {
                if (GreatOnBody.KeepsOn(d, context.GreatOn(d.Guid, d.Appraisal), itsOwn) is { } kept)
                {
                    return (itsOwn.Kind == GreatOnBodyKind.NotYet ? LoreReview(kept + " now; ", Pick) : null) ?? Pick(SelfEquipKind.None, kept);
                }
            }
        }

        // M6 cantrips first (the owner, 2026-11-20: we need major cantrips; a lit major cantrip beats armour differences; armour barely matters so long as it is not terrible, and she has no unarmoured areas; priority goes to
        // Focus, Life, War, Endurance, Creature, Coordination, Strength, Quickness, then the rest): the great cantrips lit on her (Major or better, any family, ACE's top layer of each) are compared down that order, the first family
        // whose tier differs deciding, then the rest by their tiers; this comes before the core cantrips, the armour, the burden and the margin. Only a swap that would leave a part of her body unarmoured is refused
        var (great, greatWhy) = GreatCompare(worn, after, context);
        if (great > 0)
        {
            return ArmourLost(worn, after) is { } bare
                ? Pick(SelfEquipKind.None, string.Create(CultureInfo.InvariantCulture, $"great cantrips first ({GreatPriorityText}): {greatWhy}, but it would leave her body unarmoured where it covers 0x{bare:X} now"))
                : Pick(displaced.Count == 0 ? SelfEquipKind.Wear : SelfEquipKind.Replace, $"great cantrips first ({GreatPriorityText}): {greatWhy} (the armour differences are secondary)");
        }

        if (great < 0)
        {
            return Pick(SelfEquipKind.None, $"great cantrips first ({GreatPriorityText}): {greatWhy}");
        }

        // M6 14 (the owner, 2026-11-15: the aim is a Minor or better cantrip for her core attributes and skills in every slot; every other built-in spell, and even the armour's own numbers, are secondary): cantrips
        // first. A piece that raises her core cantrips (the cantrip parts: War, Life, Creature and Item, Mana Conversion, and Focus and Willpower through the mana pool and regeneration) is worn whatever its armour; one that
        // lowers them is not; only when they tie do the armour, the burden and the margin decide
        var cantripGain = CantripTotal(parts);
        if (cantripGain > Eps)
        {
            return Pick(displaced.Count == 0 ? SelfEquipKind.Wear : SelfEquipKind.Replace, string.Create(CultureInfo.InvariantCulture, $"cantrips first: it raises her core cantrips by {cantripGain:0.###}% of the hour (the armour and the rest are secondary)"));
        }

        if (cantripGain < -Eps)
        {
            return Pick(SelfEquipKind.None, string.Create(CultureInfo.InvariantCulture, $"cantrips first: it would lower her core cantrips by {-cantripGain:0.###}% of the hour"));
        }

        // M6 14 (the owner, 2026-11-15: cantrips are buffs on top of the spells, and invaluable): the swap margin keeps her from trading one useful piece for another of about the same worth; a displaced piece that brings her
        // nothing (its own number at or under 0: its spells overridden by the active ones, only its burden left) is no worth to protect, so any gain replaces it
        var margin = displaced.Count == 0 || displacedOwn <= Eps ? 0 : terms.Weights.SwapMargin;
        if (gain > margin + Eps)
        {
            return Pick(displaced.Count == 0 ? SelfEquipKind.Wear : SelfEquipKind.Replace, displaced.Count == 0 ? "an upgrade in a free slot" : string.Create(CultureInfo.InvariantCulture, $"beats what it displaces by more than the swap margin {margin:0.##}"));
        }

        // M6 14 (m6-lore-spend): the lore review (LoreReview, above)
        if (LoreReview(string.Empty, Pick) is { } review)
        {
            return review;
        }

        // A piece whose spells can never light for her (a skill she neither trains nor plans, another heritage; GreatOnBody.NeverActivates) has nothing for a later visit to find: a review would hold it at every visit
        // and keep the sale from ever releasing it. A keeper (a useful great cantrip) keeps its review: the owner's keeper rule is not touched here
        if (spellsOff is not null && cantripsAsIf > terms.Weights.SwapMargin + Eps && context.UsefulGreat?.Invoke(candidate.Guid) != true && GreatOnBody.NeverActivates(a, context.Skills, context.GreatJudge?.Plan) is { } neverWhy)
        {
            return Pick(SelfEquipKind.None, "its spells can never light for her (" + neverWhy + "): no review, no credit for them");
        }

        if (spellsOff is not null && cantripsAsIf > terms.Weights.SwapMargin + Eps)
        {
            return Pick(SelfEquipKind.Review, "its spells would stay off (" + spellsOff + ") and they would be worth wearing: kept for the review at the next visit");
        }

        return Pick(SelfEquipKind.None, string.Create(CultureInfo.InvariantCulture, $"no gain over the margin {margin:0.##}{(spellsOff is null ? string.Empty : "; its spells would stay off (" + spellsOff + "): no credit for them")}"));
    }

    /// <summary>
    /// A whole set of armour pieces put on at once in place of every worn piece whose coverage it overlaps (the robe), judged by the same terms and in the same order as <see cref="Judge"/>: a pinned or unread worn piece
    /// refuses, then a wield requirement unmet, the load's stop and a part left unarmoured; then the great cantrips, the core cantrips, and the gain over the swap margin (docs/session.md section 65).
    /// </summary>
    /// <param name="set">The pieces, each with its appraisal.</param>
    /// <param name="worn">The pieces worn now.</param>
    /// <param name="context">Her numbers and the ground.</param>
    /// <param name="terms">The pick's terms.</param>
    public static ArmourSetPick JudgeSet(IReadOnlyList<GearCandidate> set, IReadOnlyList<WornPiece> worn, GearContext context, WearTerms terms)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(worn);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(terms);
        var c = CultureInfo.InvariantCulture;
        // a worn piece of the set stays on; every other worn piece whose ClothingPriority the set overlaps comes off (ACE refuses a clothing piece over one it overlaps: Creature.GetEquippedClothingArmor,
        // Creature_Equipment.cs:86-89 @95ef426d)
        var mine = set.Select(p => p.Guid).ToHashSet();
        var coverage = set.Aggregate(0u, (m, p) => m | p.Coverage);
        var displaced = worn.Where(w => !mine.Contains(w.Guid) && (w.ItemType & SelfEquipJudge.CasterType) == 0 && (GearCoverage.OfWorn(w.Coverage, w.Location) & coverage) != 0).ToList();
        ArmourSetPick No(string why) => new(false, 0, displaced, why);
        if (set.Count == 0)
        {
            return No("no piece");
        }

        if (set.FirstOrDefault(p => p.Appraisal is not { IsNotFound: false }) is { } blind)
        {
            return No(string.Create(c, $"'{blind.Name}' 0x{blind.Guid:X8} is not appraised: no set is put on on a guess"));
        }

        if (worn.FirstOrDefault(w => w.Appraisal is not { IsNotFound: false } && (w.ItemType & SelfEquipJudge.CasterType) == 0) is { } unread)
        {
            return No(string.Create(c, $"the worn '{unread.Name}' 0x{unread.Guid:X8} is not appraised: the worn set is not read whole"));
        }

        if (displaced.FirstOrDefault(d => context.IsPinned(d.Guid)) is { } pinned)
        {
            return No(SelfEquipJudge.PinnedLine("worn", pinned.Name, pinned.Guid, null, "never taken off"));
        }

        if (set.Select(p => (p, Unmet: SelfEquipJudge.WieldUnmet(p.Appraisal!, context.Skills))).FirstOrDefault(x => x.Unmet is not null) is { p: { } unwieldable } blocked)
        {
            return No(string.Create(c, $"'{unwieldable.Name}' 0x{unwieldable.Guid:X8} cannot be worn: {blocked.Unmet}"));
        }

        var wornGuids = worn.Select(w => w.Guid).ToHashSet();
        var after = worn.Where(w => !displaced.Contains(w)).Concat(set.Where(p => !wornGuids.Contains(p.Guid)).Select(p => new WornPiece(p.Guid, p.Name, p.ItemType, p.ValidLocations, p.Coverage, p.Appraisal))).ToList();
        if (context.Outfit is { Mode: Quartermaster.GearJudgeMode.On } outfit)
        {
            var burden = Burden(worn, after, terms, out var refused);
            if (refused is { } load)
            {
                return No("refused by the load: " + load.Note);
            }

            return ArmourLost(worn, after) is { } lost
                ? No(string.Create(c, $"it would leave her body unarmoured where it covers 0x{lost:X} now"))
                : JudgeSetByOutfit(worn, after, displaced, context, terms, outfit, burden);
        }

        var parts = Delta(worn, after, context, terms, out var cantripNames);
        var gain = parts.Sum(p => p.Name == "load" ? 0 : p.Value);
        var numbers = string.Create(c, $"gain {gain:0.###}% of the hour = {string.Join(", ", parts)}{(cantripNames.Count == 0 ? string.Empty : " (" + string.Join(", ", cantripNames) + ")")}; the set {string.Join(" + ", set.Select(p => $"'{p.Name}' 0x{p.Guid:X8}"))} against {(displaced.Count == 0 ? "nothing worn" : string.Join(" + ", displaced.Select(d => $"'{d.Name}' 0x{d.Guid:X8}")))}");
        var lit = GreatLit(after, context);
        IReadOnlyList<int> greatKey = [.. GreatPriority.Select(f => lit.GetValueOrDefault(f)), lit.Where(x => !GreatPriority.Contains(x.Key, StringComparer.OrdinalIgnoreCase)).Sum(x => x.Value)];
        var cantripTotal = CantripTotal(parts);
        ArmourSetPick Verdict(bool better, string why) => new(better, gain, displaced, why + ": " + numbers) { Great = greatKey, Cantrips = cantripTotal };
        if (parts.FirstOrDefault(p => p.Name == "load") is { Value: < 0, Note: { } stop })
        {
            return Verdict(false, "refused by the load: " + stop);
        }

        if (ArmourLost(worn, after) is { } bare)
        {
            return Verdict(false, string.Create(c, $"it would leave her body unarmoured where it covers 0x{bare:X} now"));
        }

        var verdict = Old();
        if (context.Outfit is { Mode: Quartermaster.GearJudgeMode.Report } report)
        {
            var would = JudgeSetByOutfit(worn, after, displaced, context, terms, report, parts.FirstOrDefault(p => p.Name == "burden"));
            return verdict with { Why = verdict.Why + string.Create(c, $"; outfit score (report): would {(would.Better ? "put it on" : "leave it")}: {would.Why}") };
        }

        return context.OutfitAbsent is { } absent ? verdict with { Why = verdict.Why + "; " + absent } : verdict;

        ArmourSetPick Old()
        {
            if (terms.FightsAlone)
            {
                return Verdict(false, Unrated);
            }

            var (great, greatWhy) = GreatCompare(worn, after, context);
            if (great != 0)
            {
                return Verdict(great > 0, $"great cantrips first ({GreatPriorityText}): {greatWhy}");
            }

            var cantripGain = cantripTotal;
            if (Math.Abs(cantripGain) > Eps)
            {
                return Verdict(cantripGain > 0, string.Create(c, $"cantrips first: it {(cantripGain > 0 ? "raises" : "would lower")} her core cantrips by {Math.Abs(cantripGain):0.###}% of the hour"));
            }

            var margin = terms.Weights.SwapMargin;
            return gain > margin + Eps ? Verdict(true, string.Create(c, $"beats what it displaces by more than the swap margin {margin:0.##}")) : Verdict(false, string.Create(c, $"no gain over the margin {margin:0.##}"));
        }
    }

    /// <summary>
    /// The set judge by the outfit score (docs/rating.md, "An outfit's score"): the exact score with the set on over the score now (the reference pack's fast score where the exact one may not run), the floor first, against the swap
    /// margin. No family order and no cantrips first; the refusals before it stand.
    /// </summary>
    private static ArmourSetPick JudgeSetByOutfit(IReadOnlyList<WornPiece> worn, List<WornPiece> after, List<WornPiece> displaced, GearContext context, WearTerms terms, Quartermaster.OutfitTerms outfit, GearScorePart? burden)
    {
        var (gain, part) = OutfitGain(worn, after, context, outfit, exact: true);
        var margin = terms.Weights.SwapMargin;
        var better = gain > margin + Eps;
        var why = string.Create(CultureInfo.InvariantCulture, $"outfit score: {(better ? "beats" : "does not beat")} what it displaces by more than the swap margin {margin:0.##}: gain {gain:0.###} {outfit.Unit} = {part}, {burden} against {(displaced.Count == 0 ? "nothing worn" : string.Join(" + ", displaced.Select(d => $"'{d.Name}' 0x{d.Guid:X8}")))}");
        return new ArmourSetPick(better, gain, displaced, why);
    }

    /// <summary>
    /// The outfit score of <paramref name="after"/> against <paramref name="before"/> (<see cref="Quartermaster.OutfitScore.Gain"/>), each on her sheet in that outfit with her Arcane Lore as the context reads it: the exact score when
    /// asked and given, else the fast one. The part's note carries both rates and both survive flags.
    /// </summary>
    private static (double Gain, GearScorePart Part) OutfitGain(IReadOnlyList<WornPiece> before, IReadOnlyList<WornPiece> after, GearContext context, Quartermaster.OutfitTerms outfit, bool exact)
    {
        var lore = context.Skills.Current(MageTemplate.ArcaneLore);
        var how = exact && outfit.Exact is not null ? "exact" : exact ? "fast (" + Quartermaster.OutfitTerms.ExactOffTodo + ")" : "fast";
        if (exact && outfit.Exact is null)
        {
            context.Notes.Once("outfit-exact-off-thread", "gear: wear pick: " + Quartermaster.OutfitTerms.ExactOffTodo);
        }

        var v0 = outfit.Evaluate(before, lore, out _, exact: exact);
        var v1 = outfit.Evaluate(after, lore, out _, exact: exact);
        var gain = Quartermaster.OutfitScore.Gain(v0, v1, outfit.HealthTie);
        return (gain, new GearScorePart("outfit", gain, string.Create(CultureInfo.InvariantCulture, $"{how} on {outfit.Ground}: worn {v0}, with it {v1}; {v1.Why}")));
    }

    /// <summary>
    /// M6 14 own lore: what a worn piece whose spells are off for her Arcane Lore alone would bring her lit (re-wielded with her lore at <paramref name="difficulty"/>, its ItemDifficulty: ACE reads the lore only at the wield,
    /// Player_Inventory.cs:313-335 @95ef426d), in percent of the hour: the worn set's terms with her lore there less the set's terms now (the load stop aside). 0 when it brings nothing.
    /// </summary>
    /// <param name="worn">The pieces she wears.</param>
    /// <param name="context">Her numbers and the ground.</param>
    /// <param name="terms">The pick's terms.</param>
    /// <param name="lore">Her Arcane Lore now.</param>
    /// <param name="difficulty">The piece's ItemDifficulty.</param>
    public static double LitGain(IReadOnlyList<WornPiece> worn, GearContext context, WearTerms terms, int lore, int difficulty)
    {
        ArgumentNullException.ThrowIfNull(worn);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(terms);
        if (context.Outfit is { Mode: Quartermaster.GearJudgeMode.On, Gear: not null } outfit)
        {
            var before = outfit.Evaluate(worn, lore, out _);
            var after = outfit.Evaluate(worn, difficulty, out _);
            return Quartermaster.OutfitScore.Gain(before, after, outfit.HealthTie);
        }

        var lifted = context with { Skills = SelfEquipJudge.WithLore(context.Skills, lore, difficulty) };
        double Value(GearContext c) => Delta([], worn, c, terms, out _).Sum(p => p.Name == "load" ? 0 : p.Value);
        return Value(lifted) - Value(context);
    }

    /// <summary>Why a piece's spells are off for her (no mana pool, mana 1 or under, an activation requirement unmet), or null when ACE would activate them.</summary>
    /// <param name="a">The piece's appraisal.</param>
    /// <param name="skills">Her numbers.</param>
    public static string? SpellsOff(Appraisal a, IGearSkills skills)
    {
        // (the worn pieces lit on her are read first by their callers: GearContext.LitBy)
        ArgumentNullException.ThrowIfNull(a);
        if (a.Spells.Length == 0)
        {
            return null;
        }

        if (a.ItemMana is not > 0)
        {
            return "no item mana: ACE activates a piece's spells only with mana above 0 (Player_Inventory.cs:313-315)";
        }

        if (a.ItemMana == 1)
        {
            return "item mana 1: ACE zeroes it and casts nothing (Player_Inventory.cs:338-342)";
        }

        return SelfEquipJudge.ActivationUnmet(a, skills);
    }

    /// <summary>
    /// M6 14: true when an enchantment in her registry (<see cref="PlayerQualities.ActiveEnchantments"/>, surpassed ones too) was cast by the piece <paramref name="guid"/>: its spells are on her now (ACE lit them when it was
    /// wielded and keeps them whatever her lore), so the wear pick counts them for a worn piece. Allocation-free.
    /// </summary>
    /// <param name="qualities">Her qualities.</param>
    /// <param name="guid">The worn piece.</param>
    public static bool LitOn(PlayerQualities qualities, uint guid)
    {
        ArgumentNullException.ThrowIfNull(qualities);
        var active = qualities.ActiveEnchantments;
        if (guid == 0 || active.IsDefaultOrEmpty)
        {
            return false;
        }

        foreach (var e in active)
        {
            if (e.Enchantment.Caster == guid)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The worn pieces <paramref name="candidate"/> displaces and where it goes on; location 0 when it cannot go on (why says so).</summary>
    private static (uint Location, List<WornPiece> Displaced, string Why) Displaces(GearCandidate candidate, IReadOnlyList<WornPiece> worn, GearContext context, WearTerms terms)
    {
        if (candidate.Coverage != 0)
        {
            var inTheWay = worn.Where(w => (w.Coverage & candidate.Coverage) != 0).ToList();
            return (candidate.ValidLocations, inTheWay, string.Empty);
        }

        if (SelfEquipJudge.FreeLocation(candidate, worn, out var blocker) is { } free)
        {
            return (free, [], string.Empty);
        }

        var valid = candidate.ValidLocations;
        var all = worn.Where(w => (w.Location & valid) != 0 && w.Coverage == 0).ToList();
        var holders = all.Where(w => !context.IsPinned(w.Guid)).ToList(); // a pinned side's slot is taken: it never comes off (docs/instructions.md section 4, "Pins and keeps")
        if (holders.Count == 0)
        {
            return all.Count == 0 ? (0, [], blocker) : (0, [], $"{blocker}; {string.Join(", ", all.Select(p => SelfEquipJudge.PinnedLine("worn", p.Name, p.Guid, null, "never taken off")))}");
        }

        // both sides of a ring or bracelet taken: the side whose piece is worth least to her comes off
        if (context.Outfit is { Mode: Quartermaster.GearJudgeMode.On } outfit && holders.Count > 1)
        {
            // Evaluate the two actual swaps. The incoming ring may duplicate a line on only one side.
            var lore = context.Skills.Current(MageTemplate.ArcaneLore);
            var best = holders.Select(h =>
            {
                var piece = new WornPiece(candidate.Guid, candidate.Name, candidate.ItemType, h.Location & valid, 0, candidate.Appraisal);
                var score = outfit.Evaluate([.. worn.Where(w => w != h), piece], lore, out _);
                return (Holder: h, Score: score);
            }).OrderByDescending(x => x.Score, Comparer<Quartermaster.OutfitVerdict>.Create((a, b) => Quartermaster.OutfitScore.Compare(a, b, outfit.HealthTie)))
              .ThenBy(x => x.Holder.Guid).First().Holder;
            return (best.Location & valid, [best], string.Empty);
        }

        var weakest = holders.OrderBy(h => Delta(worn.Where(w => w != h).ToList(), worn, context, terms, out _).Sum(p => p.Name == "load" ? 0 : p.Value))
            .ThenBy(h => context.GreatOn(h.Guid, h.Appraisal).HoldsSlot ? 1 : 0) // M6 16 E5e2, E5e5: of two sides worth the same, the one without a great cantrip that counts for her on her body comes off
            .ThenBy(h => h.Guid).First();
        return (weakest.Location & valid, [weakest], string.Empty);
    }

    /// <summary>Any cantrip's tiers: a spell is a cantrip when its name begins with one of them (the SpellTable's names: "Minor Armor", "Major Coordination"); every other built-in spell is not.</summary>
    private static readonly string[] CantripTiers = ["Minor", "Major", "Epic", "Legendary"];

    /// <summary>True when <paramref name="spellName"/> names a cantrip of any tier (<see cref="CantripTiers"/>).</summary>
    /// <param name="spellName">The spell's name (the SpellTable's), or null.</param>
    public static bool IsCantrip(string? spellName)
    {
        if (string.IsNullOrEmpty(spellName))
        {
            return false;
        }

        foreach (var tier in CantripTiers)
        {
            if (spellName.Length > tier.Length && spellName.StartsWith(tier, StringComparison.OrdinalIgnoreCase) && spellName[tier.Length] == ' ')
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// M6 cantrips first: the great cantrips (<see cref="KeepAsideRule.IsGreat"/>: Major, Epic, Legendary; any family) lit on <paramref name="set"/>, family to its tier's rank (Major 1, Epic 2, Legendary 3). A family counts once, at
    /// its highest tier lit, as ACE keeps them: of the enchantments on one stat, only the top one of each spell category counts (<c>GetEnchantmentsTopLayerByStatModType</c>, ACE.Entity/Models/PropertiesEnchantmentRegistryExtensions.cs:197-230
    /// @95ef426d: grouped by SpellCategory, the highest PowerLevel first), so a second piece of the same line is worth nothing. A piece counts when its spells are on her (lit now, or lit at a wield); a caster counts only in her hands
    /// (the caster pick moves it). A cantrip the judge of her cantrips does not keep (<see cref="GearContext.GreatJudge"/>: a skill she neither holds nor plans, a ward) is left out: it neither holds a slot nor puts a piece on.
    /// </summary>
    private static Dictionary<string, int> GreatLit(IReadOnlyList<WornPiece> set, GearContext context)
    {
        var lit = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var piece in set)
        {
            if (piece.Appraisal is not { IsNotFound: false } a || ((piece.ItemType & SelfEquipJudge.CasterType) != 0 && (piece.Location & SelfEquipJudge.Held) == 0)
                || (context.LitBy?.Invoke(piece.Guid) != true && SpellsOff(a, context.Skills) is not null))
            {
                continue;
            }

            AddGreat(lit, a, context.SpellName, context.GreatJudge);
        }

        return lit;
    }

    /// <summary>Adds <paramref name="a"/>'s great cantrips that <paramref name="judge"/> keeps (all, with no judge) to <paramref name="families"/>, each family at its highest tier's rank (<see cref="GreatLit"/>).</summary>
    private static void AddGreat(Dictionary<string, int> families, Appraisal a, Func<uint, string?> spellName, CantripJudge? judge)
    {
        foreach (var id in a.Spells)
        {
            if (spellName(id) is not { } name || !KeepAsideRule.IsGreat(name) || judge?.Judge(id, name).Keeps == false)
            {
                continue;
            }

            var space = name.IndexOf(' ', StringComparison.Ordinal);
            var rank = 1 + KeepAsideRule.GreatTiers.ToList().FindIndex(t => t.Equals(name[..space], StringComparison.OrdinalIgnoreCase));
            var family = name[(space + 1)..];
            if (!families.TryGetValue(family, out var held) || held < rank)
            {
                families[family] = rank;
            }
        }
    }

    /// <summary>
    /// The great cantrip lines (families) that <paramref name="judge"/> keeps among the pieces' appraisals, each line once whatever the number of pieces that cast it (<see cref="GreatLit"/>'s ACE rule). Lit or not is not asked:
    /// the caller passes pieces she can light. The set rule's count for its fillers (<see cref="Quartermaster.ArmourSetRule.FillersFrom"/>).
    /// </summary>
    /// <param name="appraisals">The pieces' appraisals (a null or not-found one counts nothing).</param>
    /// <param name="spellName">A spell's name by id.</param>
    /// <param name="judge">The judge of her cantrips, or null: every great cantrip counts.</param>
    public static IReadOnlyCollection<string> GreatLines(IEnumerable<Appraisal?> appraisals, Func<uint, string?> spellName, CantripJudge? judge)
    {
        ArgumentNullException.ThrowIfNull(appraisals);
        ArgumentNullException.ThrowIfNull(spellName);
        var families = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in appraisals)
        {
            if (a is { IsNotFound: false })
            {
                AddGreat(families, a, spellName, judge);
            }
        }

        return families.Keys;
    }

    /// <summary>
    /// A piece worn alone, using the active wear score. The sale ranks plain fillers for a set this way (<see cref="Quartermaster.ArmourStore.Saves"/>).
    /// </summary>
    /// <param name="piece">The piece, at its place.</param>
    /// <param name="context">Her numbers and the ground.</param>
    /// <param name="terms">The pick's terms.</param>
    public static double Worth(WornPiece piece, GearContext context, WearTerms terms)
    {
        ArgumentNullException.ThrowIfNull(piece);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(terms);
        return context.Outfit is { Mode: Quartermaster.GearJudgeMode.On, Gear: { } gear }
            ? gear.Of([piece], context.Skills.Current(MageTemplate.ArcaneLore)).Total
            : Delta([], [piece], context, terms, out _).Sum(p => p.Name == "load" ? 0 : p.Value);
    }

    /// <summary>M6 cantrips first (the owner, 2026-11-20): the great cantrip families in their order of priority, by the SpellTable's family names; every other family is "the rest".</summary>
    private static readonly string[] GreatPriority = ["Focus", "Life Magic Aptitude", "War Magic Aptitude", "Endurance", "Creature Enchantment Aptitude", "Coordination", "Strength", "Quickness"];

    private const string GreatPriorityText = "Focus, Life, War, Endurance, Creature, Coordination, Strength, Quickness, then the rest";

    /// <summary>
    /// M6 cantrips first: <paramref name="after"/>'s great cantrips against <paramref name="before"/>'s, down <see cref="GreatPriority"/>: the first family whose lit tier differs decides (1: after is better, -1: worse), then the
    /// rest by the sum of their tiers; 0 when they tie. The words name what decided.
    /// </summary>
    private static (int Sign, string Why) GreatCompare(IReadOnlyList<WornPiece> before, IReadOnlyList<WornPiece> after, GearContext context)
    {
        var b = GreatLit(before, context);
        var a = GreatLit(after, context);
        string Named(string family, int rank) => KeepAsideRule.GreatTiers[rank - 1] + " " + family;
        foreach (var family in GreatPriority)
        {
            var (rb, ra) = (b.GetValueOrDefault(family), a.GetValueOrDefault(family));
            if (ra > rb)
            {
                return (1, "it lights " + Named(family, ra) + (rb > 0 ? " over " + Named(family, rb) : string.Empty));
            }

            if (ra < rb)
            {
                return (-1, "it would put out " + Named(family, rb) + (ra > 0 ? " for " + Named(family, ra) : string.Empty));
            }
        }

        bool Rest(string family) => !GreatPriority.Contains(family, StringComparer.OrdinalIgnoreCase);
        var restB = b.Where(x => Rest(x.Key)).Sum(x => x.Value);
        var restA = a.Where(x => Rest(x.Key)).Sum(x => x.Value);
        if (restA == restB)
        {
            return (0, string.Empty);
        }

        var lit = a.Where(x => Rest(x.Key) && (!b.TryGetValue(x.Key, out var r) || r < x.Value)).Select(x => Named(x.Key, x.Value)).Order(StringComparer.Ordinal).ToList();
        var dark = b.Where(x => Rest(x.Key) && (!a.TryGetValue(x.Key, out var r) || r < x.Value)).Select(x => Named(x.Key, x.Value)).Order(StringComparer.Ordinal).ToList();
        return restA > restB
            ? (1, "it lights " + string.Join(", ", lit) + (dark.Count == 0 ? string.Empty : " for " + string.Join(", ", dark)))
            : (-1, "it would put out " + string.Join(", ", dark) + (lit.Count == 0 ? string.Empty : " for " + string.Join(", ", lit)));
    }

    /// <summary>M6 cantrips first (the owner: no unarmoured areas): the body coverage that <paramref name="before"/>'s armour (a piece with an armour level of its own) covers and <paramref name="after"/>'s does not, or null when none is lost.</summary>
    private static uint? ArmourLost(IReadOnlyList<WornPiece> before, IReadOnlyList<WornPiece> after)
    {
        static uint Covered(IReadOnlyList<WornPiece> set)
        {
            var mask = 0u;
            foreach (var w in set)
            {
                if (w.Appraisal is { IsNotFound: false } a && (w.ItemType & SelfEquipJudge.CasterType) == 0 && ArmourBase.Level(a) > 0)
                {
                    mask |= GearCoverage.OfWorn(w.Coverage, w.Location);
                }
            }

            return mask;
        }

        var lost = Covered(before) & ~Covered(after);
        return lost == 0 ? null : lost;
    }

    private static double CantripTotal(IReadOnlyList<GearScorePart> parts) =>
        parts.Where(p => p.Name is "war magic" or "mana conversion" or "life magic" or "creature" or "item" or "mana pool" or "mana regen" or "capacity").Sum(p => p.Value); // M6 14 capacity: Strength is a basic attribute (the owner's useful cantrips, 2026-11-16)

    /// <summary>
    /// The terms of wearing <paramref name="after"/> in place of <paramref name="before"/>, in percent of the hour. <paramref name="candidateAsIf"/>: that piece's spells count whatever its requirements (the review's question).
    /// </summary>
    private static List<GearScorePart> Delta(IReadOnlyList<WornPiece> before, IReadOnlyList<WornPiece> after, GearContext context, WearTerms terms, out List<string> cantrips, uint candidateAsIf = 0)
    {
        var skills = context.Skills;
        var w = terms.Weights;
        var top0 = Tops(before, skills, 0, context.LitBy);
        var top1 = Tops(after, skills, candidateAsIf, context.LitBy);
        cantrips = [.. top1.Where(t => !top0.TryGetValue(t.Key, out var b) || b.Mod.Value < t.Value.Mod.Value).Select(t => t.Value.Name)];
        double D(uint type, uint key) => Value(top1, type, key) - Value(top0, type, key);
        var focus = D(0x9001, MageTemplate.Focus);
        var self = D(0x9001, MageTemplate.Self);
        var school = (focus + self) / 4.0;
        var dWar = D(0x9010, MageTemplate.WarMagic) + school;
        var dMc = D(0x9010, MageTemplate.ManaConversion) + ((focus + self) / 6.0);
        var parts = new List<GearScorePart>
        {
            War(dWar, context, terms),
            Mana(dMc, context, terms),
            Points("life magic", D(0x9010, MageTemplate.LifeMagic) + school, w.LifeMagic),
            Points("creature", D(0x9010, MageTemplate.CreatureEnchantment) + school, w.CreatureEnchantment),
            Points("item", D(0x9010, MageTemplate.ItemEnchantment) + school, w.ItemEnchantment),
            Pool(self, skills, w),
            Regen(top0, top1, w),
            Armour(before, after, context, terms),
            GearScore.CapacityPart(D(0x9001, GearContext.Strength), terms.Load), // M6 14 capacity: a Strength cantrip's top layer, 150 capacity a point
            Burden(before, after, terms, out var load),
        };
        if (load is { } stop)
        {
            parts.Add(stop);
        }

        return parts;
    }

    /// <summary>The strongest active cantrip of each family on the set (ACE's top layer), by its stat's (type, key).</summary>
    private static Dictionary<(uint, uint), CantripRow> Tops(IReadOnlyList<WornPiece> set, IGearSkills skills, uint asIf, Func<uint, bool>? litBy = null)
    {
        var tops = new Dictionary<(uint, uint), CantripRow>();
        foreach (var piece in set)
        {
            if (!SpellsCount(piece, skills, asIf, litBy))
            {
                continue;
            }

            foreach (var id in piece.Appraisal!.Spells)
            {
                if (CantripRows.Of(id) is { } row && (!tops.TryGetValue((row.Mod.Type, row.Mod.Key), out var held) || held.Mod.Value < row.Mod.Value))
                {
                    tops[(row.Mod.Type, row.Mod.Key)] = row;
                }
            }
        }

        return tops;
    }

    /// <summary>
    /// True when the spells of <paramref name="piece"/> count on her: it is appraised, and it is <paramref name="asIf"/>, lit on her now (<paramref name="litBy"/>) or one ACE would light (<see cref="SpellsOff"/> is null). A caster counts
    /// only in her hands: the held caster's cantrips are in every set alike, but ACE keeps only the top layer of a family across every worn and wielded piece (GetEnchantments_TopLayer, EnchantmentManager.cs:123-129 @95ef426d), so a
    /// wielded sceptre's Major Strength leaves a pair of Major Strength shoes nothing to add.
    /// </summary>
    /// <param name="piece">The piece.</param>
    /// <param name="skills">Her numbers, for the activation requirements.</param>
    /// <param name="asIf">A piece counted as lit whatever its requirements, or 0.</param>
    /// <param name="litBy">True for a piece whose spells are on her now, or null.</param>
    internal static bool SpellsCount(WornPiece piece, IGearSkills skills, uint asIf, Func<uint, bool>? litBy)
    {
        ArgumentNullException.ThrowIfNull(piece);
        if (piece.Appraisal is not { IsNotFound: false } a || (piece.Guid != asIf && litBy?.Invoke(piece.Guid) != true && SpellsOff(a, skills) is not null))
        {
            return false;
        }

        return (piece.ItemType & SelfEquipJudge.CasterType) == 0 || (piece.Location & SelfEquipJudge.Held) != 0;
    }

    private static double Value(Dictionary<(uint, uint), CantripRow> tops, uint type, uint key) =>
        tops.TryGetValue((type, key), out var row) ? row.Mod.Value : (type == 0x5008 ? 1.0 : 0.0);

    /// <summary>ACE's <c>SkillCheck.GetSkillChance</c> (SkillCheck.cs:9-22 @95ef426d) on a fractional skill: 1 - 1 / (1 + e^(factor x (skill - difficulty))).</summary>
    private static double Chance(double skill, double difficulty, double factor) => ManaConversionModel.SkillChanceAt(skill, difficulty, factor);

    private static GearScorePart War(double delta, GearContext context, WearTerms terms)
    {
        if (Math.Abs(delta) < Eps)
        {
            return new("war magic", 0);
        }

        if (terms.Caster.Bolt is not { } bolt || context.Skills.Current(MageTemplate.WarMagic) is not { } war)
        {
            const string Todo = "m6-wear-war-unread";
            context.Notes.Once(Todo, "gear: wear pick: TODO(" + Todo + "): no plan bolt or War Magic read: a War Magic cantrip counts nothing");
            return new("war magic", 0, string.Create(CultureInfo.InvariantCulture, $"{delta:+0.##;-0.##} points, TODO({Todo}): no bolt or War Magic read"));
        }

        double Landed(double s) => Chance(s, bolt.Power, 0.07) * Chance(s, terms.TargetMagicDefence, 0.03);
        var before = Landed(war);
        var after = Landed(war + delta);
        var percent = before > 0 ? ((after / before) - 1.0) * 100.0 : 0;
        return new("war magic", terms.Caster.Weights.Damage * percent, string.Create(CultureInfo.InvariantCulture, $"{delta:+0.##;-0.##} on War Magic {war}: {before:0.0000} to {after:0.0000} of {bolt.Name}'s casts land against Magic Defense {terms.TargetMagicDefence} ({percent:+0.##;-0.##}%) x {terms.Caster.Weights.Damage:0.###}"));
    }

    private static GearScorePart Mana(double delta, GearContext context, WearTerms terms)
    {
        if (Math.Abs(delta) < Eps)
        {
            return new("mana conversion", 0);
        }

        var skill = context.Skills.Current(MageTemplate.ManaConversion);
        if (context.Skills.AdvancementClass(MageTemplate.ManaConversion) is > 0 and < (int)SkillRules.TrainedClass)
        {
            return new("mana conversion", 0, "her Mana Conversion is untrained: ACE pays the base (Creature_Magic.cs:41-45)");
        }

        if (terms.Caster.Bolt is not { } bolt || skill is not > 0)
        {
            const string Todo = "m6-wear-mana-unread";
            context.Notes.Once(Todo, "gear: wear pick: TODO(" + Todo + "): no plan bolt or Mana Conversion read: a Mana Conversion cantrip counts nothing");
            return new("mana conversion", 0, string.Create(CultureInfo.InvariantCulture, $"{delta:+0.##;-0.##} points, TODO({Todo})"));
        }

        var before = ManaConversionModel.ExpectedCost(bolt.BaseMana, bolt.Power, (uint)skill.Value);
        var after = ManaConversionModel.ExpectedCost(bolt.BaseMana, bolt.Power, (uint)Math.Max(0, Math.Round(skill.Value + delta)));
        var percent = after > 0 ? ((before / after) - 1.0) * 100.0 : 0;
        return new("mana conversion", terms.Caster.Weights.Mana * percent, string.Create(CultureInfo.InvariantCulture, $"{delta:+0.##;-0.##} on Mana Conversion {skill}: {bolt.Name} {before:0.##} to {after:0.##} mana a cast ({percent:+0.##;-0.##}% bolts a bar) x {terms.Caster.Weights.Mana:0.###}"));
    }

    /// <summary>
    /// M6 14 (<c>m6-lore-spend</c>): what <paramref name="points"/> more of one of her magic skills brings her, in percent of the hour, by the pick's own terms: War Magic on the landed share of the plan's bolts, Mana Conversion on the bolts a
    /// bar, Life, Creature and Item Enchantment by their weights a point (the terms a cantrip of the skill is scored by). Any other skill: 0, named. The Arcane Lore rule weighs a piece's gain against it (<see cref="LoreSpend"/>).
    /// </summary>
    /// <param name="skill">The skill id.</param>
    /// <param name="points">The points added.</param>
    /// <param name="context">Her numbers and the ground.</param>
    /// <param name="terms">The pick's terms.</param>
    public static GearScorePart SkillPoints(uint skill, double points, GearContext context, WearTerms terms)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(terms);
        var w = terms.Weights;
        return skill switch
        {
            MageTemplate.WarMagic => War(points, context, terms),
            MageTemplate.ManaConversion => Mana(points, context, terms),
            MageTemplate.LifeMagic => Points("life magic", points, w.LifeMagic),
            MageTemplate.CreatureEnchantment => Points("creature", points, w.CreatureEnchantment),
            MageTemplate.ItemEnchantment => Points("item", points, w.ItemEnchantment),
            _ => new(SelfEquipJudge.SkillName(skill), 0, "no term of the pick weighs it"),
        };
    }

    private static GearScorePart Points(string name, double delta, double weight) =>
        Math.Abs(delta) < Eps ? new(name, 0) : new(name, weight * delta, string.Create(CultureInfo.InvariantCulture, $"{delta:+0.##;-0.##} points x {weight:0.###}"));

    private static GearScorePart Pool(double self, IGearSkills skills, LadderWearScore w)
    {
        if (Math.Abs(self) < Eps)
        {
            return new("mana pool", 0);
        }

        var max = skills.VitalMax(MaxManaVital);
        if (max is not > 0)
        {
            return new("mana pool", 0, "her maximum mana is unread: not weighed");
        }

        var percent = self / max.Value * 100.0;
        return new("mana pool", w.ManaPool * percent, string.Create(CultureInfo.InvariantCulture, $"Self {self:+0.##;-0.##} on a bar of {max} ({percent:+0.##;-0.##}%) x {w.ManaPool:0.###}"));
    }

    private static GearScorePart Regen(Dictionary<(uint, uint), CantripRow> top0, Dictionary<(uint, uint), CantripRow> top1, LadderWearScore w)
    {
        var (r0, r1) = (Value(top0, 0x5008, 5), Value(top1, 0x5008, 5));
        if (Math.Abs(r1 - r0) < Eps)
        {
            return new("mana regen", 0);
        }

        var gain = (r1 / r0) - 1.0;
        return new("mana regen", 100.0 * w.ManaRegenASecond * gain * w.ManaPointSeconds, string.Create(CultureInfo.InvariantCulture, $"x{r0:0.##} to x{r1:0.##} on {w.ManaRegenASecond:0.##} mana a second at {w.ManaPointSeconds:0.###} s a point"));
    }

    /// <summary>
    /// Her damage factor on <paramref name="set"/>: each part of the body by its share of the hits (<see cref="ArmorReport.HitShares"/>), the mean over the ground's damage types (the seven when it gives none) of ACE's
    /// <c>66.67 / (66.67 + armour)</c>, the part's armour being Armor Self and the strongest body-armour cantrip plus, for each piece that covers it, <c>(ArmorLevel + Impenetrability) x clamp(protection + bane, -2, 2)</c>
    /// (Monster_Melee.cs:409-452, 490-530 @95ef426d); her lines' Impenetrability and bane on every piece of armour (her pass casts them on what she wears), a piece's own stronger Impenetrability in their place while its spells are on.
    /// The ArmorLevel and the protection are the piece's own (<see cref="ArmourBase"/>): an appraisal taken while she wore the piece holds the enchantments on it, and reading those as the piece's own counted them twice.
    /// </summary>
    /// <param name="set">The worn pieces.</param>
    /// <param name="context">Her numbers and the ground's damage types.</param>
    /// <param name="lines">Her armour lines.</param>
    public static double DamageFactor(IReadOnlyList<WornPiece> set, GearContext context, ArmourLines lines)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(lines);
        var types = context.DamageTypes is { Count: > 0 } given ? given : throw new InvalidOperationException("wear score: the ground gives no damage types: the damage factor is not read");
        var body = 0.0;
        var pieces = new List<(uint Coverage, int Level, double Impen, Appraisal A)>();
        foreach (var w in set)
        {
            if (w.Appraisal is not { IsNotFound: false } a || (w.ItemType & SelfEquipJudge.CasterType) != 0)
            {
                continue;
            }

            var on = context.LitBy?.Invoke(w.Guid) == true || SpellsOff(a, context.Skills) is null; // M6 14: a worn piece lit on her stays lit whatever her lore now
            var own = 0.0;
            foreach (var id in a.Spells)
            {
                if (!on)
                {
                    break; // its spells are off: no Impenetrability or Armor of its own
                }

                if (!IsCantrip(context.SpellName(id)))
                {
                    continue; // M6 cantrips first (the owner, 2026-11-20): a built-in spell that is no cantrip is ignored: her own spells are cast over it
                }

                if (GearScore.StatOf(id) is { } row && row.Type == 0x9004 && row.Key == 28)
                {
                    own = Math.Max(own, row.Value);
                }
                else if (GearScore.StatOf(id) is { Type: 0xA080 } bodyRow)
                {
                    body = Math.Max(body, bodyRow.Value);
                }
            }

            var level = ArmourBase.Level(a); // its own level: the appraised one holds the Impenetrability on it, which her line or its own spell below would add again
            var coverage = GearCoverage.OfWorn(w.Coverage, w.Location);
            if (coverage != 0 && (level > 0 || own > 0))
            {
                pieces.Add((coverage, level, Math.Max(level > 0 ? ArmorReport.ImpenetrabilityAt(lines.Impenetrability) : 0, own), a));
            }
        }

        var factor = 0.0;
        foreach (var (_, coverage, share) in ArmorReport.HitShares)
        {
            var mean = 0.0;
            foreach (var type in types)
            {
                // M6 14 (the owner, 2026-11-15: an item's Armor Self V is overridden by the active spells): her Armor Self line and a worn item's Armor Self are one category, and ACE applies its top layer
                // (GetEnchantments_TopLayer, EnchantmentManager.cs:123-129 @95ef426d): the higher of the two, never their sum
                var armour = Math.Max(ArmorReport.ArmorSelfAt(lines.ArmorSelf), body);
                foreach (var p in pieces)
                {
                    if ((p.Coverage & coverage) != 0)
                    {
                        armour += (p.Level + p.Impen) * Math.Clamp(GearScore.ModVs(p.A, type, out _) + (p.Level > 0 ? ArmorReport.BaneAt(lines.Bane) : 0), -2.0, 2.0);
                    }
                }

                mean += armour > 0 ? ArmorReport.ArmorMod / (ArmorReport.ArmorMod + armour) : armour < 0 ? 1.0 - (armour / ArmorReport.ArmorMod) : 1.0;
            }

            factor += share * mean / types.Count;
        }

        return factor;
    }

    private static GearScorePart Armour(IReadOnlyList<WornPiece> before, IReadOnlyList<WornPiece> after, GearContext context, WearTerms terms)
    {
        if (context.DamageTypes is not { Count: > 0 })
        {
            return new("armour", 0, "the ground gives no damage types: armour not weighed");
        }

        var f0 = DamageFactor(before, context, terms.Lines);
        var f1 = DamageFactor(after, context, terms.Lines);
        if (Math.Abs(f1 - f0) < 1e-9)
        {
            return new("armour", 0);
        }

        if (terms.Hitter is not { } hitter)
        {
            return new("armour", 0, string.Create(CultureInfo.InvariantCulture, $"damage factor {f0:0.0000} to {f1:0.0000}, but the rung names no hitter: not weighed"));
        }

        var w = terms.Weights;
        var hit = hitter.Hit * f0 * ArmorReport.ProtectionAt(terms.Lines.Protection);
        var share = 100.0 * w.AttacksASecond * hit * w.HealthPointSeconds;
        var cut = 1.0 - (f1 / f0);
        return new("armour", share * cut, string.Create(CultureInfo.InvariantCulture, $"damage factor {f0:0.0000} to {f1:0.0000} ({cut * 100:+0.##;-0.##}% less) of a health share of {share:0.##}% ({hitter.Name}'s {hitter.Hit} to {hit:0.#} a hit, {w.AttacksASecond:0.##} a second, {w.HealthPointSeconds:0.###} s a point)"));
    }

    /// <summary>The burden's cost, and the load stop (<paramref name="stop"/>, a negative part named "load") where the kept load after the swap passes the jump's line on a ground with jumps.</summary>
    private static GearScorePart Burden(IReadOnlyList<WornPiece> before, IReadOnlyList<WornPiece> after, WearTerms terms, out GearScorePart? stop)
    {
        stop = null;
        static int BurdenOf(WornPiece p) => p.Appraisal?.Burden ?? 0;

        // a piece taken off goes to the pack rules and is sold; an attuned one cannot be sold or dropped (Player_Inventory.cs:1389-1393 @95ef426d), so its burden stays; so does that of a piece the sale keeps (terms.StaysInPack)
        var on = after.Where(p => !before.Contains(p)).Sum(BurdenOf);
        var off = before.Where(p => !after.Contains(p) && !GearScore.Attuned(p.Appraisal) && terms.StaysInPack?.Invoke(p) != true).Sum(BurdenOf);
        var delta = on - off;
        var capacity = terms.Capacity;
        if (capacity is not > 0)
        {
            return new("burden", 0, string.Create(CultureInfo.InvariantCulture, $"{delta:+0;-0} burden, capacity unread: not weighed"));
        }

        var percent = (double)delta / capacity.Value * 100.0;
        if (terms.Jumps && delta > 0 && terms.KeptBurden is { } kept)
        {
            var line = capacity.Value * MageLootThresholds.JumpLoadLinePercent / 100;
            var load = kept + delta;
            if (load > line)
            {
                stop = new("load", -1, string.Create(CultureInfo.InvariantCulture, $"her kept load {kept} {delta:+0;-0} = {load} passes the jump's line {line} ({MageLootThresholds.JumpLoadLinePercent}% of {capacity}): past it the flight falls under the pit's need"));
            }
        }

        return delta == 0 ? new("burden", 0) : new("burden", -terms.Weights.Burden * percent, string.Create(CultureInfo.InvariantCulture, $"{delta:+0;-0} of {capacity} ({percent:+0.##;-0.##}%) x {terms.Weights.Burden:0.###}"));
    }
}
