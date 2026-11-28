using System.Globalization;
using System.Runtime.CompilerServices;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;

namespace Lifestone.Client.Session.Mage;

/// <summary>Whether the sack's swap is due.</summary>
public enum PackSwapKind
{
    /// <summary>Nothing to swap: no Sack among her side packs, or not every focus held.</summary>
    NotDue,

    /// <summary>Due now, in <see cref="PackSwapPlan.Order"/>.</summary>
    Due,

    /// <summary>Due, but it cannot be done this visit: set aside for one buff cycle.</summary>
    Aside,
}

/// <summary>The order of the swap's steps.</summary>
public enum PackSwapOrder
{
    /// <summary>A container slot is free: the Pack is bought, the Sack's items go into it, then the empty Sack is sold.</summary>
    BuyFirst,

    /// <summary>Every container slot is taken: the Sack's items go to the main pack, the empty Sack is sold, then the Pack is bought; the sort after the buys puts the items to their pack.</summary>
    EmptyFirst,
}

/// <summary>What the swap's plan reads, every part from the live state or the ground's profile.</summary>
/// <param name="AllFoci">True when she holds the focus of every school (<see cref="FociComponents.AllFociHeld"/>).</param>
/// <param name="Packs">Her side packs in column order (<see cref="PackLayout.SidePacks"/>).</param>
/// <param name="ContainerRoom">The container slots free (<see cref="PackLayout.ContainerRoom"/>).</param>
/// <param name="MainFree">The main pack's free slots.</param>
/// <param name="Seller">The home vendor that sells the Pack, or null.</param>
/// <param name="Price">The Pack's price at that vendor, or null.</param>
/// <param name="Purse">The pyreals she can spend.</param>
/// <param name="SackBuyer">The home vendor whose buy mask takes a container, or null (the empty Sack is then dropped).</param>
public readonly record struct PackSwapFacts(bool AllFoci, IReadOnlyList<SidePack> Packs, int ContainerRoom, int MainFree, string? Seller, int? Price, long Purse, string? SackBuyer);

/// <summary>The swap's plan: whether it is due, in which order, the Sack it replaces, and why, for the log and in a player's words.</summary>
/// <param name="Kind">Due, not due, or set aside.</param>
/// <param name="Order">The order of the steps, when due.</param>
/// <param name="Sack">The Sack it replaces, when there is one.</param>
/// <param name="Why">The reason, for the log.</param>
/// <param name="Plain">The reason a set-aside gives the player, or empty.</param>
public sealed record PackSwapPlan(PackSwapKind Kind, PackSwapOrder Order, SidePack? Sack, string Why, string Plain = "");

/// <summary>
/// The ruling in docs/autopilot-rules.md, section "The last Sack becomes a Pack": once she holds every focus her spells burn Prismatic Tapers and the scarabs, so she carries far fewer components, and the Sack among her side
/// packs is swapped for a Pack that looks like the others. Pure over <see cref="PackSwapFacts"/>; the town trip runs the steps (<c>ResupplyRun.PackSwapPass</c>, docs/session.md section 53).
/// </summary>
/// <remarks>
/// The Sack is weenie 166 (ACE's <c>starterGear.json</c>: the gear of the Jump skill); her other side packs are weenie 136 "Pack", bought at home (<see cref="FighterKit.SidePackWcid"/>). Both hold 24 items, weigh 15 and are worth
/// 65; the Pack's setup 0x02000151 and icon 0x06001BAF are the other packs' own, the Sack's are 0x02000181 and 0x0600102C (SELECT of PropertyInt 5, 6, 19 and PropertyDID 1, 8 of weenies 136 and 166, ace_world). A player holds
/// at most 7 side containers, the foci counted (<see cref="GearKit.ContainerCapacity"/>), so with four foci and three packs no slot is free and the Sack is emptied and sold before the Pack is bought. ACE refuses the sale of a
/// container that is not empty (Player_Commerce.cs 285-290 @95ef426d), and pays a sale in new coin stacks that need a free main-pack slot (Player_Commerce.cs 176-191).
/// </remarks>
public static class PackSwap
{
    /// <summary>The Sack: weenie 166 (ace_world; ACE's <c>starterGear.json</c> gives one with the Jump skill).</summary>
    public const uint SackWcid = 166;

    /// <summary>The Pack that replaces it: the side pack she buys (<see cref="FighterKit.SidePackWcid"/>).</summary>
    public const uint PackWcid = FighterKit.SidePackWcid;

    /// <summary>The ItemType a vendor's buy mask must take for a sale of the Sack: Container 0x200.</summary>
    public const uint ContainerType = PackRules.ContainerType;

    /// <summary>The Sack the swap replaces: the lowest Sack in the column, or null.</summary>
    /// <param name="packs">Her side packs in column order.</param>
    public static SidePack? SackOf(IReadOnlyList<SidePack> packs)
    {
        ArgumentNullException.ThrowIfNull(packs);
        for (var i = packs.Count - 1; i >= 0; i--)
        {
            if (packs[i].Wcid == SackWcid)
            {
                return packs[i];
            }
        }

        return null;
    }

    /// <summary>The plan: not due, due in an order, or set aside with its reason.</summary>
    /// <param name="facts">What it reads.</param>
    public static PackSwapPlan Plan(in PackSwapFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts.Packs);
        if (SackOf(facts.Packs) is not { } sack)
        {
            return new(PackSwapKind.NotDue, PackSwapOrder.BuyFirst, null, "no Sack (weenie 166) among her side packs");
        }

        if (!facts.AllFoci)
        {
            return new(PackSwapKind.NotDue, PackSwapOrder.BuyFirst, sack, "not every focus is held: the account formula's components still need the room");
        }

        if (facts.Seller is null || facts.Price is not { } price)
        {
            return new(PackSwapKind.Aside, PackSwapOrder.BuyFirst, sack, Text($"no home vendor sells the Pack (weenie {PackWcid})"), "no shop in town sells a Pack");
        }

        if (facts.Purse < price)
        {
            return new(PackSwapKind.Aside, PackSwapOrder.BuyFirst, sack, Text($"the purse, {Math.Max(0, facts.Purse)} pyreals, does not pay the Pack's {price} at {facts.Seller}"), Text($"she cannot pay the {price} pyreals for a Pack"));
        }

        if (facts.ContainerRoom > 0)
        {
            return new(PackSwapKind.Due, PackSwapOrder.BuyFirst, sack, Text($"every focus held: a Pack from {facts.Seller} for {price} into the free container slot ({facts.ContainerRoom} free), the Sack's {sack.Count} item(s) into it, then the empty Sack {SackGoes(facts)}"));
        }

        var room = sack.Count + (facts.SackBuyer is null ? 0 : 1);
        if (facts.MainFree < room)
        {
            return new(
                PackSwapKind.Aside,
                PackSwapOrder.EmptyFirst,
                sack,
                Text($"no container slot is free, and the main pack's {facts.MainFree} free slot(s) do not take the Sack's {sack.Count} item(s){(facts.SackBuyer is null ? string.Empty : " and the sale's coin")}"),
                Text($"her main pack has no room for the {sack.Count} items in her Sack"));
        }

        return new(PackSwapKind.Due, PackSwapOrder.EmptyFirst, sack, Text($"every focus held, and no container slot is free: the Sack's {sack.Count} item(s) to the main pack, the empty Sack {SackGoes(facts)}, then a Pack from {facts.Seller} for {price}; the sort after the buys puts the items to their pack"));
    }

    private static string SackGoes(in PackSwapFacts facts) => facts.SackBuyer is { } buyer ? "sold to " + buyer : "dropped at home (no home vendor buys a container)";

    /// <summary>The check after: the Sack is gone and one more Pack is in her side column. Null when it holds; else what is wrong.</summary>
    /// <param name="before">Her side packs before the swap.</param>
    /// <param name="after">Her side packs after it.</param>
    /// <param name="sack">The Sack it replaced.</param>
    public static string? CheckAfter(IReadOnlyList<SidePack> before, IReadOnlyList<SidePack> after, uint sack)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        var still = after.Any(p => p.Guid == sack);
        var packsBefore = before.Count(p => p.Wcid == PackWcid);
        var packsAfter = after.Count(p => p.Wcid == PackWcid);
        if (!still && packsAfter == packsBefore + 1)
        {
            return null;
        }

        return Text($"{(still ? "the Sack is still in her side column" : "the Sack is gone")}, and the Packs went {packsBefore} -> {packsAfter} (one more wanted)");
    }

    /// <summary>The facts of the live state (her foci, her side packs and the slots) with the ground's seller, price and buyer.</summary>
    /// <param name="state">The session's read model.</param>
    /// <param name="mainFree">The main pack's free slots.</param>
    /// <param name="seller">The home vendor that sells the Pack, or null.</param>
    /// <param name="price">The Pack's price there, or null.</param>
    /// <param name="purse">The pyreals she can spend.</param>
    /// <param name="sackBuyer">The home vendor whose mask takes a container, or null.</param>
    public static PackSwapFacts Read(GameState state, int mainFree, string? seller, int? price, long purse, string? sackBuyer)
    {
        ArgumentNullException.ThrowIfNull(state);
        var scratch = new List<uint>();
        var all = FociComponents.AllFociHeld(w => GearInventory.CountOf(state, scratch, w) > 0);
        return new PackSwapFacts(all, PackLayout.SidePacks(state), PackLayout.ContainerRoom(state), mainFree, seller, price, purse, sackBuyer);
    }

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}

/// <summary>What the pack moves tell the player, drained by the autopilot into the story (<see cref="AutopilotPlain"/>).</summary>
public enum PackNewsKind
{
    /// <summary>The Sack was swapped for a Pack; the detail is the vendor.</summary>
    Swapped,

    /// <summary>The side column was put back in its order.</summary>
    Ordered,

    /// <summary>The swap was set aside; the detail is the reason in a player's words.</summary>
    Aside,

    /// <summary>The swap's buff cycle has passed: it is tried again.</summary>
    Back,
}

/// <summary>One line of news for the story.</summary>
/// <param name="Kind">What happened.</param>
/// <param name="Detail">Its detail in a player's words.</param>
/// <param name="Minutes">For a set-aside, the whole minutes until it is tried again.</param>
public readonly record struct PackNews(PackNewsKind Kind, string Detail, int Minutes = 0);

/// <summary>
/// One session's memory of the sack's swap: its set-aside for one buff cycle (<see cref="SetAsides.CycleSeconds"/>, docs/session.md section 213.4) and the news the moves leave for the story. The trip and the autopilot read
/// it on the session's one clock.
/// </summary>
public sealed class PackSwapDesk
{
    private static readonly ConditionalWeakTable<GameState, PackSwapDesk> PerSession = new();
    private readonly List<PackNews> _news = [];
    private double _until = double.NegativeInfinity;
    private string? _why;

    private PackSwapDesk()
    {
    }

    /// <summary>The desk of a session, made on first use.</summary>
    /// <param name="state">The session's read model.</param>
    public static PackSwapDesk For(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return PerSession.GetValue(state, static _ => new PackSwapDesk());
    }

    /// <summary>Why the swap is set aside at <paramref name="now"/>, with the minutes left, or null.</summary>
    /// <param name="now">The session clock.</param>
    public string? Standing(double now) => _why is not null && now < _until
        ? string.Create(CultureInfo.InvariantCulture, $"{_why}; set aside for one buff cycle, weighed again in {MinutesLeft(now)} min")
        : null;

    /// <summary>Sets the swap aside for one buff cycle from <paramref name="now"/>, and leaves its news.</summary>
    /// <param name="why">The reason, for the log.</param>
    /// <param name="plain">The reason in a player's words.</param>
    /// <param name="now">The session clock.</param>
    public void SetAside(string why, string plain, double now)
    {
        _why = why ?? throw new ArgumentNullException(nameof(why));
        _until = now + SetAsides.CycleSeconds;
        _news.Add(new PackNews(PackNewsKind.Aside, plain, MinutesLeft(now)));
    }

    /// <summary>Leaves news for the story.</summary>
    /// <param name="news">The news.</param>
    public void Note(PackNews news) => _news.Add(news);

    /// <summary>A set-aside whose buff cycle has passed at <paramref name="now"/> is handed back once, as news, and forgotten; returns its reason, or null.</summary>
    /// <param name="now">The session clock.</param>
    public string? TakeBack(double now)
    {
        if (_why is not { } why || now < _until)
        {
            return null;
        }

        _why = null;
        _news.Add(new PackNews(PackNewsKind.Back, string.Empty));
        return why;
    }

    /// <summary>The news since the last call, each once.</summary>
    public IReadOnlyList<PackNews> TakeNews()
    {
        if (_news.Count == 0)
        {
            return [];
        }

        PackNews[] news = [.. _news];
        _news.Clear();
        return news;
    }

    private int MinutesLeft(double now) => (int)Math.Ceiling(Math.Max(0, _until - now) / 60);
}
