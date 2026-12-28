using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.Tests.Session.Journey;
using Xunit;

namespace Lifestone.Client.Tests.Session.Quests;

/// <summary>The Sword of Lost Light's file, and how its station goes on from what he holds and what stands there (docs/session.md section 58).</summary>
public sealed class LostLightQuestTests
{
    private const string Key = "sword-of-lost-light";
    private const uint Shield = 1457;

    private static Quest Quest => QuestCatalog.Get(Key);

    /// <summary>Each thing the quest takes, with the walk to it.</summary>
    private static IReadOnlyList<(QuestStep Go, QuestStep Take)> Fetches => [.. Quest.Steps.Where(s => s.Kind == QuestStepKind.PickUp).Select(s => (Quest.Steps[s.Index - 1], s))];

    /// <summary>The fetches by their place in the file: each is a step a death, a restart or a trip may leave him at.</summary>
    public static TheoryData<int> EachFetch() => [.. Enumerable.Range(0, Fetches.Count)];

    [Fact]
    public void It_is_for_one_who_swings_and_a_mages_travel_and_doors_stay_as_they_are()
    {
        Assert.Contains(QuestCatalog.For(CharacterRole.Fighter), q => q.Key == Key);
        Assert.DoesNotContain(QuestCatalog.For(CharacterRole.WarMage), q => q.Key == Key);
        Assert.Empty(QuestCatalog.LockedDoors(CharacterRole.WarMage));
        Assert.Same(TravelRoutes.Default, TravelRoutes.For(CharacterRole.WarMage));
        Assert.Empty(TravelRoutes.Default.OfQuests);
    }

    [Fact]
    public void It_is_walks_to_what_it_takes_and_no_door_comes_before_its_key()
    {
        Assert.Equal(Quest.Steps.Count, Fetches.Count * 2);
        Assert.All(Fetches, f => Assert.Equal((QuestStepKind.Go, f.Take.Target!.Wcid), (f.Go.Kind, f.Go.Target?.Wcid)));
        foreach (var (key, landblock) in Quest.LockedDoors.Where(d => d.Key is not null).Select(d => (d.Key!.Wcid, d.At.CellId >> 16)).Distinct())
        {
            var fetched = Fetches.Single(f => f.Take.Item!.Wcid == key).Take;
            Assert.Contains(Fetches, f => f.Go.Index > fetched.Index && f.Go.Place!.Cell >> 16 == landblock);
        }
    }

    [Fact]
    public void Its_sentences_read_plain()
    {
        foreach (var line in new[] { Quest.Name, AutopilotPlain.WaitsForItsReturn("Guardian of the Lost Light", 480), AutopilotPlain.QuestGearTaken("Sword of Lost Light") }
            .Concat(Quest.Steps.Select(s => s.What)).Concat(Quest.Steps.Select(s => s.Place?.Name).OfType<string>()).Concat(TravelRoutes.For(CharacterRole.Fighter).Places.Where(p => TravelRoutes.Default.Places.All(d => d.Key != p.Key)).Select(p => p.Name)))
        {
            Assert.Null(AutopilotPlain.Jargon(line));
        }

        Assert.Equal("Waiting up to 8 minutes for the Guardian of the Lost Light to come back: it carries what she needs.", AutopilotPlain.WaitsForItsReturn("Guardian of the Lost Light", 480));
    }

    /// <summary>With the things of the fetches before one in his pack, his first walk is to that one's place, wherever the quest stopped.</summary>
    [Theory]
    [MemberData(nameof(EachFetch))]
    public void It_goes_on_at_the_first_thing_he_lacks(int fetch)
    {
        var rig = Rig(Fetches[fetch].Go.Place!, held: fetch);
        var run = Start(rig);
        StepUntil(rig, run, () => rig.Travel.Requests.Count > 0);

        var first = rig.Travel.Requests[0];
        Assert.Equal(Fetches[fetch].Go.Place!.Cell, first.Destination.Location.Position.CellId);
        Assert.Equal(fetch, rig.Lines("is held already and the next step picks it up: no walk").Count);
    }

    /// <summary>One key lost is fetched again, and nothing else.</summary>
    [Fact]
    public void A_key_that_is_gone_is_fetched_again()
    {
        const int lost = 2;
        var rig = Rig(Fetches[lost].Go.Place!, held: 9, without: lost);
        var run = Start(rig);
        StepUntil(rig, run, () => rig.Travel.Requests.Count > 0);

        Assert.Equal(Fetches[lost].Go.Place!.Cell, rig.Travel.Requests[0].Destination.Location.Position.CellId);
    }

    [Fact]
    public void The_shield_is_taken_from_the_guardian_he_has_killed()
    {
        var rig = AtTheGuardian(held: Fetches.Count - 1);
        rig.Corpse(0x80009001, "Guardian of the Lost Light", 2);
        rig.OnOpen[0x80009001] = () =>
        {
            rig.ChestItem(0x80009002, Shield, "Superior Shield", 0x80009001);
            rig.ChestOpens(0x80009001, 0x80009002);
        };
        var run = Start(rig);
        StepUntil(rig, run, () => Held(rig, Shield));

        Assert.True(Held(rig, Shield), string.Join("\n", rig.R.H.Log.Lines.TakeLast(25)));
        Assert.Single(rig.Lines("lies dead"));
        Assert.Empty(rig.Lines("waiting up to"));
    }

    [Fact]
    public void A_guardian_who_is_gone_is_waited_for_and_the_wait_ends_by_name()
    {
        var rig = AtTheGuardian(held: Fetches.Count - 2);
        var run = Start(rig);
        var began = rig.Now;
        var status = StepUntil(rig, run, () => false, maxSeconds: 900);

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.InRange(rig.Now - began, 480, 600);
        Assert.NotEmpty(rig.Lines("pick-up:creature-away"));
    }

    private static QuestRig AtTheGuardian(int held) => Rig(Fetches[^1].Go.Place!, held);

    private static QuestRig Rig(QuestPlace at, int held, int? without = null)
    {
        var rig = new QuestRig(level: 35);
        rig.Session.State.Policy = Policies.Swordsman();
        for (var i = 0; i < held; i++)
        {
            if (i != without)
            {
                var thing = Fetches[i].Take.Item!;
                rig.PackItem(0x80008000u + (uint)i, thing.Wcid!.Value, thing.Name);
            }
        }

        rig.Teleport(at.Cell, at.Point!.Value + new Vector3(0.5f, 0, 0));
        return rig;
    }

    private static QuestRun Start(QuestRig rig) => new(rig.Context(routes: TravelRoutes.For(CharacterRole.Fighter)), Quest, JourneyPlans.FromHome, null);

    private static bool Held(QuestRig rig, uint wcid) => StationItems.InPackOf(rig.Session.State, wcid).Count > 0;

    private static ScenarioStatus StepUntil(QuestRig rig, QuestRun run, Func<bool> done, double maxSeconds = 120)
    {
        var status = ScenarioStatus.Running;
        for (var end = rig.Now + maxSeconds; status == ScenarioStatus.Running && !done() && rig.Now < end;)
        {
            status = rig.Turn(run);
        }

        return status;
    }
}
