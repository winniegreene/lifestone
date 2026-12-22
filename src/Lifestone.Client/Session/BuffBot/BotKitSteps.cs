using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.CharacterCreation;
using Lifestone.ServerTools;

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
/// <param name="Capacity">A side pack's item slots (its ItemsCapacity, PropertyInt 6, as the server described it); 0 for anything else, a focus among them, or a side pack described with none.</param>
public readonly record struct BotHeld(uint Guid, uint Wcid, int Stack, bool Wielded, uint Container, uint ValidLocations, bool SidePack = false, int MaxStack = 0, int Capacity = 0);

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
/// <param name="Credits">The skill credits it holds unspent (PropertyInt AvailableSkillCredits).</param>
/// <param name="Ties">Its portal ties as ACE holds them (LinkedPortalOneDID, LinkedPortalTwoDID: the mod's <c>portal ties</c>), or null when unread.</param>
public sealed record BotKitSnapshot(uint Self, long AvailableXp, IReadOnlyDictionary<(BotRaiseKind Kind, uint Id), BotStat> Stats, IReadOnlySet<uint> Known, IReadOnlyList<BotHeld> Held, uint Options1, IReadOnlySet<uint>? Banked = null, int Credits = 0, (uint One, uint Two)? Ties = null);

/// <summary>What the kit step does next.</summary>
public enum BotKitStepKind
{
    /// <summary>Ask the mod's <c>xp</c> verb for <see cref="BotKitStep.Amount"/>.</summary>
    Xp,

    /// <summary>Spend <see cref="BotKitStep.Amount"/> on <see cref="BotKitStep.Raise"/>.</summary>
    Raise,

    /// <summary>Teach <see cref="BotKitStep.Spells"/> (the mod's <c>spell learn</c>).</summary>
    Learn,

    /// <summary>Ask the mod's <c>item</c> verb for <see cref="BotKitStep.Wcid"/>, a stack of <see cref="BotKitStep.Amount"/> (the verb clamps it to the weenie's most). Its own material is asked only up to what its side packs can take.</summary>
    Spawn,

    /// <summary>Wear <see cref="BotKitStep.Item"/> where <see cref="BotKitStep.Mask"/> allows.</summary>
    Wield,

    /// <summary>Move <see cref="BotKitStep.Item"/> into <see cref="BotKitStep.Container"/>, a side pack with a free slot.</summary>
    Pack,

    /// <summary>Merge <see cref="BotKitStep.Amount"/> of <see cref="BotKitStep.Item"/> onto <see cref="BotKitStep.Container"/>, a stack of the same weenie in one of its side packs: a top-up takes no new slot.</summary>
    Merge,

    /// <summary>Set the first option word to <see cref="BotKitStep.Mask"/> (the allow-gives bit on).</summary>
    AllowGive,

    /// <summary>Train <see cref="BotKitStep.Train"/> with its credits.</summary>
    Train,

    /// <summary>Read its portal ties (the mod's <c>portal ties</c>).</summary>
    ReadTies,

    /// <summary>Tie <see cref="BotKitStep.Portal"/>: the mod gives the tie in place, the ties read and checked (<see cref="BotTieRun"/>).</summary>
    Tie,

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
/// <param name="Train">The skill to train.</param>
/// <param name="Portal">The portal to tie.</param>
public sealed record BotKitStep(BotKitStepKind Kind, string Label, long Amount = 0, BotRaise? Raise = null, IReadOnlyList<uint>? Spells = null, uint Wcid = 0, uint Item = 0, uint Container = 0, uint Mask = 0, BotTrain? Train = null, KojiPortal? Portal = null);

/// <summary>
/// M6 item 17 R2: the real bot's kit, one step at a time, from what it holds now (check, act, check: the scenario sends the step, waits for its outcome, reads the bot again and asks for the next). Each step is asked only while
/// still needed, so a whole kit is only verified and a half-made one gets the rest, in order: a skill to train, the experience the raises still cost, the raises, the spells, the items, the wear, its materials into its side packs, the
/// allow-gives option, its portal ties. Pure, so <c>BotKitStepsTests</c> runs it. Its main pack is the bank (D141): its side packs take everything in the main pack that is not banked (its own materials, the creation's letter,
/// training wand, food and tokens among them), so the bank has every slot. docs/session.md section 171 has the placement rule.
/// </summary>
public static class BotKitSteps
{
    /// <summary>The first character option word's allow-gives bit (retail's option table, <c>PlayerOptionTable</c>: AllowGive, word 1, 0x40).</summary>
    public const uint AllowGiveOption = 0x40;

    /// <summary>Only missing kit spells. An existing bot can learn a new line without changing its pack, stats or ties.</summary>
    public static BotKitStep SpellsOnly(BotKitPlan plan, BotKitSnapshot bot)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(bot);
        var unknown = plan.Spells.Where(id => !bot.Known.Contains(id)).Take(PlayerTools.MaxSpellIds).ToArray();
        return unknown.Length == 0
            ? new(BotKitStepKind.Done, "all kit spells known")
            : new(BotKitStepKind.Learn, string.Create(CultureInfo.InvariantCulture, $"learn {unknown.Length} spell(s) of {plan.Spells.Count} ({plan.Spells.Count(bot.Known.Contains)} known)"), Spells: unknown);
    }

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

        // A skill to train with the credits the creation left comes before its raise.
        foreach (var t in plan.Trains)
        {
            if (!bot.Stats.TryGetValue((BotRaiseKind.Skill, t.Skill), out var trained))
            {
                return new(BotKitStepKind.Fault, $"{t.Name} is not in the character's description");
            }

            if (!trained.Untrained)
            {
                continue;
            }

            return bot.Credits >= t.Cost
                ? new(BotKitStepKind.Train, string.Create(c, $"train {t.Name} for {t.Cost} credits ({bot.Credits} unspent)"), t.Cost, Train: t)
                : new(BotKitStepKind.Fault, string.Create(c, $"{t.Name} costs {t.Cost} credits to train and it holds {bot.Credits}"));
        }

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

        var spells = SpellsOnly(plan, bot);
        if (spells.Kind == BotKitStepKind.Learn)
        {
            return spells;
        }

        foreach (var grant in plan.Items)
        {
            var held = bot.Held.Where(h => h.Wcid == grant.Wcid).Sum(h => h.Stack);
            if (held >= grant.Count)
            {
                continue;
            }

            long ask = grant.Count - held;
            var label = string.Create(c, $"item {grant.Wcid} ({grant.What}): holds {held} of {grant.Count}, asks {ask}");
            if (grant.Own)
            {
                // The verb puts a new stack in the main pack while it has room (ItemVerb: ACE TryCreateInInventoryWithNetworking), and the pack step moves it to a side pack: a stack no side pack can take is never made.
                var (free, onto) = Room(plan, bot, grant.Wcid);
                if (free <= 0)
                {
                    if (onto <= 0)
                    {
                        return new(BotKitStepKind.Fault, string.Create(c, $"{label}, but no side pack has room for it: {Packs(bot)}; its main pack is the bank"));
                    }

                    if (onto < ask)
                    {
                        ask = onto;
                        label = string.Create(c, $"item {grant.Wcid} ({grant.What}): holds {held} of {grant.Count}, asks {ask}: its side packs have no free slot, and its stacks there take {onto} more");
                    }
                }
            }

            return new(BotKitStepKind.Spawn, label, ask, Wcid: grant.Wcid);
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

        var waiting = Waiting(bot).FirstOrDefault();
        if (waiting.Guid != 0)
        {
            return PackStep(bot, waiting, plan.Items.Any(i => i.Own && i.Wcid == waiting.Wcid) ? "its own material" : "not banked");
        }

        if ((bot.Options1 & AllowGiveOption) == 0)
        {
            return new(BotKitStepKind.AllowGive, string.Create(c, $"allow gives (options 0x{bot.Options1:X8} -> 0x{bot.Options1 | AllowGiveOption:X8})"), Mask: bot.Options1 | AllowGiveOption);
        }

        // Its portal ties last: they need the spells, the foci and the scarabs above. A tie is given only while ACE's tie of the side names another portal, so a changed setting ties again and an unchanged one never does.
        if (plan.Ties.Count > 0)
        {
            if (bot.Ties is not { } ties)
            {
                return new(BotKitStepKind.ReadTies, string.Create(c, $"read its portal ties ({plan.Ties.Count} set)"));
            }

            foreach (var portal in plan.Ties)
            {
                if (BotPortals.TieMismatch(portal, ties.One, ties.Two) is { } why)
                {
                    return new(BotKitStepKind.Tie, string.Create(c, $"tie the {BuffBotPortalWire.SideWord(portal.Side)} portal to {portal.Name} (weenie {portal.Wcid}): {why}"), Wcid: portal.Wcid, Portal: portal);
                }
            }
        }

        return new(BotKitStepKind.Done, string.Create(c, $"the kit is whole: {plan.Raises.Count} raises at their top ranks, {plan.Spells.Count} spells, {plan.Items.Count} item lines, gives allowed, {plan.Ties.Count} portal tie(s)"));
    }

    /// <summary>
    /// Where one item in the main pack goes (docs/session.md section 171, the pack step; the brain files his own materials by it too, section 172): a merge onto a stack of its weenie with room in any side pack, else a move into a
    /// side pack with a free slot (its Pack first), else a fault naming the packs, before anything is sent.
    /// </summary>
    /// <param name="bot">The bot as it holds now.</param>
    /// <param name="item">The item, in the main pack.</param>
    /// <param name="why">Why it leaves the main pack, for the log.</param>
    public static BotKitStep PackStep(BotKitSnapshot bot, BotHeld item, string why)
    {
        ArgumentNullException.ThrowIfNull(bot);
        var c = CultureInfo.InvariantCulture;

        // A full side pack refuses a new stack with no reason (ACE gives WeenieError 0 for most refusals), so a stack with room in any side pack comes first, then a side pack with a free slot.
        var onto = Stacks(bot, item.Wcid).FirstOrDefault();
        if (onto.Guid != 0)
        {
            var amount = Math.Min(item.Stack, onto.MaxStack - onto.Stack);
            return new(BotKitStepKind.Merge, string.Create(c, $"merge {amount} of {item.Wcid} (0x{item.Guid:X8}, {item.Stack}, {why}) onto its stack 0x{onto.Guid:X8} ({onto.Stack} of {onto.MaxStack}) in its side pack 0x{onto.Container:X8}: its main pack is the bank"), amount, Item: item.Guid, Container: onto.Guid);
        }

        var into = Containers(bot).FirstOrDefault(p => p.Free > 0);
        if (into.Pack.Guid == 0)
        {
            return new(BotKitStepKind.Fault, string.Create(c, $"no side pack has room for {item.Wcid} (0x{item.Guid:X8}, {item.Stack}, {why}): {Packs(bot)}; its main pack is the bank"));
        }

        return new(BotKitStepKind.Pack, string.Create(c, $"move {item.Wcid} (0x{item.Guid:X8}, {item.Stack}, {why}) to its side pack 0x{into.Pack.Guid:X8} ({into.Free} of {into.Pack.Capacity} slots free): its main pack is the bank"), Item: item.Guid, Container: into.Pack.Guid);
    }

    /// <summary>What the pack step moves out of the main pack, in the read model's order: every item there but a side pack, a focus and a banked piece.</summary>
    private static IEnumerable<BotHeld> Waiting(BotKitSnapshot bot)
    {
        var banked = bot.Banked ?? new HashSet<uint>();
        return bot.Held.Where(h => h.Container == bot.Self && !h.Wielded && !h.SidePack && !banked.Contains(h.Guid));
    }

    /// <summary>Its side packs and foci (a focus holds nothing), but a banked one.</summary>
    private static IEnumerable<BotHeld> SidePacks(BotKitSnapshot bot)
    {
        var banked = bot.Banked ?? new HashSet<uint>();
        return bot.Held.Where(p => p.SidePack && !banked.Contains(p.Guid));
    }

    /// <summary>The side packs whose item slots are described, the kit's own Pack first, each with its free slots.</summary>
    private static List<(BotHeld Pack, int Free)> Containers(BotKitSnapshot bot) =>
        [.. SidePacks(bot)
            .Where(p => p.Capacity > 0)
            .OrderBy(p => p.Wcid == BotKit.PackWcid ? 0 : 1)
            .Select(p => (p, Math.Max(0, p.Capacity - bot.Held.Count(i => i.Container == p.Guid))))];

    /// <summary>The stacks of <paramref name="wcid"/> in its side packs that take more, in the read model's order.</summary>
    private static IEnumerable<BotHeld> Stacks(BotKitSnapshot bot, uint wcid)
    {
        var packs = SidePacks(bot).Select(p => p.Guid).ToHashSet();
        return bot.Held.Where(t => t.Wcid == wcid && packs.Contains(t.Container) && t.MaxStack > t.Stack);
    }

    /// <summary>
    /// The room its side packs have for a new stack of <paramref name="wcid"/> once the pack step has placed what already waits in the main pack: the free slots left, and what its stacks of the weenie there still take.
    /// A piece the wear step will put on does not wait for a slot.
    /// </summary>
    private static (int Free, long Onto) Room(BotKitPlan plan, BotKitSnapshot bot, uint wcid)
    {
        long Takes(uint id) => Stacks(bot, id).Sum(t => (long)(t.MaxStack - t.Stack));
        var worn = plan.Items.Where(i => !i.Own && i.Wcid != BotKit.PackWcid).Select(i => i.Wcid).ToHashSet();
        var free = Containers(bot).Sum(p => p.Free);
        var onto = new Dictionary<uint, long>();
        foreach (var w in Waiting(bot))
        {
            if (worn.Contains(w.Wcid) && !bot.Held.Any(x => x.Wcid == w.Wcid && x.Wielded))
            {
                continue;
            }

            var room = onto.TryGetValue(w.Wcid, out var r) ? r : Takes(w.Wcid);
            var merged = Math.Min(w.Stack, room);
            onto[w.Wcid] = room - merged;
            if (w.Stack > merged)
            {
                free--;
            }
        }

        return (free, onto.TryGetValue(wcid, out var left) ? left : Takes(wcid));
    }

    /// <summary>Its side packs for the log: each one's slots used of its capacity.</summary>
    private static string Packs(BotKitSnapshot bot) =>
        string.Join(", ", SidePacks(bot).Where(p => p.Capacity > 0).Select(p => string.Create(CultureInfo.InvariantCulture, $"side pack {p.Wcid} 0x{p.Guid:X8} {bot.Held.Count(i => i.Container == p.Guid)} of {p.Capacity}")))
        is { Length: > 0 } list ? list : "it holds no side pack with its slots described";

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
