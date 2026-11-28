using System.Collections.Immutable;
using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The quest station's unlock, lever and deadline over the quest's stand-in ACE (<see cref="QuestRig"/>), with the server's recorded answers to a pick (ACE <c>UnlockerHelper.UseUnlocker</c> and <c>ConsumeUnlocker</c>,
/// <c>WorldObjects/Lock.cs</c>): opened at once; failed then opened (the recovery <c>pick-again</c>); untrained (WeenieError 0x04B4, nothing used); out of picks; unlocked already (no pick sent). Then a lever whose next step ends inside its
/// window or outside it, a timed part met or passed, and an order whose skill need cannot be priced refused before anything is sent. The rig's view has no SkillTable, so her Lockpick reads 0 for the chance and the tries follow the
/// picks she holds; the server's answer decides each try.
/// </summary>
public sealed class QuestLockStepTests
{
    private const uint Door = 0x7116019F;
    private const uint DoorWcid = 7002;
    private const uint Lever = 0x71160100;
    private const uint LeverWcid = 7000;
    private const uint Peerless = 0x80009001;
    private const string Won = "You have successfully picked the lock!  It is now unlocked.\n ";
    private const string Lost = "You have failed to pick the lock.  It is still locked.  ";

    private static readonly QuestThing DoorThing = new(DoorWcid, "Foundry door");

    private sealed class Lock
    {
        private int _identifySeen;
        private uint _identify = 900;
        private byte _sequence = 60;

        public Lock(bool locked = true, bool trained = true)
        {
            Rig = new QuestRig();
            var basis = ReducerHarness.Create(Door, ReducerHarness.Stamps(), new AcPosition(QuestRig.HomeCell, new Vector3(85, 7.7f, 94), Quaternion.Identity), name: "Foundry door");
            Rig.R.H.R.Reducer.OnCreateObject(Rig.R.H.R.Context, basis with { Weenie = basis.Weenie with { Name = "Foundry door", WeenieClassId = DoorWcid, ObjectDescriptionFlags = DoorCrossings.DoorFlag } }, isUpdate: false);
            Locked = locked;
            if (trained)
            {
                Rig.R.Raw(AceWireWriters.PrivateUpdateSkill(++_sequence, new AceSkill(MageTemplate.Lockpick, 0, 2, 0, 0)));
            }
        }

        public QuestRig Rig { get; }

        /// <summary>What the door's appraisal says (PropertyBool 3 Locked) and ResistLockpick 50, the chain's lowest lock.</summary>
        public bool Locked { get; set; }

        public int Identifies { get; private set; }

        /// <summary>A pick in the main pack with <paramref name="uses"/> left (its Structure).</summary>
        public void Pick(uint guid, uint wcid, ushort uses)
        {
            var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: Lockpicks.Of(wcid)!.Name);
            Rig.R.H.R.Reducer.OnCreateObject(Rig.R.H.R.Context, basis with { Weenie = basis.Weenie with { Name = Lockpicks.Of(wcid)!.Name, Header = WeenieHeaderFlags.Container | WeenieHeaderFlags.Structure, ContainerId = WorldActionRig.Player, WeenieClassId = wcid, Structure = uses } }, isUpdate: false);
            Rig.R.Server((p, seq) => AceM3Writers.PutObjInContainer(p, seq, guid, WorldActionRig.Player, 0, 0));
        }

        /// <summary>The server's answers to the picks, in order (ACE's lines); each try takes one.</summary>
        public void Answers(params Action<uint>[] answers)
        {
            var queue = new Queue<Action<uint>>(answers);
            Rig.OnRecipe = (source, _) => queue.Dequeue()(source);
        }

        /// <summary>A won pick: the line, the door's Locked false (ACE broadcasts it), the uses left, the UseDone.</summary>
        public void Opens(uint pick, int left)
        {
            Rig.System(Won + $"Your lockpicks have {left} uses left.");
            Assert.True(Rig.R.H.State.Objects.TryGet(Door, out var door));
            door.Locked = false;
            Rig.R.Raw(AceM3Writers.PublicUpdatePropertyInt(++_sequence, pick, AppraisalIds.Structure, left));
            Rig.R.UseDone();
        }

        /// <summary>A lost pick: the line with the uses left (or used up, and the pick gone), the UseDone.</summary>
        public void Fails(uint pick, int left)
        {
            Rig.System(Lost + (left == 0 ? "Your lockpicks are used up." : $"Your lockpicks have {left} uses left."));
            if (left == 0)
            {
                Rig.Removed(pick);
            }
            else
            {
                Rig.R.Raw(AceM3Writers.PublicUpdatePropertyInt(++_sequence, pick, AppraisalIds.Structure, left));
            }

            Rig.R.UseDone();
        }

        public (QuestRun Run, ScenarioStatus Status) Run(params QuestStep[] steps)
        {
            var quest = QuestRig.Quest("lock-test", new QuestDone(null, "never said", null), null, steps);
            return Run(quest);
        }

        public (QuestRun Run, ScenarioStatus Status) Run(Quest quest)
        {
            var (run, status) = Rig.Run(new QuestRun(Rig.Context(), quest, JourneyPlans.FromHome, null), pump: Appraise);
            return ((QuestRun)run, status);
        }

        /// <summary>The door's appraisal (ACE AppraiseInfo: ResistLockpick only while locked, and the Locked bool).</summary>
        private void Appraise()
        {
            var sends = Rig.R.H.Net.Sends;
            while (_identifySeen < sends.Count)
            {
                var send = sends[_identifySeen++];
                if (send.Kind != FakeSendKind.Identify || send.Guid != Door)
                {
                    continue;
                }

                Identifies++;
                var ints = Locked ? ImmutableDictionary<uint, int>.Empty.Add(QuestRun.ResistLockpick, 50) : ImmutableDictionary<uint, int>.Empty;
                Rig.R.H.R.Reducer.OnIdentifyResponse(Rig.R.H.R.Context, new GameEventHeader(WorldActionRig.Player, ++_identify, 0x00C9), new IdentifyResponseMsg(
                    Door, IdentifyResponseFlags.IntStatsTable | IdentifyResponseFlags.BoolStatsTable, true, ints, ImmutableDictionary<uint, long>.Empty, ImmutableDictionary<uint, bool>.Empty.Add(3, Locked),
                    ImmutableDictionary<uint, double>.Empty, ImmutableDictionary<uint, string>.Empty, ImmutableDictionary<uint, uint>.Empty, [], null, null, null, null, null, null, null, null));
            }
        }

        public string Dump => string.Join(" | ", Rig.Lines("unlock").Concat(Rig.Lines("quest_step")));
    }

    private static QuestStep Unlock(int index = 0) => QuestRig.Step(index, QuestStepKind.Unlock, "the Foundry door", target: DoorThing);

    private static QuestStep Go(int index, float x) => QuestRig.Step(index, QuestStepKind.Go, "on", place: new QuestPlace(QuestRig.HomeCell, new Vector3(x, 7.7f, 94), "a spot"));

    [Fact]
    public void A_pick_that_wins_opens_the_door_and_the_step_reads_it()
    {
        var l = new Lock();
        l.Pick(Peerless, 516, 50);
        l.Answers(p => l.Opens(p, 49));

        var (_, status) = l.Run(Unlock(), Go(1, 86));

        Assert.True(status == ScenarioStatus.Failed, l.Dump); // the stand-in quest's done reply is never said: the steps are what is proved
        Assert.Contains(l.Rig.Lines("quest_step: n=0 kind=unlock"), s => s.Contains(" ok=yes ", StringComparison.Ordinal) && s.Contains("opened=picked picks_used=1 tries=1", StringComparison.Ordinal));
        Assert.Single(l.Rig.Lines("unlock: check before: Foundry door (0x7116019F) ResistLockpick 50; Lockpick 0 + Peerless Lockpick +20 = 20"));
        Assert.Single(l.Rig.Events, e => e.StartsWith("recipe:", StringComparison.Ordinal));
    }

    [Fact]
    public void A_lost_pick_is_tried_again_by_the_named_recovery_and_the_second_opens()
    {
        var l = new Lock();
        l.Pick(Peerless, 516, 50);
        l.Answers(p => l.Fails(p, 49), p => l.Opens(p, 48));

        l.Run(Unlock(), Go(1, 86));

        Assert.Contains(l.Rig.Lines("quest_step: n=0 kind=unlock"), s => s.Contains(" ok=yes ", StringComparison.Ordinal) && s.Contains("opened=picked picks_used=2 tries=2", StringComparison.Ordinal));
        Assert.Single(l.Rig.Lines("recovery=pick-again: try 2 of"));
        Assert.Equal(2, l.Rig.Events.Count(e => e.StartsWith("recipe:", StringComparison.Ordinal)));
    }

    [Fact]
    public void The_servers_untrained_answer_stops_the_step_by_name_with_nothing_used()
    {
        var l = new Lock();
        l.Pick(Peerless, 516, 50);
        l.Answers(_ => l.Rig.R.UseDone(0x04B4)); // ACE: GameEventUseDone YouArentTrainedInLockpicking, no ConsumeUnlocker

        var (run, status) = l.Run(Unlock());

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Equal("unlock:untrained", run.FailName);
        Assert.Single(l.Rig.Events, e => e.StartsWith("recipe:", StringComparison.Ordinal));
    }

    [Fact]
    public void Untrained_in_her_own_sheet_no_pick_is_sent()
    {
        var l = new Lock(trained: false);
        l.Pick(Peerless, 516, 50);

        var (run, _) = l.Run(Unlock());

        Assert.Equal("unlock:untrained", run.FailName);
        Assert.DoesNotContain(l.Rig.Events, e => e.StartsWith("recipe:", StringComparison.Ordinal));
    }

    [Fact]
    public void A_pick_used_up_on_a_lost_try_leaves_her_out_of_picks_by_name()
    {
        var l = new Lock();
        l.Pick(Peerless, 516, 1);
        l.Answers(p => l.Fails(p, 0));

        var (run, status) = l.Run(Unlock());

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.True(run.FailName == "unlock:out-of-picks", l.Dump);
        Assert.Contains("Foundry door stayed locked after 1 tries, and she holds no lockpick with a use left", run.Failure, StringComparison.Ordinal);

        var none = new Lock();
        var (bare, _) = none.Run(Unlock());
        Assert.Equal("unlock:no-picks", bare.FailName);
    }

    [Fact]
    public void A_door_unlocked_already_takes_no_pick()
    {
        var l = new Lock(locked: false);
        l.Pick(Peerless, 516, 50);

        l.Run(Unlock(), Go(1, 86));

        Assert.Contains(l.Rig.Lines("quest_step: n=0 kind=unlock"), s => s.Contains(" ok=yes ", StringComparison.Ordinal) && s.Contains("opened=already picks_used=0", StringComparison.Ordinal));
        Assert.Equal(1, l.Identifies);
        Assert.DoesNotContain(l.Rig.Events, e => e.StartsWith("recipe:", StringComparison.Ordinal));
    }

    /// <summary>A lever with its door: the use opens the door (Ethereal) a moment later.</summary>
    private static Lock LeverRig()
    {
        var l = new Lock();
        l.Rig.Npc(Lever, "Lever", LeverWcid, QuestRig.HomeCell, new Vector3(84, 8.5f, 94));
        l.Rig.OnUse[Lever] = () =>
        {
            Assert.True(l.Rig.R.H.State.Objects.TryGet(Door, out var door));
            door.State |= PhysicsState.Ethereal;
        };
        return l;
    }

    private static QuestStep LeverStep(double seconds) =>
        QuestRig.Step(0, QuestStepKind.Use, "the lever", target: new QuestThing(LeverWcid, "Lever")) with { Opens = new QuestOpens(DoorThing, seconds, "test") };

    [Fact]
    public void A_lever_holds_its_window_when_the_next_step_ends_in_time_and_stops_by_name_when_it_does_not()
    {
        var quick = LeverRig();
        quick.Run(LeverStep(30), Go(1, 90));
        Assert.Contains(quick.Rig.Lines("quest_step: n=0 kind=use"), s => s.Contains(" ok=yes ", StringComparison.Ordinal) && s.Contains("door=open window_s=30", StringComparison.Ordinal));
        Assert.Contains(quick.Rig.Lines("quest_step: n=1 kind=go"), s => s.Contains(" ok=yes ", StringComparison.Ordinal));

        var slow = LeverRig();
        slow.Rig.Travel.RunningSteps = _ => 400; // 100 s of walking at the rig's 0.25 s steps
        var (run, status) = slow.Run(LeverStep(30), Go(1, 90));
        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Equal("lever:window-passed", run.FailName);
        Assert.Contains(slow.Rig.Lines("quest_step: n=1 kind=go"), s => s.Contains("fail=lever:window-passed", StringComparison.Ordinal));
    }

    [Fact]
    public void A_lever_named_by_its_guid_is_the_one_used_though_another_of_its_class_stands_nearer()
    {
        const uint Nearer = 0x71160101; // the Keep's 0x701F50E3 beside 0x701F50E4: one weenie, 1.24 m apart, two doors
        Lock Twin()
        {
            var l = LeverRig();
            l.Rig.Npc(Nearer, "Lever", LeverWcid, QuestRig.HomeCell, new Vector3(84, 7.9f, 94));
            return l;
        }

        var named = Twin();
        var step = LeverStep(30) with { Target = new QuestThing(LeverWcid, "Lever") { Guid = Lever } };
        named.Run(step, Go(1, 90));
        Assert.Contains("use:" + Lever.ToString("X8", System.Globalization.CultureInfo.InvariantCulture), named.Rig.Events);
        Assert.DoesNotContain("use:" + Nearer.ToString("X8", System.Globalization.CultureInfo.InvariantCulture), named.Rig.Events);
        Assert.Contains(named.Rig.Lines("quest_step: n=0 kind=use"), s => s.Contains(" ok=yes ", StringComparison.Ordinal));
        Assert.Single(named.Rig.Lines("approach: Lever (7000) by its placed guid 0x71160100"));

        var nearest = Twin();
        var (run, _) = nearest.Run(LeverStep(30), Go(1, 90));
        Assert.Contains("use:" + Nearer.ToString("X8", System.Globalization.CultureInfo.InvariantCulture), nearest.Rig.Events); // no guid: the nearest of the class, the wrong lever
        Assert.Equal("lever:door-not-open", run.FailName);
    }

    [Fact]
    public void A_named_guid_of_another_class_or_out_of_view_stops_by_name_and_nothing_is_used()
    {
        var other = LeverRig();
        var wrong = LeverStep(30) with { Target = new QuestThing(LeverWcid + 1, "Lever") { Guid = Lever } };
        var (run, _) = other.Run(wrong, Go(1, 90));
        Assert.Contains("Lever: another object", run.Failure, StringComparison.Ordinal);
        Assert.DoesNotContain(other.Rig.Events, e => e.StartsWith("use:", StringComparison.Ordinal));

        var gone = LeverRig();
        var unseen = LeverStep(30) with { Target = new QuestThing(LeverWcid, "Lever") { Guid = 0x71160199 } };
        var (missing, _) = gone.Run(unseen, Go(1, 90));
        Assert.Contains("Lever not in view", missing.Failure, StringComparison.Ordinal);
        Assert.DoesNotContain(gone.Rig.Events, e => e.StartsWith("use:", StringComparison.Ordinal));
    }

    [Fact]
    public void A_lever_whose_door_does_not_open_stops_by_name()
    {
        var l = new Lock();
        l.Rig.Npc(Lever, "Lever", LeverWcid, QuestRig.HomeCell, new Vector3(84, 8.5f, 94));

        var (run, _) = l.Run(LeverStep(30), Go(1, 90));

        Assert.Equal("lever:door-not-open", run.FailName);
    }

    [Fact]
    public void A_timed_part_met_runs_on_and_one_passed_stops_the_quest_by_name()
    {
        Quest Timed(double seconds) => QuestRig.Quest("timed", new QuestDone(null, "never said", null), null, Go(0, 86), Go(1, 88), Go(2, 90)) with { TimedPart = new QuestTimedPart(0, 1, seconds, "test") };

        var met = new Lock();
        met.Run(Timed(60));
        Assert.Contains(met.Rig.Lines("quest_step: n=2 kind=go"), s => s.Contains(" ok=yes ", StringComparison.Ordinal));

        var late = new Lock();
        late.Rig.Travel.RunningSteps = _ => 200; // 50 s a walk: the second ends past 60 s
        var (run, status) = late.Run(Timed(60));
        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Equal("deadline:passed", run.FailName);
        Assert.Empty(late.Rig.Lines("quest_step: n=2 kind=go"));
    }

    [Fact]
    public void An_order_whose_skill_cannot_be_priced_is_refused_before_anything_is_sent()
    {
        var l = new Lock(trained: false);
        var quest = QuestRig.Quest("needs", new QuestDone(null, "never said", null), null, Go(0, 86)) with { NeedsSkill = new QuestSkillNeed(MageTemplate.Lockpick, "Lockpick", 300, "test") };

        var (run, _) = l.Run(quest);

        Assert.Equal("skill:no-tables", run.FailName); // the rig's view holds no SkillTable or XpTable
        Assert.Empty(l.Rig.Lines("quest_step: n=0"));
        Assert.DoesNotContain(l.Rig.R.H.Net.Sends, s => s.Kind is FakeSendKind.TrainSkill or FakeSendKind.RaiseSkill);
    }
}
