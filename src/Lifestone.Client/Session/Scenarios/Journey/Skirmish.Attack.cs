using DatReaderWriter.Enums;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.World;
using Lifestone.Client.Session.Threat;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Scenarios.Journey;

internal sealed partial class Skirmish
{
    private readonly CombatGroup _group = new();
    private readonly CombatTargets _targets = new();
    private readonly List<ThreatStander> _attackers = [];
    private readonly List<(uint Guid, double Distance)> _clear = [];

    // The job supplies an objective or a fallback when nothing is in the clear. A stop on the road
    // can attract more attackers, so gather again on each decision, including before a second shot.
    private void GatherThreats(List<ThreatStander> into) => host.GatherAttackers(into);

    private bool SelectAttacker(uint current, out uint guid, out string name, out double metres)
    {
        var fallback = host.NextAttacker(out guid, out name, out metres);
        if (!fallback && host.OnTheRun)
        {
            // The stop has expired. Give the route its safety and run-past decision before extending it.
            return false;
        }

        GatherThreats(_attackers);
        _clear.Clear();
        if (_attackers.Count == 0)
        {
            return fallback;
        }

        // Finish the one-cast fallback for a blocked shot before ranking bolts again.
        // Otherwise two attackers can displace each other on every retry, each erasing
        // the other's verdict and sending another health query without yielding a frame.
        // Only a still-present attacker can keep that decision.
        if (_lineGaveUp != 0)
        {
            foreach (var a in _attackers)
            {
                if (a.Guid == _lineGaveUp && !_lineShots.IsDropped(a.Guid, S.Clock.Now, a.Metres))
                {
                    (guid, name, metres) = (a.Guid, a.Name, a.Metres);
                    return true;
                }
            }
        }

        var keep = false;
        foreach (var a in _attackers)
        {
            if (_lineShots.BoltsGivenUp(a.Guid) || _serverNoLine.Contains(a.Guid)
                || _lineShots.IsDropped(a.Guid, S.Clock.Now, a.Metres))
            {
                continue;
            }

            if (Swings)
            {
                if (!SwingReachOf(a.Guid).InReach)
                {
                    continue; // he fights what he can swing at from where he stands before what he must walk to
                }
            }
            else if (_attackers.Count > 1 && (Bolt(a.Wcid, out _, out _) is not { } bolt
                || PlanarMetres(a.Guid, a.Metres) > SpellReach(bolt)
                || !ShotLedger.CanAim(S, bolt.Id, a.Guid)))
            {
                continue;
            }

            _clear.Add((a.Guid, a.Metres));
            keep |= a.Guid == current;
        }

        var chosen = keep ? current : _targets.First(S, S.Clock.Now, _clear, SideOf, out _);
        if (chosen == 0 && Swings && _attackers.Exists(a => a.Guid == current))
        {
            chosen = current; // the one he walks to
        }

        if (chosen == 0 && fallback)
        {
            return true; // the normal blocked-shot, range and Life Magic rules still own this target
        }

        var selected = chosen == 0 ? _attackers[0] : _attackers.First(a => a.Guid == chosen);
        (guid, name, metres) = (selected.Guid, selected.Name, selected.Metres);
        return true;
    }

    private SwitchSide SideOf(IGameSessionView session, double clock, WorldObject o)
    {
        var wcid = o.Weenie.WeenieClassId;
        var health = ThreatBoard.For(session).Health.Read(o.Guid, clock);
        if (Swings)
        {
            return _targets.Side(session, clock, o, health.Health, _swingSide?.At(session, wcid, clock).Choice?.DamagePerSecond ?? 0, Context.AttackTimes ?? CreatureAttackTimes.For(Context.Dats));
        }

        var defence = host.Kinds.Of(wcid, o.Name ?? "creature").MagicDefence ?? 0;
        var bolt = CombatTargets.BestBolt(session.State, wcid, id => Context.Spells.GetValueOrDefault(id), id => _boltsRefused.Contains(id) || _permanentRefusals.Contains(id), cap: BoltCap);
        return _targets.Side(session, clock, o, health.Health, defence, bolt?.Expected ?? 0,
            id => Context.Spells.TryGetValue(id, out var info) && info.School == MagicSchool.WarMagic,
            Context.AttackTimes ?? CreatureAttackTimes.For(Context.Dats));
    }

    private void GatherGroup(uint guid, double distance, double fraction)
    {
        _group.Clear();
        _group.Add(guid, distance, fraction);
        foreach (var (other, metres) in _clear)
        {
            if (other != guid && metres <= CombatGroup.Sight)
            {
                var health = ThreatBoard.For(S).Health.Read(other, S.Clock.Now);
                _group.Add(other, metres, health.Known ? health.Health / health.Max : 1.0);
            }
        }
    }

    private FightPicker? _picker;
    private FightPicker Picker => _picker ??= new FightPicker(Context.Log, FightScenario.LogCategory)
    {
        Rows = DebuffRows.FromSpellTable(Context.Spells, out _),
        LogEveryDecision = true,
    };

    private readonly HashSet<uint> _opened = [];
    private MeasuredHeals _heals = null!;
    private FightDrain _drain = null!;
    private uint _lastOpener;

    private SpellInfo PickAttack(FightScenario combat, uint guid, string name, uint wcid, double distance, double incoming,
        SpellInfo top, ref string why, out FightMoveKind move, out uint anchor, out FightSnapshot s)
    {
        s = default;
        anchor = guid;
        move = FightMoveKind.Bolt;
        var state = S.State;
        var clock = S.Clock.Now;
        var health = ThreatBoard.For(S).Health.Read(guid, clock);
        var q = state.Self.Qualities;
        if (!health.Known || !GearCasts.TryCurrentSkill(q, MageTemplate.WarMagic, out _, out _)
            || !q.TryGetSkill(MageTemplate.WarMagic, out _) || BoltElement.ElementOfSpell(top.Id) is not { } element)
        {
            return top;
        }

        var chance = WarBoltPick.FightChance(state);
        var spells = Context.Spells;
        var remaining = Math.Max(0, health.Health - incoming);
        var defence = host.Kinds.Of(wcid, name).MagicDefence ?? 0;
        var opened = _opened.Contains(guid);
        if (combat.LiveElement(S, guid, wcid, remaining, defence, distance, BoltCap, element, !opened,
            id => _boltsRefused.Contains(id) || _permanentRefusals.Contains(id)) is { } plan
            && plan.Bolt.SpellId != top.Id && spells.TryGetValue(plan.Bolt.SpellId, out var selected))
        {
            top = selected;
            element = plan.Bolt.Element;
            why = FormattableString.Invariant($"element plan: {plan.Opener ?? "no opener"} then {top.Name}, {plan.Seconds:0.0} s including recovery");
        }

        var bolt = top;
        if (remaining < health.Max && WarBoltPick.Finisher(state, spells, top, wcid, remaining, distance, chance,
            Account, _boltsRefused, _permanentRefusals, vulnerability: at => Picker.BoltMultiplier(guid, element, at), clock: clock) is { } cheaper)
        {
            why = FormattableString.Invariant($"finisher: {cheaper.Name} covers {remaining:0.#} health even on its lowest hit, saving mana over {top.Name}");
            bolt = cheaper;
        }

        if (distance > SpellReach(bolt) || !WarSpellData.TryGet(bolt.Id, out _))
        {
            return bolt;
        }

        combat.ReadRecovery(S, guid, bolt, in s, _boltsRefused);
        GatherGroup(guid, distance, remaining / health.Max);
        var target = new FightScenario.WalkTarget(health, defence, distance, incoming, _group, opened, _lastOpener);
        if (combat.ScoreWalk(S, guid, in target, out s, out var alternative) is not { } pick)
        {
            return bolt;
        }

        var id = pick.Kind switch
        {
            FightMoveKind.War => alternative?.Row.Id ?? 0,
            FightMoveKind.DrainHealth => DrainPicker.Ids[pick.Level - 1],
            FightMoveKind.Debuff => Picker.Rows.Find(pick.Debuff, pick.Level)?.Id ?? 0,
            _ => 0u,
        };
        if (id == 0 || !spells.TryGetValue(id, out var chosen) || !state.Self.Spellbook.Knows(id) || _boltsRefused.Contains(id) || _permanentRefusals.Contains(id))
        {
            return bolt;
        }

        // A vulnerability only pays if the matching bolt has a path. Let the normal shot check handle a wall.
        if (pick.Kind == FightMoveKind.Debuff && !ShotLedger.CanAim(S, bolt.Id, guid))
        {
            return bolt;
        }

        if (pick.Kind == FightMoveKind.War && alternative is { Row.Kind: WarKind.Ring } ring && incoming == 0)
        {
            anchor = _group.Anchor(ring, guid, out _, out _);
        }

        (why, move) = (pick.Why, pick.Kind);
        return chosen;
    }

    private void NoteDrainGain(Shot shot, string text)
    {
        if (!MeasuredHeals.TryParseDrain(text, out var gain, out var spell, out var target)
            || Picker.Rows.Named(spell) is not { } row)
        {
            return;
        }

        var elapsed = S.Clock.Now - shot.Sent;
        _heals.Note(spell, target, gain);
        _heals.NoteSeconds(spell, elapsed);
        Picker.Rates.NoteHeal(elapsed, gain);
        ThreatBoard.For(S).Health.Took(shot.Guid, CombatAttack.DrainTake(gain, row.LossPercent, row.TransferCap));
        shot.Zero = gain == 0;
    }

    private void NoteInstant(Shot shot)
    {
        var landed = shot.Proved;
        if (shot.Move == FightMoveKind.Debuff)
        {
            _lastOpener = shot.Spell.Id;
            if (landed && Picker.Rows.Named(shot.Spell.Name) is { } row)
            {
                Picker.NoteLanded(shot.Guid, row.Kind, row.Magnitude, shot.AnsweredAt + row.DurationSeconds);
            }
        }
        else
        {
            S.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out var max);
            var end = shot switch
            {
                { Proved: true, Zero: false } => CastEnd.Landed,
                { Proved: true } => CastEnd.NoEffect,
                { Answer: null } => CastEnd.Unproven,
                _ => CastEnd.Resisted,
            };
            _drain.Ended(end, false, health, max, shot.Answer ?? "no proof", S.Clock.Now);
        }

        Log($"fight-back: {shot.Spell.Name} on '{shot.Name}': {shot.Answer ?? "no proof"}");
    }
}
