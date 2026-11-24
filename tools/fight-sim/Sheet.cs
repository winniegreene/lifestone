using System.Globalization;
using System.Text.Json;
using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Server.Managers;

namespace Lifestone.FightSim;

/// <summary>
/// dungeon-fit (docs/dungeon-fit.md): her sheet as ACE holds it after the command line's stand-ins (<c>--wield</c>, <c>--set</c>, <c>--bars</c>), written as JSON in a fixed order: her level, attributes, vitals, skills, the
/// spells of her book, what she wields and her enchantments without the time they have left. Everything the fight simulator reads of her is in it, and nothing that changes while she stands still, so two runs that write
/// the same file meet the same her: tools\dungeon-fit.ps1 keys its cache by the file's SHA-256.
/// </summary>
internal static class Sheet
{
    public static int Run(Options options)
    {
        var her = World.RestoreHer(options);
        var sheet = new
        {
            character = her.Name,
            level = her.Level ?? 0,
            stand_ins = new
            {
                set = options.Set,
                bars = options.Bars,
                wield = options.Wield,
                with = options.With,
                quests = options.Quests,
                build = options.Build is null ? null : new { name = Lifestone.Client.Session.Mage.CharacterBuild.Parse(File.ReadAllText(options.Build)).Name, start = Lifestone.Client.Session.Mage.CharacterBuild.Parse(File.ReadAllText(options.Build)).StartLine, level = her.Level, buffs = options.BuildBaseBuffs ? "base" : "self" },
            },
            portal_quests = World.PortalQuests(her, options.Quests),
            xp_modifier = her.GetXPAndLuminanceModifier(XpType.Kill) * PropertyManager.GetDouble("xp_modifier").Item,
            attributes = her.Attributes.OrderBy(a => a.Key).Select(a => new { name = a.Key.ToString(), @base = a.Value.Base, current = a.Value.Current, ranks = a.Value.Ranks }),
            vitals = new[] { ("health", her.Health), ("stamina", her.Stamina), ("mana", her.Mana) }.Select(v => new { name = v.Item1, max = v.Item2.MaxValue, @base = v.Item2.Base, ranks = v.Item2.Ranks }),
            skills = her.Skills.Where(s => s.Value.AdvancementClass >= SkillAdvancementClass.Trained).OrderBy(s => s.Key)
                .Select(s => new { name = s.Key.ToString(), advancement = s.Value.AdvancementClass.ToString(), @base = s.Value.Base, current = s.Value.Current, ranks = (int)s.Value.Ranks }),
            spells = (her.Biota.PropertiesSpellBook?.Keys ?? []).Order(),
            wielded = her.EquippedObjects.Values.OrderBy(w => w.WeenieClassId).ThenBy(w => w.Name, StringComparer.Ordinal).Select(w => new { wcid = w.WeenieClassId, name = w.Name }),
            // Without the layer, the caster and the time: a rebuff gives a new layer and start time and the same effect, and the fight reads only the effect.
            enchantments = (her.Biota.PropertiesEnchantmentRegistry ?? []).Select(e => new { spell = e.SpellId, category = (int)e.SpellCategory, power = e.PowerLevel, stat_type = (uint)e.StatModType, stat_key = e.StatModKey, stat_value = e.StatModValue })
                .OrderBy(e => e.spell).ThenBy(e => e.stat_type).ThenBy(e => e.stat_key).ThenBy(e => e.stat_value),
        };
        var json = JsonSerializer.Serialize(sheet, new JsonSerializerOptions { WriteIndented = true });
        if (options.SheetFile is { } path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, json);
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"sheet: {her.Name} level {her.Level} written to {path}"));
        }
        else
        {
            Console.WriteLine(json);
        }

        return 0;
    }
}
