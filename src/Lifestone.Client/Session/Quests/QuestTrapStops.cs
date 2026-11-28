using System.Globalization;

namespace Lifestone.Client.Session.Quests;

/// <summary>What a trap stop reads of her: health, mana and the count of her active enchantments.</summary>
/// <param name="Health">Her health now.</param>
/// <param name="HealthMax">Her maximum health.</param>
/// <param name="Mana">Her mana now.</param>
/// <param name="ManaMax">Her maximum mana.</param>
/// <param name="Buffs">Her active enchantments.</param>
public readonly record struct QuestTrapRead(uint Health, uint HealthMax, uint Mana, uint ManaMax, int Buffs)
{
    /// <summary>The read as the log writes it.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"health {Health}/{HealthMax}, mana {Mana}/{ManaMax}, {Buffs} enchantments");
}

/// <summary>
/// The stops after a trap plate on a step's walk (docs/session.md section 218, "Trap plates"): the step names the plates its walk crosses and the stop the route check prices after each (<see cref="QuestStep.Traps"/>). A plate's
/// effect is read in her state, never guessed from where she stands: against her read when the walk began (or after the last stop), a heal is due when her health fell, a mana stop when her mana fell under the walk's line
/// (docs/autopilot-rules.md, "No top-off above 75%"), and a rebuff when an enchantment she held is gone. Each named stop is taken at most as often as the step names it, so the walk's stops are bounded.
/// </summary>
public static class QuestTrapStops
{
    /// <summary>The share of her maximum mana under which a walk stops for its mana (docs/autopilot-rules.md, "No top-off above 75%").</summary>
    public const int ManaLinePercent = 75;

    /// <summary>The stop due now, or null: the first named stop, in the order heal, mana, rebuff, that her read shows and that has not been taken as often as the step names it.</summary>
    /// <param name="traps">The step's plates.</param>
    /// <param name="taken">How often each stop has been taken on this step.</param>
    /// <param name="before">Her read when the walk began, or after the last stop.</param>
    /// <param name="now">Her read now.</param>
    /// <param name="why">The reading in words.</param>
    public static QuestTrapStop? Due(IReadOnlyList<QuestTrap> traps, IReadOnlyDictionary<QuestTrapStop, int> taken, QuestTrapRead before, QuestTrapRead now, out string why)
    {
        ArgumentNullException.ThrowIfNull(traps);
        ArgumentNullException.ThrowIfNull(taken);
        var c = CultureInfo.InvariantCulture;
        foreach (var stop in new[] { QuestTrapStop.Heal, QuestTrapStop.Mana, QuestTrapStop.Rebuff })
        {
            var named = traps.Count(t => t.Stop == stop);
            if (named == 0 || taken.GetValueOrDefault(stop) >= named)
            {
                continue;
            }

            var plates = string.Join(", ", traps.Where(t => t.Stop == stop).Select(t => string.Create(c, $"{t.Name} 0x{t.Plate:X8}")));
            var shown = stop switch
            {
                QuestTrapStop.Heal => now.Health < before.Health && now.Health < now.HealthMax,
                QuestTrapStop.Mana => now.Mana < before.Mana && (ulong)now.Mana * 100 < (ulong)now.ManaMax * ManaLinePercent,
                _ => now.Buffs < before.Buffs,
            };
            if (shown)
            {
                why = string.Create(c, $"{stop.ToString().ToLowerInvariant()} after a plate of the walk ({plates}): {before} when the walk began, {now} now");
                return stop;
            }
        }

        why = string.Create(c, $"no plate's effect shows: {now}");
        return null;
    }
}
