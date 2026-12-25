using Lifestone.Client.Session.Mage;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Fighter;

/// <summary>What an item's own spell adds to one who swings while the item is worn: a row of <see cref="BuffStatMods"/>, or of the skills only he uses. A cantrip is <see cref="AceCantripStatMods"/>'s.</summary>
internal static class SwingItemSpells
{
    // I to VII. SELECT id, name, stat_Mod_Type, stat_Mod_Key, stat_Mod_Val FROM ace_world.spell WHERE name LIKE 'Heavy Weapon Mastery Self%' OR name LIKE 'Healing Mastery Self%' OR name LIKE 'Shield Mastery Self%'
    // OR id = 2241
    private const uint SkillAdditive = 0x9010;
    private static readonly double[] Points = [10, 15, 20, 25, 30, 35, 40];
    private static readonly Dictionary<uint, BuffStatMod> Rows = Runs(
        (Enumerable.Range(418, 6).Append(2309), FighterTemplate.HeavyWeapons),
        (Enumerable.Range(874, 6).Append(2241), FighterTemplate.Healing),
        (Enumerable.Range(5851, 7), FighterTemplate.Shield));

    /// <summary>The spell's row, or null for one that is no Creature or Life line on him, or not known.</summary>
    internal static BuffStatMod? Of(uint spell) => BuffStatMods.BySpell.TryGetValue(spell, out var row) || Rows.TryGetValue(spell, out row) ? row : null;

    private static Dictionary<uint, BuffStatMod> Runs(params (IEnumerable<int> Ids, uint Skill)[] runs) =>
        runs.SelectMany(r => r.Ids.Select((id, i) => new BuffStatMod((uint)id, SkillAdditive, r.Skill, Points[i]))).ToDictionary(r => r.Id);
}
