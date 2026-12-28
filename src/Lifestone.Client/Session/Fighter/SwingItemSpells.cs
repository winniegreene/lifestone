using Lifestone.Client.Session.Mage;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Fighter;

/// <summary>What an item's own spell adds to one who swings while the item is worn: a row of <see cref="BuffStatMods"/>, or of the skills only he uses. A cantrip is <see cref="AceCantripStatMods"/>'s.</summary>
internal static class SwingItemSpells
{
    // I to VII, and VIII for an aura. SELECT id, name, stat_Mod_Type, stat_Mod_Key, stat_Mod_Val FROM ace_world.spell WHERE name LIKE 'Heavy Weapon Mastery Self%' OR name LIKE 'Healing Mastery Self%'
    // OR name LIKE 'Shield Mastery Self%' OR id = 2241; and WHERE name LIKE 'Aura of %' AND stat_Mod_Key IN (168, 360, 361); Defender's are among BuffStatMods'
    private const uint SkillAdditive = 0x9010, IntAura = 0x2009004, FloatAura = 0x2009008;
    private const uint WeaponDamage = 360, WeaponTime = 361, WeaponOffence = 168;
    private static readonly double[] Points = [10, 15, 20, 25, 30, 35, 40];
    private static readonly Dictionary<uint, BuffStatMod> Rows = Runs(
        (Enumerable.Range(418, 6).Append(2309), SkillAdditive, FighterTemplate.HeavyWeapons, Points),
        (Enumerable.Range(874, 6).Append(2241), SkillAdditive, FighterTemplate.Healing, Points),
        (Enumerable.Range(5851, 7), SkillAdditive, FighterTemplate.Shield, Points),
        ([35, .. Enumerable.Range(1612, 5), 2096, 4395], IntAura, WeaponDamage, [2, 4, 8, 12, 16, 20, 22, 24]), // Blood Drinker
        ([49, .. Enumerable.Range(1623, 5), 2116, 4417], IntAura, WeaponTime, [-10, -20, -30, -40, -50, -60, -70, -80]), // Swift Killer
        ([.. Enumerable.Range(1587, 6), 2106, 4405], FloatAura, WeaponOffence, [0.03, 0.05, 0.07, 0.1, 0.13, 0.15, 0.17, 0.2])); // Heart Seeker

    /// <summary>The spell's row, or null for one that is no Creature or Life line on him and no aura of a weapon, or not known.</summary>
    internal static BuffStatMod? Of(uint spell) => BuffStatMods.BySpell.TryGetValue(spell, out var row) || Rows.TryGetValue(spell, out row) ? row : null;

    /// <summary>True for a property of a weapon that a swing reads from the weapon and from him alike (<see cref="SwingAuras"/>): the damage, the time, the offence and the defence, by either id.</summary>
    internal static bool RaisesWeapon(uint key) => key is WeaponDamage or WeaponTime or WeaponOffence or CasterFold.DefenceKey or 44 or 49 or 62 or GearScore.WeaponDefenseFloat;

    private static Dictionary<uint, BuffStatMod> Runs(params (IEnumerable<int> Ids, uint Type, uint Key, double[] Values)[] runs) =>
        runs.SelectMany(r => r.Ids.Select((id, i) => new BuffStatMod((uint)id, r.Type, r.Key, r.Values[i]))).ToDictionary(r => r.Id);
}
