using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Mage;

/// <summary>Whom a kit or a drink is weighed for.</summary>
/// <param name="Healing">His Healing as it stands now.</param>
/// <param name="Specialised">True when Healing is specialised.</param>
/// <param name="HealthMax">His maximum health.</param>
/// <param name="StaminaMax">His maximum stamina.</param>
public readonly record struct RemedyBuyer(int Healing, bool Specialised, uint HealthMax, uint StaminaMax);

/// <summary>What an hour of his took of each kind, as his visits measured it (<see cref="PackRoomMemory.UseRecord"/>): uses of kits, and points of the drinks.</summary>
public readonly record struct RemedyUseAnHour(double KitUses, double StaminaPoints, double HealthPoints)
{
    /// <summary>The rate of <paramref name="kind"/>.</summary>
    public double Of(RemedyKind kind) => kind switch { RemedyKind.Kit => KitUses, RemedyKind.Stamina => StaminaPoints, _ => HealthPoints };
}

/// <summary>The ware one kind is bought in, and how many.</summary>
/// <param name="Ware">The ware.</param>
/// <param name="Price">Its price at the home town's healer.</param>
/// <param name="Held">What the pack holds of the kind, in this ware: a kit counts from half its uses on.</param>
/// <param name="Keep">How many a visit buys it to.</param>
/// <param name="TripUnder">Under it a trip is due; 0 calls none.</param>
/// <param name="Paid">True when the budget pays it clear of its trip line, and one at least while any is wanted.</param>
/// <param name="Use">What one use gives him where he heals.</param>
public readonly record struct RemedyChoice(RemedyWare Ware, int Price, int Held, int Keep, int TripUnder, bool Paid, HealCandidate Use);

/// <summary>
/// Which kit and which drink a swordsman buys, and how many (docs/hazzard.md, "What he carries"). The best is the one that gives back the most a second by the fight's own rules (<see cref="FieldHeal"/>, <see cref="HealPick.Sustained(in HealCandidate)"/>),
/// among those his home town sells and the trip's budget pays. Pure, and allocates nothing.
/// </summary>
public static class RemedyPick
{
    /// <summary>The trip line of what heals him and of his stamina drinks: under half a kit's uses left, or no drink.</summary>
    public const int HealTripUnder = 1;

    private static readonly FightEmergency Emergency = new(FightOptions.DefaultEmergencyFloorPercent, FightOptions.DefaultEmergencySafePercent, FightOptions.DefaultEmergencyMarginPercent);

    /// <summary>
    /// Where he heals: the health of his line (<see cref="FightEmergency.LineFor"/>), in a combat stance. A kit's chance falls with what he is missing and its gain grows with it, so at full health or at half of it another kit would win.
    /// </summary>
    public static FieldHealInput At(in RemedyBuyer him) =>
        new((uint)Math.Max(0, Emergency.LineFor(0, him.HealthMax)), him.HealthMax, him.StaminaMax, him.Healing, him.Specialised, CombatModes.Melee, default);

    /// <summary>What one use of <paramref name="ware"/> gives him there. He takes a stamina drink with none left.</summary>
    public static HealCandidate UseOf(RemedyWare ware, in RemedyBuyer him)
    {
        ArgumentNullException.ThrowIfNull(ware);
        return UseOf(ware.AsRemedy(), in him);
    }

    /// <inheritdoc cref="UseOf(RemedyWare, in RemedyBuyer)"/>
    public static HealCandidate UseOf(in Remedy ware, in RemedyBuyer him)
    {
        var at = At(in him);
        if (ware.Vital == Remedies.Stamina)
        {
            at = at with { Health = 0, HealthMax = him.StaminaMax };
        }

        return ware.IsKit ? FieldHeal.Kit(in ware, in at) : FieldHeal.Drink(in ware, in at);
    }

    /// <summary>The uses of a kit that stay for his fights: with fewer left a trip is due (<see cref="HeldIn"/>), and between fights his stamina spell spends none of them.</summary>
    /// <param name="full">The uses of a full one.</param>
    public static int KeptForFights(int full) => (full + 1) / 2;

    /// <summary>What <paramref name="amount"/> (uses of kits, points of drinks) comes to in <paramref name="ware"/>. A kit under half its uses counts for none, so the last one calls the trip before it is empty.</summary>
    public static int HeldIn(RemedyWare ware, long amount)
    {
        ArgumentNullException.ThrowIfNull(ware);
        return (int)Math.Min(int.MaxValue, ware.Kind == RemedyKind.Kit ? (amount + ware.Uses - KeptForFights(ware.Uses)) / ware.Uses : amount / ware.Boost);
    }

    /// <summary>
    /// How many of <paramref name="ware"/> last until the next trip that is due anyway (<see cref="PackBudgetRule.SupplyMinutes"/>): by his own use an hour, and never under what the role's first hours are sized for. The kits stand over
    /// their trip line, and the health drinks behind the kits fill him from his heal line <see cref="RoleRemedies.DrinkHeals"/> times.
    /// </summary>
    public static int KeepOf(RemedyWare ware, in RemedyBuyer him, in HealCandidate use, RoleRemedies role, in RemedyUseAnHour measured)
    {
        ArgumentNullException.ThrowIfNull(ware);
        ArgumentNullException.ThrowIfNull(role);
        const double Hours = PackBudgetRule.SupplyMinutes / 60;
        var at = At(in him);
        var (floor, unit) = ware.Kind switch
        {
            RemedyKind.Kit => (Hours * role.HealthFills * at.HealthMax / Math.Max(1, use.Chance * use.Heal), ware.Uses),
            RemedyKind.Stamina => (Hours * role.StaminaFills * at.Stamina, ware.Boost),
            _ => ((double)role.DrinkHeals * (at.HealthMax - at.Health), ware.Boost),
        };
        return (ware.Kind == RemedyKind.Kit ? HealTripUnder : 0) + (int)Math.Ceiling(Math.Max(floor, Hours * measured.Of(ware.Kind)) / unit);
    }

    /// <summary>The ware <paramref name="kind"/> is bought in at the home town of <paramref name="ground"/>, or null when no healer there sells any.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="ground">The ground.</param>
    /// <param name="him">Whom it is for.</param>
    /// <param name="role">His role's figures.</param>
    /// <param name="count">The count his settings file says, or null: by use.</param>
    /// <param name="amount">What the pack holds of the kind: uses of kits, points of drinks.</param>
    /// <param name="measured">His own use.</param>
    /// <param name="budget">What the trip may spend on it.</param>
    /// <param name="callsTrips">True for a kind that calls a trip by itself.</param>
    public static RemedyChoice? Choose(RemedyKind kind, HuntingGround ground, in RemedyBuyer him, RoleRemedies role, int? count, long amount, in RemedyUseAnHour measured, long budget, bool callsTrips)
    {
        ArgumentNullException.ThrowIfNull(ground);
        RemedyChoice? best = null;
        for (var h = 0; h < ground.Healers.Count; h++)
        {
            var sells = ground.Healers[h].Sells;
            for (var s = 0; s < sells.Count; s++)
            {
                if (HealerCatalog.Default.Ware(sells[s].Wcid) is not { } ware || ware.Kind != kind)
                {
                    continue;
                }

                var use = UseOf(ware, in him);
                var keep = count ?? KeepOf(ware, in him, in use, role, in measured);
                var trip = callsTrips ? Math.Min(keep, HealTripUnder) : 0;
                var held = HeldIn(ware, amount);
                var paid = held >= keep || (long)sells[s].Price * Math.Max(1, LogisticsCounters.ClearCount(keep, trip) - held) <= budget;
                var next = new RemedyChoice(ware, sells[s].Price, held, keep, trip, paid, use);
                if (best is not { } b || Beats(in next, in b))
                {
                    best = next;
                }
            }
        }

        return best;
    }

    /// <summary>One he can pay beats one he cannot. Of two he can pay the one that gives back more a second wins, of two he cannot the one that costs less for what it gives back.</summary>
    private static bool Beats(in RemedyChoice next, in RemedyChoice best)
    {
        if (next.Paid != best.Paid)
        {
            return next.Paid;
        }

        var more = HealPick.Sustained(next.Use) - HealPick.Sustained(best.Use);
        return next.Paid && Math.Abs(more) > 1e-9 ? more > 0 : Cost(in next) < Cost(in best);
    }

    private static double Cost(in RemedyChoice c) => c.Price / Math.Max(1e-9, c.Ware.Uses * c.Use.Chance * c.Use.Heal);
}
