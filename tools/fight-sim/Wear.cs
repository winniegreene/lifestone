using System.Globalization;
using ACE.Entity.Enum;
using ACE.Server.Entity;
using ACE.Server.Factories;
using ACE.Server.WorldObjects;

namespace Lifestone.FightSim;

/// <summary>
/// <c>--wear</c>: "what if she wore that piece". Each piece goes on the restored character in memory only, with ACE's own calls, so every command after it reads ACE's answer for her in that outfit
/// (docs/fight-sim.md, "Commands"). The worn pieces ACE would refuse it over come off first (<see cref="WearPlan.TakenOff"/>) as an unwield takes a piece off: Creature.TryDequipObject, Creature.RemoveItemSpell for each
/// spell of its book (TryDequipObjectWithBroadcasting, Creature_Equipment.cs:441-450) and Player.DequipItemFromSet (TryDequipObjectWithNetworking, Player_Inventory.cs:407-409). The piece goes on through
/// Creature.TryEquipObject (:315-337) and, as Player.TryEquipObjectWithNetworking does (Player_Inventory.cs:313-319), its spells are cast when it has mana and she meets its activation requirement
/// (TryActivateSpells, :324-365) and its set's spells by Player.EquipItemFromSet. Nothing is saved.
/// <para>Not checked: the wield requirement (Player.CheckWieldRequirements is in the move's handler, Player_Inventory.cs:2080-2134): the line printed names its numbers and the caller reads them.</para>
/// </summary>
internal static class Wear
{
    private const EquipMask Wearable = EquipMask.Clothing | EquipMask.Armor | EquipMask.Jewelry;

    /// <summary>Puts on <paramref name="her"/> each piece <paramref name="wear"/> names (<see cref="WearPlan.Parse"/>), in order, and returns one line for each.</summary>
    public static IReadOnlyList<string> PutOn(Player her, string wear) => [.. WearPlan.Parse(wear).Select(pick => PutOn(her, pick))];

    private static string PutOn(Player her, WearPlan.Pick pick)
    {
        var (item, from) = Find(her, pick);
        if (her.EquippedObjects.ContainsKey(item.Guid))
        {
            return Line($"--wear: she already wears {item.Name} ({from})");
        }

        var isClothing = item is Clothing;
        var worn = her.EquippedObjects.Values.Where(w => w.CurrentWieldedLocation is not null && (w.CurrentWieldedLocation & Wearable) != 0)
            .Select(w => new WearPlan.Worn(w.Guid.Full, w.Name, (uint)(w.ClothingPriority ?? 0), (uint)(w.CurrentWieldedLocation ?? 0))).ToList();
        var slot = WearPlan.Slot(isClothing, (uint)(item.ValidLocations ?? 0), worn);
        var off = WearPlan.TakenOff(isClothing, (uint)(item.ClothingPriority ?? 0), slot, worn);
        foreach (var w in off)
        {
            TakeOff(her, w);
        }

        if (pick.Wcid is null && !her.TryRemoveFromInventory(item.Guid, out _))
        {
            throw new InvalidOperationException($"--wear: ACE did not take {item.Name} ({from}) out of her packs");
        }

        if (!her.TryEquipObject(item, (EquipMask)slot))
        {
            var still = her.GetEquippedItems(item, (EquipMask)slot).Select(w => w.Name);
            throw new InvalidOperationException($"--wear: ACE refused {item.Name} ({from}) at {(EquipMask)slot}: she still wears {string.Join(", ", still)} over it");
        }

        var spells = Activate(her, item);
        if (item.HasItemSet)
        {
            var before = Registry(her);
            her.EquipItemFromSet(item);
            var added = Registry(her).Except(before).Select(SpellName).ToList();
            spells += Line($"; its set ({item.EquipmentSetId}) lit {(added.Count == 0 ? "nothing more" : string.Join(", ", added))}");
        }

        var covers = item.ClothingPriority is { } cp and not 0 ? cp.ToString() : "no body part";
        return Line($"--wear: AS IF she wore {item.Name} ({from}) at {(EquipMask)slot}: in memory only, nothing saved; ArmorLevel {item.ArmorLevel ?? 0}, covers {covers}; off: {(off.Count == 0 ? "nothing" : string.Join(", ", off.Select(w => Line($"{w.Name} (0x{w.Guid:X8})"))))}; {spells}; {Requirements(item)}");
    }

    /// <summary>The piece <paramref name="pick"/> names and how it was named: one of her items (not the caster in her hands), or a fresh one of a world weenie.</summary>
    private static (WorldObject Item, string From) Find(Player her, WearPlan.Pick pick)
    {
        if (pick.Wcid is { } wcid)
        {
            var made = WorldObjectFactory.CreateNewWorldObject(wcid) ?? throw new ArgumentException($"--wear: weenie {wcid} is not in the world database");
            return ((made.ValidLocations ?? 0) & Wearable) != 0 && ((made.ValidLocations ?? 0) & EquipMask.Selectable) == 0
                ? (made, Line($"wcid {wcid}, made fresh"))
                : throw new ArgumentException($"--wear: weenie {wcid} ({made.Name}) is not worn armour, clothing or jewellery (ValidLocations {made.ValidLocations})");
        }

        var pieces = her.GetAllPossessions().Where(i => ((i.ValidLocations ?? 0) & Wearable) != 0 && ((i.ValidLocations ?? 0) & EquipMask.Selectable) == 0).ToList();
        var found = pick.Guid is { } guid ? pieces.Where(i => i.Guid.Full == guid).ToList() : pieces.Where(i => string.Equals(i.Name, pick.Name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (found.Count != 1)
        {
            var list = string.Join("\n", pieces.OrderBy(i => i.Name, StringComparer.Ordinal).Select(i => Line($"  0x{i.Guid.Full:X8}  {i.Name}  ArmorLevel {i.ArmorLevel ?? 0}{(her.EquippedObjects.ContainsKey(i.Guid) ? "  (worn)" : string.Empty)}")));
            throw new ArgumentException($"--wear '{pick.Text}' fits {found.Count} of the pieces she carries or wears; name one by its name, its id or wcid:N:\n{list}");
        }

        return (found[0], Line($"0x{found[0].Guid.Full:X8}"));
    }

    private static void TakeOff(Player her, WearPlan.Worn w)
    {
        if (!her.TryDequipObject(new ACE.Entity.ObjectGuid(w.Guid), out var old, out _))
        {
            throw new InvalidOperationException($"--wear: ACE refused to take off {w.Name}");
        }

        foreach (var spell in old.Biota.PropertiesSpellBook?.Keys.ToList() ?? [])
        {
            if (!old.HasProcSpell((uint)spell))
            {
                her.RemoveItemSpell(old, (uint)spell, true);
            }
        }

        her.DequipItemFromSet(old);
    }

    /// <summary>Casts the piece's spells as Player.TryActivateSpells does, and says which are lit and which are off, and why.</summary>
    private static string Activate(Player her, WorldObject item)
    {
        var book = (item.Biota.PropertiesSpellBook?.Keys ?? []).Where(s => !item.HasProcSpell((uint)s) && s != item.SpellDID).ToList();
        if (book.Count == 0)
        {
            return "no spells";
        }

        var names = string.Join(", ", book.Select(s => SpellName(s)));
        if ((item.ItemCurMana ?? 0) <= 0)
        {
            return Line($"its spells are off, it holds no mana: {names}");
        }

        var use = item.CheckUseRequirements(her);
        if (!use.Success)
        {
            var lore = her.GetCreatureSkill(Skill.ArcaneLore).Current;
            var why = item.ItemDifficulty is { } difficulty && lore < difficulty
                ? Line($"her Arcane Lore {lore} is under its ItemDifficulty {difficulty}")
                : "she does not meet its activation requirement (WorldObject.CheckUseRequirements)";
            return Line($"its spells are off, {why}: {names}");
        }

        if (item.ItemCurMana == 1)
        {
            return Line($"its spells are off, ACE spends its last point of mana and casts nothing (TryActivateSpells): {names}");
        }

        var lit = new List<string>();
        var not = new List<string>();
        foreach (var spell in book)
        {
            var onItem = (item.Biota.PropertiesEnchantmentRegistry ?? []).Count;
            var onHer = Registry(her);
            var cast = her.CreateItemSpell(item, (uint)spell);
            var took = Registry(her).Except(onHer).Any() || (item.Biota.PropertiesEnchantmentRegistry ?? []).Count > onItem;
            (cast && took ? lit : not).Add(SpellName(spell));
        }

        return Line($"lit: {(lit.Count == 0 ? "none" : string.Join(", ", lit))}{(not.Count == 0 ? string.Empty : "; cast by ACE and not taken (Creature.CreateItemSpell): " + string.Join(", ", not))}");
    }

    /// <summary>Her enchantment registry as (spell, caster) pairs, to see what a cast added.</summary>
    private static HashSet<(int Spell, uint Caster)> Registry(Player her) => [.. (her.Biota.PropertiesEnchantmentRegistry ?? []).Select(e => (e.SpellId, e.CasterObjectId))];

    private static string SpellName((int Spell, uint Caster) e) => SpellName(e.Spell);

    private static string SpellName(int id) => new Spell((uint)id) is { NotFound: false } spell ? spell.Name : Line($"spell {id}");

    private static string Requirements(WorldObject item)
    {
        var all = new[]
        {
            (item.WieldRequirements, item.WieldSkillType, item.WieldDifficulty),
            (item.WieldRequirements2, item.WieldSkillType2, item.WieldDifficulty2),
            (item.WieldRequirements3, item.WieldSkillType3, item.WieldDifficulty3),
            (item.WieldRequirements4, item.WieldSkillType4, item.WieldDifficulty4),
        }.Where(r => r.Item1 != WieldRequirement.Invalid).Select(r => Line($"{r.Item1} {r.Item2} {r.Item3}")).ToList();
        return all.Count == 0 ? "no wield requirement" : "its wield requirement is " + string.Join(" and ", all) + ", not checked here";
    }

    private static string Line(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
