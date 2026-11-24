using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.BuffBot;

/// <summary>
/// One item's full stats in Koji's inventory file (docs/bot-orders.md section 4): what ACE answered when he examined it (GameEvent 0x00C9 IdentifyObjectResponse, the client's <see cref="Appraisal"/>), written whole. The stats a
/// player reads first are named (workmanship, material, armour and weapon numbers, mana, spellcraft, wield requirements, the spells by their names in the dat spell table); every table the server sent is written too, by property id, so
/// nothing it said is left out.
/// </summary>
/// <remarks>
/// TODO(m7-bot-stat-names): the raw tables are keyed by ACE's property ids (PropertyInt, PropertyFloat, ...), not by name; naming every id needs ACE's enum names ported with their header and listing (CLAUDE.md, ported code), which is not
/// done. The named fields above them are the client's own (<see cref="AppraisalIds"/>).
/// </remarks>
public static class BotItemStats
{
    /// <summary>ACE's <c>WieldRequirement</c> words for a requirement's type (the client's <see cref="WieldRequirement"/>): 1 Skill, 2 RawSkill, 3 Attrib, 4 RawAttrib, 5 SecondaryAttrib, 6 RawSecondaryAttrib, 7 Level, 8 Training.</summary>
    private static readonly string[] WieldTypes = ["none", "skill", "raw_skill", "attribute", "raw_attribute", "vital", "raw_vital", "level", "training"];

    // The armour profile's eight protections in ACE's write order (ArmorProfileExtensions.Write).
    private static readonly string[] Protections = ["slashing", "piercing", "bludgeoning", "cold", "fire", "acid", "nether", "lightning"];

    /// <summary>Writes one item's <c>stats</c> object.</summary>
    /// <param name="w">The writer, at a property's value.</param>
    /// <param name="a">His appraisal of the item.</param>
    /// <param name="spellName">A spell's name from the dat spell table, or null when the table has no such spell.</param>
    public static void Write(Utf8JsonWriter w, Appraisal a, Func<uint, string?> spellName)
    {
        ArgumentNullException.ThrowIfNull(w);
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(spellName);
        w.WriteStartObject();
        w.WriteBoolean("success", a.Success);
        w.WriteNumber("appraisal_seq", a.Sequence);
        Nullable(w, "item_type", a.ItemType);
        Nullable(w, "level", a.Level);
        Nullable(w, "workmanship", a.Workmanship);
        Nullable(w, "material", a.Material);
        Nullable(w, "value", a.Value);
        Nullable(w, "burden", a.Burden);
        Nullable(w, "stack_size", a.StackSize);
        Nullable(w, "max_stack_size", Int(a, AppraisalIds.MaxStackSize));
        Nullable(w, "armor_level", a.ArmorLevel);
        Nullable(w, "damage", a.WeaponDamage);
        NullableReal(w, "damage_variance", a.WeaponDamageVariance);
        Nullable(w, "damage_type", a.WeaponDamageType);
        Nullable(w, "weapon_speed", a.WeaponSpeed);
        Nullable(w, "weapon_skill", a.WeaponSkill);
        NullableReal(w, "elemental_damage_mod", a.Floats.TryGetValue(AppraisalIds.ElementalDamageMod, out var edm) ? edm : null);
        Nullable(w, "spellcraft", Int(a, AppraisalIds.Spellcraft));
        Nullable(w, "arcane_lore", Int(a, AppraisalIds.ArcaneLore));
        Nullable(w, "resist_magic", Int(a, AppraisalIds.ResistMagic));
        if (a.ItemMana is { } mana)
        {
            w.WriteStartArray("mana");
            w.WriteNumberValue(mana);
            if (a.ItemMaxMana is { } most)
            {
                w.WriteNumberValue(most);
            }
            else
            {
                w.WriteNullValue();
            }

            w.WriteEndArray();
        }
        else
        {
            w.WriteNull("mana");
        }

        if (a.UsesLeft is { } uses)
        {
            w.WriteStartArray("uses");
            w.WriteNumberValue(uses);
            if (a.MaxUses is { } max)
            {
                w.WriteNumberValue(max);
            }
            else
            {
                w.WriteNullValue();
            }

            w.WriteEndArray();
        }
        else
        {
            w.WriteNull("uses");
        }

        Nullable(w, "healing_boost", a.HealingBoost);
        Nullable(w, "boosted_vital", a.BoostedVital);
        w.WriteStartArray("wield_requirements");
        foreach (var r in a.WieldRequirements)
        {
            w.WriteStartObject();
            w.WriteString("type", r.Type >= 0 && r.Type < WieldTypes.Length ? WieldTypes[r.Type] : r.Type.ToString(CultureInfo.InvariantCulture));
            w.WriteNumber("skill", r.Skill);
            w.WriteNumber("difficulty", r.Difficulty);
            w.WriteEndObject();
        }

        w.WriteEndArray();
        Spells(w, "spells", a.Spells, spellName);
        Spells(w, "enchantments", a.ItemEnchantments, spellName);
        if (a.Armor is { } armor)
        {
            w.WriteStartObject("protections");
            float[] values = [armor.Slashing, armor.Piercing, armor.Bludgeoning, armor.Cold, armor.Fire, armor.Acid, armor.Nether, armor.Lightning];
            for (var i = 0; i < Protections.Length; i++)
            {
                w.WriteNumber(Protections[i], Math.Round(values[i], 4));
            }

            w.WriteEndObject();
        }
        else
        {
            w.WriteNull("protections");
        }

        if (a.Weapon is { } weapon)
        {
            w.WriteStartObject("weapon");
            w.WriteNumber("damage_type", weapon.DamageType);
            w.WriteNumber("speed", weapon.WeaponTime);
            w.WriteNumber("skill", weapon.WeaponSkill);
            w.WriteNumber("damage", weapon.Damage);
            w.WriteNumber("variance", weapon.DamageVariance);
            w.WriteNumber("damage_mod", weapon.DamageMod);
            w.WriteNumber("length", weapon.WeaponLength);
            w.WriteNumber("max_velocity", weapon.MaxVelocity);
            w.WriteNumber("offense", weapon.WeaponOffense);
            w.WriteEndObject();
        }
        else
        {
            w.WriteNull("weapon");
        }

        Text(w, "use_text", a.UseText);
        Text(w, "short_description", a.ShortDescription);
        Text(w, "long_description", a.LongDescription);

        // Everything the server sent, by property id (TODO(m7-bot-stat-names)).
        w.WriteStartObject("raw");
        Table(w, "ints", a.Ints, (x, v) => x.WriteNumberValue(v));
        Table(w, "int64s", a.Int64s, (x, v) => x.WriteNumberValue(v));
        Table(w, "bools", a.Bools, (x, v) => x.WriteBooleanValue(v));
        Table(w, "floats", a.Floats, (x, v) => x.WriteNumberValue(double.IsFinite(v) ? v : 0));
        Table(w, "strings", a.Strings, (x, v) => x.WriteStringValue(v));
        Table(w, "data_ids", a.DataIds, (x, v) => x.WriteStringValue(SteerJson.Guid(v)));
        w.WriteStartArray("spell_book");
        foreach (var entry in a.SpellBook)
        {
            w.WriteNumberValue(entry);
        }

        w.WriteEndArray();
        w.WriteEndObject();
        w.WriteEndObject();
    }

    private static int? Int(Appraisal a, uint id) => a.Ints.TryGetValue(id, out var v) ? v : null;

    private static void Spells(Utf8JsonWriter w, string name, IEnumerable<uint> ids, Func<uint, string?> spellName)
    {
        w.WriteStartArray(name);
        foreach (var id in ids)
        {
            w.WriteStartObject();
            w.WriteNumber("id", id);
            Text(w, "name", spellName(id));
            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    private static void Table<T>(Utf8JsonWriter w, string name, IReadOnlyDictionary<uint, T> table, Action<Utf8JsonWriter, T> value)
    {
        w.WriteStartObject(name);
        foreach (var (id, v) in table.OrderBy(p => p.Key))
        {
            w.WritePropertyName(id.ToString(CultureInfo.InvariantCulture));
            value(w, v);
        }

        w.WriteEndObject();
    }

    private static void Nullable(Utf8JsonWriter w, string name, long? value)
    {
        if (value is { } v)
        {
            w.WriteNumber(name, v);
        }
        else
        {
            w.WriteNull(name);
        }
    }

    private static void NullableReal(Utf8JsonWriter w, string name, double? value)
    {
        if (value is { } v && double.IsFinite(v))
        {
            w.WriteNumber(name, v);
        }
        else
        {
            w.WriteNull(name);
        }
    }

    private static void Text(Utf8JsonWriter w, string name, string? value)
    {
        if (value is null)
        {
            w.WriteNull(name);
        }
        else
        {
            w.WriteString(name, value);
        }
    }
}
