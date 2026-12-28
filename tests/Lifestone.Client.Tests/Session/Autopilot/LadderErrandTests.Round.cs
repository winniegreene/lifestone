using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Animation;
using Lifestone.Data.World;
using Lifestone.Tests.Shared.Net;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// A ladder errand of keys and locked doors whose later walk asks for the buff bot's round (<see cref="QuestStep.RoundSeconds"/>, docs/session.md section 58): called only while the round lasts for the walk it makes next, without
/// holding the next due errand back; and what it fetched before it ended keeps it callable.
/// </summary>
public sealed partial class LadderErrandTests
{
    private const uint FirstKey = 1421, SecondKey = 2617;
    private const int RoundAsked = 1900;

    /// <summary>Two keys to fetch one after the other: the walk to the second asks for the round.</summary>
    private static Quest TwoKeys(int before = 30) => Errand(before: before, key: KeyA) with
    {
        Steps =
        [
            KeyStep(0, QuestStepKind.Go, "to the first key"),
            KeyStep(1, QuestStepKind.PickUp, "the first key") with { Item = new QuestThing(FirstKey, "Worn Small Key") },
            KeyStep(2, QuestStepKind.Go, "to the second key") with { RoundSeconds = RoundAsked },
            KeyStep(3, QuestStepKind.PickUp, "the second key") with { Item = new QuestThing(SecondKey, "Carved Key") },
        ],
        LockedDoors = [new LockedDoor(0x7018F03F, 2615, "Door", new CellFrame(0x018F0177, new AcFrame(Vector3.Zero, Quaternion.Identity)), new DoorKey(SecondKey, "Carved Key"))],
    };

    private static QuestStep KeyStep(int index, QuestStepKind kind, string what) =>
        TrophyQuestTests.Step(index, kind, what) with { Place = kind == QuestStepKind.Go ? new QuestPlace(Holtburg, Vector3.Zero, what) : null };

    /// <summary>
    /// The pick by what stands on her and what she holds. On a run that visits the bot the next walk alone asks, as his next visit renews the round for the later one; on a run that does not visit him nothing would, so the errand is
    /// not begun. The next due errand is taken in its place.
    /// </summary>
    [Theory]
    [InlineData(true, false, 0, null)] // the first key's walk asks for no round
    [InlineData(true, true, 0, "and 0 s are left: her next visit to him renews it")]
    [InlineData(true, true, RoundAsked - 100, " s are left: her next visit to him renews it")]
    [InlineData(true, true, RoundAsked + 100, null)]
    [InlineData(false, false, 0, "and 0 s are left: this run does not visit him")]
    [InlineData(false, false, RoundAsked + 100, null)] // what stands on her lasts, whoever cast it when
    public void An_errand_that_asks_for_the_round_waits_for_it_and_holds_no_other_back(bool visits, bool firstHeld, int left, string? why)
    {
        var keys = TwoKeys();
        var other = Errand(key: KeyB);
        QuestTimers? timers = null;
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, false, spec => CompletesOwn(spec, timers!, keys, other), timers = new QuestTimers("Winnie"),
            options: new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1, BuffBot = visits });
        autopilot.TrophyQuests = [];
        w.Run(autopilot, x => x.State == AutopilotState.Fight && x.CurrentRun is IStoppableFight, 20000);
        autopilot.TrophyQuests = [keys, other];
        if (firstHeld)
        {
            w.Trip.Own("Worn Small Key", FirstKey, 0x4000, 0);
        }

        RoundOnHer(w, left);
        autopilot.ErrandCycleFreshForTest();
        var before = w.Lines.Count();
        var now = autopilot.LadderErrandNowForTest("Cycle", log: true);

        Assert.Equal((why is null ? KeyA : KeyB, null), (now.Call, now.Refusal));
        var waits = w.Lines.Skip(before).Where(l => l.StartsWith($"autopilot quest: key={KeyA}: not called now: ", StringComparison.Ordinal)).ToList();
        if (why is null)
        {
            Assert.Empty(waits);
            return;
        }

        Assert.Contains($"the walk to the second key asks for {RoundAsked} s of the buff bot's round, ", Assert.Single(waits), StringComparison.Ordinal);
        Assert.Contains(why, waits[0], StringComparison.Ordinal);
        Assert.Equal(AutopilotPlain.WaitsForWalkBuffs("the quest A test errand", visits), autopilot.Story.Back(0).Text);
    }

    /// <summary>
    /// The second key lies in the Halls of the Lost Light, behind the Carved Cave, and its own walk asks for less than the cave's. She stands outside, so the way through the cave is what the round has to last for, on a run that visits
    /// the bot and on one that does not.
    /// </summary>
    [Theory]
    [InlineData(true, 1000, false)]
    [InlineData(true, 1800, true)]
    [InlineData(false, 1000, false)]
    [InlineData(false, 1800, true)]
    public void A_walk_into_a_quests_own_dungeon_waits_for_the_round_of_the_whole_way(bool visits, int left, bool called)
    {
        var steps = TwoKeys().Steps;
        var keys = TwoKeys() with
        {
            Steps =
            [
                steps[0] with { Place = new QuestPlace(0x018F0158, Vector3.Zero, "the cave"), RoundSeconds = 1700 }, steps[1],
                steps[2] with { Place = new QuestPlace(0x01CE011E, Vector3.Zero, "the halls"), RoundSeconds = 500 }, steps[3],
            ],
        };
        QuestTimers? timers = null;
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, false, spec => CompletesOwn(spec, timers!, keys), timers = new QuestTimers("Winnie"), x => x.Role = CharacterRole.Fighter,
            new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1, BuffBot = visits });
        autopilot.TrophyQuests = [];
        w.Run(autopilot, x => x.State == AutopilotState.Fight && x.CurrentRun is IStoppableFight, 20000);
        autopilot.TrophyQuests = [keys];
        w.Trip.Own("Worn Small Key", FirstKey, 0x4000, 0);
        RoundOnHer(w, left);
        autopilot.ErrandCycleFreshForTest();
        var before = w.Lines.Count();
        var now = autopilot.LadderErrandNowForTest("Cycle", log: true);

        Assert.Equal((called ? KeyA : null, null), (now.Call, now.Refusal));
        Assert.Equal(called ? 0 : 1, w.Lines.Skip(before).Count(l => l.StartsWith($"autopilot quest: key={KeyA}: not called now: the walk to the second key asks for 1700 s of the buff bot's round, ", StringComparison.Ordinal)));
    }

    /// <summary>
    /// A call that brought home a key goes on at a later way home, whatever ended it: its keys are its gain, as a hunt's things are (<c>its hunt gained</c>). One that brought nothing is set aside as any failure is.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_errand_that_fetched_a_key_before_its_round_ran_short_is_called_again(bool fetched)
    {
        var (w, autopilot, _) = Climber(TwoKeys(), (spec, world) => new ScriptedRun(
            spec.Name,
            _ =>
            {
                if (fetched && Quests(world).Length == 1)
                {
                    world.Trip.Own("Worn Small Key", FirstKey, 0x4000, 0);
                    RoundOnHer(world, RoundAsked + 3000);
                }

                return ScenarioStatus.Failed;
            },
            () => Fields(spec, done: false, QuestRun.RoundShort)) { Failure = QuestRun.RoundShort + ": the test's short round" });
        w.Run(autopilot, a => a.State == AutopilotState.Fight && Kinds(w).Count(k => k == "logistics") >= 3, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        Assert.Equal(fetched ? 2 : 1, Quests(w).Length); // the second call fetches nothing and sets it aside
        Assert.Equal(fetched ? 1 : 0, w.Lines.Count(l => l.Contains("its hunt gained (0 -> 1 of the hunted items held)", StringComparison.Ordinal)));
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: ladder errand failed: key={KeyA} stop=failed:quest:{KeyA}:{QuestRun.RoundShort}", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("a walk step failed", StringComparison.Ordinal)); // a round that ran short is no walk that failed
    }

    /// <summary>Every line of her run's profile on her for <paramref name="seconds"/> more, as ACE's 0x02C2 carries it; none for 0.</summary>
    private static void RoundOnHer(ApWorld w, double seconds)
    {
        if (seconds <= 0)
        {
            return;
        }

        ushort category = 1000;
        foreach (var line in BuffBotWire.ForRecipient(BuffBotWire.Default, w.Trip.Vendor.State.Self.Name).Lines)
        {
            var entry = new AceEnchantment((ushort)line.SpellId, 1, category++, 0, 300, 0.0, seconds, BotTestId.Guid, 0f, 0f, 0.0, 0x9001, 1, 0f, 0);
            w.Trip.Vendor.R.Server((p, s) => AceM3Writers.MagicUpdateEnchantment(p, s, entry));
        }

        w.Trip.Vendor.R.Tick();
    }
}
