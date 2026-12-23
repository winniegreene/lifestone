using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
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
        ["Armor Self", "Bludgeon Protection Self", .. ArmourBanes.AllArmourLines];

    // Shopping can prepare for an early hunt. Only the home pass can authorize it.
    private static IEnumerable<(string Name, uint School, IReadOnlyList<uint> Ids)> Required(EarlyHunt hunt)
    {
        yield return (SpellPlan.BoltLineNames[hunt.BoltElement], MageTemplate.WarMagic, WarSpellData.BoltLineIds[hunt.BoltElement]);
        yield return ("Heal Self", MageTemplate.LifeMagic, VitalsMeans.HealSelf);
    }

    private static IEnumerable<string> Missing(EarlyHunt hunt, GameState state, IReadOnlyDictionary<uint, SpellInfo> spells, double chance)
    {
        var self = state.Self;
        foreach (var (name, school, ids) in Required(hunt))
        {
            if (!GearCasts.TryCurrentSkill(self.Qualities, school, out var skill, out _) ||
                !ids.Skip(hunt.SpellLevel - 1).Any(id => self.Spellbook.Knows(id) && spells.TryGetValue(id, out var spell) && SpellPlan.Chance(skill, spell.Power) >= chance))
            {
                yield return name;
            }
        }
    }

    internal static IReadOnlyList<DailySpell> Shopping(AutopilotOptions options, QuestTimers timers, DateTimeOffset now,
        GameState state, IReadOnlyDictionary<uint, SpellInfo> spells, HuntingGround ground, Ladder ladder)
    {
        if (options.DailyQuests != DailyQuestMode.On || options.Job != AutopilotJob.LevelUp || options.Task.Kind != AutopilotTaskKind.Job)
        {
            return [];
        }

        var level = state.Self.Qualities.Level;
        int Completions(string key) => timers.Get(key)?.Completions ?? 0;
        var needs = new List<DailySpell>();
        foreach (var task in options.KillTasks)
        {
            if (task.InRound || !DailyQuests.Is(task.Key))
            {
                continue;
            }

            var opens = Math.Max(level, task.Quest.Level?.Min ?? level);
            if (options.QuestsByFile)
            {
                opens = Math.Max(opens, options.QuestPicks(level, Completions).WaitsForLevel(task.Key) ?? level);
                if (!options.QuestPicks(opens, Completions).Allows(task.Key)) continue;
            }

            var call = DailyQuests.Judge(task.Quest, opens, timers, now).Call;
            if (call == DailyCall.Take && opens <= level + 1)
            {
                // Outside an early hunt the preferred element comes from the creatures.
                // Its rank changes with skill, so quote it close to departure.
                foreach (var bolt in JobBolt.Missing(state, ground, ladder, JobBolt.Needs([task.Quest])))
                {
                    needs.Add(new DailySpell(task.Key, bolt.Line.Name, bolt.Target, opens));
                }
            }

            // An unchecked early hunt reaches NotReady only after its timer, band and route pass.
            if (call != DailyCall.NotReady || task.Quest.Level?.EarlyHunt is not { } hunt) continue;
            foreach (var line in Missing(hunt, state, spells, ladder.PlanCastChance))
            {
                needs.Add(new DailySpell(task.Key, line, hunt.SpellLevel, opens));
            }

            // The pass checks active effects, including buffs supplied by others. Ask the
            // shop about the same lines by their scroll names. It checks cover and usable upgrades.
            foreach (var name in Protections)
            {
                var line = RungGateRule.LineOf(state.Policy.Role.Buffs, name);
                if (!state.Self.Spellbook.Knows(line.Spells[hunt.SpellLevel - 1].Id))
                {
                    needs.Add(new DailySpell(task.Key, line.DatRoot, hunt.SpellLevel, opens));
                }
            }
        }

        return needs;
    }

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

        if (Missing(hunt, state, spells, chance).FirstOrDefault() is { } name)
        {
            return $"she needs a reliable {name} {ScrivenerLearnPlan.Numeral(hunt.SpellLevel)} or higher";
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
