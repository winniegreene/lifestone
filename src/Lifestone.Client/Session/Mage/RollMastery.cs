using System.Collections.Frozen;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Mage;

/// <summary>A Mastery Self spell she knows for a roll's skill (<see cref="RollMastery.Known"/>).</summary>
/// <param name="Spell">The spell id.</param>
/// <param name="Name">The spell's name.</param>
/// <param name="Skill">The skill it raises.</param>
/// <param name="Value">The points it adds to the skill.</param>
public readonly record struct RollMasteryRow(uint Spell, string Name, uint Skill, int Value);

/// <summary>
/// The Mastery Self spells that raise a recipe roll's skill (docs/session.md section 213): she casts the best one she knows just before the roll, because ACE's roll reads the buffed skill
/// (<c>RecipeManager.GetRecipeChance</c>, RecipeManager.cs: <c>playerSkill.Current</c>). What a spell adds is not in the dats, so the rows are the ACE world database's:
/// <c>SELECT id, name, stat_Mod_Type, stat_Mod_Key, stat_Mod_Val FROM ace_world.spell WHERE stat_Mod_Key = 38 AND stat_Mod_Type = 36880 AND name LIKE '%Alchemy Mastery Self%'</c>.
/// </summary>
public static class RollMastery
{
    private static readonly RollMasteryRow[] Rows =
    [
        new(1763, "Alchemy Mastery Self I", MageTemplate.Alchemy, 10),
        new(1764, "Alchemy Mastery Self II", MageTemplate.Alchemy, 15),
        new(1765, "Alchemy Mastery Self III", MageTemplate.Alchemy, 20),
        new(1766, "Alchemy Mastery Self IV", MageTemplate.Alchemy, 25),
        new(1767, "Alchemy Mastery Self V", MageTemplate.Alchemy, 30),
        new(1768, "Alchemy Mastery Self VI", MageTemplate.Alchemy, 35),
        new(4506, "Incantation of Alchemy Mastery Self", MageTemplate.Alchemy, 45),
    ];

    private static readonly FrozenSet<uint> Skills = Rows.Select(r => r.Skill).ToFrozenSet();

    /// <summary>True when the table holds the Mastery Self rows of <paramref name="skill"/>; false for a skill nobody has read from the world database yet.</summary>
    public static bool Covers(uint skill) => Skills.Contains(skill);

    /// <summary>The Mastery Self spells of <paramref name="skill"/> her book holds, the strongest first.</summary>
    public static IReadOnlyList<RollMasteryRow> Known(Spellbook book, uint skill)
    {
        ArgumentNullException.ThrowIfNull(book);
        return [.. Rows.Where(r => r.Skill == skill && book.Knows(r.Spell)).OrderByDescending(r => r.Value)];
    }

    /// <summary>The points a beneficial enchantment already adds to <paramref name="skill"/>: the strongest one standing, 0 when none does.</summary>
    public static int Standing(PlayerQualities q, uint skill)
    {
        ArgumentNullException.ThrowIfNull(q);
        var best = 0f;
        foreach (var e in q.Enchantments)
        {
            // 0x10 is EnchantmentTypeFlags.Skill and 0x8000 Additive (ACE.Entity/Enum/EnchantmentTypeFlags.cs)
            if ((e.StatModType & 0x10) != 0 && (e.StatModType & 0x8000) != 0 && e.StatModKey == skill && e.StatModValue > best)
            {
                best = e.StatModValue;
            }
        }

        return (int)best;
    }

    /// <summary>
    /// The points her skill gains when she casts the best Mastery Self she knows: its value less what stands on the skill already, never under 0. The autopilot adds it to her skill when it weighs a roll she has
    /// not walked to yet.
    /// </summary>
    public static int Gain(Spellbook book, PlayerQualities q, uint skill) =>
        Known(book, skill) is [var best, ..] ? Math.Max(0, best.Value - Standing(q, skill)) : 0;

    /// <summary>The Mastery Self spells of <paramref name="skill"/> cast at a roll, the strongest first: those the character's book holds, and none for a role that casts nothing in the field.</summary>
    public static IReadOnlyList<RollMasteryRow> AtRoll(GameState state, uint skill)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Policy.Role.CastsInTheField ? Known(state.Self.Spellbook, skill) : [];
    }

    /// <summary><see cref="Gain"/> of the spells <see cref="AtRoll"/> gives.</summary>
    public static int GainAtRoll(GameState state, uint skill) => AtRoll(state, skill).Count > 0 ? Gain(state.Self.Spellbook, state.Self.Qualities, skill) : 0;
}
