using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.CharacterCreation;

namespace Lifestone.Client.Session.BuffBot;

/// <summary>One item the bot holds, as its kit step reads it.</summary>
/// <param name="Guid">The item.</param>
/// <param name="Wcid">Its weenie.</param>
/// <param name="Stack">Its stack (1 for an item that does not stack).</param>
/// <param name="Wielded">True when it is worn or wielded.</param>
/// <param name="Container">The container it is in (the bot itself for the main pack; 0 when wielded).</param>
/// <param name="ValidLocations">Where it may be worn (ACE's ValidLocations, an EquipMask), 0 when nowhere.</param>
/// <param name="SidePack">True for what sits in the main pack's pack slots, not its item slots: a side pack, or a focus (RequiresBackpackSlot: the read model lists both as the side packs).</param>
/// <param name="MaxStack">Its weenie's MaxStackSize (PropertyInt 11), 0 when it does not stack or the read model has none.</param>
public readonly record struct BotHeld(uint Guid, uint Wcid, int Stack, bool Wielded, uint Container, uint ValidLocations, bool SidePack = false, int MaxStack = 0);

/// <summary>One stat as the bot holds it: its ranks, the experience spent on them, and whether the skill is untrained.</summary>
/// <param name="Ranks">The ranks raised.</param>
/// <param name="Spent">The experience spent on them.</param>
/// <param name="Untrained">True for a skill under trained (it cannot be raised).</param>
public readonly record struct BotStat(int Ranks, uint Spent, bool Untrained);

/// <summary>The bot as its kit step reads it, from the read model.</summary>
/// <param name="Self">The bot's own object id (its main pack's container id).</param>
/// <param name="AvailableXp">The experience it holds unspent.</param>
/// <param name="Stats">Each raise's stat, by <see cref="BotRaise.Kind"/> and <see cref="BotRaise.Id"/>; a stat missing from the description is absent.</param>
/// <param name="Known">The spells in its book.</param>
/// <param name="Held">Everything it holds.</param>
/// <param name="Options1">Its first character option word.</param>
/// <param name="Banked">The items the bank's notebook holds for players (<see cref="BotBank"/>): they stay in the main pack; null or empty when there are none.</param>
public sealed record BotKitSnapshot(uint Self, long AvailableXp, IReadOnlyDictionary<(BotRaiseKind Kind, uint Id), BotStat> Stats, IReadOnlySet<uint> Known, IReadOnlyList<BotHeld> Held, uint Options1, IReadOnlySet<uint>? Banked = null);

/// <summary>What the kit step does next.</summary>
public enum BotKitStepKind
{
    /// <summary>Ask the mod's <c>xp</c> verb for <see cref="BotKitStep.Amount"/>.</summary>
    Xp,

    /// <summary>Spend <see cref="BotKitStep.Amount"/> on <see cref="BotKitStep.Raise"/>.</summary>
    Raise,

    /// <summary>Teach <see cref="BotKitStep.Spells"/> (the mod's <c>spell learn</c>).</summary>
    Learn,

    /// <summary>Ask the mod's <c>item</c> verb for <see cref="BotKitStep.Wcid"/>, a stack of <see cref="BotKitStep.Amount"/> (the verb clamps it to the weenie's most).</summary>
    Spawn,

    /// <summary>Wear <see cref="BotKitStep.Item"/> where <see cref="BotKitStep.Mask"/> allows.</summary>
    Wield,

    /// <summary>Move <see cref="BotKitStep.Item"/> into the side pack <see cref="BotKitStep.Container"/>.</summary>
    Pack,

    /// <summary>Merge <see cref="BotKitStep.Amount"/> of <see cref="BotKitStep.Item"/> onto <see cref="BotKitStep.Container"/>, a stack of the same weenie in the side pack: a top-up takes no new slot.</summary>
    Merge,

    /// <summary>Set the first option word to <see cref="BotKitStep.Mask"/> (the allow-gives bit on).</summary>
    AllowGive,

    /// <summary>The kit is whole.</summary>
    Done,

    /// <summary>The kit cannot go on: <see cref="BotKitStep.Label"/> says why.</summary>
    Fault,
}

/// <summary>One step of the kit, and its line for the log.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Label">What it does, with its numbers.</param>
/// <param name="Amount">The experience (an <see cref="BotKitStepKind.Xp"/> or a <see cref="BotKitStepKind.Raise"/>) or the stack (a <see cref="BotKitStepKind.Spawn"/>).</param>
/// <param name="Raise">The raise.</param>
/// <param name="Spells">The spells to teach.</param>
/// <param name="Wcid">The weenie to spawn.</param>
/// <param name="Item">The item to wear or move.</param>
/// <param name="Container">The side pack, or the stack a <see cref="BotKitStepKind.Merge"/> goes onto.</param>
/// <param name="Mask">The wear's mask, or the new option word.</param>
public sealed record BotKitStep(BotKitStepKind Kind, string Label, long Amount = 0, BotRaise? Raise = null, IReadOnlyList<uint>? Spells = null, uint Wcid = 0, uint Item = 0, uint Container = 0, uint Mask = 0);

/// <summary>
/// M6 item 17 R2: the real bot's kit, one step at a time, from what it holds now (check, act, check: the scenario sends the step, waits for its outcome, reads the bot again and asks for the next). Each step is asked only while
/// still needed, so a whole kit is only verified and a half-made one gets the rest, in order: the experience the raises still cost, the raises, the spells, the items, the wear, its materials into its side pack, the
/// allow-gives option. Pure, so <c>BotKitStepsTests</c> runs it. Its main pack is the bank (D141): the side pack takes its own materials and everything else in the main pack that is not banked (the creation's letter,
/// training wand, food and tokens among them), so the bank has every slot.
/// </summary>
public static class BotKitSteps
{
    /// <summary>The first character option word's allow-gives bit (retail's option table, <c>PlayerOptionTable</c>: AllowGive, word 1, 0x40).</summary>
    public const uint AllowGiveOption = 0x40;

    /// <summary>The step to send now.</summary>
    /// <param name="plan">The kit.</param>
    /// <param name="xp">The dat's XpTable.</param>
    /// <param name="bot">The bot as it holds now.</param>
    public static BotKitStep Next(BotKitPlan plan, XpTableData xp, BotKitSnapshot bot)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(xp);
        ArgumentNullException.ThrowIfNull(bot);
        var c = CultureInfo.InvariantCulture;

        // The experience the raises still cost, then each raise in order.
        long still = 0;
        BotKitStep? raise = null;
        foreach (var r in plan.Raises)
        {
            if (!bot.Stats.TryGetValue((r.Kind, r.Id), out var stat))
            {
                return new(BotKitStepKind.Fault, $"{r.Name} is not in the character's description");
            }

            if (stat.Ranks >= r.Ranks)
            {
                continue;
            }

            if (stat.Untrained)
            {
                return new(BotKitStepKind.Fault, $"{r.Name} is untrained, so it cannot be raised: the creation did not buy it");
            }

            var cost = (long)Target(r).XpRemaining(xp, stat.Spent);
            if (cost <= 0 || cost > uint.MaxValue)
            {
                return new(BotKitStepKind.Fault, string.Create(c, $"{r.Name}: {stat.Ranks} of {r.Ranks} ranks but {cost:N0} experience still to spend (the read model and the XpTable disagree)"));
            }

            still += cost;
            raise ??= new(BotKitStepKind.Raise, string.Create(c, $"raise {r.Name} {stat.Ranks} -> {r.Ranks} for {cost:N0} experience"), cost, r);
        }

        if (still > bot.AvailableXp)
        {
            var ask = still - bot.AvailableXp;
            return new(BotKitStepKind.Xp, string.Create(c, $"xp {ask:N0} (the raises still cost {still:N0}, it holds {bot.AvailableXp:N0} unspent)"), ask);
        }

        if (raise is not null)
        {
            return raise;
        }

        var unknown = plan.Spells.Where(id => !bot.Known.Contains(id)).Take(PlayerTools.MaxSpellIds).ToArray();
        if (unknown.Length > 0)
        {
            return new(BotKitStepKind.Learn, string.Create(c, $"learn {unknown.Length} spell(s) of {plan.Spells.Count} ({plan.Spells.Count(bot.Known.Contains)} known)"), Spells: unknown);
        }

        foreach (var grant in plan.Items)
        {
            var held = bot.Held.Where(h => h.Wcid == grant.Wcid).Sum(h => h.Stack);
            if (held < grant.Count)
            {
                return new(BotKitStepKind.Spawn, string.Create(c, $"item {grant.Wcid} ({grant.What}): holds {held} of {grant.Count}, asks {grant.Count - held}"), grant.Count - held, Wcid: grant.Wcid);
            }
        }

        foreach (var wcid in plan.Items.Where(i => !i.Own && i.Wcid != BotKit.PackWcid).Select(i => i.Wcid))
        {
            if (bot.Held.Any(h => h.Wcid == wcid && h.Wielded))
            {
                continue;
            }

            var piece = bot.Held.First(h => h.Wcid == wcid);
            if (piece.ValidLocations == 0)
            {
                return new(BotKitStepKind.Fault, string.Create(c, $"the worn piece {wcid} (0x{piece.Guid:X8}) has no place it may be worn"));
            }

            return new(BotKitStepKind.Wield, string.Create(c, $"wear {wcid} (0x{piece.Guid:X8})"), Item: piece.Guid, Mask: piece.ValidLocations);
        }

        var pack = bot.Held.FirstOrDefault(h => h.Wcid == BotKit.PackWcid && h.SidePack);
        if (pack.Guid == 0)
        {
            return new(BotKitStepKind.Fault, $"it holds no side pack {BotKit.PackWcid} for its materials, so its main pack cannot be the bank");
        }

        var own = plan.Items.Where(i => i.Own).Select(i => i.Wcid).ToHashSet();
        var banked = bot.Banked ?? new HashSet<uint>();
        foreach (var h in bot.Held.Where(h => !h.Wielded && !h.SidePack && h.Container != pack.Guid && !banked.Contains(h.Guid) && (own.Contains(h.Wcid) || h.Container == bot.Self)))
        {
            var why = own.Contains(h.Wcid) ? "its own material" : "not banked";
            var onto = bot.Held.FirstOrDefault(t => t.Container == pack.Guid && t.Wcid == h.Wcid && t.Guid != h.Guid && t.MaxStack > t.Stack);
            if (onto.Guid != 0)
            {
                // A full side pack refuses a new stack with no reason (ACE gives WeenieError 0 for most refusals): the 997 tapers of Koji's top-up on 2026-11-24, his side pack at 24 of 24 items.
                var amount = Math.Min(h.Stack, onto.MaxStack - onto.Stack);
                return new(BotKitStepKind.Merge, string.Create(c, $"merge {amount} of {h.Wcid} (0x{h.Guid:X8}, {h.Stack}, {why}) onto its stack 0x{onto.Guid:X8} ({onto.Stack} of {onto.MaxStack}) in its side pack: its main pack is the bank"), amount, Item: h.Guid, Container: onto.Guid);
            }

            return new(BotKitStepKind.Pack, string.Create(c, $"move {h.Wcid} (0x{h.Guid:X8}, {h.Stack}, {why}) to its side pack 0x{pack.Guid:X8}: its main pack is the bank"), Item: h.Guid, Container: pack.Guid);
        }

        if ((bot.Options1 & AllowGiveOption) == 0)
        {
            return new(BotKitStepKind.AllowGive, string.Create(c, $"allow gives (options 0x{bot.Options1:X8} -> 0x{bot.Options1 | AllowGiveOption:X8})"), Mask: bot.Options1 | AllowGiveOption);
        }

        return new(BotKitStepKind.Done, string.Create(c, $"the kit is whole: {plan.Raises.Count} raises at their top ranks, {plan.Spells.Count} spells, {plan.Items.Count} item lines, gives allowed"));
    }

    /// <summary>The raise as the build's stat target (<see cref="StatTarget.XpRemaining"/> prices it).</summary>
    /// <param name="raise">The raise.</param>
    public static StatTarget Target(BotRaise raise)
    {
        ArgumentNullException.ThrowIfNull(raise);
        return new StatTarget(
            raise.Kind switch { BotRaiseKind.Attribute => MageStatKind.Attribute, BotRaiseKind.Vital => MageStatKind.Vital, _ => MageStatKind.Skill },
            raise.Id,
            raise.Name,
            raise.Specialized,
            raise.Ranks);
    }
}
