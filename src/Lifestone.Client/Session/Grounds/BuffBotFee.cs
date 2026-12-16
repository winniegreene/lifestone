using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.ServerTools;

namespace Lifestone.Client.Session.Grounds;

/// <summary>The keep a buy of the fee's ware reads (<see cref="BuffBotFee.KeepNow"/>), with the numbers behind it.</summary>
/// <param name="Keep">The keep: <see cref="BuffBotFee.BaseKeep"/> or <see cref="BuffBotFee.RichKeep"/>.</param>
/// <param name="Spare">Her spare money: the purse less the coin floor and every reserve.</param>
/// <param name="Test">What the spare must reach for the larger keep.</param>
/// <param name="Budget">The most a buy of the ware may spend: the purse less the coin floor and the villa's reserve.</param>
/// <param name="Why">The reading in words, with every number.</param>
public sealed record FeeKeep(int Keep, long Spare, long Test, long Budget, string Why);

/// <summary>
/// D138 (m6-plan.md; the owner, 2026-11-14): the buff bot's fee as a supply line. From <see cref="BuffBotWire.FeeLevel"/> a round at the bot costs one credit, one <see cref="BuffBotWire.FeeName"/> handed to it, so a
/// climber at or over that level carries them whatever her ground: every ground's town stock holds a line of the fee's ware (<see cref="With"/>), bought where it is sold on a way out, and the line asks for the ware from the
/// fee's level whatever her spellbook (<see cref="NeedWhy"/>).
/// </summary>
/// <remarks>
/// <para><b>Its trip line, from the stop's own rule.</b> The stop at the bot is made at home whenever a line of the bot's has under <see cref="BuffBotRule.RenewUnderSeconds"/> left of its hour, so at most once each
/// 3600 - 2700 = 900 s: <see cref="StopsPerHour"/> = 4 stops an hour, a scarab each. The trip line is an hour of stops (<see cref="TripUnder"/> = 4). Her own level VII casts burn the same ware, and no rate of that
/// burn an hour is measured apart from the fee's gives: <c>TODO(m6-fee-own-burn)</c>, logged where the trip line is read (<see cref="OwnBurnTodo"/>).</para>
/// <para><b>Its keep: the owner's ruling of 2026-11-23, she carries a lot of Platinum Scarabs.</b> The keep is <see cref="BaseKeep"/>, and <see cref="RichKeep"/> while her spare money covers the extra scarabs
/// <see cref="RichCover"/> times over (<see cref="KeepNow"/>, read at each buy by <see cref="KeepFor"/>). A visit buys at most one <see cref="Lot"/> toward it (<see cref="LotOf"/>).</para>
/// <para><b>Where it is bought.</b> A ground that names the ware already keeps it: a home stock line (the dens carry 100) covers the fee as it is; a town stock line (the Holding's at Uziz) is merged, the larger keep and
/// trip line of the two, and asks from the fee's level as well as for her book. Any other ground gets a line at the catalog's cheapest seller of the ware (<see cref="ScrivenerCatalog.ScarabSellers"/>, ties in the
/// catalog's order, never a home vendor or one in the home town): Archmage Sammam al-Ashiz of Uziz, 15,500 pyreals (SellPrice 1.55 x Value 10,000). It is bought on a way out that passes Uziz's door
/// (<c>RungChangeStation</c>'s town stock), and by the bot's stop itself, which makes the stop at his counter by the Town Network when the bot holds no credit of hers and she holds under the trip line
/// (<c>BuffBotStation</c>, through <c>IBotStopOwner.FeeStop</c>; docs/session.md section 69).</para>
/// </remarks>
public static class BuffBotFee
{
    /// <summary>The ware's burden (weenie 8897, PropertyInt 5, in the pinned world SQL v0.9.296; the Holding's line).</summary>
    public const int Burden = 4;

    /// <summary>
    /// The owner's ruling of 2026-11-23 (she carries a lot of Platinum Scarabs): the keep while the larger one is not easily affordable. It is the dens' home stock line of the ware, the stack's limit
    /// (MaxStackSize 100; <c>black-spawn-den-aluvian.json</c>, its <c>sources.supplies</c>).
    /// </summary>
    public const int BaseKeep = 100;

    /// <summary>The owner's ruling of 2026-11-23: the keep once her spare money covers the extra scarabs <see cref="RichCover"/> times over.</summary>
    public const int RichKeep = 250;

    /// <summary>The owner's ruling of 2026-11-23: the times over her spare money must cover the extra scarabs of <see cref="RichKeep"/> for that keep: twice.</summary>
    public const int RichCover = 2;

    /// <summary>
    /// The owner's ruling of 2026-11-23: the most one visit to the ware's seller buys, one lot, about six hours of the bot's rounds at <see cref="StopsPerHour"/>. She reaches the keep over many visits, never in one purchase.
    /// </summary>
    public const int Lot = 25;

    /// <summary>The count a visit buys toward <paramref name="keep"/> while she holds <paramref name="held"/>: the keep less what she holds, at most one <see cref="Lot"/>.</summary>
    /// <param name="keep">The keep a buy reads (<see cref="KeepFor"/>).</param>
    /// <param name="held">The ware held.</param>
    public static int LotOf(int keep, int held) => Math.Clamp(keep - held, 0, Lot);

    /// <summary>The loud name of the trip line's missing term: her own level VII burn of the ware an hour, not measured apart from the fee's gives.</summary>
    public const string OwnBurnTodo = "TODO(m6-fee-own-burn)";

    /// <summary>The most stops at the bot an hour: one each time a line falls under <see cref="BuffBotRule.RenewUnderSeconds"/> of its hour.</summary>
    public static int StopsPerHour { get; } = (int)Math.Ceiling(BuffBotRule.HourSeconds / (BuffBotRule.HourSeconds - BuffBotRule.RenewUnderSeconds));

    /// <summary>The line's trip line: an hour of stops.</summary>
    public static int TripUnder { get; } = StopsPerHour;

    /// <summary>The line's keep as the profile carries it (<see cref="BaseKeep"/>); the keep a buy reads is <see cref="KeepFor"/>'s.</summary>
    public static int Keep => BaseKeep;

    /// <summary>
    /// The keep from plain numbers. Her spare money is the purse less the coin floor and every reserve; while it covers the <see cref="RichKeep"/> less <see cref="BaseKeep"/> extra
    /// scarabs at <paramref name="price"/> <see cref="RichCover"/> times over, the keep is <see cref="RichKeep"/>, else <see cref="BaseKeep"/>.
    /// </summary>
    /// <param name="price">The ware's price at the line's vendor.</param>
    /// <param name="purse">The coin and the faces of the trade notes held.</param>
    /// <param name="coinFloor">The coin the trips keep as coin (<see cref="CoinFloat"/>).</param>
    /// <param name="reserve">Every reserve: the every-spell rule's, the villa's among it, with the fee's term at one <see cref="Lot"/>.</param>
    /// <param name="villa">The villa's part of <paramref name="reserve"/>: a buy of the ware never spends into it (<see cref="FeeKeep.Budget"/>).</param>
    public static FeeKeep KeepNow(long price, long purse, long coinFloor, long reserve, long villa)
    {
        var c = CultureInfo.InvariantCulture;
        var floor = Math.Max(0, coinFloor);
        var test = (long)RichCover * (RichKeep - BaseKeep) * Math.Max(0, price);
        var spare = Math.Max(0, purse - floor - Math.Max(0, reserve));
        var rich = price > 0 && spare >= test;
        var keep = rich ? RichKeep : BaseKeep;
        var budget = Math.Max(0, purse - floor - Math.Max(0, villa));
        var why = price <= 0
            ? string.Create(c, $"keep {keep}: the ware has no price on this ground, so the larger keep is not judged (the owner's ruling of 2026-11-23)")
            : string.Create(c, $"keep {keep}: her spare money {spare} (the purse {purse} less the coin floor {floor} and the reserves {Math.Max(0, reserve)}) {(rich ? "covers" : "is under")} {test}, {RichCover} times the {RichKeep - BaseKeep} more at {price} (the owner's ruling of 2026-11-23); a buy spends at most {budget}, the purse less the coin floor and the villa's {Math.Max(0, villa)}");
        return new FeeKeep(keep, spare, test, budget, why);
    }

    /// <summary>
    /// The keep a buy of the fee's ware reads now (<see cref="KeepNow"/> on the live state): the ware's price on <paramref name="ground"/>, the purse (<see cref="Quartermaster.PurseView.EverythingHeldUnreadAsZero"/>), the coin floor
    /// (<see cref="CoinFloat"/>: the trip's own spend, the fee's ware left out) and the every-spell reserve with the fee's term at one <see cref="Lot"/> (<see cref="EverySpellPlan.ReserveOf"/>, the villa's among it).
    /// </summary>
    /// <param name="ground">The ground.</param>
    /// <param name="state">The read model.</param>
    /// <param name="facts">The run's facts (the bot, the villa).</param>
    /// <param name="spells">The spell table (the stamina dance's read of the drinks), or null.</param>
    public static FeeKeep KeepFor(HuntingGround ground, GameState state, JourneyFacts facts, IReadOnlyDictionary<uint, Lifestone.Data.Magic.SpellInfo>? spells)
    {
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(facts);
        var price = ground.TownStock.FirstOrDefault(l => l.Wcid == BuffBotWire.FeeWcid)?.Price ?? ground.PriceOf(BuffBotWire.FeeWcid) ?? 0;
        var level = state.Self.Qualities.Level;
        var scratch = new List<uint>();
        var floor = CoinFloat.Of(CoinFloat.Spend(ground, w => GearInventory.CountOf(state, scratch, w), FociComponents.AllFociHeld(w => Quartermaster.SaleContext.HoldsFocus(state, w)), out _, out _, level, state));
        var ditched = spells is not null && DrinkDitch.Now(state, spells, out _);
        var reserve = EverySpellPlan.ReserveOf(ground, level, facts.BuffBotOn?.Invoke() ?? false, facts.EverySpellVilla, state.HouseStatus, 0, "none at the fee's keep", ditched, potions: state.OwnerFigures.Potions);
        return KeepNow(price, Quartermaster.PurseView.EverythingHeldUnreadAsZero(state), floor, reserve.Total, reserve.Villa);
    }

    /// <summary>The ground's town stock with the fee's line in it (see the class).</summary>
    /// <param name="lines">The profile's town stock.</param>
    /// <param name="supplies">The profile's supplies.</param>
    /// <param name="homeTown">The ground's home town.</param>
    /// <param name="homeVendors">The ground's home vendors.</param>
    /// <param name="catalog">The scrivener catalog (its scarab sellers).</param>
    public static IReadOnlyList<TownStockLine> With(IReadOnlyList<TownStockLine> lines, GroundSupplies supplies, string homeTown, IReadOnlyList<GroundVendor> homeVendors, ScrivenerCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(supplies);
        ArgumentNullException.ThrowIfNull(homeVendors);
        ArgumentNullException.ThrowIfNull(catalog);
        if (supplies.StockOf(BuffBotWire.FeeWcid) is not null)
        {
            return lines; // a home stock line keeps the ware already
        }

        var merged = new List<TownStockLine>(lines.Count + 1);
        var found = false;
        foreach (var line in lines)
        {
            if (line.Wcid == BuffBotWire.FeeWcid)
            {
                found = true;
                merged.Add(line with { Keep = Math.Max(line.Keep, Keep), TripUnder = Math.Max(line.TripUnder, TripUnder), FeeFromLevel = BuffBotWire.FeeLevel, FeeOnly = false });
            }
            else
            {
                merged.Add(line);
            }
        }

        if (!found && LineAt(catalog, homeTown, homeVendors) is { } fee)
        {
            merged.Add(fee);
        }

        return merged;
    }

    /// <summary>The fee's line at the cheapest seller of the ware away from home, or null when the catalog lists none.</summary>
    /// <param name="catalog">The scrivener catalog.</param>
    /// <param name="homeTown">The home town.</param>
    /// <param name="homeVendors">The home vendors.</param>
    public static TownStockLine? LineAt(ScrivenerCatalog catalog, string homeTown, IReadOnlyList<GroundVendor> homeVendors)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(homeVendors);
        TownStockLine? best = null;
        foreach (var seller in catalog.ScarabSellersOf(BuffBotWire.FeeWcid))
        {
            if (homeVendors.Any(v => v.Wcid == seller.Wcid) || seller.SaleOf(BuffBotWire.FeeWcid) is not { } sale)
            {
                continue;
            }

            var price = seller.PriceOf(sale.Value);
            foreach (var place in seller.Places)
            {
                if (string.Equals(place.Town, homeTown, StringComparison.Ordinal) || (best is not null && best.Price <= price))
                {
                    continue;
                }

                var vendor = new GroundVendor(seller.Name, seller.Wcid, place.Guid, place.Cell, place.Point, place.Cell, null, 0, [new VendorWare(BuffBotWire.FeeWcid, BuffBotWire.FeeName, price)]);
                best = new TownStockLine(BuffBotWire.FeeWcid, BuffBotWire.FeeName, Keep, TripUnder, price, Burden, place.Town, vendor) { FeeFromLevel = BuffBotWire.FeeLevel, FeeOnly = true };
            }
        }

        return best;
    }

    /// <summary>
    /// Why the fee does not ask for the ware of <paramref name="line"/> at <paramref name="level"/> (the token and the words), or null when it does or does not decide. A fee line asks from its level, whatever the book;
    /// under it the fee's own line is not needed (<c>under-fee</c>: a round is free), and a merged line falls back to its book's rule.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <param name="level">Her level.</param>
    /// <param name="decided">True when the fee decided (needed, or the fee's own line under its level).</param>
    public static (string Token, string Why)? NeedWhy(TownStockLine line, int level, out bool decided)
    {
        ArgumentNullException.ThrowIfNull(line);
        decided = false;
        if (line.FeeFromLevel is not { } fee)
        {
            return null;
        }

        if (level >= fee)
        {
            decided = true;
            return null;
        }

        if (!line.FeeOnly)
        {
            return null;
        }

        decided = true;
        return ("under-fee", string.Create(CultureInfo.InvariantCulture, $"level {level} is under the buff bot's fee level {fee}: a round is free, so no {line.Name} is carried for it"));
    }
}
