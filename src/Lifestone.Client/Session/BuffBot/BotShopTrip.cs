using System.Globalization;
using System.Numerics;
using Lifestone.Client.Navigation;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;
using Lifestone.Data.World;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.ServerTools;

namespace Lifestone.Client.Session.BuffBot;

/// <summary>A single vendor stop. Recompute the order from the live inventory after walking there.</summary>
internal sealed record BotShopOrder(GroundVendor Vendor, Func<GameState, VendorBuyRequest?> Request, int MaxLines = 1);

/// <summary>
/// Walk from the post to a vendor, buy the requested wares and return even after a refusal. Koji buys tapers from Cindrue
/// (docs/session.md section 176). Wren supplies a pack order for Renald.
/// </summary>
/// <param name="walk">The journey's walker.</param>
/// <param name="post">Its post.</param>
/// <param name="postRange">How near the post the walk back ends, in metres.</param>
/// <param name="log">Where its lines go.</param>
/// <param name="dats">The host's collision data for choosing a clear spot on the shop floor.</param>
internal sealed class BotShopTrip(Func<IGameSessionView, TravelRequest, double, ITravelLeg> walk, TeleportDestination post, double postRange, Action<string> log, DatSet? dats = null) : ScriptLeg("bot-shop", log)
{
    /// <summary>The most one walk may take, in seconds: her stop waits <see cref="BuffBotRule.AwaySeconds"/> for the whole trip, and the shop is about 156 m off.</summary>
    public const double WalkSeconds = 180;

    /// <summary>The seconds the vendor may take to be in view, and then her shop to open.</summary>
    public const double ShopSeconds = 15;

    private ITravelLeg? _leg;

    // By default Koji restocks tapers. Wren uses the same round trip for her own packs.
    internal BotShopOrder? Order { get; init; }

    /// <summary>The number of items the server confirmed bought.</summary>
    public int Bought { get; private set; }

    private string _ware = BuffBotWire.TaperName;

    /// <summary>The trip in one line, for the log and the desk.</summary>
    public string Summary => Failure ?? string.Create(CultureInfo.InvariantCulture, $"bought {Bought} {(Order?.MaxLines > 1 ? "items" : _ware)}");

    /// <summary>Drops the walk in hand (the run ends with the trip unfinished).</summary>
    public void Cancel()
    {
        _leg?.Dispose();
        _leg = null;
    }

    internal static CellFrame? ShopStand(DatSet? data, CellFrame? from, GroundVendor? vendor = null)
    {
        var shop = vendor ?? GroundCatalog.Get(FightOptions.DefaultGround).Vendors.Single(v => v.Wcid == BuffBotWire.CindrueWcid);
        var target = new CellFrame(shop.Cell, new AcFrame(shop.Point, Quaternion.Identity));
        var windows = ShopWindow.For(data);
        // Renald stands behind a counter. Use the outside service window, as the town visit does.
        if (vendor is not null && windows?.Find(shop) is { } outside) return outside;
        return windows?.Beside(target, from);
    }

    /// <inheritdoc/>
    protected override IEnumerable<ActionHandle?> Script()
    {
        Stage = "to the shop";
        var shop = Order?.Vendor;
        var name = shop?.Name ?? BuffBotWire.CindrueName;
        var at = ShopStand(dats, S.Actions.Move.BodyPosition ?? S.State.Self.Position, shop);
        if (dats is not null && at is null)
        {
            Fail("No visible stop for " + name);
            yield break;
        }

        var point = at?.Origin ?? shop?.StopPoint ?? new Vector3(BuffBotWire.ShopX, BuffBotWire.ShopY, BuffBotWire.ShopZ);
        var there = new TravelRequest(Destination(name, at?.CellId ?? shop?.StopCell ?? BuffBotWire.ShopCell, point), TravelPurpose.Vendor);
        foreach (var h in Walk(there, "the walk to the shop")) { yield return h; }

        if (Failure is null)
        {
            foreach (var h in Buy()) { yield return h; }
        }

        Stage = "back";
        foreach (var h in Walk(new TravelRequest(post, TravelPurpose.Spot, Range: postRange), "the walk back")) { yield return h; }
    }

    private IEnumerable<ActionHandle?> Walk(TravelRequest request, string what)
    {
        Log(what + ": started");
        _leg = walk(S, request, Now);
        var until = S.Clock.Now + WalkSeconds;
        var status = _leg.Step(S, Now);
        while (status == TravelStatus.Running && S.Clock.Now < until)
        {
            yield return null;
            status = _leg.Step(S, Now);
        }

        var why = status == TravelStatus.Arrived ? null : status == TravelStatus.Failed ? _leg.Failure : string.Create(CultureInfo.InvariantCulture, $"not there in {WalkSeconds:0} s");
        Log($"{what}: {(why is null ? "arrived" : why)} {_leg.Fields}".TrimEnd());
        Cancel();
        if (why is not null)
        {
            Fail(what + " failed: " + why);
        }
    }

    private IEnumerable<ActionHandle?> Buy()
    {
        Stage = "shop";
        var vendor = Order?.Vendor.Guid ?? BuffBotWire.CindrueGuid;
        var name = Order?.Vendor.Name ?? BuffBotWire.CindrueName;
        foreach (var h in Until(() => S.State.Objects.TryGet(vendor, out _), ShopSeconds)) { yield return h; }

        if (!S.State.Objects.TryGet(vendor, out _))
        {
            Fail(name + " is not in view");
            yield break;
        }

        var open = new VendorOpenResult();
        foreach (var h in VendorCounter.Open(S, vendor, open, Until, ShopSeconds)) { yield return h; }

        if (!open.Opened)
        {
            Fail($"{name}'s shop did not open: {open.Answer}");
            yield break;
        }

        // A field kit can need several distinct wares. Re-read stock after each confirmed purchase.
        var ordered = new HashSet<uint>();
        for (var i = 0; i < (Order?.MaxLines ?? 1); i++)
        {
            var request = Order is null
                ? new VendorBuyRequest(vendor, BuffBotWire.TaperWcid, Math.Max(1, BuffBotWire.RestockTo - GearInventory.CountOf(S.State, [], BuffBotWire.TaperWcid)))
                {
                    VendorName = name,
                    WareName = BuffBotWire.TaperName,
                    PartialAllowed = true,
                    MergeAfter = true,
                }
                : Order.Request(S.State);
            if (request is null || !ordered.Add(request.Wcid)) yield break;

            _ware = request.WareName ?? "items";
            var result = new VendorBuyResult();
            foreach (var h in VendorCounter.Buy(S, request, result, new VendorCounterHost("restock", Log, Until, () => PackView.MainPackFree(S.State)))) { yield return h; }

            Bought += result.Bought;
            if (!result.Ok)
            {
                Fail($"the buy: {result.Refusal}: {result.Why}");
                yield break;
            }

            Log(result.Why);
        }
    }

    // The first thing that went wrong is the trip's failure.
    private void Fail(string why)
    {
        Failure ??= why;
        Log(why);
    }
}
