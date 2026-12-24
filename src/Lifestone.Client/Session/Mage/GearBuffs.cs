using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Mage;

/// <summary>A private copy of the climber's hunting stats. Only actual casts may change the session or its armour ledger.</summary>
internal sealed class GearBuffs
{
    private readonly Dictionary<string, double> _armour = [];

    internal PlayerQualities Qualities { get; }

    private GearBuffs(PlayerQualities qualities) => Qualities = qualities;

    internal static ImmutableArray<EnchantmentDesc> Active(PlayerQualities q, double now, IReadOnlySet<uint>? removed = null) =>
        [.. q.ActiveEnchantments.Where(e => e.RemainingSeconds(now) > 0 && removed?.Contains(e.Enchantment.Caster) != true).Select(e => e.Enchantment)];

    internal static GearBuffs Project(GameState state, double now, Func<uint, SpellInfo?> spell)
    {
        var q = state.Self.Qualities;
        if (!state.Policy.BuffsByPlay || !q.IsKnown)
        {
            return new GearBuffs(q.Copy());
        }

        var result = new GearBuffs(q.Copy());
        var rows = Active(q, now).ToList();
        var profile = state.Policy.Role.Buffs;
        var bar = LadderLoader.For(state.Policy.Role).PlanBuffChance;
        Grow(state, profile.BuffOrder, spell, bar, rows, statsOnly: false);
        result.Qualities.Enchantments = [.. rows];

        foreach (var line in profile.BuffOrder.Where(l => l.Role == ProfileRole.ItemBuffArmor))
        {
            if (Best(state, line, result.Qualities.Enchantments, spell, bar) is { } level)
            {
                result._armour[line.Name] = line.Name == "Impenetrability"
                    ? ArmorReport.ImpenetrabilityAt(level.Position) : ArmorReport.BaneAt(level.Position);
            }
        }

        return result;
    }

    internal (double, double) Armour(uint type, (double Impenetrability, double Bane) actual) =>
        (Math.Max(actual.Impenetrability, _armour.GetValueOrDefault("Impenetrability")),
         LiveFightLine.BaneLineOf(type) is { } line ? Math.Max(actual.Bane, _armour.GetValueOrDefault(line)) : actual.Bane);

    // Each upgrade can unlock a higher level of an earlier line. Every addition strictly raises
    // the power of a category, so the finite spellbook bounds the number of sweeps.
    internal static void Grow(GameState state, IReadOnlyList<ProfileLine> lines, Func<uint, SpellInfo?> spell,
        double bar, List<EnchantmentDesc> rows, bool statsOnly)
    {
        var registry = rows.ToImmutableArray();
        int before;
        do
        {
            before = rows.Count;
            foreach (var line in lines)
            {
                if (line.Role is not (ProfileRole.CreatureBuff or ProfileRole.LifeBuff or ProfileRole.ItemBuffWand)
                    || Best(state, line, registry, spell, bar) is not { } level
                    || Effect(line, level) is not { } mod || (statsOnly && !(mod.IsAttribute || mod.IsSkill)))
                {
                    continue;
                }

                var row = Row(level.Id, spell(level.Id)!, mod, state.Self.Guid);
                if (!EnchantmentRules.TryClassify(in row, out var bucket)
                    || rows.Any(r => r.SpellCategory == row.SpellCategory && r.Bucket == bucket && r.PowerLevel >= row.PowerLevel))
                {
                    continue;
                }

                rows.Add(row with { Bucket = bucket });
                registry = rows.ToImmutableArray();
            }
        }
        while (rows.Count != before);
    }

    /// <summary>The registry's entry of a line's level on the character, or null when what it changes is not known.</summary>
    internal static EnchantmentDesc? RowOf(ProfileLine line, ProfileSpell level, SpellInfo info, uint caster) =>
        Effect(line, level) is { } mod && Row(level.Id, info, mod, caster) is var row && EnchantmentRules.TryClassify(in row, out var bucket) ? row with { Bucket = bucket } : null;

    private static EnchantmentDesc Row(uint spell, SpellInfo info, BuffStatMod mod, uint caster) =>
        new((ushort)spell, 1, (ushort)info.Category, 0, info.Power, 0, info.Duration, caster, 0, 0, 0, mod.Type, mod.Key, (float)mod.Value, 0, default);

    private static ProfileSpell? Best(GameState state, ProfileLine line, ImmutableArray<EnchantmentDesc> registry,
        Func<uint, SpellInfo?> spell, double bar)
    {
        if (!GearCasts.TryCurrentSkillOver(state.Self.Qualities, GearCasts.SkillOf(line.School), registry, out var skill, out _))
        {
            return null;
        }

        for (var i = line.Spells.Count - 1; i >= 0; i--)
        {
            var level = line.Spells[i];
            if (state.Self.Spellbook.Knows(level.Id) && GearCasts.Chance(skill, level.Power) >= bar && spell(level.Id) is not null)
            {
                return level;
            }
        }

        return null;
    }

    // The additional protections share the bludgeoning line's progression (ArmorReport).
    // Sprint and Jumping Mastery use the same skill bonuses as the other masteries.
    private static BuffStatMod? Effect(ProfileLine line, ProfileSpell level)
    {
        if (BuffStatMods.BySpell.TryGetValue(level.Id, out var mod))
        {
            return mod;
        }

        if (line.Name is "Sprint Self" or "Jumping Mastery Self")
        {
            var skill = line.Name == "Sprint Self" ? MageTemplate.Run : MageTemplate.Jump;
            var mastery = ArenaProfile.LineNamed("War Magic Mastery Self")!.Spells[level.Position - 1];
            return BuffStatMods.BySpell[mastery.Id] with { Id = level.Id, Key = skill };
        }

        var bane = line.Name switch
        {
            "Blade Protection Self" => "Blade Bane",
            "Piercing Protection Self" => "Piercing Bane",
            "Fire Protection Self" => "Flame Bane",
            "Cold Protection Self" => "Frost Bane",
            "Acid Protection Self" => "Acid Bane",
            "Lightning Protection Self" => "Lightning Bane",
            _ => null,
        };
        if (bane is null)
        {
            return null;
        }

        var protection = ArenaProfile.LineNamed("Bludgeon Protection Self")!.Spells[level.Position - 1];
        return BuffStatMods.BySpell[protection.Id] with { Id = level.Id, Key = FightLines.ResistanceKey(ArmourBanes.DamageBitOf(bane)) };
    }
}
