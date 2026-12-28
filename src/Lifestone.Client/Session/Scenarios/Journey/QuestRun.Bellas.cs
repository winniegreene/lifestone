using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using static Lifestone.Client.Session.Quests.BellasAugmentation;

namespace Lifestone.Client.Session.Scenarios.Journey;

public sealed partial class QuestRun
{
    private QuestResult? _bellasAccess;
    private QuestResult? _bellasGem;

    private IEnumerable<ActionHandle?> BellasJourney()
    {
        if (S.State.Self.Qualities.Level < MinLevel)
            Stop("bellas:level", $"Sir Bellas requires level {MinLevel}");
        if (Context.Dungeon.Home.LifestoneCell >> 16 != Network.Origin.Cell >> 16 ||
            Context.Facts.BoundAt is { } bound && bound.CellId >> 16 != Network.Origin.Cell >> 16)
            Stop("bellas:binding", "This route requires the Holtburg home lifestone");

        var timers = Context.QuestTimersInUse;
        var now = S.Clock.Time.GetUtcNow();
        if (!timers.IsDue(_quest, now))
        {
            foreach (var h in RecallHomeByCommand(Key)) yield return h;
            Stop("start:not-due", timers.Line(_quest, now));
        }

        foreach (var h in ReadBellasStamp(GemStamp)) yield return h;
        foreach (var h in ReadBellasStamp(AccessStamp)) yield return h;
        var pickup = timers.BellasPickup;
        var gems = CountHeld(Gem);
        if (pickup is not null && pickup.Advanced(_bellasGem!))
        {
            if (!pickup.ProvedBy(gems, _bellasGem!))
            {
                foreach (var h in RecallHomeByCommand(Key)) yield return h;
                Stop("bellas:gem-missing", "Pickup stamp advanced but the new gem is absent from the pack");
            }
            RecordBellasPickup(pickup, gems);
            foreach (var h in RecallHomeByCommand(Key)) yield return h;
            yield break;
        }
        if (pickup is not null && (pickup.Gems != gems || pickup.Solves != _bellasGem!.Completions))
            Stop("bellas:pickup-changed", "Gem count or pickup stamp changed during the interrupted attempt. Check the inventory and stamp before retrying.");

        BellasRoomRequired();
        if (!AtBellasBlock(Main.Drop))
        {
            bool expired = false;
            if (!_bellasAccess!.Held)
                foreach (var h in GetBellasAccess()) yield return h;

            if (!AtBellasBlock(Upper.Drop) && !AtBellasBlock(Lower.Drop))
            {
                foreach (var h in ReachBellasSummit()) yield return h;
                foreach (var h in BellasPortal(Upper, () => expired = true)) yield return h;
                if (expired)
                {
                    Recoveries++;
                    Log("bellas: the server says the access stamp expired. Trying one fresh jaw hand-in.");
                    foreach (var h in GetBellasAccess()) yield return h;
                    foreach (var h in ReachBellasSummit()) yield return h;
                    foreach (var h in BellasPortal(Upper)) yield return h;
                }
            }
            if (!AtBellasBlock(Lower.Drop))
                foreach (var h in BellasPortal(Lower)) yield return h;
            var aboveShaft = Here().Origin.Z > -9;
            if (aboveShaft)
                foreach (var h in WalkBellas(LowerLanding, 1, legs: [LowerDescent])) yield return h;
            var onRamp = Here().CellId is 0x007D0191 or 0x007D01BD;
            if (aboveShaft || Here().CellId == LowerLanding.Cell || onRamp
                || Here().Origin is { X: < 26, Y: < -95 and > -137, Z: < -15 })
            {
                if (!onRamp)
                    foreach (var h in WalkBellas(RampFoot, 0.9)) yield return h;
                foreach (var h in WalkBellas(RampTop, 0.9)) yield return h;
            }
            foreach (var h in BellasPortal(Main)) yield return h;
        }

        BellasRoomRequired();
        if (pickup is null)
        {
            pickup = new BellasAugmentation.Pickup(CountHeld(Gem), _bellasGem!.Completions);
            timers.SetBellasPickup(pickup);
            if (Context.QuestStore is { } store) timers.Save(store);
        }

        Stage = "bellas:boss";
        if (Here().Origin.Z > -30)
            foreach (var h in WalkBellas(MainLanding, 1)) yield return h;
        foreach (var h in WalkBellas(BellasApproach, 2, BellasWcid)) yield return h;
        long? refusal = null;
        if (CountHeld(Gem) <= pickup.Gems)
        {
            var victim = new Victim();
            foreach (var h in KillOne(BellasWcid, BellasRoom.Name, BellasRoom.Cell, BellasRoom.Point!.Value, victim, seconds: 420, lootSlain: false))
                yield return h;
            foreach (var h in Loot(victim, GemItem, pickup.Gems, mark =>
            {
                if (!QuestReads.Replied(S.State.Chat, mark, FightScenario.QuestSolvedTooText)) return false;
                refusal = mark;
                return true;
            })) yield return h;
        }

        if (refusal is { } refusedAt)
        {
            // Only a refusal from this gem's PickUp is a timer read. Combat,
            // a missing drop, or an unconfirmed pickup does not set a cooldown.
            var chat = S.State.Chat;
            for (var i = Math.Max(0, chat.Count - (int)(chat.Total - refusedAt)); i < chat.Count; i++)
            {
                if (DailyQuests.TimeLeft(chat[i].Text) is not { } remaining) continue;
                timers.SetBellasPickup(null);
                timers.DueIn(_quest, S.Clock.Time.GetUtcNow(), remaining);
                if (Context.QuestStore is { } store) timers.Save(store);
                break;
            }
            foreach (var h in RecallHomeByCommand(Key)) yield return h;
            Stop("bellas:gem-on-timer", $"ACE refused the blank gem pickup{Said(refusedAt)}");
        }

        gems = CountHeld(Gem);
        foreach (var h in ReadBellasStamp(GemStamp)) yield return h;
        foreach (var h in ReadBellasStamp(AccessStamp)) yield return h;
        if (!pickup.ProvedBy(gems, _bellasGem!))
        {
            Log($"bellas: pickup proof incomplete, gems={pickup.Gems}->{gems} solves={pickup.Solves}->{_bellasGem!.Completions}");
            foreach (var h in RecallHomeByCommand(Key)) yield return h;
            Stop("bellas:gem-unconfirmed", "Need a new blank gem in the pack and a new server pickup solve");
        }

        RecordBellasPickup(pickup, gems);
        foreach (var h in RecallHomeByCommand(Key)) yield return h;
    }

    private void RecordBellasPickup(BellasAugmentation.Pickup pickup, int gems)
    {
        Context.QuestTimersInUse.SetBellasPickup(null);
        Context.CompleteQuest(_quest, S.Clock.Time.GetUtcNow(), QuestTimers.HowServerStamp);
        QuestDone = true;
        _timer = Context.QuestStore is null ? "memory" : "saved";
        _read = $"gems={pickup.Gems}->{gems} pickup_solves={pickup.Solves}->{_bellasGem!.Completions} access={Yes(_bellasAccess!.Held)}";
        Log($"bellas: {_read}, blank gem kept");
    }

    private void BellasRoomRequired()
    {
        if (PackView.ReceiveRoom(S.State) <= 0)
            Stop("bellas:room", "Free a pack slot before collecting the quest item");
    }

    private IEnumerable<ActionHandle?> GetBellasAccess()
    {
        Stage = "bellas:jaw";
        if (CountHeld(Jaw) == 0)
        {
            if (!AtBellasBlock(Vault.Drop))
            {
                foreach (var h in BellasTown(Eastwatch)) yield return h;
                foreach (var h in BellasPortal(Vault)) yield return h;
            }
            QuestDrop = Jaw;
            try
            {
                foreach (var h in WalkBellas(EaterRoom, 7, EaterWcid)) yield return h;
                var kill = new QuestStep
                {
                    Index = 0, Kind = QuestStepKind.Kill, What = "Collect an Insatiable Eater Jaw",
                    Place = EaterRoom, Target = new(EaterWcid, "Insatiable Eater"), Item = JawItem,
                    Expect = new(null, null, null), Source = "ACE World v0.9.296 create-list row 44277", Todo = null
                };
                foreach (var h in KillAndLoot(kill)) yield return h;
            }
            finally
            {
                QuestDrop = null;
            }
        }

        Stage = "bellas:access";
        foreach (var h in BellasTown(FiunOutpost)) yield return h;
        foreach (var h in WalkBellas(RehlyunPlace, 3, RehlyunWcid)) yield return h;
        foreach (var h in PeaceMode()) yield return h;
        uint npc = 0;
        foreach (var h in Approach(RehlyunWcid, RehlyunPlace.Name, g => npc = g)) yield return h;
        var jaw = InPack(Jaw).FirstOrDefault();
        if (jaw == 0) Stop("bellas:jaw-missing", "No Insatiable Eater Jaw at the hand-in");
        var before = _bellasAccess!.Completions;
        var mark = S.State.Chat.Total;
        var give = S.Actions.Give(npc, jaw, 1, ActSource);
        yield return give;
        foreach (var h in Until(() => !InPack(Jaw).Contains(jaw), AfterSeconds)) yield return h;
        foreach (var h in ReadBellasStamp(AccessStamp)) yield return h;
        for (var poll = 0; poll < 3 && (!_bellasAccess!.Held || _bellasAccess.Completions <= before); poll++)
        {
            foreach (var h in Pause(1)) yield return h;
            foreach (var h in ReadBellasStamp(AccessStamp)) yield return h;
        }
        if (!_bellasAccess!.Held || _bellasAccess.Completions <= before || InPack(Jaw).Contains(jaw))
        {
            foreach (var h in RecallHomeByCommand(Key)) yield return h;
            Stop("bellas:access-unconfirmed", $"Fiun Rehlyun hand-in: {Describe(give)}{Said(mark)}");
        }
    }

    private IEnumerable<ActionHandle?> ReadBellasStamp(string stamp)
    {
        var ask = S.Tools.HasQuest(stamp, ActSource);
        yield return ask;
        if (ask.Outcome is not { Kind: ActionOutcomeKind.Confirmed } || ask.Result is null)
            Stop("bellas:stamp-unread", $"{stamp}: {Describe(ask)}");
        if (stamp == AccessStamp) _bellasAccess = ask.Result;
        else _bellasGem = ask.Result;
        Log($"bellas: {stamp} held={Yes(ask.Result!.Held)} solves={ask.Result.Completions}");
    }

    private bool AtBellasBlock(uint cell) =>
        S.State.Self.Travel == SelfTravel.Present && S.State.Self.Position?.CellId >> 16 == cell >> 16;

    private IEnumerable<ActionHandle?> ReachBellasSummit()
    {
        var here = Here();
        if (here.CellId == RidgeLanding.Cell && Vector3.Distance(here.Origin, Ridge.Landing) <= 3
            || here.CellId == Upper.Origin.Cell && Vector3.Distance(here.Origin, Upper.Origin.Point!.Value) <= 8)
            yield break;
        if (here.CellId != RidgeFoot.Cell || Vector3.Distance(here.Origin, Ridge.Start) > 2)
        {
            foreach (var h in BellasTown(Eastwatch)) yield return h;
            foreach (var h in WalkBellas(RidgeFoot, 0.6)) yield return h;
        }
        var go = new TravelRequest(Destination(RidgeLanding.Name, RidgeLanding.Cell, Ridge.Landing), TravelPurpose.Cell, Range: 1)
        {
            AuthoredCrossing = Ridge
        };
        foreach (var h in TravelFightingBack(go, RidgeLanding.Name, optional: true)) yield return h;
        var after = Here();
        if (LastTravelFailure is not null || after.CellId != RidgeLanding.Cell || Vector3.Distance(after.Origin, Ridge.Landing) > 2)
            Stop("bellas:ridge-crossing", $"Expected the verified ridge landing, got {after}: {LastTravelFailure ?? "landing check failed"}");
    }

    private IEnumerable<ActionHandle?> BellasTown(Portal town)
    {
        if (AtBellasBlock(town.Drop)) yield break;
        if (!AtBellasBlock(Network.Drop))
        {
            foreach (var h in RecallHomeByCommand(Key)) yield return h;
            foreach (var h in BellasPortal(Network)) yield return h;
        }
        foreach (var h in BellasPortal(town)) yield return h;
    }

    private IEnumerable<ActionHandle?> WalkBellas(QuestPlace place, double range, uint? wcid = null, Func<bool>? arrived = null, IReadOnlyList<PilotLeg>? legs = null)
    {
        LastPlace = place;
        var walk = new TravelRequest(Destination(place.Name, place.Cell, place.Point!.Value), TravelPurpose.Cell, Range: range,
            Way: place == RampTop ? WestRamp : null)
        {
            InteractionTarget = wcid is { } target ? (target, null) : null,
            SupplementalLegs = legs ?? []
        };
        if (wcid == Main.Wcid)
        {
            foreach (var h in TravelFightingBack(walk, place.Name, optional: true, finished: arrived)) yield return h;
            if (LastTravelFailure is { } failure)
                Stop("bellas:lower-crossing", $"No verified Lower Level walk to Pit Short from 0x{Here().CellId:X8}: {failure}");
            yield break;
        }
        foreach (var h in WalkWithRecovery(walk, place.Name, arrived is null ? null : () => arrived() ? 0 : null))
            yield return h;
    }

    private IEnumerable<ActionHandle?> BellasPortal(Portal portal, Action? expired = null)
    {
        bool Arrived() => AtBellasBlock(portal.Drop);
        if (Arrived()) yield break;
        foreach (var h in WalkBellas(portal.Origin, 4, portal.Wcid, Arrived)) yield return h;
        if (Arrived()) yield break;
        foreach (var h in PeaceMode()) yield return h;
        uint guid = 0;
        foreach (var h in Approach(portal.Wcid, portal.Origin.Name, g => guid = g)) yield return h;
        if (Arrived()) yield break;

        var mark = S.State.Chat.Total;
        var use = S.Actions.Use(guid, ActSource);
        yield return use;
        bool AccessExpired() => QuestReads.Replied(S.State.Chat, mark, "You completed the quest this portal requires too long ago!");
        foreach (var h in Until(() => Arrived() || AccessExpired(), PortalSeconds)) yield return h;
        if (Arrived()) yield break;
        if (expired is not null && AccessExpired())
        {
            expired();
            yield break;
        }
        Stop("bellas:portal", $"{portal.Origin.Name}: expected landblock {portal.Drop >> 16:X4}, got {Here()} ({Describe(use)}){Said(mark)}");
    }
}
