using System.Collections.Immutable;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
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

    /// <summary>
    /// For one who swings, what stands on him over the given rows of a registry: the lines he casts himself are taken out of them and grown again over the rest. So a piece that lifts his Focus or his Self counts by the lines it lets
    /// him cast. Null for one who casts.
    /// </summary>
    internal Func<IEnumerable<EnchantmentDesc>, ImmutableArray<EnchantmentDesc>>? Regrow { get; private init; }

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

        var profile = state.Policy.Role.Buffs;
        var bar = LadderLoader.For(state.Policy.Role).PlanBuffChance;
        var result = new GearBuffs(q.Copy()) { Regrow = state.Policy.Role.Attack == RoleAttack.Swing ? RegrowOf(state, profile, spell, bar) : null };
        var rows = Active(q, now).ToList();
        if (result.Regrow is { } regrow)
        {
            rows = [.. regrow(rows)];
        }
        else
        {
            Grow(state, profile.BuffOrder, spell, bar, rows, statsOnly: false);
        }

        result.Qualities.Enchantments = [.. rows];

        foreach (var line in profile.BuffOrder.Where(l => l.Role == ProfileRole.ItemBuffArmor))
        {
            if (Best(state.Self.Qualities, state.Self.Spellbook.Knows, line, result.Qualities.Enchantments, spell, bar) is { } level)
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

    // The buff bot's round stands on him for an hour and he renews it, so it is among the rows while the bot covers him. What is read of the session is copied: the outfit search asks from its own thread.
    private static Func<IEnumerable<EnchantmentDesc>, ImmutableArray<EnchantmentDesc>> RegrowOf(GameState state, IBuffProfile profile, Func<uint, SpellInfo?> spell, double bar)
    {
        var (q, self) = (state.Self.Qualities.Copy(), state.Self.Guid);
        var known = profile.BuffOrder.SelectMany(l => l.Spells).Select(s => s.Id).Where(state.Self.Spellbook.Knows).ToHashSet();
        List<EnchantmentDesc> round = [.. (BuffBotCover.For(state).Covering?.Lines ?? []).Select(line => RowOf(line, spell, self)).OfType<EnchantmentDesc>()];
        return rows =>
        {
            var on = rows.Where(r => r.Caster != self).ToList();
            foreach (var row in round)
            {
                Add(on, row);
            }

            // he casts from his own pool alone, so a line that asks more than all of it is no line of his
            Grow(q, known.Contains, self, profile.BuffOrder, id => spell(id) is { } info && info.BaseMana <= (new QualitiesSkills(q, [.. on]).VitalMax(MageTemplate.MaxMana) ?? 0) ? info : null, bar, on, statsOnly: false);
            return [.. on];
        };
    }

    private static EnchantmentDesc? RowOf(BuffBotLine line, Func<uint, SpellInfo?> spell, uint caster) =>
        spell(line.SelfSpellId) is { } info
        && ((BuffProfiles.Climber.LineNamed(line.Line) ?? BuffProfiles.Swordsman.LineNamed(line.Line)) is { } own && own.Spells.FirstOrDefault(s => s.Id == line.SelfSpellId) is { } level ? Effect(own, level) : SwingItemSpells.Of(line.SelfSpellId)) is { } mod
        && Row(line.SelfSpellId, info, mod, caster) is var row && EnchantmentRules.TryClassify(in row, out var bucket) ? row with { Bucket = bucket } : null;

    private static bool Add(List<EnchantmentDesc> rows, EnchantmentDesc row)
    {
        if (!EnchantmentRules.TryClassify(in row, out var bucket) || rows.Any(r => r.SpellCategory == row.SpellCategory && r.Bucket == bucket && r.PowerLevel >= row.PowerLevel))
        {
            return false;
        }

        rows.Add(row with { Bucket = bucket });
        return true;
    }

    internal static void Grow(GameState state, IReadOnlyList<ProfileLine> lines, Func<uint, SpellInfo?> spell, double bar, List<EnchantmentDesc> rows, bool statsOnly) =>
        Grow(state.Self.Qualities, state.Self.Spellbook.Knows, state.Self.Guid, lines, spell, bar, rows, statsOnly);

    // Each upgrade can unlock a higher level of an earlier line. Every addition strictly raises
    // the power of a category, so the finite spellbook bounds the number of sweeps.
    private static void Grow(PlayerQualities q, Func<uint, bool> knows, uint self, IReadOnlyList<ProfileLine> lines, Func<uint, SpellInfo?> spell,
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
                    || Best(q, knows, line, registry, spell, bar) is not { } level
                    || Effect(line, level) is not { } mod || (statsOnly && !(mod.IsAttribute || mod.IsSkill)))
                {
                    continue;
                }

                if (Add(rows, Row(level.Id, spell(level.Id)!, mod, self)))
                {
                    registry = rows.ToImmutableArray();
                }
            }
        }
        while (rows.Count != before);
    }

    /// <summary>The registry's entry of a line's level on the character, or null when what it changes is not known.</summary>
    internal static EnchantmentDesc? RowOf(ProfileLine line, ProfileSpell level, SpellInfo info, uint caster) =>
        Effect(line, level) is { } mod && Row(level.Id, info, mod, caster) is var row && EnchantmentRules.TryClassify(in row, out var bucket) ? row with { Bucket = bucket } : null;

    private static EnchantmentDesc Row(uint spell, SpellInfo info, BuffStatMod mod, uint caster) =>
        new((ushort)spell, 1, (ushort)info.Category, 0, info.Power, 0, info.Duration, caster, 0, 0, 0, mod.Type, mod.Key, (float)mod.Value, 0, default);

    private static ProfileSpell? Best(PlayerQualities q, Func<uint, bool> knows, ProfileLine line, ImmutableArray<EnchantmentDesc> registry,
        Func<uint, SpellInfo?> spell, double bar)
    {
        if (!GearCasts.TryCurrentSkillOver(q, GearCasts.SkillOf(line.School), registry, out var skill, out _))
        {
            return null;
        }

        for (var i = line.Spells.Count - 1; i >= 0; i--)
        {
            var level = line.Spells[i];
            if (knows(level.Id) && GearCasts.Chance(skill, level.Power) >= bar && spell(level.Id) is not null)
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
        if (SwingItemSpells.Of(level.Id) is { } known)
        {
            return known;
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
