using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Quartermaster;

/// <summary>Where in its order <see cref="SaleVerdict.Of"/> decided an item: the town trip's sale logs and remembers by it (<c>ResupplyRun.SaleItems</c>), exactly as its own filters did before M6 16 E5c.</summary>
public enum SaleStep
{
    /// <summary>Inside a side pack and not one of the kinds the sale reads there.</summary>
    SidePack,

    /// <summary>A weenie a standing keep protects (<see cref="SaleContext.OrderKept"/>), or a pinned piece (<see cref="SaleContext.OrderPinned"/>): an order fetched or bought it, or the owner keeps or pins it.</summary>
    OrderKept,

    /// <summary>The weapon or the shield the hands of a role that swings need (<see cref="SaleContext.HandsNeed"/>).</summary>
    Hands,

    /// <summary>Kept aside: a caster her gear rules need, a keep-aside match, a quest file's item, a kept scroll, a piece for review, a find the loot step noted.</summary>
    KeptAside,

    /// <summary>A mana stone the keep keeps.</summary>
    StoneKept,

    /// <summary>Rotation gear.</summary>
    Rotation,

    /// <summary>A piece of the leather set while the swap is to come.</summary>
    Leather,

    /// <summary>A drink she uses, over the pack budget's cut keep, or a kit or a drink over the count of the role's own lines: sold.</summary>
    DrinkSurplus,

    /// <summary>A drink she uses: kept.</summary>
    DrinkKept,

    /// <summary>A component the components rule keeps.</summary>
    ComponentKept,

    /// <summary>Dropped before, or refused on two trips.</summary>
    Dropped,

    /// <summary>A stock, town stock or kit line, a purse note, a focus, money or a container.</summary>
    Supplies,

    /// <summary>The sale may not offer it (worn, no value, attuned, retained, a caster the gear rules keep): the table's own keep or drop row names it, else the guard's row.</summary>
    Unsellable,

    /// <summary>The table's row (<see cref="PackRuleBook.Classify"/>) decided.</summary>
    Table,

    /// <summary>Her salvage keeps it (<see cref="SaleContext.SalvageKeeps"/>): the Ust, a bag of a listed material, or an item to salvage.</summary>
    Salvage,
}

/// <summary>The one keep, sell or drop answer on an item (<see cref="SaleVerdict.Of"/>).</summary>
/// <param name="Class">The rule's class.</param>
/// <param name="Verdict">The action, the rule's name and its reason.</param>
/// <param name="Step">Where in the order the answer was made.</param>
/// <param name="Detail">The reason in the sale's own words for a kept-aside item (the bonus, the cantrips, the caster rule's need) or an unsellable one (<c>worn</c>, <c>value 0</c>, <c>attuned</c>, <c>retained</c>, <c>floor caster</c>); else null.</param>
/// <param name="IsComponent">True when the components rule gave a verdict on the item (the trip logs a component by its own line, never by the table's).</param>
public readonly record struct SaleAnswer(PackClass Class, PackVerdict Verdict, SaleStep Step, string? Detail = null, bool IsComponent = false)
{
    /// <summary>The action.</summary>
    public PackAction Action => Verdict.Action;

    /// <summary>The rule's name.</summary>
    public string Rule => Verdict.Rule;
}

/// <summary>
/// M6 16 E5c: what the sale's rows read of the trip and the session, as one object built in one place (<see cref="For"/>): the stock lines and the kit (the ground), the held casters and stones her gear rules keep, the quest wants, the
/// scroll keeps, the session's sale memory and the pack layout's. Every member is a read: asking the verdict changes nothing. The town trip builds it here and names its own parts over it (the casters and stones of this sale, logged
/// once; the components rule, logged once a trip; the drinks its pack budget cut): <c>ResupplyRun.SaleBook</c>.
/// </summary>
public sealed record SaleContext
{
    /// <summary>The ground: its stock, town stock and kit lines, its purse's notes and its home vendors' masks.</summary>
    public required HuntingGround Ground { get; init; }

    /// <summary>The session's appraisal of an item, or null when it holds none.</summary>
    public required Func<uint, Appraisal?> Appraisal { get; init; }

    /// <summary>The keep-aside rule in force (<see cref="KeepAsideRule.For"/>), or null.</summary>
    public KeepAsideRule? KeepAside { get; init; }

    /// <summary>The name of a spell id (the SpellTable's), or null for an id it does not know.</summary>
    public required Func<uint, string?> SpellName { get; init; }

    /// <summary>The cantrip judge over her live skills (<see cref="CantripJudge.Of"/>).</summary>
    public required CantripJudge Cantrips { get; init; }

    /// <summary>Why her gear rules need a caster (<see cref="CasterKeep"/>, by guid), or null when they do not.</summary>
    public required Func<uint, string?> CasterNeed { get; init; }

    /// <summary>A rending spare for Wren. The handoff checks all other sale rules independently.</summary>
    public Func<WorldObject, bool> FireReserve { get; init; } = static _ => false;
    internal Func<WorldObject, bool> CombatCloak { get; init; } = static _ => false;
    internal Func<uint, bool> SigilSurplus { get; init; } = static _ => false;

    /// <summary>Armor for Wren to wear while tinkering, after Qwinnie's own wardrobe has first choice.</summary>
    public Func<WorldObject, bool> WorkArmor { get; init; } = static _ => false;

    /// <summary>True for a mana stone the kit keeps (<see cref="ItemManaKeeper.Kept"/>, by guid).</summary>
    public required Func<uint, bool> StoneKept { get; init; }

    /// <summary>True for a caster the gear rules keep (the caster verdicts with a need, by guid): the last of the sale's guards.</summary>
    public required Func<uint, bool> FloorCaster { get; init; }

    /// <summary>The weenie classes the quest files name (<see cref="ResupplyRun.QuestItemWcids"/>).</summary>
    public required IReadOnlySet<uint> QuestItems { get; init; }

    /// <summary>Why the scroll rule keeps a scroll (<see cref="ScrollKeepRule.Hook"/>; the trip adds the every-spell rule's), or null.</summary>
    public required Func<WorldObject, string?> ScrollKeep { get; init; }

    /// <summary>The session's sale memory: the finds the loot step noted (<see cref="SaleMemory.KeptAside"/>) and the items dropped or refused (<see cref="SaleMemory.Dropped"/>).</summary>
    public required SaleMemory Memory { get; init; }

    /// <summary>The pack layout's memory: the rotation, the pieces kept for review, the stones beyond the keep.</summary>
    public required PackMemory Packs { get; init; }

    /// <summary>True for the carried item (by guid, then weenie class) the leather swap still to come keeps: one copy of each piece (<see cref="LeatherSwap.KeepsCopy"/>).</summary>
    public required Func<uint, uint, bool> LeatherKeeps { get; init; }

    /// <summary>
    /// True for a drink stack (by guid) the pack budget cuts for sale: on a trip the stacks the trip put on its sale (a split piece too); outside one the whole stacks a trip's budget would cut as the pack stands
    /// (<see cref="PackBudgetRead.SurplusNow"/>).
    /// </summary>
    public required Func<uint, bool> DrinkSurplus { get; init; }

    /// <summary>
    /// For a kit or a drink that the role's own lines count (<see cref="RemedyLines"/>): true when they do without it (<see cref="RemedyLines.Surplus"/>), false when it is theirs. Null for any other item, and for every item of a role that carries none.
    /// </summary>
    public Func<uint, WorldObject, (RemedyKind Kind, bool Over)?> Remedy { get; init; } = static (_, _) => null;

    /// <summary>The components rule's verdict on an item (<see cref="FociComponents.Judge"/>), or null for no component.</summary>
    public required Func<uint, WorldObject, PackVerdict?> Component { get; init; }

    /// <summary>True when Healing is trained: the vitals keeper heals with a kit then, and ACE refuses one to an untrained healer (<c>Healer.HandleActionUseOnTarget</c>, WeenieError 0x04FC).</summary>
    public bool KitsInUse { get; init; }

    /// <summary>
    /// M6 16 E5c2: true when the guard <c>unsellable-class</c> is not asked: the item of a class ACE refuses (<see cref="VendorStock.UnsellableClass"/>: Bread, Arrow) is offered as its row says. Only the town trip's sale and its drink
    /// surplus read set it: the trip offers such an item, ACE refuses it, and two trips' refusals stop the offers (<see cref="SaleMemory.Dropped"/>). False everywhere else: the guard stands.
    /// </summary>
    public bool OffersRefusedClasses { get; init; }

    /// <summary>
    /// Why an order protects a weenie class, or null when none does: a standing keep (<see cref="OrderKeeps.ReasonOf"/>), or an errand order the run has accepted and not yet taken, which names it as a piece it will wear, give, use
    /// or buy (<see cref="OrderSaleHolds.ReasonOf"/>). None by default; <see cref="For"/> reads both of the session's.
    /// </summary>
    public Func<uint, string?> OrderKept { get; init; } = static _ => null;

    /// <summary>Why the owner's armour rule saves a piece for a set (<see cref="ArmourStore.Saves"/>), or null. None by default; <see cref="For"/> reads the session's.</summary>
    public Func<uint, string?> ArmourSetSaves { get; init; } = static _ => null;

    /// <summary>
    /// The gear keep's answer on a piece (<c>--gear-keep=on</c>, <see cref="GearKeepMemory.Answer"/>), or null when the keep does not act or did not judge it. A piece it answers for is kept only when it holds it; the kept-aside
    /// rows that hold gear (the keep-aside match, the wear review, the loot step's note, the set's save, rotation and the leather set) are not asked for it. None by default; <see cref="For"/> reads the session's.
    /// </summary>
    public Func<uint, GearKeepAnswer?> GearKeep { get; init; } = static _ => null;

    /// <summary>
    /// Why the outfit score's keep holds a piece from the sale whatever <c>--gear-keep</c>'s mode (<see cref="GearKeepMemory.OutfitHold"/>: worn, next ground or growth), or null. It only keeps: a piece it does not name goes on
    /// to the rows of before. None by default; <see cref="For"/> reads the session's while the outfit search is on and the host has a rating desk (with none, no search can weigh it).
    /// </summary>
    public Func<uint, string?> OutfitHolds { get; init; } = static _ => null;

    /// <summary>
    /// Why the sale keeps a piece the outfit search has not weighed yet (<see cref="GearKeepMemory.Unweighed"/>: armour, clothing or jewellery with its appraisal read that no keep of this session judged), or null. The search
    /// runs before every sale, so this holds only a piece that search did not have (no search ran, or it was not appraised when the search began). None by default; <see cref="For"/> reads the session's while the outfit search is on and the host has a rating desk (with none, no search can weigh it).
    /// </summary>
    public Func<uint, string?> OutfitUnweighed { get; init; } = static _ => null;

    /// <summary>The row that keeps an item for her salvage, with why (<see cref="SalvageGoals.Keeps"/>), or null. None by default; <see cref="For"/> reads the session's.</summary>
    public Func<WorldObject, (string Rule, string Why)?> SalvageKeeps { get; init; } = static _ => null;

    /// <summary>True for a pinned guid (<see cref="Wardrobe.IsPinned"/>, the owner's policy): a pinned piece she does not wear is held from the sale as a kept weenie is. None by default; <see cref="For"/> reads the session's pins.</summary>
    public Func<uint, bool> OrderPinned { get; init; } = static _ => false;

    /// <summary>Why the hands of a role that swings need a weapon or a shield (<see cref="RoleHands.Keeps"/>, by guid), whether they hold it now or not, or null. None by default; <see cref="For"/> reads the session's.</summary>
    public Func<uint, string?> HandsNeed { get; init; } = static _ => null;

    /// <summary>True when the outfit search weighs <paramref name="guid"/> at its next visit: armour, clothing or jewellery, not a caster, with its appraisal read (<see cref="ArmourStore.ViewAll(GameState, out int)"/>'s rule).</summary>
    internal static bool Weighable(GameState state, uint guid)
    {
        if (!state.Objects.TryGet(guid, out var o) || o is null)
        {
            return false;
        }

        return ArmourStore.Wearable(SelfEquipJudge.CandidateOf(state, o)) is not null;
    }

    /// <summary>
    /// The context from the session's state: every part read from <paramref name="state"/>, <paramref name="ground"/> and the session's memories, the costly ones (the gear rules' casters and stones, her book's burns, what she
    /// wears, the every-spell rule's inputs, the pack budget) worked out on the first ask. M6 16 E5c2: the two parts only a trip could say are read here as they stand with no trip under way, each from the place the trip reads
    /// it: the every-spell rule's scroll keeps (<see cref="EverySpellKeep.Hook"/>, on while the job's switch is: <see cref="SaleDesk.Facts"/>) and the drink stacks a trip's budget would cut
    /// (<see cref="PackBudgetRead.SurplusNow"/>, over the session's counters of the ground when it has any: none is made for the read).
    /// </summary>
    /// <param name="state">The session's read model.</param>
    /// <param name="ground">The ground.</param>
    /// <param name="character">The character's name, or null.</param>
    /// <param name="spells">The SpellTable's spells.</param>
    /// <param name="memory">The sale memory; null: the session's (<see cref="SaleDesk.Memory"/>).</param>
    /// <param name="packs">The pack layout's memory; null: the session's (<see cref="SaleDesk.Packs"/>).</param>
    public static SaleContext For(GameState state, HuntingGround ground, string? character, IReadOnlyDictionary<uint, SpellInfo> spells, SaleMemory? memory = null, PackMemory? packs = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(spells);
        memory ??= SaleDesk.For(state).Memory;
        packs ??= SaleDesk.For(state).Packs;
        var keeps = new Lazy<(Func<uint, string?> Casters, Func<uint, bool> Stones, HashSet<uint> Kept)>(() =>
        {
            var made = CantripRoom.GearKeeps(state, ground, spells, Wardrobe.For(state).KeepCastChance); // M6 16 E5e1: the job's chance, as the field's and the trip's
            return (made.Casters, made.Stones, [.. made.Verdicts.Where(v => v.KeptFor is not null).Select(v => v.Guid)]);
        });
        var burns = new Lazy<IReadOnlyDictionary<uint, int>>(() =>
            state.Self.Spellbook is { IsKnown: true, Count: > 0 } book ? FociComponents.BookBurns(book.Spells.Keys, spells, out _) : new Dictionary<uint, int>());
        var allFoci = new Lazy<bool>(() => AllFoci(state));
        var leather = new Lazy<(List<uint> Worn, List<(uint Guid, uint Wcid)> Carried)>(() => (WornWcids(state), LeatherSwap.Carried(state)));
        var hands = new Lazy<IReadOnlyDictionary<uint, string>>(() => RoleHands.Keeps(state));
        var scrolls = new Lazy<Func<WorldObject, string?>>(() =>
        {
            var rule = ScrollKeepRule.HookFor(() => state, ground.Key, spells, carry: false);
            var everySpell = EverySpellKeep.Hook(state, ground, spells, memory, SaleDesk.For(state).Facts);
            return item => rule(item) ?? everySpell?.Invoke(item) ?? CarriedScrolls.KeepReason(item, state.Self.Spellbook, state.Self.Qualities, spells, state.Policy.Role); // M6 16 E5c2: the every-spell rule's keeps, outside a trip too
        });
        var remedies = new Lazy<HashSet<uint>>(() => RemedyLines.Of(state, ground)?.Surplus(state) ?? []);
        SaleContext? plain = null;
        var surplus = new Lazy<HashSet<uint>>(() =>
        {
            // M6 16 E5c2: the budget a trip would plan from the pack as it stands: the loot the sale sells (the verdict's, the drinks aside) is its sale burden, as the trip plans its budget after its first sale list
            var book = plain!;
            long saleBurden = 0;
            foreach (var (guid, item, inSidePack) in SaleVerdict.Read(state))
            {
                if (SaleVerdict.Of(guid, item, inSidePack, book).Action == PackAction.Sell)
                {
                    saleBurden += item.Weenie.Burden ?? 0;
                }
            }

            var noCasters = book with { FloorCaster = static _ => false };
            return PackBudgetRead.SurplusNow(
                state,
                ground,
                spells,
                TripDesk.For(state).Standing(ground),
                allFoci.Value,
                saleBurden,
                (guid, item) => !book.Memory.KeptAside.Contains(guid) && book.OrderKept(item.Weenie.WeenieClassId) is null && !book.OrderPinned(guid) && SaleVerdict.Unsellable(guid, item, noCasters) is null); // a kept or pinned drink is no surplus: the trip skips its cut too
        });
        var reserve = new Lazy<HashSet<uint>>(() => Scenarios.WrenCasters.Shortlist(state).Select(c => c.Id).ToHashSet());
        var sigils = new Lazy<HashSet<uint>>(() => GrowingEquipment.SigilSurplus(state));
        plain = new SaleContext
        {
            Ground = ground,
            Appraisal = guid => state.Appraisals.TryGet(guid, out var appraisal) ? appraisal : null,
            KeepAside = KeepAsideRule.For(ground, state.Policy),
            SpellName = id => spells.TryGetValue(id, out var info) ? info.Name : null,
            Cantrips = CantripJudge.Of(state),
            CasterNeed = guid => keeps.Value.Casters(guid),
            FireReserve = item => (item.ItemType & SelfEquipJudge.CasterType) != 0 &&
                Scenarios.WrenCasters.Active(state) && reserve.Value.Contains(item.Guid),
            CombatCloak = item => state.Policy.WarLadder && GrowingEquipment.KeepsCloak(state, item),
            SigilSurplus = guid => state.Policy.WarLadder && sigils.Value.Contains(guid),
            WorkArmor = item => Scenarios.WrenArmor.Held(state, item),
            StoneKept = guid => keeps.Value.Stones(guid),
            FloorCaster = guid => keeps.Value.Kept.Contains(guid),
            QuestItems = QuestUseHolds.For(state).Over(ResupplyRun.QuestItemWcids), // and the materials of the quests she may still run
            ScrollKeep = item => scrolls.Value(item),
            Memory = memory,
            Packs = packs,
            LeatherKeeps = (guid, wcid) => LeatherSet.For(state.Policy.Role) is { } set && LeatherSwap.KeepsCopy(set, guid, wcid, leather.Value.Worn, leather.Value.Carried),
            DrinkSurplus = static _ => false,
            KitsInUse = RecoveryRules.ReadHealingSkill(state.Self.Qualities, out _, out _) == HealingSkillState.Read,
            Remedy = (guid, o) => state.Policy.Role.Remedies is not null && RemedyLines.KindOf(state, o, out _) is { } kind ? (kind, remedies.Value.Contains(guid)) : null,
            OrderKept = OrderKeptRead(state),
            SalvageKeeps = item => SalvageGoals.For(state).Keeps(state, item),
            OrderPinned = Wardrobe.For(state).IsPinned, // and its pins
            HandsNeed = guid => hands.Value.GetValueOrDefault(guid),
            ArmourSetSaves = ArmourStore.Saves(state, id => spells.TryGetValue(id, out var info) ? info.Name : null, FillerScorer(state, ground, character, spells)),
            GearKeep = GearKeepMemory.Deciding(state), // --gear-keep=on: a great piece the keep does not hold is sold
            OutfitHolds = OutfitScoreDesk.For(state).SearchMode != GearJudgeMode.Off ? GearKeepMemory.For(state).OutfitHold : static _ => null,
            // one who swings holds a piece for the next search only after a search of this visit: with none his pack fills up (121% of his capacity, live)
            OutfitUnweighed = OutfitScoreDesk.For(state) is { SearchMode: not GearJudgeMode.Off, Rating: not null }
                ? guid => Weighable(state, guid) && GearKeepMemory.For(state) is var keep && (state.Policy.Role.Attack != RoleAttack.Swing || keep.SearchStands) ? keep.Unweighed(guid) : null
                : static _ => null,
            Component = (_, o) =>
            {
                var wcid = o.Weenie.WeenieClassId;
                return FociComponents.IsComponent(wcid, o.ItemType)
                    ? FociComponents.Judge(wcid, o.ItemType, allFoci.Value, burns.Value, SupplyLines.Buys(state, ground, wcid))
                    : null;
            },
        };
        return plain with { DrinkSurplus = guid => surplus.Value.Contains(guid) };
    }

    /// <summary>
    /// The one read of what an order keeps from every sale and every drop through the verdict: the keeps the run stated at its last safe point, then the pieces a waiting errand order names. The town stop's read, the trip's sale and
    /// drop, the field's make-room rule and the sale estimate all read it here.
    /// </summary>
    /// <param name="state">The session's read model.</param>
    public static Func<uint, string?> OrderKeptRead(GameState state)
    {
        var keeps = OrderKeeps.For(state);
        var holds = OrderSaleHolds.For(state);
        return wcid => keeps.ReasonOf(wcid) ?? holds.ReasonOf(wcid);
    }

    /// <summary>
    /// What ranks the fillers the sale keeps (<see cref="ArmourStore.Saves"/>, <see cref="ArmourStore.FillerKeeps"/>): the wear pick's terms of her now, the kept burden not read (it asks the sale). A piece worn alone takes
    /// nothing off, so the terms ask the sale nothing.
    /// </summary>
    /// <param name="state">The session's read model.</param>
    /// <param name="ground">The ground.</param>
    /// <param name="character">The character's name, or null.</param>
    /// <param name="spells">The SpellTable's spells.</param>
    public static Func<(GearContext Context, WearTerms Terms)> FillerScorer(GameState state, HuntingGround ground, string? character, IReadOnlyDictionary<uint, SpellInfo> spells)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(spells);
        return () =>
        {
            var wardrobe = Wardrobe.For(state);
            var judge = wardrobe.WithWearTerms(ground, wardrobe.JudgeOn(ground, spells), () => For(state, ground, character, spells), keptBurden: false, out var terms);
            return (judge.Context(new QualitiesSkills(state.Self.Qualities), SelfEquipJudge.Worn(state)), terms);
        };
    }

    /// <summary>
    /// True when the pack holds the focus of every school the character casts: a mage's four, and for a role that casts its own buffs alone those of the schools it has trained.
    /// </summary>
    public static bool AllFoci(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return FociComponents.AllFociHeld(w => HoldsFocus(state, w)
            || (!state.Policy.Role.CastsInTheField && ScrivenerCatalog.Default.Foci.FirstOrDefault(f => f.Wcid == w) is { } focus && !FociPlan.Trained(focus.School, state.Self.Qualities)));
    }

    /// <summary>True when she holds the focus weenie <paramref name="wcid"/>: beside the side packs (ACE lists a focus there as ContainerType 2, <c>WorldObject.cs</c> 453-462 @95ef426d) or as an item of the main pack.</summary>
    internal static bool HoldsFocus(GameState state, uint wcid)
    {
        var inventory = state.Self.Inventory;
        foreach (var side in inventory.SidePacks)
        {
            if (side.ContainerType == 2 && state.Objects.TryGet(side.Guid, out var focus) && focus.Weenie.WeenieClassId == wcid)
            {
                return true;
            }
        }

        foreach (var entry in inventory.Pack)
        {
            if (entry.ContainerType == 0 && state.Objects.TryGet(entry.Guid, out var o) && o.Weenie.WeenieClassId == wcid)
            {
                return true;
            }
        }

        return false;
    }

    private static List<uint> WornWcids(GameState state)
    {
        var worn = new List<uint>();
        foreach (var e in state.Self.Inventory.Equipped)
        {
            if (state.Objects.TryGet(e.Guid, out var o))
            {
                worn.Add(o.Weenie.WeenieClassId);
            }
        }

        return worn;
    }
}

/// <summary>
/// M6 16 E5c (docs/automation-engine.md section 2.5, E5; m6-plan.md D139): the one keep, sell or drop verdict on an item she holds, with its rule's name and reason. It is the rule book's whole answer for the town trip
/// (docs/pack-rules.md, "The table"): the sale's own rows first, in the order the trip's filters had, then the table (<see cref="PackRuleBook.Classify"/>), then the guards on a row that would sell. The trip's sale list is the items
/// whose verdict here is <see cref="PackAction.Sell"/> and nothing else (<c>ResupplyRun.SaleItems</c>). Pure over its context: it writes no memory and no log.
/// </summary>
/// <remarks>
/// <para><b>The order</b> (the first that matches decides):</para>
/// <list type="number">
/// <item><c>side-pack-held</c>: inside a side pack and not a component, a healing kit, an essence or a piece the gear keep lets go (<see cref="SaleContext.GearKeep"/> answers "not held").</item>
/// <item><c>order-protected</c>: a pinned piece (<see cref="SaleContext.OrderPinned"/>), or a weenie a standing keep names (<see cref="SaleContext.OrderKept"/>), whatever it is.</item>
/// <item><c>gear-hands-kept</c>: the weapon and the shield the hands of a role that swings need (<see cref="SaleContext.HandsNeed"/>), before every row that would sell, drop or salvage gear.</item>
/// <item>Kept aside. A caster: <c>gear-caster-kept</c> when her gear rules need it, then <c>fire-reserve</c> for a qualifying spare on a paired climb. Any other item: <c>kept-aside-match</c>, <c>quest-item</c>, <c>scrolls-kept</c>, <c>gear-review</c>,
/// <c>kept-aside-noted</c>.</item>
/// <item><c>mana-stones</c>: a stone the keep keeps. A stone it does not keep goes on as shed.</item>
/// <item><c>gear-rotation</c> (never a caster), then <c>gear-leather-set</c>.</item>
/// <item>With the gear keep acting (<see cref="SaleContext.GearKeep"/>), a piece it judged is kept as <c>armour-set-saved</c> only when it holds it, after the quest item and the kept scroll; the gear rows of before (the keep-aside match,
/// <c>gear-review</c>, <c>kept-aside-noted</c>, the set's save, rotation and the leather set) are not asked for it. Else, after those rows, <c>outfit-held</c>: a piece the outfit score's keep holds as worn, next ground or growth
/// (<see cref="SaleContext.OutfitHolds"/>).</item>
/// <item>A kit or a drink of the role's own lines (<see cref="SaleContext.Remedy"/>): <c>healing-kits-over</c> or <c>drinks-surplus</c> when they do without it and no guard stands on it, else <c>healing-kits-in-use</c> or <c>drinks-in-use</c>.</item>
/// <item>A drink she uses: <c>drinks-surplus</c> (sold) when the trip's budget cut the stack and no guard stands on it, else <c>drinks-in-use</c>.</item>
/// <item>A component the components rule keeps (its own row), then <c>dropped-before</c>.</item>
/// <item>With salvage on (<see cref="SaleContext.SalvageKeeps"/>): <c>salvage-ust</c> and <c>salvage-bag</c>; and <c>salvage-held</c> takes the place of a table row that would sell an item to salvage.</item>
/// <item>No component: <c>supplies-stock</c>, <c>supplies-kit</c>, <c>money-notes</c> (a note of the ground's purse), <c>foci-held</c>, <c>money-coin</c>, <c>money-notes</c>, <c>containers-in-use</c>.</item>
/// <item>The table's row. When it would sell and a guard stands on the item, the guard's row keeps it: <c>gear-worn</c>, <c>value-zero-kept</c>, <c>attuned-kept</c>, <c>retained-kept</c>, <c>unsellable-class</c>,
/// <c>gear-caster-kept</c>.</item>
/// </list>
/// </remarks>
public static class SaleVerdict
{
    /// <summary>The words before a keep's reason in the <c>order-protected</c> row's detail.</summary>
    public const string OrderKeptPrefix = "kept by an order: ";

    /// <summary>The row of what the hands of a role that swings need (<see cref="SaleContext.HandsNeed"/>).</summary>
    public const string HandsKeptRule = "gear-hands-kept";

    /// <summary>The row of a piece the outfit score's keep holds (<see cref="SaleContext.OutfitHolds"/>).</summary>
    public const string OutfitHeldRule = "outfit-held";

    /// <summary>True for the three kinds the sale reads inside a side pack: a component, a healing kit, an essence.</summary>
    /// <param name="item">The item.</param>
    public static bool SoldFromSidePack(WorldObject item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return FociComponents.IsComponent(item.Weenie.WeenieClassId, item.ItemType) || item.Name.EndsWith("Healing Kit", StringComparison.OrdinalIgnoreCase) || item.Name.Contains(" Essence", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The items the sale reads, as the trip's sale list does: every ordinary item of the main pack, then every ordinary item inside a side pack (a container; a focus holds none), each with where it lies. Allocates one list.
    /// </summary>
    /// <param name="state">The session's read model.</param>
    public static List<(uint Guid, WorldObject Item, bool InSidePack)> Read(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var inventory = state.Self.Inventory;
        var items = new List<(uint, WorldObject, bool)>(inventory.Pack.Count);
        foreach (var entry in inventory.Pack)
        {
            if (entry.ContainerType == 0 && state.Objects.TryGet(entry.Guid, out var o))
            {
                items.Add((entry.Guid, o, false));
            }
        }

        foreach (var side in inventory.SidePacks)
        {
            if (side.ContainerType != 1)
            {
                continue;
            }

            foreach (var entry in inventory.ItemsIn(side.Guid))
            {
                if (entry.ContainerType == 0 && state.Objects.TryGet(entry.Guid, out var o))
                {
                    items.Add((entry.Guid, o, true));
                }
            }
        }

        return items;
    }

    /// <summary>
    /// M6 16 E5c2: true when a town trip's sale will sell the item: its verdict is sell (<see cref="Of"/>) and a vendor of the ground buys its type (<see cref="HuntingGround.SellableItemTypes"/>: the sale walks to the buyers
    /// of the types on its list, so an item no mask takes is offered to no one). The question of the trip trigger's sale estimate and the start-up audit's sale gate.
    /// </summary>
    /// <param name="guid">The item's guid.</param>
    /// <param name="item">The item.</param>
    /// <param name="inSidePack">True when it lies inside a side pack.</param>
    /// <param name="book">The context.</param>
    public static bool WillSell(uint guid, WorldObject item, bool inSidePack, SaleContext book)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(book);
        return (item.ItemType & book.Ground.SellableItemTypes) != 0 && Of(guid, item, inSidePack, book).Action == PackAction.Sell;
    }

    /// <summary>
    /// Why the sale may not offer an item, in the trip's words, or null: <c>worn</c>; <c>value 0</c> (ACE: it has no value and cannot be sold, Player_Commerce.cs 275-280 @95ef426d); <c>attuned</c> (kept back for the return to its
    /// NPC); <c>retained</c> (PropertyBool 91 or the description's Retained bit: ACE refuses it, 268-273); <c>unsellable class</c> (M6 16 E5c2: a weenie class ACE refuses whatever the mask, <see cref="VendorStock.UnsellableClass"/>,
    /// unless the context offers them: <see cref="SaleContext.OffersRefusedClasses"/>); <c>floor caster</c> (a caster the gear rules keep). The order is the trip's, the class guard added before the last.
    /// </summary>
    /// <param name="guid">The item's guid.</param>
    /// <param name="item">The item.</param>
    /// <param name="book">The context.</param>
    public static string? Unsellable(uint guid, WorldObject item, SaleContext book)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(book);
        if (item.Weenie.WielderId is { } wielder && wielder != 0)
        {
            return "worn";
        }

        if ((item.Weenie.Value ?? 0) < 1)
        {
            return "value 0";
        }

        var appraised = book.Appraisal(guid);
        if (GearScore.Attuned(appraised))
        {
            return "attuned";
        }

        if (VendorStock.Retained(item, appraised))
        {
            return "retained";
        }

        if (!book.OffersRefusedClasses && VendorStock.UnsellableClass(item.Weenie.WeenieClassId))
        {
            return "unsellable class";
        }

        return book.FloorCaster(guid) ? "floor caster" : null;
    }

    /// <summary>What the <c>order-protected</c> row names a rare find.</summary>
    public const string RareKept = "a rare find";

    /// <summary>The verdict on one item she holds (see the class remarks for the order).</summary>
    /// <param name="guid">The item's guid.</param>
    /// <param name="item">The item.</param>
    /// <param name="inSidePack">True when it lies inside a side pack; false for the main pack.</param>
    /// <param name="book">The context (<see cref="SaleContext.For"/>).</param>
    public static SaleAnswer Of(uint guid, WorldObject item, bool inSidePack, SaleContext book)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(book);
        var caster = (item.ItemType & SelfEquipJudge.CasterType) != 0;
        var gearKeep = caster ? null : book.GearKeep(guid);
        var surplus = GrowingEquipment.SigilSlotFor(item.Weenie.WeenieClassId) != 0 && book.SigilSurplus(guid);
        if (inSidePack && !surplus && !SoldFromSidePack(item) && gearKeep is not { Held: false })
        {
            return Row("side-pack-held", SaleStep.SidePack); // a piece the gear keep lets go is read where it lies: a side pack shields no gear the keep judged
        }

        var wcid = item.Weenie.WeenieClassId;
        if (RareItems.Is(item))
        {
            return Row("order-protected", SaleStep.OrderKept, OrderKeptPrefix + RareKept);
        }

        if (book.OrderPinned(guid))
        {
            return Row("order-protected", SaleStep.OrderKept, OrderKeptPrefix + string.Create(System.Globalization.CultureInfo.InvariantCulture, $"pin 0x{guid:X8}")); // the owner's word that the piece is wanted: worn or not, never loot
        }

        if (book.OrderKept(wcid) is { } keep)
        {
            return Row("order-protected", SaleStep.OrderKept, OrderKeptPrefix + keep); // before the caster split and every row that sells: a keep holds every stack
        }

        if (book.HandsNeed(guid) is { } hands)
        {
            return Row(HandsKeptRule, SaleStep.Hands, hands);
        }

        if (caster)
        {
            // CasterKeep takes priority over the workshop. Remaining casters go on as loot.
            if (book.CasterNeed(guid) is { } need)
            {
                return Row("gear-caster-kept", SaleStep.KeptAside, "her gear rules need it: " + need);
            }
            if (book.FireReserve(item))
            {
                return Row("fire-reserve", SaleStep.KeptAside, "rending spare for Wren");
            }
        }
        else
        {
            var appraisal = book.Appraisal(guid);
            if (gearKeep is null && book.KeepAside is { } rule && appraisal is not null && rule.Match(item.ItemType, appraisal, book.SpellName, book.Cantrips) is { } matched)
            {
                return Row("kept-aside-match", SaleStep.KeptAside, matched);
            }

            if (surplus && appraisal is { Success: true }
                && (item.Name == "Aetheria" || GrowingEquipment.SealedBlueCap(item, appraisal) == 1)
                && book.Ground.Vendors.Any(v => v.Buys(item.ItemType)) && !GearScore.Bonded(appraisal))
            {
                return Unsellable(guid, item, book) is { } guard
                    ? Row(GuardRow(guard), SaleStep.Unsellable, guard)
                    : Row("gear-loot", SaleStep.Table, item.Name == "Aetheria"
                        ? "reviewed Aetheria beyond the two best spares"
                        : "sealed blue cap 1 with a full higher-cap starter set");
            }

            if (ResupplyRun.QuestKeepReason(item, appraisal, book.QuestItems) is { } quest)
            {
                return Row("quest-item", SaleStep.KeptAside, quest);
            }

            if (book.CombatCloak(item))
                return Row("combat-cloak", SaleStep.KeptAside, "Growing combat cloak retained for outfit review");

            if (book.ScrollKeep(item) is { } scroll)
            {
                return Row("scrolls-kept", SaleStep.KeptAside, scroll);
            }

            if (gearKeep is { } answer)
            {
                if (answer.Held)
                {
                    return Row("armour-set-saved", SaleStep.KeptAside, "the gear keep holds it: " + answer.Why); // the bank or the villa takes it at this trip's later stops
                }
            }
            else
            {
                var held = GearHeldBefore(guid, appraisal, book);
                if (held.Name is not null)
                {
                    return Row(held.Name, SaleStep.KeptAside, held.Detail);
                }

                if (book.OutfitHolds(guid) is { } wears)
                {
                    return Row(OutfitHeldRule, SaleStep.KeptAside, wears); // the score owns what she wears: a Minor or a ward it picks is kept like any other line
                }

                if (book.OutfitUnweighed(guid) is { } unweighed)
                {
                    return Row(OutfitHeldRule, SaleStep.KeptAside, unweighed);
                }
            }

            if (book.WorkArmor(item))
                return Row("work-armor", SaleStep.KeptAside, "Wren's tinkering armor");
        }

        var shed = book.Packs.Shed.Contains(guid);
        if ((item.ItemType & PackRules.ManaStoneType) != 0)
        {
            if (book.StoneKept(guid))
            {
                return Row("mana-stones", SaleStep.StoneKept);
            }

            shed = true; // a stone beyond the kit's target is loot to sell: the trip notes it in the layout's memory
        }

        if (gearKeep is null && !caster && book.Packs.Rotation.Contains(guid) && KeepAsideRule.DefenceSkillNeeded(book.Appraisal(guid), book.Cantrips.Plan) is null)
        {
            return Row("gear-rotation", SaleStep.Rotation);
        }

        if (gearKeep is null && book.LeatherKeeps(guid, wcid))
        {
            return Row("gear-leather-set", SaleStep.Leather);
        }

        return AfterGear(guid, item, book, wcid, shed, gearKeep is not null);
    }

    /// <summary>The kept-aside rows that hold gear by the rules of before the gear keep: the wear review, the loot step's note and the set's save; none for a piece that needs a defence skill.</summary>
    private static (string? Name, string? Detail) GearHeldBefore(uint guid, Appraisal? appraisal, SaleContext book)
    {
        if (KeepAsideRule.DefenceSkillNeeded(appraisal, book.Cantrips.Plan) is not null)
        {
            return (null, null); // M6 safe load (the owner, 2026-11-20): a piece that needs a defence skill to wield is not kept, whatever noted it
        }

        if (book.Packs.WearReview.Contains(guid))
        {
            return ("gear-review", "the wear pick keeps it for the next visit's review (pack rule gear-review)");
        }

        if (book.Memory.KeptAside.Contains(guid))
        {
            return ("kept-aside-noted", "noted by the loot step");
        }

        return book.ArmourSetSaves(guid) is { } saved ? ("armour-set-saved", saved) : (null, null); // docs/autopilot-rules.md, "Gear and supplies": the bank or the villa takes it at this trip's later stops
    }

    /// <summary>The verdict's order from the drinks on (see the class remarks). <paramref name="keepJudged"/>: the gear keep acts and judged the piece, so the table's <c>gear-review</c> row is not asked for it.</summary>
    private static SaleAnswer AfterGear(uint guid, WorldObject item, SaleContext book, uint wcid, bool shed, bool keepJudged)
    {
        if (book.Remedy(guid, item) is { } remedy)
        {
            var over = (remedy.Over || book.DrinkSurplus(guid)) && Unsellable(guid, item, book) is null;
            return remedy.Kind == RemedyKind.Kit
                ? Row(over ? "healing-kits-over" : "healing-kits-in-use", over ? SaleStep.DrinkSurplus : SaleStep.DrinkKept)
                : Row(over ? "drinks-surplus" : "drinks-in-use", over ? SaleStep.DrinkSurplus : SaleStep.DrinkKept);
        }

        if (ResupplyRun.DrinkInUse(wcid))
        {
            return book.DrinkSurplus(guid) && Unsellable(guid, item, book) is null ? Row("drinks-surplus", SaleStep.DrinkSurplus) : Row("drinks-in-use", SaleStep.DrinkKept);
        }

        var component = book.Component(guid, item);
        if (component is { Action: PackAction.Keep } kept)
        {
            return new SaleAnswer(PackClass.Components, kept, SaleStep.ComponentKept, IsComponent: true);
        }

        if (book.Memory.Dropped.Contains(guid))
        {
            return Row("dropped-before", SaleStep.Dropped) with { IsComponent = component is not null };
        }

        if (component is null)
        {
            var supplies = book.Ground.Supplies;
            if (supplies.StockOf(wcid) is not null || book.Ground.TownStock.Any(t => t.Wcid == wcid))
            {
                return Row("supplies-stock", SaleStep.Supplies);
            }

            if (supplies.KitOf(wcid) is not null)
            {
                return Row("supplies-kit", SaleStep.Supplies);
            }

            if (supplies.Purse.Notes.Any(n => n.Wcid == wcid))
            {
                return Row("money-notes", SaleStep.Supplies);
            }

            if (GearKit.MageFociWcids.Contains(wcid))
            {
                return Row("foci-held", SaleStep.Supplies);
            }

            if ((item.ItemType & SellRules.ItemTypeMoney) != 0)
            {
                return Row("money-coin", SaleStep.Supplies);
            }

            if ((item.ItemType & VendorStock.PromissoryNoteType) != 0)
            {
                return Row("money-notes", SaleStep.Supplies);
            }

            if ((item.ItemType & PackRules.ContainerType) != 0)
            {
                return Row("containers-in-use", SaleStep.Supplies);
            }
        }

        var salvage = book.SalvageKeeps(item);
        if (salvage is { } own && own.Rule != SalvageGoals.HeldRow)
        {
            return Row(own.Rule, SaleStep.Salvage, own.Why); // the Ust and the bags: no row sells or drops them
        }

        var guard = Unsellable(guid, item, book);
        var (cls, verdict) = PackRuleBook.Classify(new PackFacts(
            wcid,
            item.Name,
            item.ItemType,
            (int)(item.Weenie.Value ?? 0),
            Worn: item.Weenie.WielderId is { } w && w != 0,
            Attuned: GearScore.Attuned(book.Appraisal(guid)),
            QuestItem: book.QuestItems.Contains(wcid),
            Drink: ResupplyRun.DrinkInUse(wcid),
            BuyerTakes: book.Ground.Vendors.Any(v => v.Buys(item.ItemType)),
            Component: component,
            Shed: shed,
            WearReview: !keepJudged && book.Packs.WearReview.Contains(guid),
            KitInUse: book.KitsInUse));
        if (verdict.Action == PackAction.Drop && GearScore.Attuned(book.Appraisal(guid)))
        {
            // M6 sprint (m6-drop-refused, docs/session.md section 149): no drop row offers an item ACE refuses to drop: an attuned one (Player.HandleActionDropItem, Player_Inventory.cs:1389-1393 @95ef426d, WeenieError 0x0426)
            return Row("attuned-no-drop", SaleStep.Unsellable, "attuned") with { IsComponent = component is not null };
        }

        if (guard is null)
        {
            // only what the sale would sell is salvaged: every keep above and in the table has had its say
            return verdict.Action == PackAction.Sell && salvage is { } held
                ? Row(held.Rule, SaleStep.Salvage, held.Why)
                : new SaleAnswer(cls, verdict, SaleStep.Table, IsComponent: component is not null);
        }

        // a guard stands on the item: the table's own keep or drop row names it; a row that would sell is held by the guard's row
        if (verdict.Action != PackAction.Sell)
        {
            return new SaleAnswer(cls, verdict, SaleStep.Unsellable, guard, component is not null);
        }

        return Row(GuardRow(guard), SaleStep.Unsellable, guard) with { IsComponent = component is not null };
    }

    /// <summary>The row that keeps an item the table would sell, for the sale's guard <paramref name="guard"/> (<see cref="Unsellable"/>).</summary>
    private static string GuardRow(string guard) => guard switch
    {
        "worn" => "gear-worn",
        "value 0" => "value-zero-kept",
        "attuned" => "attuned-kept",
        "retained" => "retained-kept",
        "unsellable class" => "unsellable-class",
        _ => "gear-caster-kept",
    };

    private static SaleAnswer Row(string name, SaleStep step, string? detail = null)
    {
        var rule = PackRuleBook.Of(name);
        return new SaleAnswer(rule.Class, rule.Verdict, step, detail);
    }
}
