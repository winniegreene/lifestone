using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

// The item window's special properties, limits, capacity, lock, craftsman, rare and description lines and the weapon and armour data (docs/retail-ui.md section 23, "The re-ask, the creature view and the words"), each re-expressed
// from its ItemExamineUI::Appraisal_Show* function (11.6096 addresses below) over the words of ExamineItemWords. A retail empty AddItemInfo("") is a string.Empty row; a double-spaced line (AddItemInfo's last argument 0) is
// added by AddSpaced.
public sealed partial class GameExaminePanel
{
    /// <summary>The weapon, shield and held slots (<c>Appraisal_ShowWeaponAndArmorData</c>'s first test).</summary>
    internal const uint WeaponSlots = 0x3F00000;

    /// <summary>The slots that show a speed: the melee and missile weapon and the two-handed slots.</summary>
    internal const uint SpeedSlots = 0x2500000;

    /// <summary>The shield slot.</summary>
    internal const uint ShieldSlot = 0x200000;

    /// <summary>The missile weapon (launcher) slot.</summary>
    internal const uint LauncherSlot = 0x400000;

    /// <summary>The ammunition slot (the decompile folds the mask into a string address; read as the paperdoll's 0x800000, <c>GamePaperDoll</c>).</summary>
    internal const uint AmmoSlot = 0x800000;

    /// <summary>The worn slots that show coverage (<c>lm &amp; 0x8007FFF</c>).</summary>
    internal const uint ClothingSlots = 0x8007FFF;

    /// <summary>The Shield skill (<c>CACQualities::InqSkill(0x30)</c> in the shield lines).</summary>
    internal const uint ShieldSkillId = 0x30;

    /// <summary>The weapon mask bits of the damage modifier and the attack bonus (ACE <c>WeaponMask</c>: 0x20 DamageMod, 0x1 AttackSkill).</summary>
    internal const uint WeaponDamageModBit = 0x20, WeaponAttackSkillBit = 0x1;

    /// <summary>The item window's context for <paramref name="guid"/>, whose world object is <paramref name="obj"/> (null: a vendor's row or an object the client lost).</summary>
    private static ExamineItemContext ItemContextFor(IGameSessionView session, UiServices services, uint guid, WorldObject? obj, Appraisal appraisal)
    {
        ExamineObjectFields? fields = obj is not null ? obj.ExamineFields() : session.State.Vendor?.Find(guid)?.ExamineFields(); // a vendor's row is no world object: its description is the vendor's list's
        uint? valid = appraisal.HookValidLocations ?? fields?.ValidLocations;
        var table = session.SkillTable;
        var q = session.State.Self.Qualities;
        int? shield = null;
        if (table is not null && table.TryGetSkill(ShieldSkillId, out var entry) && SkillRules.TryCurrent(q, ShieldSkillId, entry.Formula, entry.MinLevel, out var current))
        {
            shield = (int)current;
        }

        var now = session.Clock.Now;
        return new ExamineItemContext(
            valid,
            fields?.Priority ?? 0,
            appraisal.HookAmmoType is { } hookAmmo ? (int)hookAmmo : fields?.AmmoType ?? 0,
            fields?.ItemsCapacity ?? 0,
            fields?.ContainersCapacity ?? 0,
            table is null ? null : id => table.TryGetSkill(id, out var skill) && skill.Name.Length > 0 ? skill.Name : null,
            ExamineItemWords.MaterialLookup(services.MaterialName),
            shield,
            (int)SkillRules.ClassOf(q, ShieldSkillId),
            id => q.SharedCooldownLeft(id, now));
    }

    /// <summary>
    /// <c>Appraisal_ShowSpecialProperties</c> (11.6096 0x004B07E0): an empty row; "You can only carry N of these items." (PropertyInt 279) after one; the cooldown (PropertyFloat 167) and, for a shared cooldown (PropertyInt 280), what is
    /// left of it on the player and an empty row; the cleave (PropertyInt 292 above 1) and an empty row; then "Properties: " and the comma list (slayer, Multi-Strike, the imbues, Magic Absorbing, Unenchantable, attuned, bonded,
    /// Retained, Crushing Blow, Biting Strike, Armor Cleaving, Resistance Cleaving, Cast on Strike, Ivoryable, Dyeable), the imbue note, the left-side tether, and an empty row after what was written.
    /// </summary>
    private static void SpecialPropertiesLines(Appraisal a, ExamineItemContext c, List<string> lines, Func<uint, uint, string?>? enumString)
    {
        lines.Add(string.Empty);
        if (a.Int(279) is { } unique)
        {
            lines.Add(string.Empty);
            lines.Add("You can only carry " + unique.ToString("N0", CultureInfo.InvariantCulture) + " of these items.");
        }

        if (a.Float(167) is { } cooldown)
        {
            lines.Add("Cooldown When Used: " + ExamineCreatureLines.DeltaTimeText((int)(ulong)cooldown));
            if (a.Int(280) is { } shared)
            {
                if (c.CooldownRemaining?.Invoke(shared) is { } left)
                {
                    lines.Add("Cooldown Remaining: " + ExamineCreatureLines.DeltaTimeText((int)(ulong)left));
                }

                lines.Add(string.Empty);
            }
        }

        if (a.Int(292) is { } cleave and > 1)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"Cleave: {cleave} enemies in front arc."));
            lines.Add(string.Empty);
        }

        var properties = new List<string>(4);
        if (a.Int(166) is { } slayer && CreatureTypeName(slayer, enumString) is { } slain)
        {
            properties.Add(slayer == 31 ? "Bael'Zharon's Hate" : slain + " slayer");
        }

        if (a.Int(47) is { } attackType && (attackType & 0x79E0) != 0)
        {
            properties.Add("Multi-Strike");
        }

        uint imbues = 0;
        foreach (var id in ImbueIds)
        {
            if (a.Int(id) is { } bits)
            {
                imbues |= unchecked((uint)bits);
            }
        }

        ExamineItemWords.ImbueWords(imbues, properties);
        if (a.Float(159) is not null)
        {
            properties.Add("Magic Absorbing");
        }

        if (a.Int(36) is >= 9999)
        {
            properties.Add("Unenchantable");
        }

        if (a.Int(114) is { } attuned && ExamineItemWords.AttunedWord(attuned) is { } attunedWord)
        {
            properties.Add(attunedWord);
        }

        if (a.Int(33) is { } bonded && ExamineItemWords.BondedWord(bonded) is { } bondedWord)
        {
            properties.Add(bondedWord);
        }

        if (a.Bool(91) == true)
        {
            properties.Add("Retained");
        }

        if (a.Float(136) is not null)
        {
            properties.Add("Crushing Blow");
        }

        if (a.Float(147) is not null)
        {
            properties.Add("Biting Strike");
        }

        if (a.Float(155) is not null)
        {
            properties.Add("Armor Cleaving");
        }

        if (a.Float(157) is not null && a.Int(263) is { } resisted)
        {
            properties.Add("Resistance Cleaving: " + DamageTypeName(unchecked((uint)resisted)));
        }

        if (a.DataId(55) is not null)
        {
            properties.Add("Cast on Strike");
        }

        if (a.Bool(99) == true)
        {
            properties.Add("Ivoryable");
        }

        if (a.Bool(100) == true)
        {
            properties.Add("Dyeable");
        }

        var written = false;
        if (properties.Count > 0)
        {
            lines.Add("Properties: " + string.Join(", ", properties));
            written = true;
        }

        if (imbues != 0)
        {
            lines.Add("This item cannot be further imbued.");
            written = true;
        }

        if (a.Bool(130) == true)
        {
            lines.Add("This item is tethered to the left side.");
            lines.Add(string.Empty);
        }
        else if (written)
        {
            lines.Add(string.Empty);
        }
    }

    /// <summary>The imbue PropertyInts <c>Appraisal_ShowSpecialProperties</c> ORs: 179 ImbuedEffect and 303 to 306 ImbuedEffect2 to 5.</summary>
    private static readonly uint[] ImbueIds = [179, 303, 304, 305, 306];

    /// <summary><c>Appraisal_ShowLevelLimitInfo</c> (0x004B2FC0): the character levels the item is restricted to (PropertyInts 86 and 87, each counted only above 0) and a portal's destination (PropertyString 38).</summary>
    private static void LevelLimitLines(Appraisal a, List<string> lines)
    {
        var min = a.Int(86) ?? -1;
        var max = a.Int(87) ?? -1;
        string? line = (min > 0, max > 0) switch
        {
            (false, true) => $"Restricted to characters of Level {max} or below.",
            (true, false) => $"Restricted to characters of Level {min} or greater.",
            (true, true) when min == max => $"Restricted to characters of Level {min}.",
            (true, true) => $"Restricted to characters of Levels {min} to {max}.",
            _ => null,
        };
        if (line is not null)
        {
            AddSpaced(lines, line);
        }

        if (a.String(38) is { } destination)
        {
            AddSpaced(lines, "Destination: " + destination);
        }
    }

    /// <summary>
    /// <c>Appraisal_ShowUsageLimitInfo</c> (0x004B3110): the level (PropertyInt 369), the skill and its level (366, 367) and the specialised skill (368) using the item needs, named by <see cref="SkillNameFor"/>; an empty row before the first.
    /// </summary>
    private static void UsageLimitLines(Appraisal a, ExamineItemContext c, List<string> lines, ILogSink log)
    {
        var first = true;
        void Add(string line)
        {
            if (first)
            {
                lines.Add(string.Empty);
                first = false;
            }

            lines.Add(line);
        }

        if (a.Int(369) is { } level and > 0)
        {
            Add(string.Create(CultureInfo.InvariantCulture, $"Use requires level {level}."));
        }

        if (a.Int(366) is { } skill and not 0 && a.Int(367) is { } skillLevel and not 0 && SkillNameFor(skill, c, log) is { } skillName)
        {
            Add(string.Create(CultureInfo.InvariantCulture, $"Use requires {skillName} of at least {skillLevel}."));
        }

        if (a.Int(368) is { } specialized and not 0 && SkillNameFor(specialized, c, log) is { } specializedName)
        {
            Add($"Use requires specialized {specializedName}.");
        }
    }

    /// <summary>
    /// <c>Appraisal_ShowItemLevelInfo</c> (0x004B4300): with an item base XP (PropertyInt64 5), a maximum level (PropertyInt 319) and a scheme (320) all above 0, "Item Level: L / Max", "Item XP: xp / next" and an empty row
    /// (<see cref="ExamineItemWords.ItemTotalXpToLevel"/>); a cloak whose proc (PropertyInt 352) is 2 adds the client's 200-damage sentence and an empty row.
    /// </summary>
    private static void ItemLevelLines(Appraisal a, List<string> lines)
    {
        if (a.Int64(5) is { } baseXp and > 0 && a.Int(319) is { } maxLevel and > 0 && a.Int(320) is { } scheme and > 0)
        {
            var xp = (ulong)Math.Max(0L, a.Int64(4) ?? 0L);
            var level = ExamineItemWords.ItemTotalXpToLevel(xp, (ulong)baseXp, maxLevel, scheme);
            var next = ExamineItemWords.ItemLevelToTotalXp(Math.Min(level + 1, maxLevel), (ulong)baseXp, maxLevel, scheme);
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"Item Level: {level} / {maxLevel}"));
            lines.Add($"Item XP: {ExamineItemWords.XpText(xp)} / {ExamineItemWords.XpText(next)}");
            lines.Add(string.Empty);
        }

        if (a.Int(352) == 2)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"This cloak has a chance to reduce an incoming attack by {CloakProcDamage} damage."));
            lines.Add(string.Empty);
        }
    }

    /// <summary>The cloak proc's damage in <c>Appraisal_ShowItemLevelInfo</c>'s sentence: the client's literal 200.</summary>
    internal const int CloakProcDamage = 200;

    /// <summary>The rare timer's minutes in <c>Appraisal_ShowRareInfo</c>'s sentence, both times: the client's literal 3.</summary>
    internal const int RareTimerMinutes = 3;

    /// <summary>
    /// <c>Appraisal_ShowCapacity</c> (0x004B2D20): what a container holds (its CreateObject's item and container capacities) and a book's pages (PropertyInts 175 and 174); not for an item with a hook profile.
    /// </summary>
    private static void CapacityLines(Appraisal a, ExamineItemContext c, List<string> lines)
    {
        if (a.Hook is not null)
        {
            return;
        }

        var (items, containers) = (c.ItemsCapacity, c.ContainersCapacity);
        string? line = (items > 0, containers > 0) switch
        {
            (true, true) => $"Can hold up to {items} items and {containers} containers.",
            (true, false) => $"Can hold up to {items} items.",
            (false, true) => $"Can hold up to {containers} containers.",
            _ => null,
        };
        if (line is not null)
        {
            AddSpaced(lines, line);
        }

        if (a.Int(175) is { } maxPages && a.Int(174) is { } pages)
        {
            AddSpaced(lines,string.Create(CultureInfo.InvariantCulture, $"{pages} of {maxPages} pages full."));
        }
    }

    /// <summary>
    /// <c>Appraisal_ShowLockAppraiseInfo</c> (0x004B2E30): a lock's state (PropertyBool 3) and how hard it is to pick (PropertyInt 38 the resistance, 173 the chance, <see cref="ExamineItemWords.LockpickWord"/>); with no lock state a
    /// lockpick's bonus (PropertyInt 38). Not for an item with a hook profile.
    /// </summary>
    private static void LockLines(Appraisal a, List<string> lines)
    {
        if (a.Hook is not null)
        {
            return;
        }

        var resistance = a.Int(38);
        if (a.Bool(3) is { } locked)
        {
            if (!locked)
            {
                AddSpaced(lines, "Unlocked");
                return;
            }

            AddSpaced(lines, "Locked");
            if (resistance is not { } r)
            {
                AddSpaced(lines, "You can't tell how hard the lock is to pick.");
            }
            else if (a.Int(173) is { } chance && ExamineItemWords.LockpickWord(chance) is { } word)
            {
                AddSpaced(lines, string.Create(CultureInfo.InvariantCulture, $"The lock looks {word} to pick (Resistance {r})."));
            }

            return;
        }

        if (resistance is > 0)
        {
            AddSpaced(lines, string.Create(CultureInfo.InvariantCulture, $"Bonus to Lockpick Skill: +{resistance}"));
        }
        else if (resistance is < 0)
        {
            AddSpaced(lines, string.Create(CultureInfo.InvariantCulture, $"Bonus to Lockpick Skill: {resistance}"));
        }
    }

    /// <summary><c>Appraisal_ShowCraftsman</c> (0x004B1440): "Created by" the craftsman (PropertyString 25), unless the item is wielded or activated only by its owner (PropertyBool 85 or 94).</summary>
    private static void CraftsmanLine(Appraisal a, List<string> lines)
    {
        if (a.Bool(85) != true && a.Bool(94) != true && a.String(25) is { } craftsman)
        {
            lines.Add($"Created by {craftsman}.");
        }
    }

    /// <summary><c>Appraisal_ShowRareInfo</c> (0x004B4200): a rare's timer sentence (PropertyBool 108) and its number (PropertyInt 17).</summary>
    private static void RareLines(Appraisal a, List<string> lines)
    {
        if (a.Bool(108) == true)
        {
            AddSpaced(lines, string.Create(
                CultureInfo.InvariantCulture,
                $"This rare item has a timer restriction of {RareTimerMinutes} minutes. You will not be able to use another rare item with a timer within {RareTimerMinutes} minutes of using this one."));
        }

        if (a.Int(17) is { } rare)
        {
            AddSpaced(lines, string.Create(CultureInfo.InvariantCulture, $"Rare #{rare}"));
        }
    }

    /// <summary>
    /// <c>Appraisal_ShowDescription</c> (0x004B75B0): the time left on an item that expires (PropertyInts 267, 98 and 268, <see cref="ExamineItemWords.ExpiryText"/>); the long description (PropertyString 16, or the gear plating's name
    /// 52 in its place) after an empty row, decorated by PropertyInt 172: bit 1 the workmanship word, a material (PropertyInt 131) its name (every occurrence of it taken out of the text, which is then trimmed), bit 4 the gems
    /// (", set with" the count and the gem); else the short description (15) after an empty row; then a portal's restrictions (PropertyInt 111) after an empty row, and the augmentation cost (PropertyInt64 3) in every case. The material and the gem are named by the UI's one lookup
    /// (<see cref="ExamineItemContext.MaterialName"/> over <c>UiServices.MaterialName</c>): a type it cannot name is left out of the decoration, as <c>RetailObjectName</c> leaves it out of a name, and the lookup logs
    /// <c>TODO(material-name)</c>; the workmanship word and the rest stay.
    /// </summary>
    private static void DescriptionLines(Appraisal a, ExamineItemContext c, List<string> lines, ILogSink log)
    {
        if (a.Int(267) is not null && a.Int(98) is not null && a.Int(268) is { } remaining)
        {
            lines.Add(ExamineItemWords.ExpiryText(remaining));
        }

        if (a.String(16) is { } longDescription)
        {
            var description = a.String(52) ?? longDescription;
            if (a.Int(172) is { } decoration)
            {
                var prepend = string.Empty;
                var append = string.Empty;
                if ((decoration & 1) != 0 && a.Workmanship is { } workmanship)
                {
                    prepend += WorkmanshipWord(workmanship) + " ";
                }

                if (a.Int(131) is { } material and > 0 && c.MaterialName?.Invoke(material) is { Length: > 0 } materialName)
                {
                    prepend += materialName + " ";
                    if (description.Contains(materialName, StringComparison.Ordinal))
                    {
                        description = description.Replace(materialName, string.Empty, StringComparison.Ordinal).Trim(); // PStringBase::replace loops strstr: every occurrence, case-sensitive; trimmed only when replaced
                    }
                }

                if ((decoration & 4) != 0 && a.Int(177) is { } gemCount && a.Int(178) is { } gemType && c.MaterialName?.Invoke(gemType) is { Length: > 0 } gemName)
                {
                    var gems = gemCount == 1 ? gemName : ExamineItemWords.PluralGemName(gemType, gemName);
                    append = string.Create(CultureInfo.InvariantCulture, $", set with {gemCount} {gems}");
                }

                description = prepend + description + append;
            }

            lines.Add(string.Empty);
            lines.Add(description);
        }
        else if (a.String(15) is { } shortDescription)
        {
            lines.Add(string.Empty);
            lines.Add(shortDescription);
        }

        if (a.Int(111) is { } portal)
        {
            lines.Add(string.Empty);
            if ((portal & 2) != 0)
            {
                lines.Add("Player Killers may not use this portal.");
            }

            if ((portal & 4) != 0)
            {
                lines.Add("Lite Player Killers may not use this portal.");
            }

            if ((portal & 8) != 0)
            {
                lines.Add("Non-Player Killers may not use this portal.");
            }

            if ((portal & 0x20) != 0)
            {
                lines.Add("This portal cannot be recalled nor linked to.");
            }

            if ((portal & 0x10) != 0)
            {
                lines.Add("This portal cannot be summoned.");
            }

            lines.Add(string.Empty); // each sentence ends in a line break, the last one too
        }

        if (a.Int64(3) is { } cost)
        {
            Todo(log, "examine-augmentation-cost", $"the item's augmentation cost ({cost}) is the string table's ID_Examine_Item_AugmentationCost (table 0x10000001), which the examine window does not read yet; the line is left out");
        }
    }

    /// <summary>
    /// <c>Appraisal_ShowWeaponAndArmorData</c> (0x004B1780) over the item's slots: a shield's levels; with a weapon profile the skill (<see cref="ExamineItemWords.SkillToString"/> and the weapon type), the damage or a launcher's damage
    /// bonus, the elemental bonus, a launcher's damage modifier, the speed (and a launcher's range) for the weapon slots, the attack bonus; then, with a profile or without, a launcher's or an ammunition's ammunition line. Worn clothing
    /// shows what it covers.
    /// </summary>
    private static void WeaponAndArmorLines(Appraisal a, ExamineItemContext c, List<string> lines, Dictionary<int, int> colors)
    {
        var lm = c.ValidLocations ?? 0u; // unknown slots draw no weapon or armour lines, as retail's SetAppraiseInfo 0x004B7ED0 fills nothing without the weenie
        if ((lm & WeaponSlots) == 0)
        {
            if ((lm & ClothingSlots) != 0 && ExamineItemWords.CoverageText(c.Priority) is { } covers)
            {
                lines.Add(covers);
            }

            return;
        }

        if ((lm & ShieldSlot) != 0)
        {
            ShieldLines(a, c, lines, colors);
        }

        if (a.Weapon is not null)
        {
            WeaponProfileLines(a, lm, c, lines, colors);
        }

        var ammo = c.AmmoType;
        var ammoLine = (lm & LauncherSlot) != 0 ? ExamineItemWords.AmmoUsesText(ammo) : (lm & AmmoSlot) != 0 ? ExamineItemWords.AmmoUsedByText(ammo) : null;
        if (ammoLine is not null)
        {
            lines.Add(ammoLine);
        }
    }

    /// <summary>The shield's "Base Shield Level" (PropertyInt 28, in the armour level's colour) and its level with the player's Shield skill (halved below specialised, at most the base); "Shield Level: Unknown" without a level.</summary>
    private static void ShieldLines(Appraisal a, ExamineItemContext c, List<string> lines, Dictionary<int, int> colors)
    {
        if (a.Int(AppraisalIds.ArmorLevel) is not { } level)
        {
            lines.Add("Shield Level: Unknown");
            return;
        }

        AddColored(lines, colors, string.Create(CultureInfo.InvariantCulture, $"Base Shield Level: {level}"), ArmorColor(a, ArmorLevelBit));
        var skill = c.ShieldSkill ?? 0;
        if (c.ShieldClass < 3)
        {
            skill /= 2;
        }

        lines.Add(string.Create(CultureInfo.InvariantCulture, $"Effective Shield Level : {Math.Min(skill, level)} (with Shield skill)"));
    }

    /// <summary>
    /// The weapon profile's lines (<c>Appraisal_ShowWeaponAndArmorData</c>): "Skill: " and the weapon type, the damage ("Damage Bonus: " and no type for a launcher with an ammunition type; ", unknown type" for no type), the elemental
    /// bonus, a launcher's damage modifier, the speed and a launcher's range for the weapon slots, and the attack bonus for all but a launcher with ammunition. The colours are the weapon mask's (M5 7 D142).
    /// </summary>
    private static void WeaponProfileLines(Appraisal a, uint lm, ExamineItemContext c, List<string> lines, Dictionary<int, int> colors)
    {
        var launcher = (lm & LauncherSlot) != 0;
        var bonus = launcher && c.AmmoType != 0; // retail's "raised": a launcher's damage is a bonus to its ammunition's
        if (a.WeaponSkill is { } skill && ExamineItemWords.SkillToString(skill) is { } skillName)
        {
            lines.Add("Skill: " + skillName + (a.Int(353) is { } weaponType ? ExamineItemWords.WeaponTypeSuffix(weaponType) : string.Empty));
        }

        if (a.WeaponDamage is { } damage)
        {
            var label = bonus ? "Damage Bonus: " : "Damage: ";
            string text;
            if (damage <= -1)
            {
                text = label + "Unknown";
            }
            else
            {
                var type = bonus ? string.Empty : a.WeaponDamageType is { } damageType and not 0 ? ", " + DamageTypeName(unchecked((uint)damageType)) : ", unknown type";
                text = label + ExamineItemWords.DamageRangeText(damage, a.WeaponDamageVariance ?? 0.0) + type;
            }

            var damageColor = WeaponColor(a, WeaponDamageBit);
            AddColored(lines, colors, text, damageColor != ExamineColor.Normal ? damageColor : WeaponColor(a, WeaponVarianceBit));
        }

        if (a.Int(ElementalDamageBonusId) is { } elementalBonus and > 0)
        {
            var element = a.WeaponDamageType is { } elementType ? DamageTypeName(unchecked((uint)elementType)) : "Unknown";
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"Elemental Damage Bonus: {elementalBonus}, {element}."));
        }

        if (bonus && a.WeaponDamageMod is { } damageMod)
        {
            if (a.Success)
            {
                AddColored(lines, colors, $"Damage Modifier: {ModifierText(damageMod)}.", WeaponColor(a, WeaponDamageModBit));
            }
            else
            {
                lines.Add("Damage Modifier: Unknown");
            }
        }

        if ((lm & SpeedSlots) != 0 && a.WeaponSpeed is { } speed)
        {
            if (speed <= -1)
            {
                lines.Add("Speed:  Unknown"); // two spaces: retail's literal
                if (launcher)
                {
                    lines.Add("Range:  Unknown");
                }
            }
            else
            {
                AddColored(lines, colors, string.Create(CultureInfo.InvariantCulture, $"Speed: {SpeedWord(speed)} ({speed})"), WeaponColor(a, WeaponSpeedBit));
                if (launcher && a.WeaponMaxVelocity is { } velocity)
                {
                    lines.Add(ExamineItemWords.MissileRangeText(velocity, a.WeaponMaxVelocityEstimated == true));
                }
            }
        }

        if (a.WeaponOffense is { } offense && offense != 1.0 && !bonus)
        {
            AddColored(lines, colors, ExamineItemWords.AttackBonusText(offense), WeaponColor(a, WeaponAttackSkillBit));
        }
    }

    /// <summary>
    /// A skill's name for a wield or activation requirement and a usage limit (<c>SkillSystem::InqSkillName</c>, 11.6096 0x005C96C0: the dat's SkillTable, "Unknown Skill" for an id it lacks). Without the table (a test, or before the
    /// session has its dats) the hand table <see cref="SkillName"/> answers, with <c>TODO(m4-examine-skill-names)</c> logged.
    /// </summary>
    internal static string SkillNameFor(int skill, ExamineItemContext c, ILogSink log)
    {
        if (c.SkillTableName is { } table)
        {
            return table(unchecked((uint)skill)) ?? "Unknown Skill";
        }

        Todo(log, "m4-examine-skill-names", $"skill {skill} is named from the hand table: the session has no SkillTable yet (retail reads SkillSystem::InqSkillName)");
        return SkillName(skill);
    }
}