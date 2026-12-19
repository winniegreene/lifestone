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

/// <summary>
/// The bot's trip for tapers (docs/session.md section 176): on foot to Archmage Cindrue's, one buy up to <see cref="BuffBotWire.RestockTo"/> through the vendor counter (a trade note changed when the coin is short), and on
/// foot back to its post. Check, act, check: whatever fails, it still walks back, and the end names it (<see cref="ScriptLeg.Failure"/>).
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

    /// <summary>The tapers the server confirmed bought.</summary>
    public int Bought { get; private set; }

    /// <summary>The trip in one line, for the log and the desk.</summary>
    public string Summary => Failure is null ? string.Create(CultureInfo.InvariantCulture, $"bought {Bought} {BuffBotWire.TaperName}") : Failure;

    /// <summary>Drops the walk in hand (the run ends with the trip unfinished).</summary>
    public void Cancel()
    {
        _leg?.Dispose();
        _leg = null;
    }

    internal static CellFrame? ShopStand(DatSet? data, CellFrame? from)
    {
        var shop = GroundCatalog.Get(FightOptions.DefaultGround).Vendors.Single(v => v.Wcid == BuffBotWire.CindrueWcid);
        var target = new CellFrame(shop.Cell, new AcFrame(shop.Point, Quaternion.Identity));
        return ShopWindow.For(data)?.Beside(target, from);
    }

    /// <inheritdoc/>
    protected override IEnumerable<ActionHandle?> Script()
    {
        Stage = "to the shop";
        var at = ShopStand(dats, S.Actions.Move.BodyPosition ?? S.State.Self.Position);
        if (dats is not null && at is null)
        {
            Fail("No visible stop for " + BuffBotWire.CindrueName);
            yield break;
        }

        var point = at?.Origin ?? new Vector3(BuffBotWire.ShopX, BuffBotWire.ShopY, BuffBotWire.ShopZ);
        var there = new TravelRequest(Destination(BuffBotWire.CindrueName, at?.CellId ?? BuffBotWire.ShopCell, point), TravelPurpose.Vendor);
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
        const uint Vendor = BuffBotWire.CindrueGuid;
        foreach (var h in Until(() => S.State.Objects.TryGet(Vendor, out _), ShopSeconds)) { yield return h; }

        if (!S.State.Objects.TryGet(Vendor, out _))
        {
            Fail(BuffBotWire.CindrueName + " is not in view");
            yield break;
        }

        var open = new VendorOpenResult();
        foreach (var h in VendorCounter.Open(S, Vendor, open, Until, ShopSeconds)) { yield return h; }

        if (!open.Opened)
        {
            Fail($"{BuffBotWire.CindrueName}'s shop did not open: {open.Answer}");
            yield break;
        }

        var held = GearInventory.CountOf(S.State, [], BuffBotWire.TaperWcid);
        var request = new VendorBuyRequest(Vendor, BuffBotWire.TaperWcid, Math.Max(1, BuffBotWire.RestockTo - held))
        {
            VendorName = BuffBotWire.CindrueName,
            WareName = BuffBotWire.TaperName,
            PartialAllowed = true,
            MergeAfter = true,
        };
        var result = new VendorBuyResult();
        foreach (var h in VendorCounter.Buy(S, request, result, new VendorCounterHost("restock", Log, Until, () => PackView.MainPackFree(S.State)))) { yield return h; }

        Bought = result.Bought;
        if (!result.Ok)
        {
            Fail($"the buy: {result.Refusal}: {result.Why}");
            yield break;
        }

        Log(result.Why);
    }

    // The first thing that went wrong is the trip's failure.
    private void Fail(string why)
    {
        Failure ??= why;
        Log(why);
    }
}
