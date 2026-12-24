using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// Checks the character after spending and buffing, before accepting an early daily. One who casts needs the hunt's bolt, Heal Self and its protections at the hunt's spell level. One who swings needs what the rating says of the
/// swing in hand against the hunt's own creatures, with what stands on him lasting the hunt (docs/rating.md, "A swing").
/// </summary>
internal static class DailyHuntReadiness
{
    private static readonly string[] Protections =
        ["Armor Self", "Bludgeon Protection Self", .. ArmourBanes.AllArmourLines];

    private static readonly string[] MixedProtections = [.. Protections, "Blade Protection Self", "Piercing Protection Self"];

    private static string[] ProtectionLines(EarlyHunt hunt) => hunt.CompanionWcid is null ? Protections : MixedProtections;

    private static bool Swings(GameState state) => state.Policy.Role.Attack == RoleAttack.Swing;

    // Shopping can prepare for an early hunt. Only the home pass can authorize it. No scroll makes a swing better, so one who swings has nothing to learn for it.
    private static IEnumerable<(string Name, uint School, IReadOnlyList<uint> Ids)> Required(EarlyHunt hunt, GameState state)
    {
        if (Swings(state))
        {
            yield break;
        }

        yield return (SpellPlan.BoltLineNames[hunt.BoltElement], MageTemplate.WarMagic, WarSpellData.BoltLineIds[hunt.BoltElement]);
        yield return ("Heal Self", MageTemplate.LifeMagic, VitalsMeans.HealSelf);
    }

    private static IEnumerable<string> Missing(EarlyHunt hunt, GameState state, IReadOnlyDictionary<uint, SpellInfo> spells, double chance)
    {
        var self = state.Self;
        foreach (var (name, school, ids) in Required(hunt, state))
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

            task.SelectHunt(options.GroundRules);
            var opens = Math.Max(level, task.Quest.Level?.Min ?? level);
            if (GroundCatalog.TryGet(task.Ground)?.Entry?.MinLevel is { } portal)
            {
                opens = Math.Max(opens, portal);
            }
            if (options.QuestsByFile)
            {
                opens = Math.Max(opens, options.QuestPicks(level, Completions).WaitsForLevel(task.Key) ?? level);
                if (!options.QuestPicks(opens, Completions).Allows(task.Key)) continue;
            }

            var call = DailyQuests.Judge(task.Quest, opens, timers, now).Call;
            if (call == DailyCall.Take && opens <= level + 1 && !Swings(state))
            {
                // Outside an early hunt the preferred element comes from the creatures.
                // Its rank changes with skill, so quote it close to departure.
                foreach (var bolt in JobBolt.Missing(state, ground, ladder, JobBolt.Needs([task.Quest])))
                {
                    needs.Add(new DailySpell(task.Key, bolt.Line.Name, bolt.Target, opens));
                }
            }

            // An unchecked early hunt reaches NotReady only after its timer, band and route pass.
            if (call != DailyCall.NotReady || task.Quest.Level?.EarlyHunt is not { } hunt || Swings(state)) continue;
            if (hunt.CompanionWcid is not null && opens > level + 1) continue;
            foreach (var line in Missing(hunt, state, spells, ladder.RequiredCastChance()))
            {
                needs.Add(new DailySpell(task.Key, line, hunt.SpellLevel, opens));
            }

            // The pass checks active effects, including buffs supplied by others. Ask the
            // shop about the same lines by their scroll names. It checks cover and usable upgrades.
            foreach (var name in ProtectionLines(hunt))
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

    internal static bool NeedsUpgrade(EarlyHunt hunt, BuffCycle cycle, double now)
    {
        var casts = new List<string>();
        return cycle.PassCastsNow(now, casts, 0) > 0 &&
            ProtectionLines(hunt).Any(name => casts.Contains(name) && cycle.ActiveLevel(name, now) < hunt.SpellLevel);
    }

    internal static string? HealthRefusal(EarlyHunt hunt, uint health, uint maximum, string who = "she")
    {
        if (hunt.CompanionWcid is not null)
        {
            if (maximum < hunt.Health)
            {
                return string.Create(CultureInfo.InvariantCulture, $"{who} has {maximum} maximum health and needs {hunt.Health}");
            }

            return health >= maximum * 0.9 ? null : who + " needs to heal to at least 90% before a mixed hunt";
        }

        return health >= hunt.Health ? null : string.Create(CultureInfo.InvariantCulture, $"{who} has {health} health and needs {hunt.Health}");
    }

    internal static string? Refusal(EarlyHunt hunt, GameState state, BuffCycle cycle, double now, IReadOnlyDictionary<uint, SpellInfo> spells, double chance, uint? target = null)
    {
        var self = state.Self;
        var who = state.Policy.Role.Pronoun;
        self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out var maximum);
        if (HealthRefusal(hunt, health, maximum, who) is { } hold)
        {
            return hold;
        }

        var pieces = ArmorReport.Read(SelfEquipJudge.Worn(state), out var unread);
        if (unread != 0 || pieces.Count == 0 || GearCoverage.Gaps(pieces.Select(p => p.Coverage)) != 0)
        {
            return who + " needs a full set of checked armour";
        }

        if (Missing(hunt, state, spells, chance).FirstOrDefault() is { } name)
        {
            return $"{who} needs a reliable {name} {ScrivenerLearnPlan.Numeral(hunt.SpellLevel)} or higher";
        }

        return Swings(state)
            ? LastingRefusal(hunt, state, cycle, now, spells) ?? SwingRefusal(state, now, target, hunt.CompanionWcid)
            : ProtectionRefusal(hunt, cycle, now, who) ?? (hunt.CompanionWcid is { } companion ? MixedRefusal(state, now, target, companion) : null);
    }

    private static string? SwingRefusal(GameState state, double now, uint? target, uint? companion) =>
        target is { } id && Bestiary.Find(id) is { } kind && OutfitScoreDesk.For(state).Rating?.Tables is { } tables
            ? SwingRefusal(HerSheetLive.FromState(state, tables.Tables, now), kind, companion is { } beside ? Bestiary.Find(beside) : null, tables)
            : state.Policy.Role.Pronoun + " needs a fight estimate for the hunt";

    /// <summary>What the rating says of the swing in hand against two of the hunt's creature, and the other kind of a mixed hunt beside them: the group a caster's mixed hunt is judged by.</summary>
    internal static string? SwingRefusal(HerSheet him, CreatureCapabilities kind, CreatureCapabilities? other, RatingTables tables)
    {
        Span<GroupMember> pack = other is null
            ? [GroupMember.Of(him, kind, tables.Times, tables.Paces, 2)]
            : [GroupMember.Of(him, kind, tables.Times, tables.Paces, 2), GroupMember.Of(him, other, tables.Times, tables.Paces)];
        foreach (var m in pack)
        {
            if (!m.Rating.Rated)
            {
                return $"no figure is known of a swing at the {m.Kind.Identity.Name}";
            }

            if (!CanLand(m.Rating.Best.LandChance, life: 1)) // nothing opens a swing's fight
            {
                return string.Create(CultureInfo.InvariantCulture, $"a swing lands on the {m.Kind.Identity.Name} {m.Rating.Best.LandChance:P1} of the time, too rarely for the hunt");
            }
        }

        var risk = RatedSpotHer.Unbeatable(him, pack, tables.Times, tables.Paces).DeathTailHealed;
        return risk <= GroundPickRule.DeathBar ? null
            : string.Create(CultureInfo.InvariantCulture, $"the hunt's group carries a {risk:P1} chance of death even with healing");
    }

    private static string? MixedRefusal(GameState state, double now, uint? target, uint companion)
    {
        if (target is not { } id || Bestiary.Find(id) is not { } kind || Bestiary.Find(companion) is not { } other ||
            kind.Defence.MagicDefence is not { } defence || OutfitScoreDesk.For(state).Rating?.Tables is not { } tables)
        {
            return "she needs a fight estimate for the mixed group";
        }

        var sheet = HerSheetLive.FromState(state, tables.Tables, now);
        var bolt = ResistRoll.LandChance(sheet.WarMagic, (uint)defence);
        var life = ResistRoll.LandChance(sheet.LifeMagic, (uint)defence);
        if (!CanLand(bolt, life))
        {
            return string.Create(CultureInfo.InvariantCulture, $"her bolt lands {bolt:P1} and her vulnerability {life:P1} of the time, too rarely for the hunt");
        }

        Span<GroupMember> pack = [GroupMember.Of(sheet, kind, tables.Times, tables.Paces, 2), GroupMember.Of(sheet, other, tables.Times, tables.Paces)];
        var risk = RatedSpotHer.Unbeatable(sheet, pack, tables.Times, tables.Paces).DeathTailHealed;
        return risk <= GroundPickRule.DeathBar ? null
            : string.Create(CultureInfo.InvariantCulture, $"the mixed group carries a {risk:P1} chance of death even with healing");
    }

    // The bolt has to land repeatedly. The opener needs to stick only once.
    internal static bool CanLand(double bolt, double life) => bolt >= 0.60 && 1 - ((1 - life) * (1 - life)) >= 0.80;

    private static string? ProtectionRefusal(EarlyHunt hunt, BuffCycle cycle, double now, string who)
    {
        // The cycle reads the weakest and earliest expiring piece. A pass can omit an unknown line,
        // so check every required line even when everything the pass attempted succeeded.
        var lines = new List<BuffCycle.LineState>();
        cycle.ReadLines(now, lines);
        foreach (var name in ProtectionLines(hunt))
        {
            var line = lines.FirstOrDefault(l => l.Line.Name == name);
            if (!line.Active || cycle.ActiveLevel(name, now) < hunt.SpellLevel)
            {
                return $"{who} needs {name} {ScrivenerLearnPlan.Numeral(hunt.SpellLevel)} or higher in effect";
            }

            if (EndsEarly(hunt, line.Remaining))
            {
                return Lasting(hunt, name, who);
            }
        }

        return null;
    }

    /// <summary>One who swings is asked for no protection by name: his own pass casts only what takes something off a blow, and the rating counts what stands on him, his own lines and the buff bot's alike. All of it must last.</summary>
    private static string? LastingRefusal(EarlyHunt hunt, GameState state, BuffCycle cycle, double now, IReadOnlyDictionary<uint, SpellInfo> spells)
    {
        var lines = new List<BuffCycle.LineState>();
        cycle.ReadLines(now, lines); // the lines he knows, those on his armour among them
        var who = state.Policy.Role.Pronoun;
        foreach (var line in lines)
        {
            if (line.Active && EndsEarly(hunt, line.Remaining))
            {
                return Lasting(hunt, line.Line.Name, who);
            }
        }

        foreach (var line in state.Policy.Role.Buffs.Lines)
        {
            if (spells.TryGetValue(line.Spells[0].Id, out var spell) && EffectRules.TryInEffectOf(state.Self.Qualities, spell.Category, now, out var on) && EndsEarly(hunt, on.RemainingSeconds(now)))
            {
                return Lasting(hunt, line.Name, who);
            }
        }

        return null;
    }

    private static bool EndsEarly(EarlyHunt hunt, double left) => double.IsNaN(left) || left < hunt.ProtectionSeconds;

    private static string Lasting(EarlyHunt hunt, string line, string who) =>
        string.Create(CultureInfo.InvariantCulture, $"{who} needs {line} to last another {Math.Ceiling(hunt.ProtectionSeconds / 60.0)} minutes");
}
