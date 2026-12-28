using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The villa's world for the order tests: the server's house answers through the reducer (no house, or one owned), what the packs hold toward the price, and the villa stations scripted. Every count, wcid and level is
/// <see cref="VillaFacts"/>'s.
/// </summary>
internal static class VillaRig
{
    private static int _event = 7000;

    /// <summary>The server's HouseStatus "no house" (0x0226), as ACE answers a HouseQuery for an account that owns none.</summary>
    public static void NoHouse(ApWorld w) =>
        w.Trip.Vendor.H.R.Reducer.OnHouseStatus(w.Trip.Vendor.H.R.Context, new GameEventHeader(WorldActionRig.Player, (uint)Interlocked.Increment(ref _event), GameEventTypes.HouseStatus), new HouseStatusEvent(HouseStatusEvent.NoHouse));

    /// <summary>The server's HouseData (0x0225) of the villa the account owns (null: the purchase order's first), its rent free this period (the rent paid), its period begun at <paramref name="rentTime"/>.</summary>
    public static void Owned(ApWorld w, DateTimeOffset rentTime, VillaHouse? house = null) => Owned(w.Trip.Vendor, rentTime, house);

    /// <inheritdoc cref="Owned(ApWorld, DateTimeOffset, VillaHouse?)"/>
    public static void Owned(VendorRig rig, DateTimeOffset rentTime, VillaHouse? house = null)
    {
        var start = (uint)rentTime.ToUnixTimeSeconds();
        rig.H.R.Reducer.OnHouseData(
            rig.H.R.Context,
            new GameEventHeader(WorldActionRig.Player, (uint)Interlocked.Increment(ref _event), GameEventTypes.HouseData),
            new HouseDataMsg(start, start, (uint)VillaFacts.Block1401.Type, true, [], [], ReducerHarness.Position((house ?? VillaFacts.Block1401.Houses[0]).House.Cell)));
        rig.R.Tick();
    }

    /// <summary>
    /// The whole price in the packs and the block's level: the purchase is the schedule's next step. The money is one stack of ACE's largest trade note (<see cref="PurseNotes.All"/>, the weenies' faces), as many as cover
    /// <see cref="VillaFacts.PricePyreals"/>; the stack's Value is the whole stack's, as the wire sends it (<see cref="VillaReads.Price"/>). Without <paramref name="lockpick"/> the price lacks its Crude Lockpick, so the lockpick's
    /// buy is the next step and the purchase the one after it.
    /// </summary>
    public static void PriceHeld(ApWorld w, bool lockpick = true)
    {
        var note = PurseNotes.All.MaxBy(n => n.Value)!;
        var count = (int)((VillaFacts.PricePyreals + note.Value - 1) / note.Value);
        w.Trip.Own(note.Name, note.Wcid, VendorStock.PromissoryNoteType, (uint)(count * (long)note.Value), (ushort)count);
        Writs(w, VillaFacts.PriceWrits);
        if (lockpick)
        {
            Lockpick(w);
        }

        w.Level(VillaSchedule.FromLevel); // the villa's start (the block's own MinLevel is under it)
        w.Trip.Vendor.R.Tick();
    }

    /// <summary>The pair of minor stones one writ takes (<see cref="WritFacts.StonesPerWrit"/>, the first caves' stones) and the purchase's Crude Lockpick in the pack: the writ hand-in is due, and no lockpick is to buy.</summary>
    public static void StonesHeld(ApWorld w)
    {
        Lockpick(w);
        Stones(w);
    }

    /// <summary>The pair of minor stones one writ takes (<see cref="WritFacts.StonesPerWrit"/>, the first caves' stones) in the pack: the writ hand-in is due.</summary>
    public static void Stones(ApWorld w)
    {
        foreach (var cave in WritFacts.Caves.Take(WritFacts.StonesPerWrit))
        {
            w.Trip.Own(cave.StoneName, cave.StoneWcid, 0x800, 0);
        }

        w.Trip.Vendor.R.Tick();
    }

    /// <summary>A villa owned, its period begun now, and one period's writs held (<see cref="VillaFacts.RentWrits"/>): no villa step is due.</summary>
    public static void OwnedNothingDue(ApWorld w)
    {
        Writs(w, VillaFacts.RentWrits);
        Owned(w, w.Trip.Vendor.H.R.Clock.Time.GetUtcNow());
    }

    /// <summary>The ItemType of ACE's weenie 11710, the Writ of Refuge: Misc (as <c>GameSlumlordPanelTests</c> reads it).</summary>
    private const uint WritItemType = 0x80;

    /// <summary>The Value of ACE's weenie 11710, one writ.</summary>
    private const uint WritValue = 100;

    /// <summary><paramref name="count"/> Writs of Refuge in one stack, at the weenie's type and value (the stack's Value is the whole stack's, as the wire sends it).</summary>
    public static void Writs(ApWorld w, int count) => w.Trip.Own("Writ of Refuge", VillaFacts.WritWcid, WritItemType, (uint)(count * WritValue), (ushort)count);

    /// <summary>One Crude Lockpick in the pack, at its weenie's value (<see cref="LockpickFacts.LockpickValue"/>).</summary>
    public static void Lockpick(ApWorld w) => w.Trip.Own("Crude Lockpick", VillaFacts.LockpickWcid, 0x800, (uint)LockpickFacts.LockpickValue);

    /// <summary>
    /// The villa stations scripted over <paramref name="w"/>'s own script: each records its step in <paramref name="steps"/> and ends by <paramref name="end"/> (null: well, <c>reason=bought</c>); a null status never ends (a
    /// death or a cut drops it). <paramref name="work"/> runs at the station's first frame with its step's name (what the station would change in the world, or a read of the scenario while it runs).
    /// </summary>
    public static void Stations(ApWorld w, List<string> steps, Func<string, (ScenarioStatus? Status, string Line)>? end = null, Action<string>? work = null)
    {
        var inner = w.Factory.Script;
        w.Factory.Script = spec =>
        {
            if (spec.Kind != StationKinds.Villa)
            {
                return inner?.Invoke(spec);
            }

            var step = spec.Arguments[VillaStations.StepArgument];
            var (status, line) = end?.Invoke(step) ?? (ScenarioStatus.Succeeded, "ok=yes reason=bought");
            return new ScriptedRun(
                spec.Name,
                n =>
                {
                    if (n == 0)
                    {
                        steps.Add(step);
                        work?.Invoke(step);
                    }

                    return status;
                },
                () => line) { Failure = status == ScenarioStatus.Failed ? "villa:scripted: the scripted station failed" : null };
        };
    }
}
