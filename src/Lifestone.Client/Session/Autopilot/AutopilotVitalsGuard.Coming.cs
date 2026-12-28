using System.Globalization;
using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.World;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// M6 fight as they come (the owner's ruling of 2026-11-22; docs/session.md section 196): the vitals guard's read of one creature that will catch her anyway on a travel leg, for the race with it (<see cref="AsTheyCome"/>). The numbers are
/// the guard's own, the ones its race reads for an attacker on her: its derived incoming (<see cref="IncomingNow"/>'s: its mean hit with criticals on her armour and live resistance, at its own attack timing, through ACE's evade and resist
/// rolls on her defences; <see cref="CreatureFacts"/>), its largest hit (a critical on the same factor), its known health (the one picture, <see cref="HealthOf"/>), and her seconds to kill it (<see cref="AttackersOnHer"/>'s: her measured
/// damage a second on its kind, else the fight's derivation, <see cref="DerivedAgainst"/>). A number it cannot read is null, named.
/// </summary>
internal sealed partial class AutopilotVitalsGuard
{
    /// <summary>The read of <paramref name="guid"/> (see the class), or null when it is not a creature the client holds.</summary>
    /// <param name="session">The session.</param>
    /// <param name="clock">The session clock.</param>
    /// <param name="guid">The creature.</param>
    /// <param name="metres">Its distance where the client draws it.</param>
    /// <param name="heard">True when its name is heard attacking her (the live race prices it already).</param>
    /// <param name="chase">Its chase in words (its pace against hers, its order to move to her).</param>
    public ComingCreature? Coming(IGameSessionView session, double clock, uint guid, double metres, bool heard, string chase)
    {
        ArgumentNullException.ThrowIfNull(session);
        var state = session.State;
        if (!state.Objects.TryGet(guid, out var o) || (o.ItemType & CreatureItemType) == 0)
        {
            return null;
        }

        var c = CultureInfo.InvariantCulture;
        var name = o.Name ?? "creature";
        var wcid = o.Weenie.WeenieClassId;
        double? incoming = null;
        var largest = 0.0;
        StaminaCost stamina = default;
        string incomingWords;
        if (CreatureFacts.All.Find(wcid) is { } fact)
        {
            var one = _line.DerivedOn(state, wcid, name, fact, clock);
            (incoming, largest, stamina) = (one.PerSecond, one.LargestHit, CostOf(in one));
            incomingWords = string.Create(c, $"its derived {incoming:0.##}/s on her ({one.Words()}), largest hit {largest:0.#}");
        }
        else
        {
            incomingWords = $"its incoming is not read: weenie {wcid} has no facts in any profile";
        }

        double? health = null;
        double? kill = null;
        string killWords;
        if (Track(o, Listed(wcid), state) is not { } known)
        {
            killWords = "its maximum health is known nowhere";
        }
        else
        {
            var left = HealthOf(session, known, clock, out _);
            health = left;
            var war = GearCasts.TryCurrentSkill(state.Self.Qualities, MageTemplate.WarMagic, out var current, out _) ? current : 0u;
            var defence = (uint)Math.Max(0, known.MagicDefence);
            var chance = LandsOn(session, wcid, war, defence);
            if (!AgainstKind(session, clock, wcid, known.Name, chance, out var dps, out var derived))
            {
                killWords = string.Create(c, $"{left} health left, but {_kills.Unmeasured(clock)}; {(Swings(session) ? "no swing of his" : "no bolt line of her book")} is derived on it");
                return new ComingCreature(guid, name, metres, heard, incoming, largest, health, null, $"{chase}; {incomingWords}; {killWords}") { Stamina = stamina };
            }

            kill = dps > 0 ? left / dps : double.PositiveInfinity;
            stamina = stamina.Plus(KillCost(session, wcid, kill.Value));
            killWords = string.Create(c, $"{left} health left, {SideWords(session)} land {_kills.LandShare(known.Name, chance):0.##} ({RollWords(session, chance, war, defence)}{derived}): {(dps > 0 ? kill.Value.ToString("0.0", c) + " s" : "never")} to kill");
        }

        return new ComingCreature(guid, name, metres, heard, incoming, largest, health, kill, $"{chase}; {incomingWords}; {killWords}") { Stamina = stamina };
    }

    // The server's last word on it is that it moves to him, turns to him or strikes at him
    private bool AfterHim(GameState state, WorldObject o) => HostileReach.Names(o.Motion, state.Self.Guid) && HostileReach.LivingCreature(state, o) && !_watch.IsKilled(o.Guid);

    private bool AnyAfterHim(GameState state)
    {
        foreach (var o in state.Objects.All)
        {
            if (AfterHim(state, o))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// <see cref="Race"/> with each creature that is after him and not counted in it, as one that runs at him and has not struck yet: what a way home that binds his hands is weighed on, as they reach him long before it is over. One
    /// whose kill he cannot count on is one he does not outlast. False when he is not read.
    /// </summary>
    public bool RaceWithRunners(IGameSessionView session, double clock, out LosingRaceInput input, out LosingRaceAnswer answer)
    {
        if (!Race(session, clock, out input, out answer))
        {
            return false;
        }

        var (state, alone) = (session.State, true);
        foreach (var o in state.Objects.All)
        {
            if (!AfterHim(state, o) || _counted.Contains(o.Guid) || Coming(session, clock, o.Guid, double.NaN, heard: false, "is after him") is not { IncomingPerSecond: { } incoming } one)
            {
                continue;
            }

            alone = false;
            var who = string.Create(CultureInfo.InvariantCulture, $"'{one.Name}' 0x{one.Guid:X8} {incoming:0.#}/s derived, it is after him");
            input = AsTheyCome.With(in input, who, incoming, one.LargestHit, one.Health ?? 0, one.KillSeconds ?? double.PositiveInfinity, one.Stamina);
        }

        answer = alone ? answer : LosingRace.Decide(in input);
        return true;
    }

    /// <summary>
    /// The group rule for the creatures one pull brings; null when he is not read. With nobody on him the pull is all that is weighed, and what a dead creature did to him is not. With somebody on him, one that the race counts already is
    /// not added a second time.
    /// </summary>
    public PullAnswer? Pull(IGameSessionView session, double clock, IReadOnlyList<WakeCreature> pull)
    {
        ArgumentNullException.ThrowIfNull(pull);
        if (!Race(session, clock, out var race, out _) || session.State.Self.Position is not { } here)
        {
            return null;
        }

        var at = here.ToGlobal();
        var from = new Vector2((float)at.X, (float)at.Y);
        var reads = new List<ComingCreature>(pull.Count);
        foreach (var c in pull)
        {
            var metres = Vector2.Distance(from, c.Centre);
            reads.Add(Coming(session, clock, c.Guid, metres, heard: false, "not awake yet") ?? new ComingCreature(c.Guid, c.Name, metres, false, null, 0, null, null, "the client no longer holds it"));
        }

        if (!race.Engaged)
        {
            race = PullOnPurpose.NobodyOnHer(in race);
        }

        foreach (var counted in race.Each.ToArray())
        {
            reads.RemoveAll(r => r.Guid == counted.Guid);
        }

        return PullOnPurpose.Decide(race, reads, session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out _, out var full) ? full : null);
    }
}
