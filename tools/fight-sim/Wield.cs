using System.Globalization;
using System.Reflection;
using ACE.Entity.Enum;
using ACE.Server.Factories;
using ACE.Server.WorldObjects;

namespace Lifestone.FightSim;

/// <summary>
/// <c>--wield</c>: "what if she held that". Each caster, melee weapon or shield named goes in the restored character's hands, in memory only, with ACE's own calls, so every command after it (her sheet, a matchup, the
/// ranking) is ACE's answer for her with it. What ACE refuses it beside comes off first (Creature.GetEquippedItems for its own slot, Player.CheckWeaponCollision for the other hand): the unwield takes the item's spells
/// off her and off it (Creature.TryDequipObject, Creature_Equipment.cs:378-404, and Creature.RemoveItemSpell for each spell of its book, as TryDequipObjectWithBroadcasting does, :441-450 @95ef426d). The wield puts the
/// new one in her hands (Creature.TryEquipObject, :315-337) and, when it has mana and she meets its activation requirement, casts each of its spells (Creature.CreateItemSpell, Creature_Magic.cs:98-133, as
/// Player.TryActivateSpells does, Player_Inventory.cs:324-365). Nothing is saved: no SaveChanges is ever called.
/// <para>Not checked: the wield requirement (ACE's check is in the move's handler, Player_Inventory.cs:2126-2229, which needs a world): the line printed names the requirement's numbers and hers, and the caller reads
/// them.</para>
/// </summary>
internal static class Wield
{
    private static readonly MethodInfo Collides = typeof(Player).GetMethod("CheckWeaponCollision", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(WorldObject), typeof(EquipMask?), typeof(CombatMode?)])
        ?? throw new InvalidOperationException("Player.CheckWeaponCollision is not in this ACE build");

    /// <summary>Puts each item <paramref name="wield"/> names in <paramref name="her"/> hands, in order (a name, an object id as 0x..., or wcid:N made fresh; separated by semicolons), and returns what was done, one line each.</summary>
    public static string Swap(Player her, string wield)
    {
        var done = string.Join(Environment.NewLine, WearPlan.Parse(wield, "--wield").Select(pick => Take(her, pick)));
        AceOffline.Stand(her);
        return done;
    }

    private static string Take(Player her, WearPlan.Pick pick)
    {
        var (found, from) = Find(her, pick);
        if (her.EquippedObjects.ContainsKey(found.Guid))
        {
            return $"--wield: she already holds {found.Name}";
        }

        var slot = SlotOf(found);
        var off = new List<string>();
        foreach (var held in her.GetEquippedItems(found, slot).Concat([her.GetEquippedMainHand(), her.GetEquippedOffHand()]).OfType<WorldObject>().Distinct().ToList())
        {
            if (her.GetEquippedItems(found, slot).Contains(held) || !(bool)Collides.Invoke(her, [found, slot, null])!)
            {
                TakeOff(her, held);
                off.Add(held.Name);
            }
        }

        var item = found;
        if ((pick.Wcid is null && !her.TryRemoveFromInventory(found.Guid, out item)) || !her.TryEquipObject(item, slot))
        {
            throw new InvalidOperationException($"ACE refused to wield {found.Name}");
        }

        var need = item.WieldRequirements == WieldRequirement.Invalid
            ? "no wield requirement"
            : string.Create(CultureInfo.InvariantCulture, $"its wield requirement is {item.WieldRequirements} {item.WieldSkillType} {item.WieldDifficulty}, not checked here");
        return string.Create(CultureInfo.InvariantCulture, $"--wield: AS IF she held {item.Name} ({from}) in place of {(off.Count == 0 ? "nothing" : string.Join(" and ", off))}: in memory only, nothing saved; {Activate(her, item)}; {need}");
    }

    /// <summary>The item <paramref name="pick"/> names, and how it was named: one of her own, or a fresh one of a world weenie.</summary>
    private static (WorldObject Item, string From) Find(Player her, WearPlan.Pick pick)
    {
        if (pick.Wcid is { } wcid)
        {
            var made = WorldObjectFactory.CreateNewWorldObject(wcid) ?? throw new ArgumentException($"--wield: weenie {wcid} is not in the world database");
            return SlotOf(made) != EquipMask.None ? (made, $"wcid {wcid}, made fresh") : throw new ArgumentException($"--wield: weenie {wcid} ({made.Name}) is no caster, melee weapon or shield (ValidLocations {made.ValidLocations})");
        }

        var items = her.GetAllPossessions().Where(i => SlotOf(i) != EquipMask.None).ToList();
        var found = pick.Guid is { } guid ? items.Where(i => i.Guid.Full == guid).ToList() : items.Where(i => string.Equals(i.Name, pick.Name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (found.Count != 1)
        {
            var list = string.Join("\n", items.OrderBy(i => i.Name, StringComparer.Ordinal).Select(i => string.Create(CultureInfo.InvariantCulture, $"  0x{i.Guid.Full:X8}  {i.Name}{(her.EquippedObjects.ContainsKey(i.Guid) ? "  (in her hands)" : string.Empty)}")));
            throw new ArgumentException($"--wield '{pick.Text}' fits {found.Count} of the casters, melee weapons and shields she carries; name one by its name, its id or wcid:N:\n{list}");
        }

        return (found[0], string.Create(CultureInfo.InvariantCulture, $"0x{found[0].Guid.Full:X8}"));
    }

    /// <summary>The slot ACE wields it at, or None for an item this option does not take (a bow, armour).</summary>
    private static EquipMask SlotOf(WorldObject item)
    {
        var valid = item.ValidLocations ?? EquipMask.None;
        return item is Caster ? EquipMask.Held : new[] { EquipMask.TwoHanded, EquipMask.MeleeWeapon, EquipMask.Shield }.FirstOrDefault(slot => (valid & slot) != 0);
    }

    private static void TakeOff(Player her, WorldObject held)
    {
        if (!her.TryDequipObject(held.Guid, out var old, out _))
        {
            throw new InvalidOperationException($"ACE refused to unwield {held.Name}");
        }

        foreach (var spell in old.Biota.PropertiesSpellBook?.Keys.ToList() ?? [])
        {
            if (!old.HasProcSpell((uint)spell))
            {
                her.RemoveItemSpell(old, (uint)spell, true);
            }
        }
    }

    private static string Activate(Player her, WorldObject item)
    {
        var book = item.Biota.PropertiesSpellBook?.Keys.ToList() ?? [];
        if (book.Count == 0 && item is not Caster)
        {
            return "no spells";
        }

        if (item.ItemCurMana is not > 0)
        {
            return "its spells are off: it holds no mana";
        }

        if (!item.CheckUseRequirements(her).Success)
        {
            return "its spells are off: she does not meet its activation requirement";
        }

        var cast = 0;
        foreach (var spell in book)
        {
            if (!item.HasProcSpell((uint)spell) && spell != item.SpellDID && her.CreateItemSpell(item, (uint)spell))
            {
                cast++;
            }
        }

        return string.Create(CultureInfo.InvariantCulture, $"{cast} of its spells cast on the wield");
    }
}
