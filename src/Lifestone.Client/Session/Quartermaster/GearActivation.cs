using System.Collections.Immutable;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Quartermaster;

/// <summary>Check the selected pieces together, before removing anything. The old caster is still in her hand.</summary>
internal sealed class GearActivation(IReadOnlyList<GearCandidate> pieces, IReadOnlySet<uint> takingOff)
{
    internal string? Problem { get; private set; }

    internal static GearActivation For(GameState state, uint guid, params uint[] off) =>
        new(state.Objects.TryGet(guid, out var item) ? [SelfEquipJudge.CandidateOf(state, item)] : [], off.ToHashSet());

    // An item chosen for its physical armour can be worth wearing even when no cast can light it.
    // Once a plan counts its magic, a failed cast must not silently turn it into such a piece.
    private readonly HashSet<uint> _light = [];

    internal IReadOnlyList<uint> Plan(GameState state, double now, IReadOnlyDictionary<uint, SpellInfo> spells, string? account)
    {
        Problem = null;
        var q = state.Self.Qualities;
        var current = GearBuffs.Active(q, now, takingOff);
        var live = new QualitiesSkills(q, current);
        var items = pieces.Where(p => p.Appraisal is { IsNotFound: false }).ToList();
        if (items.All(p => SelfEquipJudge.WieldUnmet(p.Appraisal!, live) is null
            && (p.Appraisal!.Spells.IsEmpty || (p.Appraisal.ItemMana is not > 1 && !_light.Contains(p.Guid)) || WearScore.SpellsOff(p.Appraisal, live) is null)))
        {
            return [];
        }

        var lines = state.Policy.Role.Buffs.BuffOrder.Where(l => l.Role == ProfileRole.CreatureBuff
            && l.Spells.Any(s => state.Self.Spellbook.Knows(s.Id))).ToList();
        var bar = LadderLoader.For(state.Policy.Role).PlanBuffChance;
        var full = current.ToList();
        GearBuffs.Grow(state, lines, id => spells.GetValueOrDefault(id), bar, full, statsOnly: true);
        var projected = new QualitiesSkills(q, [.. full]);
        foreach (var piece in items)
        {
            var a = piece.Appraisal!;
            if (SelfEquipJudge.WieldUnmet(a, projected) is { } unmet)
            {
                Problem = $"{piece.Name} cannot be equipped even with buffs ({unmet})";
                return [];
            }

            if (!a.Spells.IsEmpty && WearScore.SpellsOff(a, projected) is null)
            {
                _light.Add(piece.Guid);
            }
        }

        string? Missing(ImmutableArray<EnchantmentDesc> rows)
        {
            var skills = new QualitiesSkills(q, rows);
            foreach (var p in items)
            {
                var a = p.Appraisal!;
                var reason = SelfEquipJudge.WieldUnmet(a, skills) ?? (_light.Contains(p.Guid) ? WearScore.SpellsOff(a, skills) : null);
                if (reason is not null)
                {
                    return $"{p.Name}: {reason}";
                }
            }

            return null;
        }

        if (Missing(current) is null)
        {
            return [];
        }

        var held = LevelFloor.HeldForAccount(state, DatReaderWriter.Enums.MagicSchool.CreatureEnchantment, account);
        SpellInfo? Payable(uint id) => spells.TryGetValue(id, out var info)
            && (held is null || !LevelFloor.ShortOf(held, info, out _, account)) ? info : null;
        List<EnchantmentDesc> TryLines()
        {
            var rows = current.ToList();
            GearBuffs.Grow(state, lines, Payable, bar, rows, statsOnly: true);
            return rows;
        }

        // Prefer one direct cast at today's skill over a chain to unlock a stronger spell.
        // The mastery lines come after the bootstrap attributes in the profile.
        foreach (var line in lines.AsEnumerable().Reverse())
        {
            var direct = current.ToList();
            GearBuffs.Grow(state, [line], Payable, bar, direct, statsOnly: true);
            if (direct.Count > current.Length && Missing(current.Add(direct[current.Length])) is null)
            {
                return [(uint)direct[current.Length].SpellId];
            }
        }

        var plan = TryLines();
        if (Missing([.. plan]) is { } shortOf)
        {
            Problem = $"no payable buff sequence for {shortOf}";
            return [];
        }

        // Drop whole lines first. Recompute the remaining spells at the skill she can
        // actually reach without each prerequisite, including lower levels of the same spell.
        foreach (var line in lines.ToArray())
        {
            var at = lines.IndexOf(line);
            lines.RemoveAt(at);
            var trial = TryLines();
            if (Missing([.. trial]) is null)
            {
                plan = trial;
            }
            else
            {
                lines.Insert(at, line);
            }
        }

        // A higher level may have replaced a bootstrap cast. Keep that first cast only
        // if it was necessary to reach one of the later spells.
        var casts = plan.Skip(current.Length).ToList();
        for (var i = 0; i < casts.Count;)
        {
            var trial = current;
            var reachable = true;
            for (var j = 0; j < casts.Count; j++)
            {
                if (j == i)
                {
                    continue;
                }

                if (!GearCasts.TryCurrentSkillOver(q, MageTemplate.CreatureEnchantment, trial, out var skill, out _)
                    || GearCasts.Chance(skill, casts[j].PowerLevel) < bar)
                {
                    reachable = false;
                    break;
                }

                trial = trial.Add(casts[j]);
            }

            if (reachable && Missing(trial) is null)
            {
                casts.RemoveAt(i);
            }
            else
            {
                i++;
            }
        }

        return [.. casts.Select(c => (uint)c.SpellId)];
    }

    internal IEnumerable<ActionHandle?> Prepare(IGameSessionView session, JourneyContext context, Action<string> log)
    {
        var state = session.State;
        if (!state.Policy.BuffsByPlay || pieces.Count == 0)
        {
            yield break;
        }

        var names = string.Join(", ", pieces.Select(p => p.Name));
        var sent = new HashSet<uint>();
        var enteredMagic = false;
        var q = state.Self.Qualities;
        while (Plan(state, session.Clock.Now, context.Spells, context.Facts.Buff.AccountName) is [var id, ..])
        {
            var spell = context.Spells[id];
            if (!HeldCaster.Held(state))
            {
                Problem = $"no caster held for {spell.Name}";
                break;
            }

            if (q.CombatMode != CombatModes.Magic)
            {
                yield return session.Actions.SetCombatMode(CombatMode.Magic, ActionSource.Automation);
                if (q.CombatMode != CombatModes.Magic)
                {
                    Problem = $"could not enter magic mode for {spell.Name}";
                    break;
                }

                enteredMagic = true;
                continue; // Another caster may have covered the gap during the mode change.
            }

            if (!sent.Add(id))
            {
                Problem = $"{spell.Name} did not raise the required stat";
                break;
            }

            var worn = state.Self.Inventory.Equipped.Count;
            var cost = GearCasts.ManaCeiling(spell, worn);
            if (!q.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out _) || mana < cost)
            {
                Problem = $"short of mana for {spell.Name}";
                break;
            }

            log($"gear: casting {spell.Name} to equip or activate {names}");
            ArmourSetMemory.For(state).Say(AutopilotPlain.BuffForGear(spell.Name, names));
            var attempt = new CastAttempt(session.Actions, state, context.Log, context.Spells);
            var end = attempt.Start(new CastRequest
            {
                Levels = [id], Rules = CastRules.BuffLineD14, Purpose = $"equip {names}", WornItems = worn,
            }, session.Clock.Now);
            while (end == CastEnd.Running)
            {
                yield return null;
                end = attempt.Step(session.Clock.Now);
            }

            log($"gear: {spell.Name} for {names}: {end.Name()} ({attempt.Report.Why})");
            if (!end.Succeeded())
            {
                Problem = $"{spell.Name} failed ({end.Name()})";
                break;
            }
        }

        if ((enteredMagic || sent.Count > 0) && q.CombatMode == CombatModes.Magic)
        {
            yield return session.Actions.SetCombatMode(CombatMode.NonCombat, ActionSource.Automation);
            if (q.CombatMode != CombatModes.NonCombat)
            {
                Problem = "could not return to peace mode";
            }
        }

        if (Problem is not null)
        {
            log($"gear: leaving {names} in the pack: {Problem}");
        }
    }
}
