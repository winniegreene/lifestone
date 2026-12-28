using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Fighter;

/// <summary>What a hunt for an item costs a role that swings (<see cref="SwingHunt"/>).</summary>
/// <param name="Weapon">The weapon it is priced with.</param>
/// <param name="Carrier">The creature that carries the item.</param>
/// <param name="KillSeconds">The seconds of swings until one of them falls.</param>
/// <param name="CorpseSeconds">The seconds a corpse of it takes: the swings at every kind felled on the way to it, or its respawn where that is slower.</param>
/// <param name="Corpses">The corpses the items still wanted take on average.</param>
internal sealed record SwingHuntPrice(string Weapon, string Carrier, double KillSeconds, double CorpseSeconds, double Corpses)
{
    /// <summary>The hours of the hunt, with no walk, no heal and no loot in them.</summary>
    public double Hours => Corpses * CorpseSeconds / 3600;
}

/// <summary>
/// The price of a hunt for an item in the swings of a role's own weapon, where <see cref="HuntBurnModel"/> counts a caster's bolts (docs/hazzard.md, "His goals"). The weapon is the one his hands take on that ground
/// (<see cref="RoleHands"/>): of those he holds and may wield, the one that fells all its creatures fastest on average. One that cannot hurt a kind that stands there comes last, however fast it fells the carrier.
/// </summary>
internal static class SwingHunt
{
    /// <summary>What <paramref name="missing"/> more items cost, or null with why. The swings' figures are read first, so a hunt has its price before he has fought at all.</summary>
    /// <param name="session">The session.</param>
    /// <param name="ground">The hunt's ground.</param>
    /// <param name="hunt">The hunt-until step, with its carriers.</param>
    /// <param name="missing">The items still wanted.</param>
    /// <param name="why">Why there is no price.</param>
    public static SwingHuntPrice? Of(IGameSessionView session, HuntingGround ground, QuestStep hunt, int missing, out string why)
    {
        ArgumentNullException.ThrowIfNull(session);
        WeaponWorth.For(session.State).Read(session.Dats, session.SkillTable);
        return Of(session.State, ground, hunt, missing, out why);
    }

    /// <summary>
    /// The creature that carries the hunt's item, by name, when no weapon he holds and may wield hurts it: nothing is found there then. Null when one does, for a role that swings no weapon, for a hunt that names no carrier, and while the
    /// figures of a weapon are not known.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="hunt">The hunt-until step.</param>
    public static string? Unhurt(IGameSessionView session, QuestStep hunt)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(hunt);
        var state = session.State;
        if (state.Policy.Role.Attack != RoleAttack.Swing || hunt.Carriers is not { Count: > 0 } carriers)
        {
            return null;
        }

        var worth = WeaponWorth.For(state);
        worth.Read(session.Dats, session.SkillTable);
        var weapons = RoleHands.Wieldable(state);
        return weapons.Count > 0 && carriers.All(c => weapons.All(w => worth.SecondsAKill(w, c.Wcid) is double.PositiveInfinity)) ? carriers[0].Name : null;
    }

    /// <summary>
    /// The creature the hunt is priced on (<see cref="HuntStockRule.BestCarrier"/>) and the weapon his hands take on <paramref name="ground"/>, or, when none he holds fells every creature there, the one that fells that creature
    /// fastest. Null for a role that swings no weapon, for a hunt that names no carrier, and while a figure is not known.
    /// </summary>
    internal static (QuestCarrier Carrier, GearCandidate Weapon)? Priced(IGameSessionView session, HuntingGround ground, QuestStep hunt)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(hunt);
        var state = session.State;
        if (state.Policy.Role.Attack != RoleAttack.Swing || hunt.Carriers is not { Count: > 0 } carriers)
        {
            return null;
        }

        var worth = WeaponWorth.For(state);
        worth.Read(session.Dats, session.SkillTable);
        var carrier = HuntStockRule.BestCarrier(carriers, wcid => HuntBurnModel.SlotsReached(ground, wcid), out _);
        var weapon = Takes(state, worth, ground) ?? RoleHands.Wieldable(state).Where(w => worth.SecondsAKill(w, carrier.Wcid) is < double.PositiveInfinity)
            .OrderBy(w => worth.SecondsAKill(w, carrier.Wcid)).ThenBy(w => w.Burden).ThenBy(w => w.Guid).FirstOrDefault();
        return weapon is null ? null : (carrier, weapon);
    }

    private static GearCandidate? Takes(GameState state, WeaponWorth worth, HuntingGround ground) =>
        RoleHands.Wieldable(state).Where(w => worth.SecondsAKill(w, ground) is < double.PositiveInfinity).OrderBy(w => worth.SecondsAKill(w, ground)).ThenBy(w => w.Burden).ThenBy(w => w.Guid).FirstOrDefault();

    /// <summary>What <paramref name="missing"/> more items cost, or null with why.</summary>
    /// <param name="state">The read model.</param>
    /// <param name="ground">The hunt's ground.</param>
    /// <param name="hunt">The hunt-until step, with its carriers.</param>
    /// <param name="missing">The items still wanted.</param>
    /// <param name="why">Why there is no price.</param>
    public static SwingHuntPrice? Of(GameState state, HuntingGround ground, QuestStep hunt, int missing, out string why)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(hunt);
        if (hunt.Carriers is not { Count: > 0 } carriers || missing <= 0)
        {
            why = "the hunt names no creature that carries the item, or nothing is missing";
            return null;
        }

        var carrier = HuntStockRule.BestCarrier(carriers, wcid => HuntBurnModel.SlotsReached(ground, wcid), out _);
        var slots = Math.Max(1, HuntBurnModel.SlotsReached(ground, carrier.Wcid));
        var kinds = ground.Targets.Where(t => t.Role == GroundRole.Target && t.Wcid != carrier.Wcid).Select(t => (t.Wcid, Share: HuntBurnModel.SlotsReached(ground, t.Wcid) / (double)slots)).Where(k => k.Share > 0).ToList();
        var worth = WeaponWorth.For(state);
        if (Takes(state, worth, ground) is not { } weapon)
        {
            why = $"no weapon he holds is known to fell every creature of {ground.Name}: none does, none is read, or no fight has read the swings yet";
            return null;
        }

        why = string.Empty;
        var kill = worth.SecondsAKill(weapon, carrier.Wcid)!.Value;
        return new SwingHuntPrice(weapon.Name, carrier.Name, kill, Math.Max(kill + kinds.Sum(k => k.Share * worth.SecondsAKill(weapon, k.Wcid)!.Value), RespawnSeconds(ground, carrier.Wcid)), missing / carrier.Shade);
    }

    /// <summary>The hunt's price for the log, with the swings' figures read first.</summary>
    /// <param name="session">The session.</param>
    /// <param name="ground">The hunt's ground.</param>
    /// <param name="hunt">The hunt-until step.</param>
    /// <param name="missing">The items still wanted.</param>
    public static string Line(IGameSessionView session, HuntingGround ground, QuestStep hunt, int missing)
    {
        ArgumentNullException.ThrowIfNull(session);
        WeaponWorth.For(session.State).Read(session.Dats, session.SkillTable);
        return Line(session.State, ground, hunt, missing);
    }

    /// <summary>The hunt's price for the log.</summary>
    /// <param name="state">The read model.</param>
    /// <param name="ground">The hunt's ground.</param>
    /// <param name="hunt">The hunt-until step.</param>
    /// <param name="missing">The items still wanted.</param>
    public static string Line(GameState state, HuntingGround ground, QuestStep hunt, int missing) =>
        Of(state, ground, hunt, missing, out var why) is { } p
            ? string.Create(CultureInfo.InvariantCulture,
                $"grind: with '{p.Weapon}' a {p.Carrier} falls in {p.KillSeconds:0.#} s and a corpse of it takes {p.CorpseSeconds:0.#} s, the other kinds on the way and its respawn counted; {missing} more take {p.Corpses:0} corpses on average, {p.Hours:0.#} h of swings (TODO(swing-hunt-walk): no walk, no heal and no loot in it)")
            : $"grind: not priced: {why}";

    // The seconds between two spawns of a creature over all its slots the walk reaches: each comes its delay and half a tick after the death on average. 0 when the ground places none.
    private static double RespawnSeconds(HuntingGround ground, uint wcid)
    {
        var perSecond = 0.0;
        foreach (var slot in ground.Respawn.Slots)
        {
            if (slot.Wcid == wcid && ground.IsWalkable(slot.Cell) && ground.Respawn.GeneratorOf(slot.Generator) is { } g && g.DelaySeconds + (g.TickSeconds / 2) is > 0 and var seconds)
            {
                perSecond += 1 / seconds;
            }
        }

        return perSecond > 0 ? 1 / perSecond : 0;
    }
}
