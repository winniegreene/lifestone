using System.Globalization;
using System.Numerics;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// A pick-up the server refuses for room ("Unable to put ... into container", ACE Player_Inventory.cs:1322) frees one slot by the loot plan's own order, then picks up once more
/// (<c>recovery=room-for-pick-up</c>), over the stand-in ACE (<see cref="QuestRig"/>).
/// </summary>
public sealed class QuestPickUpRoomTests
{
    private const uint Prize = 0x80000701;
    private const uint PrizeWcid = 40002;
    private const uint FirstGem = 0x80001000;
    private const uint GemType = 0x800;

    private static string X(uint v) => v.ToString("X8", CultureInfo.InvariantCulture);

    private static QuestRig FullRig(int gems, bool onFloor = true)
    {
        var rig = new QuestRig();
        if (onFloor)
        {
            rig.Npc(Prize, "a prize", PrizeWcid, QuestRig.HomeCell, new Vector3(86, 8, 94));
        }

        for (var i = 0; i < gems; i++)
        {
            rig.ValuedItem(FirstGem + (uint)i, 9000 + (uint)i, "Gem " + i, GemType, 500 + (uint)i, 1); // the lowest value is the first
        }

        rig.PackFull = true;
        return rig;
    }

    private static Quest PrizeQuest() =>
        QuestRig.Quest("test-room", new QuestDone(null, null, new QuestThing(PrizeWcid, "a prize")), null, QuestRig.Step(0, QuestStepKind.PickUp, "the prize", item: new QuestThing(PrizeWcid, "a prize")));

    [Fact]
    public void A_pick_up_refused_for_room_drops_the_lowest_value_sell_loot_and_picks_up_once_more()
    {
        var rig = FullRig(102);

        var (_, status) = rig.Run(new QuestRun(rig.Context(), PrizeQuest(), JourneyPlans.FromHome, null));

        Assert.Equal(ScenarioStatus.Succeeded, status);
        // the first pick-up is refused by the client itself (no pack slot is free): the drop is the one recovery, then one pick-up goes
        Assert.Equal(["drop:" + X(FirstGem), "pick-up:" + X(Prize)], rig.Events.Where(e => e.StartsWith("pick-up:", StringComparison.Ordinal) || e.StartsWith("drop:", StringComparison.Ordinal)).ToArray());
        Assert.Contains(rig.Lines("recovery=room-for-pick-up"), l => l.Contains("check after: gone from her pack, 1 free slot(s)", StringComparison.Ordinal));
    }

    [Fact]
    public void A_pick_up_refused_for_room_with_no_sell_loot_drops_nothing_and_never_touches_the_kit()
    {
        var rig = FullRig(0);
        for (var i = 0; i < 102; i++)
        {
            rig.PackItem(FirstGem + (uint)i, 9000 + (uint)i, "Thing " + i); // no value: not sell loot
        }

        var (_, status) = rig.Run(new QuestRun(rig.Context(), PrizeQuest(), JourneyPlans.FromHome, null));

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.DoesNotContain(rig.Events, e => e.StartsWith("drop:", StringComparison.Ordinal));
        Assert.Contains(rig.Lines("recovery=room-for-pick-up"), l => l.Contains("no sell loot to drop", StringComparison.Ordinal));
    }

    [Fact]
    public void A_chest_take_refused_for_room_drops_the_lowest_value_sell_loot_and_takes_the_item_on_the_second_try()
    {
        const uint chest = 0x7F682100;
        const uint inChest = 0x80000702;
        var rig = FullRig(102, onFloor: false);
        rig.Npc(chest, "a chest", 7408, QuestRig.HomeCell, new Vector3(86, 8, 94));
        rig.ChestItem(inChest, PrizeWcid, "a prize", chest);
        rig.OnOpen[chest] = () => rig.ChestOpens(chest, inChest);
        var thing = new QuestThing(7408, "a chest") { Guid = chest };
        var quest = QuestRig.Quest("test-chest-room", new QuestDone(null, null, new QuestThing(PrizeWcid, "a prize")), null, QuestRig.Step(0, QuestStepKind.PickUp, "the prize", target: thing, item: new QuestThing(PrizeWcid, "a prize")));

        var (_, status) = rig.Run(new QuestRun(rig.Context(), quest, JourneyPlans.FromHome, null));

        Assert.Equal(ScenarioStatus.Succeeded, status);
        // the first take is refused by the client itself (no pack slot is free): the drop, then the one more take
        Assert.Equal(["drop:" + X(FirstGem), "pick-up:" + X(inChest)], rig.Events.Where(e => e.StartsWith("pick-up:", StringComparison.Ordinal) || e.StartsWith("drop:", StringComparison.Ordinal)).ToArray());
        Assert.Contains(rig.Lines("recovery=room-for-pick-up"), l => l.Contains("check after: gone from her pack", StringComparison.Ordinal));
    }

    [Fact]
    public void A_pick_up_the_server_cancels_walks_up_close_with_her_own_walker_and_picks_up_once_more()
    {
        var rig = FullRig(0);
        rig.PackFull = false;
        rig.CancelPickUps = 1;

        var (_, status) = rig.Run(new QuestRun(rig.Context(), PrizeQuest(), JourneyPlans.FromHome, null));

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.Where(l => l.Contains("pick-up", StringComparison.Ordinal)).Take(10)));
        Assert.Equal(["pick-up:" + X(Prize), "pick-up:" + X(Prize)], rig.Events.Where(e => e.StartsWith("pick-up:", StringComparison.Ordinal)).ToArray());
        Assert.True(rig.Lines("recovery=pick-up-again").Any(l => l.Contains("its walk was cancelled, 0x36", StringComparison.Ordinal)), string.Join(" | ", rig.Lines("pick-up")));
        Assert.Contains(rig.Travel.Requests, r => r.ObjectGuid == Prize && r.Range == QuestStepLeg.PickUpCloseMetres); // her own walk to the item's use radius, before the second PickUp
    }

    [Fact]
    public void A_pick_up_the_server_cancels_twice_fails_the_step_by_name()
    {
        var rig = FullRig(0);
        rig.PackFull = false;
        rig.CancelPickUps = 2;

        var (_, status) = rig.Run(new QuestRun(rig.Context(), PrizeQuest(), JourneyPlans.FromHome, null));

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Equal(2, rig.Events.Count(e => e.StartsWith("pick-up:", StringComparison.Ordinal)));
        Assert.Contains(rig.Lines("pick-up:not-taken").Concat(rig.Lines("not in the pack after the recovery")), l => l.Length > 0);
    }
}
