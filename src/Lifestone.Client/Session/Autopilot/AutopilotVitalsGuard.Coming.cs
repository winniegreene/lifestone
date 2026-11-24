using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;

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
        string incomingWords;
        if (CreatureFacts.All.Find(wcid) is { } fact)
        {
            var timing = Times.Of(wcid, name);
            var factor = _line.FactorFor(state, fact.DamageTypes, clock, out _);
            _line.SpellFactorFor(state, 0); // her registry as now, for the spells' resistance
            incoming = timing.PerSecondOn(FightLines.MeanHit(fact.Hitter), factor, _line.SpellResistance, DefenceRead.Of(state.Self.Qualities));
            largest = FightLines.CriticalHit(fact.Hitter) * factor;
            incomingWords = string.Create(c, $"its derived {incoming:0.##}/s on her ({timing.Short()}, factor {factor:0.####}), largest hit {largest:0.#}");
        }
        else
        {
            incomingWords = $"its incoming is not read: weenie {wcid} has no facts in any profile";
        }

        double? health = null;
        double? kill = null;
        string killWords;
        if (Track(o, Listed(wcid), state.Chat.Total) is not { } known)
        {
            killWords = "its maximum health is known nowhere";
        }
        else
        {
            var left = HealthOf(session, known, clock, out _);
            health = left;
            var war = GearCasts.TryCurrentSkill(state.Self.Qualities, MageTemplate.WarMagic, out var current, out _) ? current : 0u;
            var defence = (uint)Math.Max(0, known.MagicDefence);
            var chance = KillRate.LandChance(war, defence);
            var derived = string.Empty;
            if (!_kills.TryAgainst(clock, known.Name, chance, out var dps))
            {
                if (!DerivedAgainst(session, wcid, known.Name, chance, clock, out dps, out derived))
                {
                    killWords = string.Create(c, $"{left} health left, but {_kills.Unmeasured(clock)}; no bolt line of her book is derived on it");
                    return new ComingCreature(guid, name, metres, heard, incoming, largest, health, null, $"{chase}; {incomingWords}; {killWords}");
                }

                derived = "; " + derived;
            }

            kill = dps > 0 ? left / dps : double.PositiveInfinity;
            killWords = string.Create(c, $"{left} health left, her bolts land {_kills.LandShare(known.Name, chance):0.##} (ACE's {chance:0.##} at War Magic {war} against Magic Defense {defence}{derived}): {(dps > 0 ? kill.Value.ToString("0.0", c) + " s" : "never")} to kill");
        }

        return new ComingCreature(guid, name, metres, heard, incoming, largest, health, kill, $"{chase}; {incomingWords}; {killWords}");
    }
}
