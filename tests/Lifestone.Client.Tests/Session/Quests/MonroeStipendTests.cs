using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.Tests.Session.Journey;

namespace Lifestone.Client.Tests.Session.Quests;

public sealed class MonroeStipendTests
{
    private static readonly Quest Quest = QuestCatalog.Get(MonroeStipend.Key);
    private static readonly DateTimeOffset Start = DateTimeOffset.UnixEpoch.AddYears(56);

    private static LadderErrandCall Asked(QuestTimers timers, DateTimeOffset now, int level = 1) =>
        Assert.Single(AutopilotQuestRule.LadderCalls(
            new TrophyQuestInput(null, [Quest], timers, now, w => w == 46423 ? 12 : 0, level, false,
                GroundCatalog.Get("tusker-burrow").Home.LifestoneCell, GroundCatalog.All, TravelRoutes.Default),
            new Dictionary<string, string>()));

    [Fact]
    public void Automatic_at_all_levels_with_only_a_walk_and_a_talk_and_no_spell_required()
    {
        Assert.Equal(AutopilotQuestUse.Auto, AutopilotSettingsFile.First().Quests[Quest.Key]);
        Assert.Equal(AutopilotQuestUse.Auto, AutopilotSettingsFile.Sprint().Quests[Quest.Key]);
        Assert.Equal([QuestStepKind.Go, QuestStepKind.Talk], Quest.Steps.Select(s => s.Kind));
        Assert.All(Quest.Steps, s => Assert.Equal(46424u, s.Target?.Wcid));
        Assert.Equal(46423u, Quest.Steps[1].Expect.Item?.Wcid);
        Assert.Equal(Quest.Done.Item, Quest.Steps[1].Expect.Item);
        Assert.True(Asked(new("Test"), Start, 275).Runs);

        var routes = TravelRoutes.Default;
        var candidate = QuestRun.TripCandidate(Quest, Quest.Steps[0], Quest.Start, routes);
        var input = new TownTripInput("holtburg", 1, false, true) { ReturnByCommand = true };
        var trip = TownNetworkTrip.Choose([candidate], input, routes, LeverDoors.Default);
        Assert.True(trip.Chosen is not null, trip.Why);
        Assert.Equal(["holtburg-to-network", "network-to-arwic"], trip.Chosen.Hops.Select(p => p.Key));
        Assert.Equal("/lifestone", trip.Chosen.Home);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void Only_a_new_payment_completes_the_station_and_saves_a_timer(bool paid, bool refused)
    {
        const uint npc = 0x7C6A9070;
        var rig = new QuestRig { RecallTo = (QuestRig.HomeCell, new Vector3(84, 7.7f, 94)) };
        var context = rig.Context();
        var place = Quest.Start;
        rig.Put(place.Cell, place.Point!.Value - Vector3.UnitY);
        rig.Npc(npc, "Monroe", 46424, place.Cell, place.Point.Value);
        rig.PackItem(0x80000503, 46423, "Stipend");
        rig.OnUse[npc] = () =>
        {
            rig.Tell(npc, "Monroe", refused ? "Ah, but I have already given you a stipend this week." : "Another stipend for your service.");
            if (paid) rig.PackItem(0x80000504, 46423, "Stipend");
        };

        var (run, _) = rig.Run(new QuestRun(context, Quest, JourneyPlans.FromHome, null));
        Assert.True(run.Ok == paid, run.VerdictFields());
        Assert.Equal(paid ? 1 : 0, context.QuestTimersInUse.Get(Quest.Key)?.Completions ?? 0);
        Assert.Equal(!paid && !refused, context.QuestTimersInUse.IsDue(Quest, rig.Session.Clock.Time.GetUtcNow()));
        Assert.Single(rig.Events, e => e == $"use:{npc:X8}");
        if (paid || refused) Assert.Single(rig.Acts, e => e == "recall");
        Assert.DoesNotContain(rig.Events, e => e.StartsWith("give:", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Wren_returns_through_both_portals_after_a_payment_or_refusal_even_on_resume(bool paid)
    {
        var rig = new QuestRig();
        var store = new MemoryCheckpointStore();
        var context = rig.Context(store);
        var visit = new WrenStipend(context);
        var hops = new List<string>();
        foreach (var key in new[] { "holtburg-to-network", "network-to-arwic", "arwic-to-network", "network-to-holtburg" })
        {
            var edge = context.Routes.Edge(key);
            rig.Npc(edge.Guid, edge.Name, edge.Wcid, edge.Cell, edge.Origin);
            rig.OnUse[edge.Guid] = () =>
            {
                hops.Add(key);
                rig.After(0.5, () => rig.Teleport(edge.DestCell, edge.DestOrigin));
            };
        }
        const uint npc = 0x7C6A9070;
        rig.Npc(npc, "Monroe", 46424, Quest.Start.Cell, Quest.Start.Point!.Value);
        rig.OnUse[npc] = () =>
        {
            if (paid) rig.PackItem(0x80000504, 46423, "Stipend");
            else rig.Tell(npc, "Monroe", "Ah, but I have already given you a stipend this week.");
        };

        Assert.True(visit.TryStart(rig.Session, rig.Now));
        var resumed = false;
        while (rig.Now < 300)
        {
            rig.R.Tick(0.25);
            rig.Pump();
            rig.R.Tick();
            if (!visit.Step(rig.Session, rig.Now)) break;
            if (!resumed && visit.Stage is null && store.Json is not null)
            {
                visit = new WrenStipend(rig.Context(store));
                resumed = true;
            }
        }

        Assert.True(resumed, string.Join("\n", rig.Lines("").TakeLast(12)));
        Assert.Equal(["holtburg-to-network", "network-to-arwic", "arwic-to-network", "network-to-holtburg"], hops);
        Assert.Equal(QuestRig.HomeCell >> 16, rig.Session.State.Self.Position!.Value.CellId >> 16);
        Assert.DoesNotContain("recall", rig.Acts);
        Assert.DoesNotContain(rig.Events, e => e.StartsWith("give:", StringComparison.Ordinal));
        var saved = QuestTimers.Load(store, context.Character);
        Assert.Equal(paid ? 1 : 0, saved.Get(Quest.Key)?.Completions ?? 0);
        Assert.False(saved.IsDue(Quest, rig.Session.Clock.Time.GetUtcNow()));
    }

    [Fact]
    public void Every_six_days_except_after_the_fourth_payment_even_across_restarts()
    {
        var timers = new QuestTimers("Test");
        timers.BindTo(1);
        timers.SetTempleHerbsPending(true);
        foreach (var day in new[] { 0, 6, 12, 18, 27, 33, 39, 45, 54 })
        {
            var now = Start.AddDays(day);
            if (day > 0) Assert.Equal("not-due", Asked(timers, now.AddSeconds(-1)).Refusal);
            Assert.True(Asked(timers, now).Runs);
            timers.Complete(Quest, now, QuestTimers.HowItem);
            timers = QuestTimers.Parse(timers.ToJson(), "Test");
            Assert.True(timers.TempleHerbsPending);
        }

        Assert.Equal(9, timers.Get(Quest.Key)?.Completions);
        timers.BindTo(2);
        Assert.True(Asked(timers, Start).Runs);
        Assert.Equal(Start.AddDays(6), timers.Complete(Quest, Start, QuestTimers.HowItem).NextDue);
    }

    [Fact]
    public void A_late_fourth_claim_still_needs_six_more_days()
    {
        var timers = new QuestTimers("Test");
        foreach (var day in new[] { 0, 6, 12, 25 }) timers.Complete(Quest, Start.AddDays(day), QuestTimers.HowItem);
        Assert.Equal(Start.AddDays(31), timers.NextDue(Quest));
    }

    [Fact]
    public void A_refusal_defers_without_claiming_a_payment_or_inheriting_an_old_reply()
    {
        var chat = new ChatLog();
        chat.Add(new(0, ChatKind.Tell, 0, "Monroe", 1, "Ah, but I have already given you a stipend this week."));
        Assert.Null(MonroeStipend.Wait(chat, 1, 1));
        Assert.Null(MonroeStipend.Wait(chat, 0, 2));
        Assert.Equal(TimeSpan.FromDays(1), MonroeStipend.Wait(chat, 0, 1));
        chat.Add(new(1, ChatKind.Tell, 0, "Monroe", 1, "I am afraid you've received all you can for this month."));
        chat.Add(new(2, ChatKind.System, 0, null, 0, "You must wait 2d 23h 59m 59s to receive stipends again."));
        Assert.Equal(TimeSpan.FromDays(3), MonroeStipend.Wait(chat, 1, 1));
        var timers = new QuestTimers("Test");
        timers.BindTo(1);
        timers.DeferStipend(Start.AddDays(3));
        timers = QuestTimers.Parse(timers.ToJson(), "Test");
        Assert.Null(timers.Get(Quest.Key));
        Assert.False(Asked(timers, Start).Runs);
        Assert.True(Asked(timers, Start.AddDays(3)).Runs);
        timers.BindTo(2);
        Assert.True(Asked(timers, Start).Runs);
    }
}
