using DatReaderWriter.Enums;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// She recasts the buffs she knows, including Qwinnie's Salvaging and Loyalty lines and the following eight from the bot's <c>all</c> profile (<see cref="BuffProfiles.Climber"/>,
/// each learned by play): Sprint Self and Jumping Mastery Self, and the Blade, Piercing, Fire, Cold, Acid and Lightning Protections. Live, sprint 15 (2026-11-22, the Atlan wand's two Nubilous Golem fights): the bot's level VII of
/// each lapsed 45 minutes into the fight and the errand's lapse rule let it go (<c>m6-line-lapse-uncovered</c>, "no line of her own profile") while her book held level VI of all eight (a read-only SELECT of her spell book).
/// </summary>
/// <remarks>
/// The ids and names are the world's spell rows (a read-only SELECT of <c>ace_world.spell</c> by family, 2026-11-22: the self line's I to VI, its level VII blessing, its level VIII incantation); the names, powers and durations are
/// the SpellTable's (0x0E00000E), pinned by <c>OwnCoverLinesDatTests</c>. A line is cast only at the levels her book holds, like every by-play line (<c>BuffCycle.Wants</c>, <c>Choose</c>).
/// </remarks>
public static class OwnCoverLines
{
    private static readonly uint[] Powers = [1, 50, 100, 150, 200, 250, 300, 400];
    private static readonly double[] Durations = [1800, 1800, 1800, 1800, 1800, 2700, 3600, 5400];

    /// <summary>Additional buffs learned by play, in the order the climber casts them.</summary>
    public static IReadOnlyList<ProfileLine> Lines { get; } =
    [
        Line("Blade Protection Self", MagicSchool.LifeMagic, ProfileRole.LifeBuff, [(1109, "Blade Protection Self I"), (1110, "Blade Protection Self II"), (1111, "Blade Protection Self III"), (1112, "Blade Protection Self IV"), (1113, "Blade Protection Self V"), (1114, "Blade Protection Self VI"), (2151, "Blessing of the Blade Turner"), (4462, "Incantation of Blade Protection Self")]),
        Line("Piercing Protection Self", MagicSchool.LifeMagic, ProfileRole.LifeBuff, [(1133, "Piercing Protection Self I"), (1134, "Piercing Protection Self II"), (1135, "Piercing Protection Self III"), (1136, "Piercing Protection Self IV"), (1137, "Piercing Protection Self V"), (1138, "Piercing Protection Self VI"), (2161, "Blessing of the Arrow Turner"), (4472, "Incantation of Piercing Protection Self")]),
        Line("Fire Protection Self", MagicSchool.LifeMagic, ProfileRole.LifeBuff, [(20, "Fire Protection Self I"), (1090, "Fire Protection Self II"), (1091, "Fire Protection Self III"), (1092, "Fire Protection Self IV"), (1093, "Fire Protection Self V"), (1094, "Fire Protection Self VI"), (2157, "Fiery Blessing"), (4468, "Incantation of Fire Protection Self")]),
        Line("Cold Protection Self", MagicSchool.LifeMagic, ProfileRole.LifeBuff, [(1030, "Cold Protection Self I"), (1031, "Cold Protection Self II"), (1032, "Cold Protection Self III"), (1033, "Cold Protection Self IV"), (1034, "Cold Protection Self V"), (1035, "Cold Protection Self VI"), (2155, "Icy Blessing"), (4466, "Incantation of Cold Protection Self")]),
        Line("Acid Protection Self", MagicSchool.LifeMagic, ProfileRole.LifeBuff, [(515, "Acid Protection Self I"), (516, "Acid Protection Self II"), (517, "Acid Protection Self III"), (518, "Acid Protection Self IV"), (519, "Acid Protection Self V"), (520, "Acid Protection Self VI"), (2149, "Caustic Blessing"), (4460, "Incantation of Acid Protection Self")]),
        Line("Lightning Protection Self", MagicSchool.LifeMagic, ProfileRole.LifeBuff, [(1066, "Lightning Protection Self I"), (1067, "Lightning Protection Self II"), (1068, "Lightning Protection Self III"), (1069, "Lightning Protection Self IV"), (1070, "Lightning Protection Self V"), (1071, "Lightning Protection Self VI"), (2159, "Storm's Blessing"), (4470, "Incantation of Lightning Protection Self")]),
        Line("Sprint Self", MagicSchool.CreatureEnchantment, ProfileRole.CreatureBuff, [(982, "Sprint Self I"), (983, "Sprint Self II"), (984, "Sprint Self III"), (985, "Sprint Self IV"), (986, "Sprint Self V"), (987, "Sprint Self VI"), (2301, "Saladur's Blessing"), (4616, "Incantation of Sprint Self")]),
        Line("Jumping Mastery Self", MagicSchool.CreatureEnchantment, ProfileRole.CreatureBuff, [(970, "Jumping Mastery Self I"), (971, "Jumping Mastery Self II"), (972, "Jumping Mastery Self III"), (973, "Jumping Mastery Self IV"), (974, "Jumping Mastery Self V"), (975, "Jumping Mastery Self VI"), (2257, "Jahannan's Blessing"), (4572, "Incantation of Jumping Mastery Self")]),
        // ACE world spells 3499–3505 and 4499. The VII Self and Other ids are seven apart.
        Line("Arcanum Salvaging Self", MagicSchool.CreatureEnchantment, ProfileRole.CreatureBuff,
            [(3499, "Arcanum Salvaging Self I"), (3500, "Arcanum Salvaging Self II"), (3501, "Arcanum Salvaging Self III"),
             (3502, "Arcanum Salvaging Self IV"), (3503, "Arcanum Salvaging Self V"), (3504, "Arcanum Salvaging Self VI"),
             (3505, "Arcanum Salvaging VII"), (4499, "Incantation of Arcanum Salvaging Self")]),
        // ACE world spell.stat_Mod_Key 36. The VII counterpart of Koji's Odif's Boon is Odif's Blessing.
        Line("Fealty Self", MagicSchool.CreatureEnchantment, ProfileRole.CreatureBuff,
            [(946, "Fealty Self I"), (947, "Fealty Self II"), (948, "Fealty Self III"), (949, "Fealty Self IV"),
             (950, "Fealty Self V"), (951, "Fealty Self VI"), (2233, "Odif's Blessing"), (4548, "Incantation of Fealty Self")]),
    ];

    /// <summary>The line names in <see cref="Lines"/> order.</summary>
    public static IReadOnlyList<string> Names { get; } = [.. Lines.Select(l => l.Name)];

    private static ProfileLine Line(string name, MagicSchool school, ProfileRole role, (uint Id, string Name)[] spells) =>
        new(name, name, school, role, [.. spells.Select((s, i) => new ProfileSpell(i + 1, s.Id, s.Name, Powers[i], Durations[i]))], ByPlay: true);
}
