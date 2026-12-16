using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Tests.Session.Housing;

/// <summary>
/// The villa walk-only test (<c>/villa walk</c> under <c>--villa-walk-only=on</c>, docs/commands.md): the purchase station walk-only walks to the block's first house's guardian, says so, and sends no house query, no Use and no
/// purchase. Over the scripted world (<see cref="VendorRig"/>) with the guardian at his placed spot and the body in his place, so the trip is the walk only; the same station not walk-only asks the house status first.
/// </summary>
public sealed class VillaWalkOnlyTests
{
    private static (VendorRig Rig, JourneyContext Context, PlacedThing Guardian) AtMireHill()
    {
        var guardian = VillaFacts.Block1401.Houses[0].Guardian;
        var rig = new VendorRig(10_000);
        rig.PlaceAt(guardian.Guid, guardian.Name, guardian.Cell, guardian.Point, 3f, guardian.Wcid);
        rig.StandAt(guardian.Cell, guardian.Point + new Vector3(12, 0, 0)); // in the guardian's place: no portal trip first
        rig.Tick();
        var context = new JourneyContext { Character = "BSD Mage", Account = "test", Log = rig.H.Log, Travel = new LogisticsStationTests.TripTravel(rig), Spells = new Dictionary<uint, SpellInfo>() };
        return (rig, context, guardian);
    }

    [Fact]
    public void The_walk_only_purchase_reaches_the_guardian_and_never_queries_uses_or_buys()
    {
        var (rig, context, guardian) = AtMireHill();
        var station = VillaStations.Create(VillaStations.WalkOnlySpec());

        var status = new J3aStationRig(rig.R).Run(station.Start(context), 400);

        var lines = rig.H.Log.Entries.Select(e => e.Message).ToList();
        var dump = string.Join(" | ", lines.Where(l => l.Contains("villa", StringComparison.Ordinal)));
        Assert.True(status == ScenarioStatus.Succeeded, dump);
        Assert.Contains(lines, l => l.Contains($"{VillaPurchaseStation.WalkOnlyReached}: house 1423's guardian 0x{guardian.Guid:X8} is ", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains(VillaPurchaseStation.LinePrefix, StringComparison.Ordinal) && l.Contains(" ok=yes reason=walk-only", StringComparison.Ordinal));
        var sent = rig.H.ActionLog.All().Select(e => e.Kind).ToList();
        Assert.DoesNotContain(ActionKind.BuyHouse, sent);
        Assert.DoesNotContain(ActionKind.QueryHouse, sent);
        Assert.DoesNotContain(ActionKind.Use, sent);
    }

    [Fact]
    public void The_same_station_not_walk_only_asks_the_house_status_first()
    {
        var (rig, context, _) = AtMireHill();
        var station = new VillaPurchaseStation(VillaFacts.Block1401, VillaFacts.ClimberAccountOpensVillas);

        new J3aStationRig(rig.R).Run(station.Start(context), 40);

        Assert.Contains(ActionKind.QueryHouse, rig.H.ActionLog.All().Select(e => e.Kind)); // the rig sees a purchase's first send, so the walk-only test above would see one
    }
}
