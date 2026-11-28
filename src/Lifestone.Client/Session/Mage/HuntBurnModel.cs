using System.Globalization;
using DatReaderWriter.Enums;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Mage;

/// <summary>One kind of creature the hunt kills, as the model reads it (<see cref="HuntBurnModel.PerCorpse"/>).</summary>
/// <param name="Name">The creature's name.</param>
/// <param name="Slots">Its spawn slots the hunt's walk reaches.</param>
/// <param name="Bolt">The bolt she casts at it.</param>
/// <param name="CastsAKill">The casts a kill.</param>
/// <param name="BurnACast">The mean count of the ware one cast burns.</param>
public sealed record HuntBurnKind(string Name, int Slots, string Bolt, double CastsAKill, double BurnACast);

/// <summary>
/// What a looted carrier corpse costs her of a spell component before she has hunted the ground (docs/session.md section 131, "The hunt's stock"): the bolts at the carrier and at the other kinds the hunt's walk reaches, each
/// kind by the line that hits it hardest from her book (<see cref="CastElement.BestOn"/>), the casts a kill of the crossing's kill model (<see cref="ApproachCost.BoltKill"/>) and the component a cast burns on the foci
/// formula (<see cref="GearCasts.FociBurnPerCast"/>). The other kinds count by their spawn slots against the carrier's.
/// <para>Not in it, named <see cref="OtherCasts"/>: her heals, drains, openers and rebuffs in the hunt, and the carriers she kills and cannot loot. Her own measure replaces the model once a hunt has made one
/// (<see cref="HuntStockMemory.Measured"/>).</para>
/// </summary>
public static class HuntBurnModel
{
    /// <summary>The casts and corpses the model does not count.</summary>
    public const string OtherCasts = "TODO(m6-hunt-stock-other-casts)";

    /// <summary>The spawn slots of <paramref name="wcid"/> on <paramref name="ground"/> that lie in a cell the walk reaches (<see cref="HuntingGround.IsWalkable"/>).</summary>
    /// <param name="ground">The ground.</param>
    /// <param name="wcid">The creature.</param>
    public static int SlotsReached(HuntingGround ground, uint wcid)
    {
        ArgumentNullException.ThrowIfNull(ground);
        var n = 0;
        foreach (var slot in ground.Respawn.Slots)
        {
            if (slot.Wcid == wcid && ground.IsWalkable(slot.Cell))
            {
                n++;
            }
        }

        return n;
    }

    /// <summary>The ware a looted carrier corpse costs from the kinds' numbers: each kind's slots over the carrier's, times its casts a kill and the ware a cast burns.</summary>
    /// <param name="carrierSlots">The carrier's slots the walk reaches (at least 1).</param>
    /// <param name="kinds">The kinds the hunt kills, the carrier among them.</param>
    public static double PerCorpse(int carrierSlots, IReadOnlyList<HuntBurnKind> kinds)
    {
        ArgumentNullException.ThrowIfNull(kinds);
        var per = 0.0;
        foreach (var kind in kinds)
        {
            per += (double)kind.Slots / Math.Max(1, carrierSlots) * kind.CastsAKill * kind.BurnACast;
        }

        return per;
    }

    /// <summary>The model for her as she stands, or null with <paramref name="why"/> when a part of it cannot be read (the caller keeps today's stock and says so).</summary>
    /// <param name="state">The session's read model: her War Magic, her book, the caster in her hands, the War focus.</param>
    /// <param name="ground">The hunt's ground: its targets' health and Magic Defense, its spawn slots.</param>
    /// <param name="carrier">The carrier the need is sized on.</param>
    /// <param name="spells">The SpellTable's spells.</param>
    /// <param name="componentId">The ware's component id in the dat's table.</param>
    /// <param name="wareName">The ware's name.</param>
    /// <param name="jobChance">The chance the job's fight casts at, read while no fight has stated its own on the ground.</param>
    /// <param name="why">Why there is no model.</param>
    public static HuntBurn? Of(GameState state, HuntingGround ground, QuestCarrier carrier, IReadOnlyDictionary<uint, SpellInfo> spells, uint componentId, string wareName, double jobChance, out string why)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(carrier);
        ArgumentNullException.ThrowIfNull(spells);
        var c = CultureInfo.InvariantCulture;
        if (!GearCasts.TryCurrentSkill(state.Self.Qualities, MageTemplate.WarMagic, out var war, out var noWar))
        {
            why = "her War Magic is not read: " + noWar;
            return null;
        }

        if (!state.Self.Inventory.IsKnown || GearInventory.CountOf(state, [], LevelFloor.FocusOf(MagicSchool.WarMagic)) == 0)
        {
            why = "her pack is not read, or holds no War Magic focus: her bolts would burn the account's formula, which the model does not read";
            return null;
        }

        if (!ground.Targets.Any(t => t.Wcid == carrier.Wcid && t.Role == GroundRole.Target))
        {
            why = $"the profile of {ground.Key} names no target {carrier.Name} ({carrier.Wcid})";
            return null;
        }

        var (chance, cap, stated) = CastElement.For(state).TermsOn(ground.Key, jobChance);
        var carrierSlots = SlotsReached(ground, carrier.Wcid);
        var kinds = new List<HuntBurnKind>();
        var left = new List<string>();
        foreach (var target in ground.Targets)
        {
            var slots = target.Wcid == carrier.Wcid ? Math.Max(1, carrierSlots) : carrierSlots > 0 ? SlotsReached(ground, target.Wcid) : 0;
            if (target.Role != GroundRole.Target || slots == 0)
            {
                continue;
            }

            var isCarrier = target.Wcid == carrier.Wcid;
            if (target.MaxHealth <= 0)
            {
                if (isCarrier)
                {
                    why = $"the profile of {ground.Key} holds no maximum health for {target.Name}";
                    return null;
                }

                left.Add($"{target.Name} (no maximum health in the profile)");
                continue;
            }

            if (CastElement.BestOn(state, target.Wcid, id => spells.TryGetValue(id, out var s) ? s : null, chance, cap) is not { } pick || !spells.TryGetValue(pick.SpellId, out var info) || !WarSpellData.TryGet(pick.SpellId, out var row))
            {
                why = string.Create(c, $"her book holds no bolt line castable at chance {chance:0.##} under level {cap} for {target.Name}");
                return null;
            }

            if (pick.Expected <= 0)
            {
                if (isCarrier)
                {
                    why = $"every bolt line she can cast does nothing to {target.Name}";
                    return null;
                }

                left.Add($"{target.Name} (no line of hers harms it)");
                continue;
            }

            var kill = ApproachCost.BoltKill(info.Name, row, info.Power, info.BaseMana, war, target.MaxHealth, target.MagicDefence, pick.Resist * pick.Caster);
            if (!double.IsFinite(kill.Casts))
            {
                why = $"the kill model gives no count of casts for {target.Name}";
                return null;
            }

            kinds.Add(new HuntBurnKind(target.Name, slots, info.Name, kill.Casts, GearCasts.FociBurnPerCast(info, componentId, war)));
        }

        var per = PerCorpse(carrierSlots, kinds);
        var parts = string.Join("; ", kinds.Select(k => string.Create(c, $"{k.Name} {k.Slots} slot(s), {k.CastsAKill:0.##} casts of {k.Bolt} a kill, {k.BurnACast:0.###} a cast")));
        why = string.Empty;
        return new HuntBurn(per, false, string.Create(
            c,
            $"the model, no hunt measured yet: her War Magic {war}, the fight's chance {chance:0.##} and levels to {cap} ({(stated ? "stated by the fight there" : "the job's, no fight there yet")}); {parts}{(carrierSlots == 0 ? "; the ground's spawn data places no carrier on the walk, so the carrier alone is counted" : string.Empty)}{(left.Count == 0 ? string.Empty : "; left out: " + string.Join(", ", left))}; casts a kill by ApproachCost.BoltKill, the burn by ACE Spell.TryBurnComponents (ComponentLoss x CDM x Power / skill a slot); {OtherCasts}: her heals, drains, openers and rebuffs, and carriers killed but not looted, are not counted"));
    }
}
