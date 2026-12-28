using System.Globalization;
using System.Runtime.CompilerServices;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// M6 14 (the lead, 2026-11-16: the element casters the fight's element line actually uses): the bolt lines the fight put in hand this session (its start line and each line a target's hardest took, <c>FightScenario.LoadLine</c>), by
/// element. One per session (<see cref="For"/>); game thread only.
/// </summary>
public sealed class ElementsUsed
{
    private static readonly ConditionalWeakTable<GameState, ElementsUsed> PerSession = new();
    private readonly HashSet<string> _used = new(StringComparer.Ordinal);

    /// <summary>The memory of a session, made on first use.</summary>
    /// <param name="state">The session's read model.</param>
    public static ElementsUsed For(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return PerSession.GetValue(state, static _ => new ElementsUsed());
    }

    /// <summary>The elements used, in no order.</summary>
    public IReadOnlyCollection<string> Used => _used;

    /// <summary>Notes that the fight put <paramref name="element"/>'s bolt line in hand.</summary>
    /// <param name="element">The element (a key of <see cref="WarSpellData.BoltLineIds"/>).</param>
    public void Note(string element) => _used.Add(element);
}

/// <summary>What <see cref="CasterKeep.Choose"/> reads of one held caster.</summary>
/// <param name="Guid">The caster.</param>
/// <param name="Name">Its name.</param>
/// <param name="Wielded">True when she wields it.</param>
/// <param name="Read">True when its appraisal is read.</param>
/// <param name="Usable">True when she meets its wield requirements (read).</param>
/// <param name="UsefulGreat">True when it casts a great cantrip useful to her.</param>
/// <param name="Mana">Its mana (ItemCurMana; 0 when none or unread).</param>
/// <param name="MaxMana">Its mana capacity (ItemMaxMana; 0 when none).</param>
/// <param name="Element">Its element: ACE's DamageType bits (PropertyInt 45, <see cref="SelfEquipJudge.DamageTypeInt"/>), 0 for a caster with none (a plain staff, orb or wand: one group of its own).</param>
public readonly record struct HeldCasterFacts(uint Guid, string Name, bool Wielded, bool Read, bool Usable, bool UsefulGreat, int Mana, int MaxMana, uint Element = 0);

/// <summary>One held caster's verdict (<see cref="CasterKeep.Decide"/>).</summary>
/// <param name="Guid">The caster.</param>
/// <param name="Name">Its name.</param>
/// <param name="KeptFor">Why her gear rules need it, or null: it is sell loot.</param>
/// <param name="Line">The verdict as the log prints it, with its numbers.</param>
public readonly record struct CasterKeepVerdict(uint Guid, string Name, string? KeptFor, string Line)
{
    /// <summary>Selected to fight with, independently of the first reason to keep it.</summary>
    public bool CombatPick { get; init; }
}

/// <summary>
/// M6 14 (the owner's ruling, 2026-11-16: drop the loot casters too; her cycle line read casters=14): the casters she carries are only the ones her gear rules need, derived live each time it is asked; every other caster is sell loot, ranked like
/// any other in the swap and at the sale. Kept, in this order (the first reason named):
/// <list type="number">
/// <item>the caster she wields;</item>
/// <item>a caster not appraised yet (never sold blind);</item>
/// <item>a caster with a useful great cantrip (<see cref="CantripRoom.IsUsefulGreatPiece(GameState, uint, Func{uint, string}, CantripPlan, Action{string}, string)"/>);</item>
/// <item>for each element the fight's element line uses (the plan's element and every line the fight put in hand this session, <see cref="ElementsUsed"/>) that she can cast (a level of its bolt line in her book castable at the cast
/// chance, <see cref="WarSpellData.BoltLineIds"/>), the best caster for that element by the caster score whose wield requirements she meets (<see cref="GearScore.Caster"/>, the judge of that element);</item>
/// <item>the gear floor's "two casters always" (<see cref="CharacterRole.CastersWanted"/>: one for a swordsman): while fewer usable casters are kept, the best other on the plan's element;</item>
/// <item>the mana rule's charged spare (<see cref="CasterManaRule"/>: the spare it swaps to is the one holding the most mana);</item>
/// <item>a caster short of a wield requirement whose score as wielded beats hers over the swap margin (<see cref="SelfEquipJudge.ShortCasters"/>): the experience spend works toward it (<see cref="CasterSpend"/>).</item>
/// </list>
/// M6 safe load (the owner, 2026-11-20: no more than one caster for each element): the first caster kept in that order claims its element (<see cref="HeldCasterFacts.Element"/>; the casters with none are one group), the wielded first,
/// and no rule after it keeps a second caster of that element: the charged spare is sought among the elements not yet held. The floor's spare ("two casters always") is the one exception: it is the best of another element, and of a
/// held element only when no other is held (else the floor would buy back at each visit the spare the sale sold). The spend's target is the other: it replaces the wielded caster, so only another kept caster's claim sells it. A caster not appraised yet has no element read and is kept as before (never sold blind).
/// Pure over the read model: allocates the verdicts.
/// </summary>
public static class CasterKeep
{
    /// <summary>The verdict of every caster she holds (wielded, the main pack, the side packs), read from the session's model and decided by <see cref="Choose"/>.</summary>
    /// <param name="state">The read model (her book, skills, inventory, appraisals).</param>
    /// <param name="spells">The SpellTable's spells (the bolt lines' powers).</param>
    /// <param name="judgeFor">The self-equip judge for an element's bits (the caster score's weights for that element).</param>
    /// <param name="planElement">The element bits of the ground's plan (the floor's spare is scored on it); 0 for none read.</param>
    /// <param name="castChance">The cast chance a bolt level must reach to count as cast (the fight's).</param>
    /// <param name="usefulGreat">True for a caster whose great cantrip is useful to her.</param>
    /// <param name="used">The elements the fight's element line used this session (<see cref="ElementsUsed"/>); the plan's element is added.</param>
    public static List<CasterKeepVerdict> Decide(GameState state, IReadOnlyDictionary<uint, SpellInfo> spells, Func<uint, SelfEquipJudge> judgeFor, uint planElement, double castChance, Func<uint, bool> usefulGreat, IReadOnlyCollection<string> used)
    {
        ArgumentNullException.ThrowIfNull(used);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(spells);
        ArgumentNullException.ThrowIfNull(judgeFor);
        ArgumentNullException.ThrowIfNull(usefulGreat);
        var guids = new List<uint>();
        GearInventory.Collect(state, guids);
        var held = new List<(WorldObject Item, Appraisal? Appraisal)>();
        var skills = new QualitiesSkills(state.Self.Qualities);
        var facts = new List<HeldCasterFacts>();
        foreach (var g in guids)
        {
            if (state.Objects.TryGet(g, out var o) && (o.ItemType & SelfEquipJudge.CasterType) != 0)
            {
                var a = state.Appraisals.TryGet(g, out var read) && !read.IsNotFound ? read : null;
                held.Add((o, a));
                facts.Add(new HeldCasterFacts(g, o.Name, state.Self.Inventory.Find(g).Kind == InventoryPlaceKind.Equipped || o.Weenie.WielderId is > 0, a is not null,
                    a is not null && SelfEquipJudge.WieldUnmet(a, skills) is null, a is not null && usefulGreat(g), a?.ItemMana ?? 0, a?.ItemMaxMana ?? 0, (uint)Math.Max(0, a?.Int(SelfEquipJudge.DamageTypeInt) ?? 0)));
            }
        }

        if (RoleCaster.Rules(state))
        {
            return RoleCaster.Verdicts(state, facts);
        }

        // the elements the fight's element line uses (the plan's and the ones it put in hand) that she can cast: a level of the line in her book castable at the cast chance
        var elements = new List<(string Name, uint Bits)>();
        if (GearCasts.TryCurrentSkill(state.Self.Qualities, MageTemplate.WarMagic, out var war, out _))
        {
            foreach (var (element, ids) in WarSpellData.BoltLineIds)
            {
                var bits = SelfEquipJudge.ElementBits[element];
                if ((used.Contains(element) || bits == planElement) && Scenarios.Journey.WarBoltPick.TopLevel(ids, Scenarios.Journey.WarBoltPick.NoCap, id => state.Self.Spellbook.Knows(id) ? spells.GetValueOrDefault(id) : null, war, castChance) >= 0)
                {
                    elements.Add((element, bits));
                }
            }
        }

        var floorElement = planElement != 0 ? planElement : elements.Count > 0 ? elements[0].Bits : 0;
        var contexts = new Dictionary<uint, GearContext>();
        double Score(uint element, uint guid)
        {
            if (!contexts.TryGetValue(element, out var context))
            {
                contexts[element] = context = judgeFor(element).Context(skills);
            }

            var x = held.First(h => h.Item.Guid == guid);
            return GearScore.Caster(guid, x.Item.Name, x.Appraisal!, context).CasterScore;
        }

        var candidates = held.Where(h => !facts.First(f => f.Guid == h.Item.Guid).Wielded).Select(h => SelfEquipJudge.CandidateOf(h.Item, h.Appraisal)).ToList();
        var spend = new Dictionary<uint, string>();
        foreach (var shortfall in judgeFor(floorElement).ShortCasters(candidates, SelfEquipJudge.Worn(state), skills))
        {
            if (shortfall.Beats && shortfall.Other is null)
            {
                spend[shortfall.Guid] = shortfall.Numbers;
            }
        }

        var verdicts = Choose(facts, elements, floorElement, Score, spend, state.Policy.Role.CastersWanted);
        var workshop = WrenCasters.Active(state);
        foreach (var element in new[] { WrenCasters.Fire, WrenCasters.Bludgeon })
        {
            // A completed rend travels with its owner, including a solo level copy.
            // Only the workshop needs to reserve ordinary candidates before an imbue.
            if (!workshop && !held.Any(h => h.Appraisal is { } a && WarFactor.Rends(a, element))) continue;
            // The wielded caster normally claims its element. Keep a better implement
            // through the next equip review, including a freshly returned imbue.
            var ranked = facts.Where(x => x.Read && ((x.Usable && x.Element == element) ||
                WarFactor.Rends(held.First(h => h.Item.Guid == x.Guid).Appraisal!, element)))
                .OrderByDescending(x => Score(element, x.Guid)).ThenByDescending(x => x.Wielded).ThenBy(x => x.Guid);
            // The current ground's spending plan may not cover a returned off-element
            // upgrade. Save the leading rend until she can wield it, plus a usable backup.
            foreach (var best in ranked.DistinctBy(x => x.Usable))
            {
                var index = verdicts.FindIndex(v => v.Guid == best.Guid);
                // A usable returned rend is part of the loadout even before visiting its ground.
                // A blank held for the workshop, or a future upgrade, is not a combat pick.
                if (best.Usable && WarFactor.Rends(held.First(h => h.Item.Guid == best.Guid).Appraisal!, element))
                {
                    verdicts[index] = verdicts[index] with { CombatPick = true };
                }
                if (verdicts[index].KeptFor is null)
                {
                    var reason = best.Usable ? $"best usable {CasterTerms.ElementName(element)} caster for review"
                        : $"stronger {CasterTerms.ElementName(element)} rending caster awaiting wield requirements";
                    verdicts[index] = verdicts[index] with { KeptFor = reason, Line = $"'{best.Name}' 0x{best.Guid:X8}: {reason}" };
                }
                if (best.Usable) break;
            }
        }
        return verdicts;
    }

    /// <summary>
    /// The rule over the facts (see the class remarks): pure. <paramref name="score"/> gives a usable caster's caster score on an element's bits; <paramref name="spend"/> holds the casters short of a wield requirement the experience spend
    /// works toward, with its numbers.
    /// </summary>
    /// <param name="casters">The casters she holds.</param>
    /// <param name="elements">The elements the fight's line uses that she can cast, by name and bits.</param>
    /// <param name="floorElement">The element the floor's spare is scored on.</param>
    /// <param name="score">A usable caster's score on an element.</param>
    /// <param name="spend">The spend's targets.</param>
    /// <param name="wanted">The casters the gear floor holds (<see cref="CharacterRole.CastersWanted"/>).</param>
    public static List<CasterKeepVerdict> Choose(IReadOnlyList<HeldCasterFacts> casters, IReadOnlyList<(string Name, uint Bits)> elements, uint floorElement, Func<uint, uint, double> score, IReadOnlyDictionary<uint, string> spend, int wanted = GearFloor.CastersWanted)
    {
        ArgumentNullException.ThrowIfNull(casters);
        ArgumentNullException.ThrowIfNull(elements);
        ArgumentNullException.ThrowIfNull(score);
        ArgumentNullException.ThrowIfNull(spend);
        var c = CultureInfo.InvariantCulture;
        var kept = new Dictionary<uint, string>();
        var combat = new HashSet<uint>();
        var byGuid = new Dictionary<uint, HeldCasterFacts>();
        foreach (var x in casters)
        {
            byGuid.TryAdd(x.Guid, x);
        }

        var claimed = new Dictionary<uint, uint>(); // M6 safe load (the owner, 2026-11-20): one caster an element, the element's bits to the caster that keeps it
        bool Free(uint guid) => !byGuid.TryGetValue(guid, out var x) || !x.Read || !claimed.TryGetValue(x.Element, out var holder) || holder == guid;
        void Keep(uint guid, string why)
        {
            if (kept.TryAdd(guid, why) && byGuid.TryGetValue(guid, out var x) && x.Read)
            {
                claimed.TryAdd(x.Element, guid);
            }
        }

        foreach (var x in casters.Where(x => x.Wielded))
        {
            Keep(x.Guid, "the caster she wields"); // first: hers claims its element
        }

        foreach (var x in casters.Where(x => !x.Wielded))
        {
            if (!x.Read)
            {
                Keep(x.Guid, "not appraised: never sold blind");
            }
            else if (x.UsefulGreat && Free(x.Guid))
            {
                Keep(x.Guid, "a useful great cantrip");
            }
        }

        uint? Best(uint element, Func<uint, bool> skip, out double best)
        {
            best = double.NegativeInfinity;
            uint? won = null;
            foreach (var x in casters)
            {
                if (skip(x.Guid) || !x.Usable)
                {
                    continue;
                }

                var s = score(element, x.Guid);
                if (won is not { } w || s > best + 1e-6 || (Math.Abs(s - best) <= 1e-6 && x.Guid < w))
                {
                    (won, best) = (x.Guid, s);
                }
            }

            return won;
        }

        foreach (var (name, bits) in elements)
        {
            if (Best(bits, g => !Free(g), out var s) is { } g)
            {
                combat.Add(g);
                Keep(g, string.Create(c, $"the best caster for the {name} line the fight uses (score {s:0.##})"));
            }
        }

        // the floor counts as GearFloor.CountsAsCaster does: the wielded, a usable one, and one not read yet
        var floor = wanted == 1 ? "the gear floor's one caster (" : "the gear floor's spare (two casters always; ";
        while (casters.Count(x => kept.ContainsKey(x.Guid) && (x.Wielded || x.Usable || !x.Read)) < wanted)
        {
            if (Best(floorElement, g => kept.ContainsKey(g) || !Free(g), out var spareScore) is { } spare)
            {
                Keep(spare, string.Create(c, $"{floor}score {spareScore:0.##} on the element 0x{floorElement:X})"));
            }
            else if (Best(floorElement, kept.ContainsKey, out var sameScore) is { } same)
            {
                // M6 safe load: the floor's spare is the one exception to one caster an element. Else a mage whose casters share one element (the shops' plain wands) would sell her spare at each visit and the floor would buy
                // it back (GearFloor.Plan buys under the number wanted)
                Keep(same, string.Create(c, $"{floor}score {sameScore:0.##} on the element 0x{floorElement:X}; no caster of another element, so the floor's spare shares one)"));
            }
            else
            {
                break;
            }
        }

        var charged = casters.Where(x => !x.Wielded && x.MaxMana > 0 && x.Mana > 0 && Free(x.Guid)).OrderByDescending(x => x.Mana).ThenBy(x => x.Guid).ToList();
        if (charged.Count > 0)
        {
            Keep(charged[0].Guid, string.Create(c, $"the mana rule's charged spare ({charged[0].Mana}/{charged[0].MaxMana} mana, the most of the spares)"));
        }

        // A spend target replaces the caster she wields, so the claim of her own caster does not sell it; the claim of another kept caster still does.
        bool ClaimedOnlyByHers(uint guid) => byGuid.TryGetValue(guid, out var x) && x.Read && claimed.TryGetValue(x.Element, out var holder) && byGuid.TryGetValue(holder, out var h) && h.Wielded;
        foreach (var (guid, numbers) in spend)
        {
            if (Free(guid) || ClaimedOnlyByHers(guid))
            {
                Keep(guid, "the experience spend works toward its wield requirement (" + numbers + ")");
            }
        }

        var names = string.Join(", ", elements.Select(e => e.Name));
        var verdicts = new List<CasterKeepVerdict>(casters.Count);
        foreach (var x in casters)
        {
            var why = kept.GetValueOrDefault(x.Guid);
            var line = why is null
                ? string.Create(c, $"'{x.Name}' 0x{x.Guid:X8}: sell loot (not the wielded, no useful great cantrip, not the best for any of the {elements.Count} element(s) the fight's line uses ({names}), not the floor's spare nor the charged spare{(x.Usable ? string.Empty : ", short of a wield requirement the spend does not work toward")}{(x.Read && claimed.TryGetValue(x.Element, out var holder) && holder != x.Guid ? string.Create(c, $", one caster an element: its element 0x{x.Element:X} is kept by '{byGuid[holder].Name}' 0x{holder:X8}") : string.Empty)})")
                : string.Create(c, $"'{x.Name}' 0x{x.Guid:X8}: kept: {why}");
            verdicts.Add(new CasterKeepVerdict(x.Guid, x.Name, why, line) { CombatPick = combat.Contains(x.Guid) });
        }

        return verdicts;
    }

    /// <summary>The verdicts as one log line: kept and sold counts, then each verdict.</summary>
    /// <param name="verdicts">The verdicts.</param>
    public static string Line(IReadOnlyList<CasterKeepVerdict> verdicts)
    {
        ArgumentNullException.ThrowIfNull(verdicts);
        return string.Create(CultureInfo.InvariantCulture, $"casters: {verdicts.Count} held, {verdicts.Count(v => v.KeptFor is not null)} kept, {verdicts.Count(v => v.KeptFor is null)} sell loot (the owner, 2026-11-16: only the casters her gear rules need): {string.Join("; ", verdicts.Select(v => v.Line))}");
    }
}
