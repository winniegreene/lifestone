using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>Checks the current mage after spending and buffing, before accepting an early daily.</summary>
internal static class DailyHuntReadiness
{
    private static readonly string[] Protections =
        ["Armor Self", "Bludgeon Protection Self", "Impenetrability", "Bludgeon Bane", .. ArmourBanes.Names];

    internal static string? Refusal(EarlyHunt hunt, GameState state, BuffCycle cycle, double now, IReadOnlyDictionary<uint, SpellInfo> spells, double chance)
    {
        var self = state.Self;
        self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out _);
        if (health < hunt.Health)
        {
            return string.Create(CultureInfo.InvariantCulture, $"she has {health} health and needs {hunt.Health}");
        }

        var pieces = ArmorReport.Read(SelfEquipJudge.Worn(state), out var unread);
        if (unread != 0 || pieces.Count == 0 || GearCoverage.Gaps(pieces.Select(p => p.Coverage)) != 0)
        {
            return "she needs a full set of checked armour";
        }

        bool CanCast(uint school, IReadOnlyList<uint> line) =>
            GearCasts.TryCurrentSkill(self.Qualities, school, out var skill, out _) &&
            line.Skip(hunt.SpellLevel - 1).Any(id => self.Spellbook.Knows(id) && spells.TryGetValue(id, out var spell) && SpellPlan.Chance(skill, spell.Power) >= chance);

        var rank = ScrivenerLearnPlan.Numeral(hunt.SpellLevel);
        if (!CanCast(MageTemplate.WarMagic, WarSpellData.BoltLineIds[hunt.BoltElement]))
        {
            return $"she needs a reliable {SpellPlan.BoltLineNames[hunt.BoltElement]} {rank} or higher";
        }

        if (!CanCast(MageTemplate.LifeMagic, VitalsMeans.HealSelf))
        {
            return $"she needs a reliable Heal Self {rank} or higher";
        }

        return ProtectionRefusal(hunt, cycle, now);
    }

    private static string? ProtectionRefusal(EarlyHunt hunt, BuffCycle cycle, double now)
    {
        // The cycle reads the weakest and earliest expiring piece. A pass can omit an unknown line,
        // so check every required line even when everything the pass attempted succeeded.
        var lines = new List<BuffCycle.LineState>();
        cycle.ReadLines(now, lines);
        foreach (var name in Protections)
        {
            var line = lines.FirstOrDefault(l => l.Line.Name == name);
            if (!line.Active || cycle.ActiveLevel(name, now) < hunt.SpellLevel)
            {
                return $"she needs {name} {ScrivenerLearnPlan.Numeral(hunt.SpellLevel)} or higher in effect";
            }

            if (double.IsNaN(line.Remaining) || line.Remaining < hunt.ProtectionSeconds)
            {
                return string.Create(CultureInfo.InvariantCulture, $"she needs {name} to last another {Math.Ceiling(hunt.ProtectionSeconds / 60.0)} minutes");
            }
        }

        return null;
    }
}
