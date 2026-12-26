using System.Numerics;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Data.Animation;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

public sealed partial class QuestRun
{
    internal sealed record MiddleField(string Direction, uint Cell, float X, float Y)
    {
        internal string Stamp => $"EFML{Direction}ManaFieldUsed";
        internal QuestPlace Place => new(Cell, new(X, Y, 12.005f), $"Middle Level {Direction} Aetheria Mana Field");
    }

    internal static readonly MiddleField[] YellowFields =
    [
        new("North", 0x89040247, 50, -20),
        new("East", 0x89040291, 80, -40),
        new("South", 0x89040255, 50, -60),
        new("West", 0x8904020B, 20, -40)
    ];
    internal static readonly MiddleField YellowCenter = new("Center", 0x8904024C, 50, -40);
    internal const uint MiddlePortalWcid = 42713;
    internal const uint MiddleEntrance = 0x890401D0;
    internal static readonly QuestPlace MiddlePortal = new(0x89040340, new(50, -43.143f, 23.937f), "Empyrean Facility Middle Level");
    internal static readonly QuestPlace MiddleHall = new(0x8904025B, new(57, 0.5f, 12.005f), "Middle Level bridge exit");
    // The arrival's floor is a static platform. Walk between its rails into the room graph.
    internal static readonly IReadOnlyList<CellFrame> MiddleBridge =
    [
        new(MiddleEntrance, new AcFrame(new(50, 0, 11.5124f), Quaternion.Identity)),
        new(MiddleHall.Cell, new AcFrame(MiddleHall.Point!.Value, Quaternion.Identity))
    ];
    private const uint MiddleWisp = 42668;

    private int AetheriaBits() => S.State.Self.Qualities.TryGetInt(GamePaperDoll.AetheriaBitfieldProperty, out var bits) ? bits : 0;
    private bool YellowUnlocked() => GrowingEquipment.YellowUnlocked(S.State);
    private bool InMiddleFacility() => S.State.Self.Position is { } at && at.CellId >> 16 == MiddleEntrance >> 16
        && at.Origin.Z is > 8 and < 16;

    private IEnumerable<ActionHandle?> YellowJourney()
    {
        if (S.State.Self.Qualities.Level < 150) Stop("yellow:level", "The Middle Level requires level 150");
        foreach (var h in ReadFlags(BlueCenter.Stamp, YellowCenter.Stamp)) yield return h;
        if (Flag(YellowCenter.Stamp) != YellowUnlocked())
            Stop("yellow:slot-mismatch", "The Middle center stamp and yellow slot disagree");
        if (YellowUnlocked())
        {
            if (InMiddleFacility())
                foreach (var h in RecallHomeByCommand(MageMilestones.Yellow)) yield return h;
            _read = "yellow=unlocked";
            yield break;
        }
        if (!Flag(BlueCenter.Stamp) || AetheriaBits() != 1)
            Stop("yellow:blue-required", "Complete Blue Aetheria before attempting the Middle Level");
        if (Context.Dungeon.Home.LifestoneCell >> 16 != 0xA9B4 ||
            Context.Facts.BoundAt is { } bound && bound.CellId >> 16 != 0xA9B4)
            Stop("yellow:binding", "The Middle Level route requires the Holtburg home lifestone");

        foreach (var h in ReadFlags([.. YellowFields.Select(f => f.Stamp)])) yield return h;
        if (!Have(MageMilestones.Aligned))
        {
            if (PackView.ReceiveRoom(S.State) < 1) Stop("yellow:room", "Reserve a slot for the Aligned Mana Stone");
            foreach (var h in CollectAlignedStone()) yield return h;
        }
        if (!InMiddleFacility())
        {
            if (!InUpperFacility())
                foreach (var h in UpperFacilityTrip()) yield return h;
            foreach (var h in Through(MiddlePortalWcid, MiddlePortal, MiddleEntrance)) yield return h;
            if (!InMiddleFacility()) Stop("yellow:arrival", $"Expected the Middle Level entrance, got {Here()}");
        }
        if (Here().CellId is MiddleEntrance or 0x89040241)
        {
            var bridge = new TravelRequest(Destination(MiddleHall.Name, MiddleHall.Cell, MiddleHall.Point!.Value),
                TravelPurpose.Cell, Range: 0.8, Way: MiddleBridge);
            foreach (var h in WalkWithRecovery(bridge, MiddleHall.Name)) yield return h;
        }

        foreach (var field in YellowFields)
            if (!Flag(field.Stamp))
                foreach (var h in ChargeMiddleField(field)) yield return h;
        foreach (var h in ReadFlags([.. YellowFields.Select(f => f.Stamp)])) yield return h;
        if (YellowFields.Any(f => !Flag(f.Stamp))) Stop("yellow:directions", "Missing a Middle Level directional stamp before center");

        foreach (var h in ChargeMiddleField(YellowCenter)) yield return h;
        if (!YellowUnlocked()) Stop("yellow:payment", "The Middle center stamp was confirmed but the yellow slot did not open");
        _read = "yellow=unlocked";
        Log("yellow: Middle Level center stamp and yellow slot confirmed");
        foreach (var h in RecallHomeByCommand(MageMilestones.Yellow)) yield return h;
    }

    private IEnumerable<ActionHandle?> PrepareYellowGroup()
    {
        const int ready = 90;
        if (LiveAttacker() != 0) yield break;
        foreach (var h in HealForQuestLeg("yellow", ready)) yield return h;
        if (S.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var hp, out var max)
            && hp * 100 < max * ready && LiveAttacker() == 0)
            Stop("yellow:health", $"Health {hp}/{max}. No safe top-up before the next Middle Level group.");
    }

    private IEnumerable<ActionHandle?> ChargeMiddleField(MiddleField field)
    {
        var spot = field.Place;
        var center = field == YellowCenter;
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            foreach (var h in PrepareYellowGroup()) yield return h;
            foreach (var h in WalkToPlace(spot, 1.3f)) yield return h;
            if (!center)
            {
                for (var kills = 0; kills < 6; kills++)
                {
                    var guid = NearestLiving(MiddleWisp, spot.Cell, spot.Point!.Value);
                    if (guid == 0 || !S.State.Objects.TryGet(guid, out var obj) || S.Live.PlaceOf(obj) is not { } at
                        || Math.Abs(at.Origin.Z - spot.Point.Value.Z) > 4
                        || Vector3.Distance(at.Origin, spot.Point.Value) > 12) break;
                    foreach (var h in KillOne(MiddleWisp, "Intense Corroding Crystalline Wisp", spot.Cell, spot.Point.Value, new Victim())) yield return h;
                }
                foreach (var h in WalkToPlace(spot, 1.3f)) yield return h;
            }

            foreach (var h in PeaceMode()) yield return h;
            foreach (var h in Pause(0.75)) yield return h;
            var stone = InPack(MageMilestones.Aligned).FirstOrDefault();
            if (stone == 0 || !InMiddleFacility() || Vector3.Distance(Here().Origin, spot.Point!.Value) > 2.5)
                Stop("yellow:field-position", $"{field.Direction}: check Aligned Mana Stone and location {Here()}");
            var mark = S.State.Chat.Total;
            yield return S.Actions.Use(stone, ActSource);
            if (center)
                foreach (var h in Until(YellowUnlocked, 10)) yield return h;
            else
                foreach (var h in Pause(3)) yield return h;
            foreach (var h in ReadFlags(field.Stamp)) yield return h;
            Log($"yellow: {field.Stamp} attempt={attempt} confirmed={Flag(field.Stamp)}{Said(mark)}");
            if (Flag(field.Stamp))
            {
                if (center)
                    foreach (var h in Until(YellowUnlocked, 5)) yield return h;
                yield break;
            }
            if (center && YellowUnlocked())
                Stop("yellow:slot-mismatch", "Yellow is open but the Middle center stamp is missing. Stopped before a second stone use.");
        }
        Stop("yellow:uncredited", $"No {field.Stamp} after two visits. Check the remaining wisps.");
    }
}
