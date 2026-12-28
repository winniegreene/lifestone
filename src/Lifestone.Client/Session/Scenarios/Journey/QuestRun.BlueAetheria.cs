using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Session.Scenarios.Journey;

// ACE's LastPortal is private. Keep evidence only for a real Upper Level
// crossing followed by a single return home in the same session.
internal sealed record UpperLevelReturn(SelfState Player, uint Guid, int Crossing)
{
    internal bool Inside(SelfState player) => ReferenceEquals(Player, player) && Guid == player.Guid
        && player.TeleportAnnouncements == Crossing && player.Position is { } at
        && at.CellId >> 16 == QuestRun.BlueEntrance >> 16 && at.Origin.Z is > 20 and < 28;

    internal bool Home(SelfState player) => ReferenceEquals(Player, player) && Guid == player.Guid
        && player.TeleportAnnouncements == Crossing + 1 && player.Travel == SelfTravel.Present
        && player.Position is { } at && at.CellId >> 16 == RecallHome.HoltburgLandblock;
}

public sealed partial class QuestRun
{
    // ACE World v0.9.296. Each of the four controllers beside a field spawns
    // a Shivering Crystalline Wisp. Only the server knows when all four are down.
    internal sealed record BlueField(string Direction, uint Cell, float X, float Y)
    {
        internal string Stamp => $"EFUL{Direction}ManaFieldUsed";
        internal QuestPlace Place => new(Cell, new(X, Y, 24.005f), Direction + " Aetheria Mana Field");
    }

    internal static readonly BlueField[] BlueFields =
    [
        new("North", 0x8904033B, 50, -20),
        new("East", 0x89040385, 80, -40),
        new("South", 0x89040349, 50, -60),
        new("West", 0x890402FF, 20, -40),
    ];
    internal static readonly BlueField BlueCenter = new("Center", 0x89040340, 50, -40);
    internal const uint BlueEntrance = 0x890402C4;
    internal static readonly QuestPlace NorthBridge = new(0x89040339, new(51.75f, -6.5f, 24.005f), "North bridge before the mana field door");
    private const uint BlueWisp = 42670;
    // The short approach from 2844 ends on the wrong side of the ridge.
    // Keep the pass in view of the streaming planner, then turn north on its west side.
    internal static readonly QuestPlace[] RimApproach =
    [
        new(0x29430014, new(55.5f, 77.5f, 19.83f), "Obsidian Rim south trail"),
        // The northern groups cover (82,109). A wandering Gotrok can also
        // cover the old bend at (82,20), which makes that destination unreachable.
        new(0x27420017, new(61.5f, 150.5f, 19.42f), "Obsidian Rim south bend"),
        new(0x26430015, new(71.5f, 119.5f, 0), "Empyrean Facility south pass"),
        new(0x24430036, new(160.5f, 131.5f, 0.96f), "Empyrean Facility west approach"),
        new(0x2444002E, new(128.5f, 120.5f, 10.46f), "Empyrean Facility west ridge")
    ];

    private IEnumerable<ActionHandle?> BlueJourney()
    {
        if (S.State.Self.Qualities.Level < 75) Stop("blue:level", "The Upper Level requires level 75");
        foreach (var h in ReadFlags(BlueCenter.Stamp)) yield return h;
        var opened = GrowingEquipment.BlueUnlocked(S.State);
        if (Flag(BlueCenter.Stamp) != opened)
            Stop("blue:slot-mismatch", "The center stamp and the blue slot disagree. Recheck the character before using a stone.");
        var needTrip = !opened || !Have(MageMilestones.Reveal);
        if (needTrip)
        {
            if (Context.Dungeon.Home.LifestoneCell >> 16 != 0xA9B4 ||
                Context.Facts.BoundAt is { } bound && bound.CellId >> 16 != 0xA9B4)
                Stop("blue:binding", "The Upper Level route requires the Holtburg home lifestone");
            if (PackView.ReceiveRoom(S.State) < (Have(MageMilestones.Aligned) ? 1 : 2))
                Stop("blue:room", "Reserve room for the Aligned and Aetheria Mana Stones");
            foreach (var h in ReadFlags([.. BlueFields.Select(f => f.Stamp)])) yield return h;
            Log($"blue: credited={string.Join(',', BlueFields.Where(f => Flag(f.Stamp)).Select(f => f.Direction))} unlocked={opened}");
            if (!Have(MageMilestones.Aligned))
                foreach (var h in CollectAlignedStone()) yield return h;
            if (!InUpperFacility())
                foreach (var h in UpperFacilityTrip()) yield return h;
            if (!InUpperFacility()) Stop("blue:wrong-floor", $"Expected the Upper Level, got {Here()}");
            if (!Flag(BlueFields[0].Stamp) && Here().CellId == BlueEntrance)
            {
                // At full run the golems catch up a fraction of a second after
                // opening the door. Keep the four field wisps behind it until
                // the pursuers are dealt with. Do not hunt idle bridge guards.
                foreach (var h in PrepareBlueGroup()) yield return h;
                foreach (var h in WalkToPlace(NorthBridge, 1)) yield return h;
                foreach (var h in Until(() => LiveAttacker() != 0, 3)) yield return h;
                if (LiveAttacker() != 0)
                {
                    Log("blue: holding the north door closed for the bridge attackers");
                    foreach (var h in DefendIfAttacked()) yield return h;
                }
            }
            foreach (var field in BlueFields)
            {
                if (Flag(field.Stamp)) continue;
                foreach (var h in ChargeBlueField(field)) yield return h;
            }

            foreach (var h in ReadFlags([.. BlueFields.Select(f => f.Stamp)])) yield return h;
            if (BlueFields.Any(f => !Flag(f.Stamp))) Stop("blue:directions", "Missing a directional stamp before the center");
            if (PackView.ReceiveRoom(S.State) < 1 && !Have(MageMilestones.Reveal))
                Stop("blue:room", "No room for the Aetheria Mana Stone");
            foreach (var h in ChargeBlueField(BlueCenter)) yield return h;
            foreach (var h in Until(() => GrowingEquipment.BlueUnlocked(S.State) && Have(MageMilestones.Reveal), 15)) yield return h;
            if (!GrowingEquipment.BlueUnlocked(S.State) || !Have(MageMilestones.Reveal))
                Stop("blue:payment", $"Center credited, blue slot={GrowingEquipment.BlueUnlocked(S.State)}, reveal tool={Have(MageMilestones.Reveal)}");
            Log("blue: Upper Level complete, blue slot and reusable reveal tool confirmed");
            foreach (var h in RecallHomeByCommand(MageMilestones.Blue)) yield return h;
        }
        foreach (var h in RevealBlue()) yield return h;
        _read = $"blue=unlocked tool={Have(MageMilestones.Reveal)} equipped={S.State.Self.Inventory.Equipped.Any(e => e.Location == GrowingEquipment.BlueSlot)}";
    }

    private bool InUpperFacility() => S.State.Self.Position is { } at && at.CellId >> 16 == BlueEntrance >> 16
        && at.Origin.Z is > 20 and < 28;

    private IEnumerable<ActionHandle?> CollectAlignedStone()
    {
        if (Here().CellId >> 16 != 0x934B)
        {
            foreach (var h in Sequence(RecallHomeByCommand(MageMilestones.Blue), Through(43065),
                BluePortal(42832, 0x0007))) yield return h;
        }
        const uint cypher = 42716;
        foreach (var h in WalkToPlace(new(0x934B012E, new(35.5683f, 28.648f, 17.205f), "Cypher the Apprentice"), target: cypher)) yield return h;
        foreach (var h in PeaceMode()) yield return h;
        uint npc = 0;
        foreach (var h in Approach(cypher, "Cypher the Apprentice", guid => npc = guid)) yield return h;
        if (Have(MageMilestones.Aligned)) yield break;
        var mark = S.State.Chat.Total;
        yield return S.Actions.Use(npc, ActSource);
        foreach (var h in Until(() => Have(MageMilestones.Aligned), 15)) yield return h;
        if (!Have(MageMilestones.Aligned)) Stop("blue:cypher", $"No Aligned Mana Stone after Cypher{Said(mark)}");
        Log("blue: received Cypher's Aligned Mana Stone");
    }

    private IEnumerable<ActionHandle?> BluePortal(uint portal, uint block)
    {
        var p = WorldPortals.All.Single(p => p.Wcid == portal && p.Cell >> 16 == block);
        // Some outdoor placements (including Desert March) store only a landblock.
        var cell = GroundDraft.OutdoorCell(p.Cell, p.Origin);
        return Through(portal, new(cell, p.Origin, p.Name), p.DestCell);
    }

    private UpperLevelReturn? _recalledLanding;

    private IEnumerable<ActionHandle?> UpperFacilityTrip()
    {
        var ticket = Context.Facts.UpperReturn;
        Context.Facts.UpperReturn = null;
        if (ticket?.Home(S.State.Self) == true &&
            RecallReadiness.PortalRecall(S.State, Context.Facts, Context.Spells, RecallHome.LastPortalRecallSpell).Castable)
        {
            foreach (var h in PrepareBlueGroup()) yield return h;
            if (!ticket.Home(S.State.Self)) Stop("blue:recall-changed", "A second crossing invalidated the Upper Level return");
            Log("blue: using Portal Recall to return to the Upper Level after a direct trip home");
            using var recall = new RecallHome(S, null, Context.Log, BlueEntrance >> 16, RecallHome.LastPortalRecallSpell);
            recall.Begin(S.Clock.Now);
            while (recall.Status == RecallStatus.Running)
            {
                yield return null;
                recall.Step(S.Clock.Now);
            }
            if (recall.Status != RecallStatus.Done || !InUpperFacility() || Vector3.Distance(Here().Origin, new(50, 0, 23.5124f)) > 6)
                Stop("blue:recall", $"Upper Level return unconfirmed: {recall.Failure} {recall.Detail}");
            Context.Facts.Recalls++;
            // The return consumed the previous ticket. Do not permit another
            // retry from here until the server confirms a new direction.
            _recalledLanding = new(S.State.Self, S.State.Self.Guid, S.State.Self.TeleportAnnouncements);
            Log("blue: Portal Recall confirmed at the Upper Level entrance");
            yield break;
        }
        if (Here().CellId >> 16 is not (0x02AA or 0x2E43 or 0x2545))
        {
            foreach (var h in Sequence(RecallHomeByCommand(MageMilestones.Blue), Through(43065),
                BluePortal(43003, 0x0007), BluePortal(9685, 0x5B9C))) yield return h;
        }
        if (Here().CellId >> 16 == 0x02AA)
            foreach (var h in BluePortal(7210, 0x02AA)) yield return h;
        if (Here().CellId >> 16 != 0x2545)
            foreach (var bend in RimApproach)
                foreach (var h in WalkToPlace(bend, 5, via: true)) yield return h;
        foreach (var h in PrepareBlueGroup()) yield return h;
        foreach (var h in BluePortal(42711, 0x2545)) yield return h;
        if (!InUpperFacility() || Vector3.Distance(Here().Origin, new(50, 0, 23.5124f)) > 6)
            Stop("blue:arrival", $"Expected the Upper Level entrance after the portal, got {Here()}");
        Context.Facts.UpperReturn = new(S.State.Self, S.State.Self.Guid, S.State.Self.TeleportAnnouncements);
    }

    // A golem can interrupt the short walk between two groups even after the previous
    // field's recovery. Check again before continuing from that fight.
    protected override IEnumerable<ActionHandle?> AfterWalkFight() => _quest.Key switch
    {
        // The Chaos Wisps outside the Upper Level can land two VI bolts before
        // the next cast. Restore health after every group on the way in too.
        MageMilestones.Blue => PrepareBlueGroup(),
        MageMilestones.Yellow when InMiddleFacility() => PrepareYellowGroup(),
        _ => []
    };

    private IEnumerable<ActionHandle?> PrepareBlueGroup()
    {
        const int ready = 90;
        if (LiveAttacker() != 0) yield break;
        foreach (var h in HealForQuestLeg("blue", ready)) yield return h;
        if (S.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var hp, out var max)
            && hp * 100 < max * ready && LiveAttacker() == 0)
            Stop("blue:health", $"Health {hp}/{max}. No safe top-up before the next group.");
    }

    // The controller needs all four wisps dead. A travel skip, a field's
    // passive mana pulse and a quiet instant on arrival prove nothing.
    private IEnumerable<ActionHandle?> ClearField(QuestPlace spot, uint wisp, string name, string key)
    {
        var point = spot.Point!.Value;
        for (var kills = 0; ; kills++)
        {
            foreach (var h in WalkToPlace(spot, 1.3f)) yield return h;
            foreach (var h in PeaceMode()) yield return h;
            foreach (var h in Pause(0.75)) yield return h;
            if (wisp == 0) yield break; // center
            var guid = NearestLiving(wisp, spot.Cell, point, includeDeferred: true);
            if (guid == 0 || !S.State.Objects.TryGet(guid, out var obj) || S.Live.PlaceOf(obj) is not { } at
                || Math.Abs(at.Origin.Z - point.Z) > 4 || Vector3.Distance(at.Origin, point) > 12) yield break;
            if (kills >= 6 || !ReadyRequiredTarget(guid))
                Stop($"{key}:guard", $"Guard 0x{guid:X8} still alive at {spot.Name}. Keeping the stone unused.");
            Log($"{key}: clearing {name} 0x{guid:X8} before using the stone at {spot.Name}");
            foreach (var h in KillOne(wisp, name, spot.Cell, point, new Victim())) yield return h;
        }
    }

    private IEnumerable<ActionHandle?> ChargeBlueField(BlueField field)
    {
        var spot = field.Place;
        var center = field == BlueCenter;
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            // Each field wakes another group. A short indoor walk need not trigger
            // the long-distance travel keeper, even after the previous fight.
            if (!center)
                foreach (var h in PrepareBlueGroup()) yield return h;
            foreach (var h in ClearField(spot, center ? 0 : BlueWisp, "Shivering Crystalline Wisp", "blue")) yield return h;
            var tool = InPack(MageMilestones.Aligned).FirstOrDefault();
            if (tool == 0 || !InUpperFacility() || Vector3.Distance(Here().Origin, spot.Point!.Value) > 2.5)
                Stop("blue:field-position", $"{field.Direction}: check Aligned Mana Stone and location {Here()}");
            var mark = S.State.Chat.Total;
            yield return S.Actions.Use(tool, ActSource);
            // The center plays several delayed messages before it credits the slot,
            // then another sequence before it hands over the reusable stone.
            if (center)
            {
                foreach (var h in Until(() => GrowingEquipment.BlueUnlocked(S.State) && Have(MageMilestones.Reveal), 10)) yield return h;
            }
            else
            {
                foreach (var h in Pause(3)) yield return h;
            }
            foreach (var h in ReadFlags(field.Stamp)) yield return h;
            Log($"blue: {field.Stamp} attempt={attempt} confirmed={Flag(field.Stamp)}{Said(mark)}");
            if (Flag(field.Stamp))
            {
                if (!center && _recalledLanding?.Inside(S.State.Self) == true)
                {
                    Context.Facts.UpperReturn = _recalledLanding;
                    _recalledLanding = null;
                    Log($"blue: new {field.Direction} credit permits one more direct return after a retreat");
                }
                yield break;
            }
            if (center && GrowingEquipment.BlueUnlocked(S.State))
                Stop("blue:slot-mismatch", "Blue is open but the center stamp is missing. Stopped before a second stone use.");
        }
        Stop("blue:uncredited", $"No {field.Stamp} after two visits. Check the remaining wisps.");
    }

    private IEnumerable<ActionHandle?> RevealBlue()
    {
        if (!GrowingEquipment.BlueUnlocked(S.State)) Stop("blue:locked", "The blue slot is locked");
        foreach (var h in PeaceMode()) yield return h;
        var worn = S.State.Self.Inventory.Equipped.FirstOrDefault(e => e.Location == GrowingEquipment.BlueSlot);
        if (worn.Guid != 0)
        {
            var identify = S.Actions.Identify(worn.Guid, ActSource);
            yield return identify;
            if (GrowingEquipment.Growth.Read(identify.Result?.Appraisal) is not { } growth)
                Stop("blue:incumbent", $"Cannot compare worn blue 0x{worn.Guid:X8} without a fresh appraisal");
            else Log($"blue: worn 0x{worn.Guid:X8} rank={growth.Rank}/{growth.Cap} xp={growth.TotalXp}");
        }
        foreach (var guid in InPack(MageMilestones.BlueSigil).ToArray())
        {
            if (!S.State.Objects.TryGet(guid, out var item)) Stop("blue:missing", $"Missing 0x{guid:X8}");
            bool Revealed() => S.State.Objects.TryGet(guid, out var live) && live.Name == "Aetheria"
                && live.Weenie.ValidLocations == GrowingEquipment.BlueSlot && S.State.Self.Inventory.Find(guid).Held;
            if (item!.Name == "Coalesced Aetheria")
            {
                var stone = InPack(MageMilestones.Reveal).FirstOrDefault();
                if (stone == 0) Stop("blue:no-tool", "The Aetheria Mana Stone must be in the pack");
                var reveal = S.Actions.UseWithTarget(stone, guid, ActSource);
                yield return reveal;
                foreach (var h in Until(Revealed, 12)) yield return h;
                if (!Revealed()) Stop("blue:reveal", $"Unconfirmed 0x{guid:X8} ({Describe(reveal)}). Stopped before the next item.");
            }
            if (!Revealed()) Stop("blue:unknown", $"Cannot identify the blue sigil 0x{guid:X8}");
            var read = S.Actions.Identify(guid, ActSource);
            yield return read;
            if (read.Result?.Appraisal is not { } a || a.Int(GrowingEquipment.SetId) is not (>= 35 and <= 39)
                || a.DataId(GrowingEquipment.ProcSpell) is not (>= 5204 and <= 5208)
                || GrowingEquipment.Growth.Read(a) is not { } growth)
                Stop("blue:appraisal", $"Incomplete revealed sigil 0x{guid:X8}");
            else Log($"blue: 0x{guid:X8} set={a.Int(GrowingEquipment.SetId)} surge={a.DataId(GrowingEquipment.ProcSpell)} rank={growth.Rank}/{growth.Cap} xp={growth.TotalXp}");
        }
        var pick = GrowingEquipment.Best(S.State, GrowingEquipment.BlueSlot);
        foreach (var h in GrowingEquipment.WearBestBlue(S, line => Log(line))) yield return h;
        if (pick is not null && !S.State.Self.Inventory.Equipped.Any(e => e.Location == GrowingEquipment.BlueSlot && e.Guid == pick.Item.Guid))
            Stop("blue:equip", $"The blue slot did not confirm 0x{pick.Item.Guid:X8}");
    }
}
