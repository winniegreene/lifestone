// The bestiary's arms (BestiaryModel.cs; docs/fight-sim.md, "The bestiary"): what a creature holds once ACE has built it, each outcome with its chance. ACE's rolls are re-expressed as their distribution, with
// no draw: the wielded treasure's sets (WorldObject.GenerateWieldedTreasureSets, WorldObject_Equipment.cs:42-109 @95ef426d) and the pick of what to wield (Creature.EquipInventoryItems and
// SelectWieldedWeapons, Monster_Inventory.cs:200-340). No ACE type; also compiled into Lifestone.Client.Tests. `bestiary --arms-check` builds the creatures with ACE and compares (BestiaryWorld.cs).

using System.Globalization;

namespace Lifestone.FightSim;

/// <summary>A row of <c>treasure_wielded</c>, read in id order.</summary>
internal readonly record struct TreasureRow(uint Id, uint Wcid, float Probability, bool SetStart, bool HasSubSet, bool Continues);

/// <summary>What a creature holds: the weenie class in each place, 0 for none.</summary>
/// <param name="Melee">The melee weapon in its right hand.</param>
/// <param name="Missile">The launcher or thrown weapon.</param>
/// <param name="Ammo">The launcher's ammunition.</param>
/// <param name="OffHand">The second weapon of a dual wield.</param>
/// <param name="Shield">The shield.</param>
internal readonly record struct Armed(uint Melee, uint Missile, uint Ammo, uint OffHand, uint Shield);

/// <summary>The outcomes of a creature's arms.</summary>
internal static class Arms
{
    /// <summary>ACE's EquipMask bits a weapon states as its ValidLocations (Source/ACE.Entity/Enum/EquipMask.cs).</summary>
    private const long MeleeSlot = 0x100000, ShieldSlot = 0x200000, MissileSlot = 0x400000, AmmoSlot = 0x800000, HeldSlot = 0x1000000, TwoHandedSlot = 0x2000000;

    /// <summary>ACE's CombatStyle bits (Source/ACE.Entity/Enum/CombatStyle.cs).</summary>
    private const long Bow = 0x10, Crossbow = 0x20, Thrown = 0x80, DualWield = 0x100, Atlatl = 0x400;

    /// <summary>ImbuedEffectType.MagicDefense (Source/ACE.Entity/Enum/ImbuedEffectType.cs).</summary>
    private const long MagicDefenseImbue = 0x1000;

    /// <summary>The digits a chance is written with: under a millionth of a spawn.</summary>
    public const int ChanceDigits = 6;

    /// <summary>The most distinct sets of arms one treasure table may roll before the generator refuses it: none comes near (the widest, 2026-11-30, is printed by <c>bestiary</c>).</summary>
    public const int MostSets = 200_000;

    private sealed record Item(uint Wcid, int Type, long Locations, long Style, long AmmoType, bool Left, bool IsShield, bool Armour, bool TwoHanded)
    {
        /// <summary>A piece of clothing's ClothingPriority (ACE's CoverageMask) and its ArmorLevel, 0 where it states none.</summary>
        public long Coverage { get; init; }

        public long ArmorLevel { get; init; }

        /// <summary>ACE counts an equipped item whose ImbuedEffect (PropertyInt 179) holds ImbuedEffectType.MagicDefense as a point of Magic Defense (Creature.GetDefenseImbues, Creature_Combat.cs:1291-1294 @95ef426d).</summary>
        public bool WardsMagic { get; init; }

        public bool Weapon => Type is AceIds.MeleeWeapon or AceIds.MissileLauncher or AceIds.Missile or AceIds.Caster;

        public bool AmmoLauncher => Style is Bow or Crossbow or Atlatl;

        public bool Ranged => AmmoLauncher || Style == Thrown;
    }

    private sealed record Held(Item Item, int Parent);

    private sealed record State(IReadOnlyList<Item> Inventory, IReadOnlyList<Held> Equipped);

    /// <summary>
    /// The outcomes of <paramref name="wcid"/>'s arms, the likeliest first; one outcome of nothing for a creature that holds nothing. ACE builds a creature in this order (Creature.cs:120-128): the wielded rows
    /// of its create list into its pack, a pick of what to wield, its wielded treasure into its pack, a second pick.
    /// </summary>
    public static IReadOnlyList<(Armed Arms, double Chance)> Of(WorldFacts world, uint wcid)
    {
        if (world.ArmsCache.TryGetValue(wcid, out var known))
        {
            return known;
        }

        var outcomes = new Dictionary<Armed, double>();
        foreach (var (state, chance) in States(world, wcid, worn: false))
        {
            var arms = ArmedOf(state.Equipped);
            outcomes[arms] = outcomes.GetValueOrDefault(arms) + chance;
        }

        IReadOnlyList<(Armed, double)> result =
            [.. outcomes.Select(o => (o.Key, Chance: Math.Round(o.Value, ChanceDigits))).Where(o => o.Chance > 0)
                .OrderByDescending(o => o.Chance).ThenBy(o => o.Key.Melee).ThenBy(o => o.Key.Missile).ThenBy(o => o.Key.Ammo).ThenBy(o => o.Key.OffHand).ThenBy(o => o.Key.Shield)];
        world.ArmsCache[wcid] = result;
        return result;
    }

    /// <summary>
    /// The outcomes of <paramref name="wcid"/>'s arms with the spells its items cast on it as ACE builds it and how many of its wielded items ward magic (<see cref="Item.WardsMagic"/>), the likeliest first. ACE casts the spells of a piece of clothing or armour as it wields it
    /// (Creature.TryWieldObjectWithBroadcasting, Creature_Equipment.cs:339-348 @95ef426d) and those of a weapon, its ammunition or a shield a tenth of a second after (TryWieldObject, 282-296), on a creature
    /// that may be attacked (TryActivateItemSpells, 301-309). A spell is on the creature when ACE turns it to the wielder (<see cref="WorldFacts.SpellsOnWielder"/>); of two of one category the one of more
    /// power stands, the later cast on a tie (the registry's top layer). A caster in its hand is one of its items. Empty for a creature no item casts anything on and none wards.
    /// </summary>
    public static IReadOnlyList<(Armed Arms, int[] Spells, int Wards, double Chance)> Built(WorldFacts world, uint wcid)
    {
        if (world.BuiltCache.TryGetValue(wcid, out var known))
        {
            return known;
        }

        IReadOnlyList<(Armed, int[], int, double)> result = [];
        var shut = world.Numbers.TryGetValue((Source.Bool, wcid, AceIds.Attackable), out var attackable) && attackable == 0;
        var possible = Possible(world, wcid).Distinct().ToList();
        bool Wards(uint w) => world.Numbers.TryGetValue((Source.Int, w, AceIds.ImbuedEffects[0]), out var imbued) && (imbued & MagicDefenseImbue) != 0;
        var clothed = possible.Any(w => world.WeenieTypes.TryGetValue(w, out var type) && type == AceIds.Clothing && (Casts(world, w) || Wards(w)));
        if (!shut && possible.Any(w => Casts(world, w) || Wards(w)))
        {
            var outcomes = new Dictionary<string, (Armed Arms, int[] Spells, int Wards, double Chance)>(StringComparer.Ordinal);
            foreach (var (state, chance) in States(world, wcid, clothed))
            {
                var arms = ArmedOf(state.Equipped);
                var spells = Standing(world, state.Equipped.Select(h => h.Item.Wcid));
                var wards = state.Equipped.Count(h => h.Item.WardsMagic);
                var key = string.Create(CultureInfo.InvariantCulture, $"{arms.Melee},{arms.Missile},{arms.Ammo},{arms.OffHand},{arms.Shield}|{string.Join(',', spells)}|{wards}");
                outcomes[key] = (arms, spells, wards, (outcomes.TryGetValue(key, out var had) ? had.Chance : 0) + chance);
            }

            if (outcomes.Values.Any(o => o.Spells.Length > 0 || o.Wards > 0))
            {
                result =
                    [.. outcomes.Values.Select(o => (o.Arms, o.Spells, o.Wards, Chance: Math.Round(o.Chance, ChanceDigits))).Where(o => o.Chance > 0)
                        .OrderByDescending(o => o.Chance).ThenBy(o => o.Arms.Melee).ThenBy(o => o.Arms.Missile).ThenBy(o => o.Arms.Ammo).ThenBy(o => o.Arms.OffHand).ThenBy(o => o.Arms.Shield)
                        .ThenBy(o => string.Join(',', o.Spells), StringComparer.Ordinal).ThenBy(o => o.Wards)];
            }
        }

        world.BuiltCache[wcid] = result;
        return result;
    }

    /// <summary>Whether an item of <paramref name="wcid"/> casts anything on it in some outcome: such a creature has a row of <c>worn</c>.</summary>
    public static bool Enchanted(WorldFacts world, uint wcid) => Built(world, wcid).Count > 0;

    /// <summary>Every spell some item casts on some creature, ascending.</summary>
    public static IEnumerable<uint> WornSpells(WorldFacts world) => world.Creatures.SelectMany(c => Built(world, c)).SelectMany(o => o.Spells).Distinct().Order().Select(s => (uint)s);

    /// <summary>The cell of a creature's built outcomes: <c>[chance, melee, missile, ammunition, off hand, shield, [spell, ...], items that ward magic]</c> each.</summary>
    public static Cell BuiltOutcomes(Entry entry) => Cell.List(
        [.. Built(entry.World, entry.Wcid).Select(o => Cell.List(
            [o.Chance, (long)o.Arms.Melee, (long)o.Arms.Missile, (long)o.Arms.Ammo, (long)o.Arms.OffHand, (long)o.Arms.Shield, Cell.List([.. o.Spells.Select(s => (Cell)(long)s)]), (long)o.Wards]))]);

    /// <summary>Whether ACE casts a spell of the item on the creature that wields it.</summary>
    public static bool Casts(WorldFacts world, uint item) => world.ItemSpells.TryGetValue(item, out var book) && book.Any(world.SpellsOnWielder.Contains);

    /// <summary>Every weenie class a creature's build may put in its pack: the wielded rows of its create list and the rows of its wielded treasure.</summary>
    public static IEnumerable<uint> Possible(WorldFacts world, uint wcid)
    {
        var created = world.CreateLists.TryGetValue(wcid, out var list) ? list.Where(c => (c.Destination & AceIds.Wield) != 0).Select(c => c.Wcid) : [];
        var rolled = world.Numbers.TryGetValue((Source.DataId, wcid, AceIds.WieldedTreasureType), out var table) && world.Treasure.TryGetValue((uint)table, out var rows) ? rows.Select(r => r.Wcid) : [];
        return created.Concat(rolled);
    }

    /// <summary>The spells that stand on a creature of those its wielded items cast on it, ascending: one a category, the one of more power, the later cast on a tie.</summary>
    private static int[] Standing(WorldFacts world, IEnumerable<uint> wielded)
    {
        var top = new Dictionary<int, (int Spell, int Power)>();
        foreach (var item in wielded)
        {
            foreach (var spell in world.ItemSpells.TryGetValue(item, out var book) ? book : [])
            {
                if (world.SpellsOnWielder.Contains(spell) && world.SpellLayers.TryGetValue(spell, out var layer) && (!top.TryGetValue(layer.Category, out var had) || layer.Power >= had.Power))
                {
                    top[layer.Category] = (spell, layer.Power);
                }
            }
        }

        return [.. top.Values.Select(t => t.Spell).Order()];
    }

    /// <summary>
    /// The states ACE's build of <paramref name="wcid"/> ends in, each with its chance. With <paramref name="worn"/> its clothing is kept in the pack and put on as ACE puts it on; without, only its weapons,
    /// ammunition and shields are followed.
    /// </summary>
    private static List<(State State, double Chance)> States(WorldFacts world, uint wcid, bool worn)
    {
        bool Counts(Item item) => Matters(item) || (worn && item.Type == AceIds.Clothing);
        var dual = world.Numbers.TryGetValue((Source.Int, wcid, AceIds.AiAllowedCombatStyle), out var styles) && (styles & DualWield) != 0;
        // ACE's IsNPC (Creature.cs:146): one nobody may attack that targets nobody wields a launcher with no ammunition
        var npc = world.Numbers.TryGetValue((Source.Bool, wcid, AceIds.Attackable), out var attackable) && attackable == 0
            && (!world.Numbers.TryGetValue((Source.Int, wcid, AceIds.TargetingTactic), out var tactic) || tactic == 0);
        var wielded = (world.CreateLists.TryGetValue(wcid, out var list) ? list.OrderBy(c => c.Id) : Enumerable.Empty<Created>()).Where(c => (c.Destination & AceIds.Wield) != 0).ToList();
        var states = Wielded([.. Created(world, wielded, Counts).Select(c => (new State([.. c.Set.Select(w => ItemOf(world, w)!)], []), c.Chance))], dual, npc, worn);
        if (world.Numbers.TryGetValue((Source.DataId, wcid, AceIds.WieldedTreasureType), out var table) && TreasureOf(world, (uint)table, worn) is { Count: > 0 } sets)
        {
            var after = new List<(State, double)>();
            foreach (var (state, chance) in states)
            {
                foreach (var (set, share) in sets)
                {
                    after.Add((state with { Inventory = [.. state.Inventory, .. set.Select(w => ItemOf(world, w)!)] }, chance * share));
                }
            }

            states = after;
        }

        return Wielded(states, dual, npc, worn); // the second pick is made with or without treasure
    }

    /// <summary>Whether <paramref name="wcid"/> holds anything in any outcome: such a creature has a row.</summary>
    public static bool Holds(WorldFacts world, uint wcid) => Of(world, wcid) is not [(var only, _)] || only != default;

    /// <summary>Every weapon and ammunition some creature holds in some outcome, ascending.</summary>
    public static IEnumerable<uint> Weapons(WorldFacts world) =>
        world.Creatures.SelectMany(c => Of(world, c)).SelectMany(o => new[] { o.Arms.Melee, o.Arms.Missile, o.Arms.Ammo, o.Arms.OffHand }).Where(w => w != 0).Distinct().Order();

    /// <summary>
    /// The attacking body part of no damage type (<c>d_Type</c> 0) that hits hardest, by the order of <see cref="Entry.HardestPart"/>; null when every attacking part states a type. ACE resolves such a hit
    /// as DamageType.Undef: no piece of armour and no protection answers it (Creature.GetArmorMod's per-piece resistance is 0 for a type it does not name, Monster_Melee.cs:535-560 @95ef426d).
    /// </summary>
    public static BodyPart? UntypedPart(Entry entry)
    {
        BodyPart? best = null;
        foreach (var part in entry.AttackingParts.Where(p => p.DType == 0))
        {
            if (best is not { } b || part.DVal > b.DVal || (part.DVal == b.DVal && (part.DVar < b.DVar || (part.DVar == b.DVar && part.Key < b.Key))))
            {
                best = part;
            }
        }

        return best;
    }

    /// <summary>A weapon's imbued effects: the OR of its five properties, as an unsigned number (ACE's ImbuedEffectType bits: 0x4 armour rending, 0x80000000 ignores all armour).</summary>
    public static Cell Imbued(Entry entry) =>
        AceIds.ImbuedEffects.Aggregate(0L, (all, id) => all | (uint)(entry.World.Numbers.TryGetValue((Source.Int, entry.Wcid, id), out var bits) ? bits : 0));

    /// <summary>The highest level of the spells of a weenie's book (ACE's WorldObject.GetMaxSpellLevel, WorldObject_Magic.cs:1950-1958 @95ef426d), 0 with no book: what an armour cleaving reads.</summary>
    public static Cell SpellLevel(Entry entry) =>
        (long)(entry.World.ItemSpells.TryGetValue(entry.Wcid, out var book) ? book.Select(s => entry.World.SpellLevels.TryGetValue(s, out var level) ? level : 0).DefaultIfEmpty(0).Max() : 0);

    /// <summary>A spell's category in the dats (ACE's SpellCategory), -1 for one the dats do not hold.</summary>
    public static Cell Category(Entry entry) => (long)(entry.World.SpellLayers.TryGetValue((int)entry.Wcid, out var layer) ? layer.Category : -1);

    /// <summary>A spell's power in the dats, -1 for one the dats do not hold.</summary>
    public static Cell Power(Entry entry) => (long)(entry.World.SpellLayers.TryGetValue((int)entry.Wcid, out var layer) ? layer.Power : -1);

    /// <summary>1 for a spell ACE casts on its caster (SpellFlags.SelfTargeted), 0 for another.</summary>
    public static Cell SelfCast(Entry entry) => (long)(entry.World.SpellCasts.TryGetValue((int)entry.Wcid, out var cast) && cast.Self ? 1 : 0);

    /// <summary>A spell's school (ACE's MagicSchool: 1 war, 2 life, 3 item, 4 creature, 5 void), 0 for one the dats do not hold.</summary>
    public static Cell School(Entry entry) => (long)(entry.World.SpellCasts.TryGetValue((int)entry.Wcid, out var cast) ? cast.School : 0);

    /// <summary>1 for a spell its target's Magic Defense may resist (the dats' SpellFlags.Resistable), 0 for one that always lands; 1 for one the dats do not hold.</summary>
    public static Cell Resistable(Entry entry) => (long)(entry.World.SpellCasts.TryGetValue((int)entry.Wcid, out var cast) && !cast.Resistable ? 0 : 1);

    /// <summary>A spell's base mana in the dats, 0 for one the dats do not hold.</summary>
    public static Cell BaseMana(Entry entry) => (long)(entry.World.SpellCasts.TryGetValue((int)entry.Wcid, out var cast) ? cast.Mana : 0);

    /// <summary>The cell of a creature's outcomes: <c>[chance, melee, missile, ammunition, off hand, shield]</c> each.</summary>
    public static Cell Outcomes(Entry entry) => Cell.List(
        [.. Of(entry.World, entry.Wcid).Select(o => Cell.List([o.Chance, (long)o.Arms.Melee, (long)o.Arms.Missile, (long)o.Arms.Ammo, (long)o.Arms.OffHand, (long)o.Arms.Shield]))]);

    /// <summary>
    /// The sets of arms a wielded treasure table rolls, each with its chance: the weapons, ammunition and shields of a roll, ascending; the other items of the table are left out.
    /// ACE's roll, as read: the rows go in order. A draw from 0 to 1 is made at the call's start, at a row that starts a set and when the chances added so far reach 1; the first row whose added chance passes the
    /// draw is made, and no other until the next draw. The rows after one that has a sub set are rolled the same way with their own draw when that row was made, and passed over when it was not, up to the next
    /// row that continues the previous set.
    /// </summary>
    public static IReadOnlyList<(uint[] Set, double Chance)> TreasureOf(WorldFacts world, uint table, bool worn = false)
    {
        var cache = worn ? world.WornTreasureCache : world.TreasureCache;
        if (cache.TryGetValue(table, out var known))
        {
            return known;
        }

        IReadOnlyList<(uint[], double)> result = [];
        if (world.Treasure.TryGetValue(table, out var rows))
        {
            var ordered = rows.OrderBy(r => r.Id).ToList();
            var index = 0;
            var sets = Roll(ordered, ref index, skip: false, w => ItemOf(world, w) is { } item && (Matters(item) || (worn && item.Type == AceIds.Clothing)), table);
            result = [.. sets.OrderBy(s => s.Key, StringComparer.Ordinal).Select(s => (Parse(s.Key), s.Value))];
        }

        cache[table] = result;
        return result;
    }

    /// <summary>
    /// The arms of a create list's wielded rows, each set with its chance (Creature.CreateListSelect, Creature_Equipment.cs:636-677, at the server's trophy_drop_rate of 1). A row that is also treasure
    /// with a shade is rolled: the rows share a draw from 0 to 1 until their shades reach 1, the first whose added shade passes the draw is made, and the rows after that start a new draw. Another row is always made.
    /// </summary>
    private static List<(uint[] Set, double Chance)> Created(WorldFacts world, List<Created> rows, Func<Item, bool> matters)
    {
        bool Counts(uint w) => ItemOf(world, w) is { } item && matters(item);
        var result = new Dictionary<string, double>(StringComparer.Ordinal) { [string.Empty] = 1.0 };
        var set = new List<(double Chance, Dictionary<string, double> Made)>();
        var added = 0f;
        foreach (var row in rows)
        {
            var made = new Dictionary<string, double>(StringComparer.Ordinal) { [Counts(row.Wcid) ? Key([row.Wcid]) : string.Empty] = 1.0 };
            if ((row.Destination & AceIds.TreasureDestination) == 0 || row.Shade == 0)
            {
                result = Both(result, made, 0);
                continue;
            }

            if (added >= 1f)
            {
                result = Both(result, OneOf(set), 0);
                set.Clear();
                added = 0f;
            }

            var before = added;
            added += row.Shade;
            var chance = Math.Max(0, Math.Min(added, 1f) - (double)Math.Min(before, 1f));
            if (chance > 0)
            {
                set.Add((chance, made));
            }
        }

        return [.. Both(result, OneOf(set), 0).OrderBy(s => s.Key, StringComparer.Ordinal).Select(s => (Parse(s.Key), s.Value))];
    }

    private static bool Matters(Item item) => item.Weapon || item.Type == AceIds.Ammunition || item.IsShield;

    private static Dictionary<string, double> Roll(List<TreasureRow> rows, ref int index, bool skip, Func<uint, bool> matters, uint table)
    {
        var result = new Dictionary<string, double>(StringComparer.Ordinal) { [string.Empty] = 1.0 };
        var set = new List<(double Chance, Dictionary<string, double> Made)>();
        var added = 0f; // ACE adds the chances as floats, and its test for a new draw reads that sum
        var continued = false;
        for (; index < rows.Count; index++)
        {
            var row = rows[index];
            if (row.Continues)
            {
                if (!continued)
                {
                    index--;
                    break;
                }

                continued = false;
            }

            var chance = 0.0;
            if (!skip)
            {
                if (row.SetStart || added >= 1f)
                {
                    result = Both(result, OneOf(set), table);
                    set.Clear();
                    added = 0f;
                }

                var before = added;
                added += row.Probability;
                chance = Math.Max(0, Math.Min(added, 1f) - (double)Math.Min(before, 1f));
            }

            var made = new Dictionary<string, double>(StringComparer.Ordinal) { [matters(row.Wcid) ? Key([row.Wcid]) : string.Empty] = 1.0 };
            if (row.HasSubSet)
            {
                index++;
                var sub = Roll(rows, ref index, skip || chance <= 0, matters, table);
                made = chance > 0 ? Both(made, sub, table) : made;
                continued = true;
            }

            if (chance > 0)
            {
                set.Add((chance, made));
            }
        }

        return Both(result, OneOf(set), table);
    }

    /// <summary>One draw's outcomes: each row's with its chance, and nothing with the rest.</summary>
    private static Dictionary<string, double> OneOf(List<(double Chance, Dictionary<string, double> Made)> set)
    {
        var one = new Dictionary<string, double>(StringComparer.Ordinal);
        var left = 1.0;
        foreach (var (chance, made) in set)
        {
            left -= chance;
            foreach (var (key, share) in made)
            {
                one[key] = one.GetValueOrDefault(key) + (chance * share);
            }
        }

        if (left > 1e-9 || one.Count == 0)
        {
            one[string.Empty] = one.GetValueOrDefault(string.Empty) + Math.Max(0, left);
        }

        return one;
    }

    /// <summary>Two independent rolls together.</summary>
    private static Dictionary<string, double> Both(Dictionary<string, double> a, Dictionary<string, double> b, uint table)
    {
        if (b.Count == 1 && b.ContainsKey(string.Empty))
        {
            return a;
        }

        var both = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var (x, p) in a)
        {
            foreach (var (y, q) in b)
            {
                var key = x.Length == 0 ? y : y.Length == 0 ? x : Key([.. Parse(x), .. Parse(y)]);
                both[key] = both.GetValueOrDefault(key) + (p * q);
            }
        }

        return both.Count <= MostSets
            ? both
            : throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"TODO(bestiary-arms-sets): wielded treasure {table} rolls over {MostSets} distinct sets of arms"));
    }

    private static string Key(IEnumerable<uint> set) => string.Join(',', set.Order().Select(w => w.ToString(CultureInfo.InvariantCulture)));

    private static uint[] Parse(string key) => key.Length == 0 ? [] : [.. key.Split(',').Select(t => uint.Parse(t, CultureInfo.InvariantCulture))];

    /// <summary>
    /// ACE's pick of what to wield from the pack, and the wield (Monster_Inventory.cs:200-340). One weapon is picked evenly from the melee weapons, launchers, thrown weapons and casters that are not for the left
    /// hand; a launcher needs ammunition of its kind in the pack, picked evenly, and one without is passed over. A creature allowed to dual wield takes a left-hand weapon beside a one-handed melee weapon. A
    /// shield is picked evenly and taken unless the weapon is ranged. Each is wielded when its place is free (<see cref="Free"/>), and goes back into the pack when it is not.
    /// </summary>
    private static List<(State State, double Chance)> Wielded(List<(State State, double Chance)> states, bool dual, bool npc, bool worn = false)
    {
        var after = new Dictionary<string, (State State, double Chance)>(StringComparer.Ordinal);
        foreach (var (dressed, chance) in states)
        {
            var state = worn ? Dressed(dressed) : dressed;
            foreach (var (picks, share) in Picks(state.Inventory, dual, npc))
            {
                var (pack, held) = (state.Inventory.ToList(), state.Equipped.ToList());
                foreach (var pick in picks)
                {
                    if (pick.Locations != 0 && Free(held, pick))
                    {
                        pack.Remove(pick);
                        held.Add(new Held(pick, ParentOf(pick)));
                    }
                }

                var key = Key(pack.Select(i => i.Wcid)) + "|" + string.Join(',', held.Select(h => h.Item.Wcid));
                after[key] = (new State(pack, held), (after.TryGetValue(key, out var had) ? had.Chance : 0) + (chance * share));
            }
        }

        return [.. after.Values];
    }

    /// <summary>ACE's CoverageMask groups (Source/ACE.Entity/Enum/CoverageMask.cs:13-41) and the EquipMask place of a cloak (EquipMask.cs:39).</summary>
    private const long Underwear = 0x7E, UnderwearShirt = 0x78, UnderwearPants = 0x16, Outerwear = 0x1FF00, Cloak = 0x8000000;

    /// <summary>The EquipMask places ACE dresses in order (EquipMask.cs:12-26): head, chest, upper arms, lower arms, hands, upper legs, abdomen, lower legs, feet; a place's armour and its clothing together.</summary>
    private static readonly long[] Places = [0x1, 0x200 | 0x2, 0x800 | 0x8, 0x1000 | 0x10, 0x20, 0x2000 | 0x40, 0x400, 0x4000 | 0x80, 0x100];

    /// <summary>
    /// The clothing ACE puts on before it picks a weapon (Creature.SelectWieldedClothing and SelectWieldedArmor, Monster_Inventory.cs:36-139 @95ef426d). Of the underwear and cloaks, sorted by how many places
    /// each covers, the first pants, the first shirt and the first cloak. Then every outer piece, by armour level and then by places covered, the most first, place by place. A piece is taken out of the
    /// pack and wielded when none of its places is taken; one that is refused is not put back. ACE's sorts keep no order among equal pieces; the pack's order stands here.
    /// </summary>
    private static State Dressed(State state)
    {
        var (pack, held) = (state.Inventory.ToList(), state.Equipped.ToList());
        void Wear(Item? piece)
        {
            if (piece is null || !pack.Remove(piece))
            {
                return;
            }

            if (piece.Locations != 0 && Free(held, piece))
            {
                held.Add(new Held(piece, ParentOf(piece)));
            }
        }

        static int Count(long bits) => System.Numerics.BitOperations.PopCount((ulong)bits);
        var under = pack.Where(i => i.Type == AceIds.Clothing && ((i.Coverage & Underwear) != 0 || (i.Locations & Cloak) != 0)).OrderByDescending(i => Count(i.Locations)).ToList();
        Wear(under.FirstOrDefault(i => (i.Coverage & UnderwearPants) != 0));
        Wear(under.FirstOrDefault(i => (i.Coverage & UnderwearShirt) != 0));
        Wear(under.FirstOrDefault(i => (i.Locations & Cloak) != 0));
        var outer = pack.Where(i => i.Type == AceIds.Clothing && (i.Coverage & Outerwear) != 0).OrderByDescending(i => i.ArmorLevel).ThenByDescending(i => Count(i.Locations)).ToList();
        foreach (var place in Places)
        {
            foreach (var piece in outer.Where(i => (i.Locations & place) != 0))
            {
                Wear(piece);
            }
        }

        return new State(pack, held);
    }

    private static IEnumerable<(List<Item> Picks, double Chance)> Picks(IReadOnlyList<Item> pack, bool dual, bool npc)
    {
        var weapons = pack.Where(i => i.Weapon).ToList();
        var ammunition = pack.Where(i => i.Type == AceIds.Ammunition && !i.Left).ToList();
        var shields = pack.Where(i => i.IsShield).ToList();
        var pickable = weapons.Where(w => !w.Left && (npc || !w.AmmoLauncher || ammunition.Any(a => a.AmmoType == w.AmmoType))).ToList();
        var lefts = weapons.Where(w => w.Left).ToList();
        var armed = new List<(List<Item> Picks, double Chance)>();
        foreach (var weapon in pickable)
        {
            var share = 1.0 / pickable.Count;
            if (weapon.AmmoLauncher)
            {
                var fits = ammunition.Where(a => a.AmmoType == weapon.AmmoType).ToList();
                armed.AddRange(fits.Count == 0 ? [([weapon], share)] : fits.Select(a => (new List<Item> { weapon, a }, share / fits.Count)));
            }
            else if (dual && weapon.Type == AceIds.MeleeWeapon && !weapon.TwoHanded && lefts.Count > 0)
            {
                armed.AddRange(lefts.Select(l => (new List<Item> { weapon, l }, share / lefts.Count)));
            }
            else
            {
                armed.Add(([weapon], share));
            }
        }

        if (armed.Count == 0)
        {
            armed.Add(([], 1.0));
        }

        foreach (var (picks, chance) in armed)
        {
            if (shields.Count > 0 && (picks.Count == 0 || !picks[0].Ranged))
            {
                foreach (var shield in shields)
                {
                    yield return ([.. picks, shield], chance / shields.Count);
                }
            }
            else
            {
                yield return (picks, chance);
            }
        }
    }

    /// <summary>
    /// ACE's test of a free place (Creature.WieldedLocationIsAvailable and GetEquippedItems, Creature_Equipment.cs:50-107): a weapon or a shield is refused when something other than ammunition already hangs
    /// from the same place on the body; anything else when something is wielded in one of its locations.
    /// </summary>
    private static bool Free(List<Held> held, Item item) => item.Locations is MeleeSlot or HeldSlot or TwoHandedSlot or ShieldSlot or MissileSlot
        ? !held.Any(h => h.Parent == ParentOf(item) && h.Item.Locations != AmmoSlot)
        : !held.Any(h => (h.Item.Locations & item.Locations) != 0);

    /// <summary>Where a wielded item hangs (Creature.GetPlacementLocation, Creature_Equipment.cs:515-557): 1 the right hand, 2 the left hand (a bow or a crossbow), 3 the shield arm, 4 the left weapon, 0 elsewhere.</summary>
    private static int ParentOf(Item item) => item.Locations switch
    {
        MeleeSlot or HeldSlot or TwoHandedSlot => 1,
        ShieldSlot => item.Armour ? 3 : 4,
        MissileSlot => item.Style is Bow or Crossbow ? 2 : 1,
        _ => 0,
    };

    /// <summary>What ACE's attack reads of the wielded items (Creature.GetEquippedMeleeWeapon, GetEquippedMissileWeapon, GetEquippedAmmo, GetEquippedShield: Creature_Equipment.cs:112-194).</summary>
    private static Armed ArmedOf(IReadOnlyList<Held> held)
    {
        uint Find(Func<Held, bool> which) => held.FirstOrDefault(which)?.Item.Wcid ?? 0;
        return new Armed(
            Find(h => h.Parent == 1 && h.Item.Locations is MeleeSlot or TwoHandedSlot),
            Find(h => h.Item.Locations == MissileSlot),
            Find(h => h.Item.Locations == AmmoSlot),
            Find(h => h.Item.Locations == ShieldSlot && !h.Item.IsShield),
            Find(h => h.Item.Locations == ShieldSlot && h.Item.IsShield));
    }

    private static Item? ItemOf(WorldFacts world, uint wcid)
    {
        if (!world.WeenieTypes.TryGetValue(wcid, out var type))
        {
            return null; // ACE makes no object of a weenie class the world does not hold
        }

        long Int(int id) => world.Numbers.TryGetValue((Source.Int, wcid, id), out var value) ? value : 0;
        return new Item(
            wcid,
            type,
            Int(AceIds.ValidLocations),
            Int(AceIds.DefaultCombatStyle),
            Int(AceIds.AmmoType),
            world.Numbers.TryGetValue((Source.Bool, wcid, AceIds.AutowieldLeft), out var left) && left != 0,
            Int(AceIds.CombatUse) == AceIds.Shield,
            Int(AceIds.ItemType) == AceIds.ArmourItem,
            Int(AceIds.WeaponSkill) == AceIds.TwoHandedCombat)
        {
            Coverage = Int(AceIds.ClothingPriority),
            ArmorLevel = Int(AceIds.ArmorLevel),
            WardsMagic = (Int(AceIds.ImbuedEffects[0]) & MagicDefenseImbue) != 0,
        };
    }
}

/// <summary>The rows of creature-arms.json's <c>untyped_parts</c>: one a creature weenie with an attacking body part that states no damage type.</summary>
internal sealed record UntypedPartRows(IReadOnlyList<Column> Columns) : RowSet(Columns)
{
    public override IEnumerable<Cell[]> Rows(WorldFacts world)
    {
        foreach (var wcid in world.Creatures.Where(c => Arms.UntypedPart(new Entry(world, c)) is not null))
        {
            var entry = new Entry(world, wcid);
            yield return [.. Columns.Select(c => Bestiary.Value(c, entry))];
        }
    }
}

/// <summary>The rows of creature-arms.json's <c>worn</c>: one a creature weenie some item of its build casts a spell on.</summary>
internal sealed record WornRows(IReadOnlyList<Column> Columns) : RowSet(Columns)
{
    public override IEnumerable<Cell[]> Rows(WorldFacts world)
    {
        foreach (var wcid in world.Creatures.Where(c => Arms.Enchanted(world, c)))
        {
            var entry = new Entry(world, wcid);
            yield return [.. Columns.Select(c => Bestiary.Value(c, entry))];
        }
    }
}

/// <summary>The rows of creature-arms.json's <c>arms</c>: one a creature weenie that holds anything in any outcome.</summary>
internal sealed record ArmsRows(IReadOnlyList<Column> Columns) : RowSet(Columns)
{
    public override IEnumerable<Cell[]> Rows(WorldFacts world)
    {
        foreach (var wcid in world.Creatures.Where(c => Arms.Holds(world, c)))
        {
            var entry = new Entry(world, wcid);
            yield return [.. Columns.Select(c => Bestiary.Value(c, entry))];
        }
    }
}
