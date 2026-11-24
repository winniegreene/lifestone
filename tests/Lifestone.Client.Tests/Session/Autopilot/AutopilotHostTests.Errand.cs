using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The runner's compiled errands over the dial (docs/instructions.md section 3, "Compiled errands"; checklist items B24 and B25; decisions E1 and E2), over the registry the game uses. The row halves, the compiler and the compiled
/// quest's station are the test's own (the real ones are proved in <c>ErrandKindsTests</c>, <c>ErrandCompilerTests</c>, <c>QuestStationCompiledTests</c> and, end to end, <c>ErrandEndToEndTests</c>); the lines are real, read
/// from the catalogs (a travel place, a vendor in it and two of its wares), so the rows' line checks pass. Proved: adjacent errand items under stop-group are one scenario order; its fused items read <c>running</c> named <c>fused:&lt;lead&gt;</c> while it is taken and each ends from its own result; a failed item fails and
/// cancels what follows it; under <c>next</c> a go and its act are one order and every other item its own; a fused item's cancel, move and clear are too late once its lead is asked; a replaced run is asked again with the items; a
/// book round trip marks the fusion again; and at the dial, a <c>[go, buy]</c> group runs one compiled quest from home and ends there with two done reports, a failed one leaves the run going with no recovery spent, a death gets one
/// retry and then <c>errand:&lt;key&gt;:cut-again</c>, and an errand that leaves her elsewhere ends with her way home. A lone go is refused <c>go-alone:no-purpose</c>. The quest order's gate reaches its report as a warning (owner
/// ruling 5).
/// </summary>
public sealed partial class AutopilotHostTests
{
    private const uint ErrandWare = 6353; // the scripted kind's own ware (the plans carry it; the lines carry the catalog's)

    /// <summary>The catalogs' own lines: a travel place, a routed vendor in it and two of its wares (read from <see cref="PlaceStands"/>, never typed).</summary>
    private static (string Place, string Vendor, uint Ware1, uint Ware2) ErrandFacts()
    {
        var vendor = PlaceStands.Vendors.First(v => v.PlaceKey is not null && v.Sells.Count >= 2 && PlaceStands.VendorRefusal(v.Key) is null && PlaceStands.Place(v.PlaceKey) is not null);
        return (vendor.PlaceKey!, vendor.Key, vendor.Sells[0].Wcid, vendor.Sells[1].Wcid);
    }

    /// <summary>The scripted errand kind: nothing already true, nothing refused (unless <see cref="Refuses"/> names a refusal), every item shown done once its steps passed.</summary>
    private sealed class ErrandKind : IErrandKind
    {
        /// <summary>The take's refusal of an item, or null (none).</summary>
        public Func<ErrandItem, ErrandRefusal?>? Refuses { get; init; }

        public ErrandRefusal? Before(OrderTurn turn, ErrandItem item) => Refuses?.Invoke(item);

        public ErrandEvidence? Already(OrderTurn turn, ErrandItem item) => null;

        public IReadOnlyList<ErrandStepPlan> Plan(OrderTurn turn, ErrandItem item) => item.Do == "equip"
            ? [new ErrandStepPlan(QuestStepKind.Wear, "wear it", null, null, new QuestThing(ErrandWare, "the ware"), null, new QuestExpect(null, null, null), "the test's own plan", ItemGuid: 0x80001234)]
            : [new ErrandStepPlan(QuestStepKind.Buy, "buy it", null, new QuestThing(ErrandWare + 1, "a vendor"), new QuestThing(ErrandWare, "the ware"), 1, new QuestExpect(null, null, null), "the test's own plan")];

        public ErrandEvidence? Proof(OrderTurn turn, ErrandItem item, bool stepsPassed) => stepsPassed ? new ErrandEvidence("done", "scripted: " + item.Id + " is shown done") : null;
    }

    private static CompiledErrand ErrandCompile(string key, string name, QuestPlace start, IReadOnlyList<(ErrandItem Item, IReadOnlyList<ErrandStepPlan> Steps)> items, DateTimeOffset at)
    {
        var steps = new List<QuestStep>();
        var map = new List<(string, int, int)>();
        foreach (var (item, plans) in items)
        {
            var first = steps.Count;
            foreach (var p in plans)
            {
                steps.Add(TrophyQuestTests.Step(steps.Count, p.Kind, p.What) with { Target = p.Target, Item = p.Item, Count = p.Count, Expect = p.Expect, Source = $"order {item.Id} step {steps.Count}: {p.Fact}", ItemGuid = p.ItemGuid });
            }

            map.Add((item.Id, first, steps.Count - 1));
        }

        return new CompiledErrand(new Quest { Key = key, Name = name, Giver = null, Start = start, Steps = steps, Done = new QuestDone(null, ErrandCompiler.DoneSentinel, null), TimerSeconds = null, Sources = ["the test's own compile"], Compiled = true }, map);
    }

    /// <summary>
    /// The den rig running, the runner over the registry the game uses, each compiled quest's station given by <paramref name="errand"/> (its key and step) and every scenario the dial builds given the test's row halves and compiler.
    /// </summary>
    private (Rig Rig, CommandRunner Runner, List<string> Keys) ErrandRig(Func<StationSpec, Rig, IStationRun?> errand, List<string>? lines = null)
    {
        var rig = new Rig(output, Den, new AutopilotOptions());
        var keys = new List<string>();
        rig.World.Factory.Script = spec => spec.Kind == StationKinds.Quest && spec.Arguments[JourneyPlans.QuestArgument] is var key && key.StartsWith(ErrandCompiler.KeyPrefix, StringComparison.Ordinal)
            ? Logged(keys, key, errand(spec, rig))
            : null;
        var dial = new DialCommandTarget(rig.Host, () => rig.View, person =>
        {
            rig.Host.Toggle(rig.View, person ? null : "steer", AutopilotHostLogic.ResumeReason);
            return "pressed";
        }, via => rig.Host.StopHere(rig.View, via));
        var runner = new CommandRunner(CommandRegistry.Default, dial, rig.World.Trip.Context().Log);
        if (lines is not null)
        {
            runner.Line += lines.Add;
        }

        rig.Host.AfterRun = runner.ClaimEnd;
        rig.Host.Toggle(rig.View);
        Assert.True(ErrandFrames(rig, runner, () => rig.Fighting()), "the run never reached its first fight");
        return (rig, runner, keys);
    }

    private static IStationRun? Logged(List<string> keys, string key, IStationRun? run)
    {
        keys.Add(key);
        return run;
    }

    /// <summary>Frames of the dial, then the runner, each scenario given the test's row halves and compiler before it can take an order.</summary>
    private static bool ErrandFrames(Rig rig, CommandRunner runner, Func<bool> reached, int frames = 40000, Action? perFrame = null)
    {
        for (var i = 0; i < frames; i++)
        {
            if (rig.Host.Scenario is { ErrandKindsForTest: null } scenario)
            {
                var kind = new ErrandKind();
                scenario.ErrandKindsForTest = _ => kind;
                scenario.ErrandCompileForTest = ErrandCompile;
            }

            if (reached())
            {
                return true;
            }

            rig.Frame();
            runner.Tick();
            perFrame?.Invoke();
        }

        return reached();
    }

    /// <summary>A compiled quest's scripted station, ending at its first step with <paramref name="fields"/> (well when <paramref name="ok"/>).</summary>
    private static ScriptedRun ErrandEnds(StationSpec spec, bool ok, string fields) =>
        new(spec.Name, _ => ok ? ScenarioStatus.Succeeded : ScenarioStatus.Failed, () => $"key={spec.Arguments[JourneyPlans.QuestArgument]} from={spec.Arguments[JourneyPlans.FromArgument]} {fields}") { Failure = ok ? null : "scripted failure" };

    private static GroupResult ErrandGroup(CommandRunner runner, string onFail, params string[] lines) =>
        runner.SubmitGroup([.. lines.Select((l, i) => new CommandItem(l, "g." + (i + 1).ToString(CultureInfo.InvariantCulture), l.Split(' ')[0]))], "g", "director", "desk", dryRun: false, onFail, front: false, lifeUtc: null);

    private static (CommandEntryState, string)[] States(GroupResult group) => [.. group.Entries.Select(e => (e.State, e.Name))];

    // ------------------------------------------------------------------------------------------------ B24: the fusion

    [Fact]
    public void Three_adjacent_errand_items_are_one_scenario_order_its_fused_items_read_fused_while_taken_and_each_ends_from_its_result()
    {
        var (place, vendor, w1, w2) = ErrandFacts();
        var (rig, runner, keys) = ErrandRig((spec, _) => ErrandEnds(spec, ok: true, "steps=3/3 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none"));
        var group = ErrandGroup(runner, CommandRunner.OnFailStopGroup, $"go {place}", $"buy {w1} 1 {vendor}", $"buy {w2} 1 {vendor}");
        Assert.Null(group.Refusal);
        var (lead, second, third) = (group.Entries[0], group.Entries[1], group.Entries[2]);
        var fused = new List<string>();

        Assert.True(ErrandFrames(rig, runner, () => third.Final, perFrame: () =>
        {
            if (lead.State == CommandEntryState.Running && !fused.Contains(second.Name + "|" + third.Name))
            {
                fused.Add(second.Name + "|" + third.Name);
            }
        }));

        Assert.Contains("fused:g.1|fused:g.1", fused);
        Assert.Equal([(CommandEntryState.Done, "done"), (CommandEntryState.Done, "done"), (CommandEntryState.Done, "done")], States(group));
        Assert.Equal(["order.g.1"], keys); // one compiled quest for the three
        Assert.Equal(ScenarioOrderKind.Errand, lead.Order!.Kind);
        Assert.Equal(["g.1", "g.2", "g.3"], lead.Order.Errand!.Items.Select(i => i.Id));
        Assert.Equal(["go", "buy", "buy"], lead.Order.Errand.Items.Select(i => i.Do));
        Assert.Equal((null, null), (second.Order, third.Order)); // never asked by itself
        Assert.Equal(AutopilotMode.Running, rig.Host.Mode);
        rig.Host.Dispose();
    }

    [Fact]
    public void A_failed_second_item_ends_failed_by_its_token_and_cancels_the_third_and_the_lead_ends_by_its_own_result()
    {
        var (place, vendor, w1, w2) = ErrandFacts();
        var (rig, runner, _) = ErrandRig((spec, _) => ErrandEnds(spec, ok: false, "steps=1/3 done=no xp=+0 reward_line=0 timer=none ok=no fail=buy:purse-short"));
        var group = ErrandGroup(runner, CommandRunner.OnFailStopGroup, $"go {place}", $"buy {w1} 1 {vendor}", $"buy {w2} 1 {vendor}");

        Assert.True(ErrandFrames(rig, runner, () => group.Entries.All(e => e.Final)));

        Assert.Equal([(CommandEntryState.Done, "done"), (CommandEntryState.Failed, "buy:purse-short"), (CommandEntryState.Cancelled, "group-failed:g.2")], States(group));
        Assert.Equal(AutopilotMode.Running, rig.Host.Mode);
        rig.Host.Dispose();
    }

    [Fact]
    public void Under_on_fail_next_a_go_and_its_act_are_one_order_and_every_other_errand_item_its_own()
    {
        var (place, vendor, w1, _) = ErrandFacts();
        var (rig, runner, keys) = ErrandRig((spec, _) => ErrandEnds(spec, ok: true, "steps=9/9 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none"));
        var group = ErrandGroup(runner, CommandRunner.OnFailNext, $"go {place}", $"buy {w1} 1 {vendor}", $"equip {w1}");

        Assert.True(ErrandFrames(rig, runner, () => group.Entries.All(e => e.Final)));

        Assert.Equal(["order.g.1", "order.g.3"], keys); // [go, buy], then [equip]
        Assert.Equal([(CommandEntryState.Done, "done"), (CommandEntryState.Done, "done"), (CommandEntryState.Done, "done")], States(group));
        Assert.Equal(["g.3"], group.Entries[2].Order!.Errand!.Items.Select(i => i.Id));
        rig.Host.Dispose();
    }

    [Fact]
    public void A_fused_items_cancel_move_and_clear_are_too_late_once_its_lead_is_asked()
    {
        var (place, vendor, w1, w2) = ErrandFacts();
        var (rig, runner, _) = ErrandRig((spec, _) => ErrandEnds(spec, ok: true, "steps=3/3 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none"));
        var group = ErrandGroup(runner, CommandRunner.OnFailStopGroup, $"go {place}", $"buy {w1} 1 {vendor}", $"buy {w2} 1 {vendor}");
        Assert.Equal(CommandEntryState.Waiting, group.Entries[0].State); // asked of the run at once

        Assert.Equal("too-late", runner.CancelItem("g.2", "director", owner: false));
        Assert.Equal("too-late", runner.Move("g.3", 0, "director", owner: false));
        Assert.Equal(0, runner.ClearBy("director", owner: false));
        Assert.Equal("too-late", runner.Cancel(group.Entries[2], "the test"));
        Assert.All(group.Entries.Skip(1), e => Assert.False(e.Final));

        Assert.True(ErrandFrames(rig, runner, () => group.Entries.All(e => e.Final)));
        Assert.All(group.Entries, e => Assert.Equal((CommandEntryState.Done, "done"), (e.State, e.Name)));
        rig.Host.Dispose();
    }

    [Fact]
    public void A_persons_clear_leaves_the_fused_items_of_an_asked_lead_with_it_and_says_how_many_stay()
    {
        var (place, vendor, w1, w2) = ErrandFacts();
        var (rig, runner, _) = ErrandRig((spec, _) => ErrandEnds(spec, ok: true, "steps=3/3 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none"));
        var group = ErrandGroup(runner, CommandRunner.OnFailStopGroup, $"go {place}", $"buy {w1} 1 {vendor}", $"buy {w2} 1 {vendor}");
        Assert.Equal(CommandEntryState.Waiting, group.Entries[0].State); // asked of the run at once

        var dry = runner.Submit("clear", "chat", person: true, dryRun: true);
        Assert.Contains("would take off 0 queued order(s); 2 stay with g.1, whose compiled quest carries them", dry.Lines[0], StringComparison.Ordinal);
        var clear = runner.Submit("clear", "chat", person: true);
        Assert.Contains("0 queued order(s) taken off; 2 stay with g.1, whose compiled quest carries them", clear.Lines[0], StringComparison.Ordinal);
        Assert.All(group.Entries.Skip(1), e => Assert.False(e.Final));

        Assert.True(ErrandFrames(rig, runner, () => group.Entries.All(e => e.Final)));
        Assert.All(group.Entries, e => Assert.Equal((CommandEntryState.Done, "done"), (e.State, e.Name)));
        Assert.Equal(["g.1", "g.2", "g.3"], group.Entries[0].Order!.Errand!.Items.Select(i => i.Id));
        rig.Host.Dispose();
    }

    [Theory]
    [InlineData(CommandRunner.OnFailStopGroup)]
    [InlineData(CommandRunner.OnFailNext)]
    public void A_go_whose_act_was_cancelled_before_its_lead_was_asked_ends_go_alone_and_nothing_is_asked(string onFail)
    {
        var (place, vendor, w1, _) = ErrandFacts();
        var (rig, runner, keys) = ErrandRig((spec, _) => ErrandEnds(spec, ok: true, "steps=2/2 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none"));
        var trip = runner.Submit("trip", "desk", "t1", by: "director", kind: "trip");
        Assert.Equal(CommandEntryState.Waiting, trip.State); // the go's group waits behind it, unasked
        var group = ErrandGroup(runner, onFail, $"go {place}", $"buy {w1} 1 {vendor}");

        Assert.Null(runner.CancelItem("g.2", "director", owner: false));
        Assert.True(ErrandFrames(rig, runner, () => group.Entries[0].Final));

        Assert.Equal([(CommandEntryState.Cancelled, "go-alone:no-purpose"), (CommandEntryState.Cancelled, "cancelled")], States(group));
        Assert.Contains("item g.2 (buy) ended cancelled:cancelled before the go was asked", group.Entries[0].Detail, StringComparison.Ordinal);
        Assert.Null(group.Entries[0].Order); // nothing asked of the run
        Assert.DoesNotContain("order.g.1", keys); // and no compiled quest walked her
        rig.Host.Dispose();
    }

    [Theory]
    [InlineData(CommandRunner.OnFailStopGroup)]
    [InlineData(CommandRunner.OnFailNext)]
    public void A_take_refusal_of_the_second_item_ends_it_by_its_token_and_the_go_before_it_group_failed_by_it(string onFail)
    {
        var (place, vendor, w1, _) = ErrandFacts();
        var (rig, runner, keys) = ErrandRig((spec, _) => ErrandEnds(spec, ok: true, "steps=2/2 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none"));
        var refusing = new ErrandKind { Refuses = item => item.Id == "g.2" ? new ErrandRefusal("pack-full", "the test's pack is full") : null };
        rig.Host.Scenario!.ErrandKindsForTest = _ => refusing;
        var group = ErrandGroup(runner, onFail, $"go {place}", $"buy {w1} 1 {vendor}");

        Assert.True(ErrandFrames(rig, runner, () => group.Entries.All(e => e.Final)));

        Assert.Equal([(CommandEntryState.Cancelled, "group-failed:g.2"), (CommandEntryState.Refused, "pack-full")], States(group));
        Assert.Contains("the test's pack is full", group.Entries[1].Detail, StringComparison.Ordinal);
        Assert.Contains("item g.2 failed first", group.Entries[0].Detail, StringComparison.Ordinal);
        Assert.Empty(keys); // refused at the take: no station
        rig.Host.Dispose();
    }

    [Fact]
    public void A_persons_stop_mid_errand_fails_the_items_whose_steps_ran_and_cancels_the_ones_never_reached()
    {
        var (place, vendor, w1, w2) = ErrandFacts();
        var (rig, runner, _) = ErrandRig((spec, _) => new ScriptedRun(spec.Name, _ => null, () => $"key={spec.Arguments[JourneyPlans.QuestArgument]} from=home steps=1/3 done=no ok=no fail=none")); // the quest runs on
        var group = ErrandGroup(runner, CommandRunner.OnFailStopGroup, $"go {place}", $"buy {w1} 1 {vendor}", $"buy {w2} 1 {vendor}");
        var lead = group.Entries[0];

        Assert.True(ErrandFrames(rig, runner, () => lead.State == CommandEntryState.Running));
        Assert.Equal(new (string, int, int)[] { ("g.1", 0, 0), ("g.2", 1, 1), ("g.3", 2, 2) }, lead.Order!.Map!); // the test's compile: one step an item
        lead.Order.ShownStep = 1; // the scripted station is no quest run, so the test writes the step the scenario reads from one (QuestRun.CurrentStep): the quest stands in g.2's step
        runner.StopByPerson("the test");

        Assert.Equal([(CommandEntryState.Failed, "person-stopped"), (CommandEntryState.Failed, "person-stopped"), (CommandEntryState.Cancelled, "person-stopped")], States(group));
        Assert.Contains("its steps 1-1 were under way at step 2 of 3", group.Entries[1].Detail, StringComparison.Ordinal);
        Assert.Contains("its steps 2-2 were not reached", group.Entries[2].Detail, StringComparison.Ordinal);
        rig.Host.Dispose();
    }

    [Theory]
    [InlineData(CommandRunner.OnFailStopGroup)]
    [InlineData(CommandRunner.OnFailNext)]
    public void An_unasked_leads_fused_item_whose_life_ends_with_its_lead_ends_expired(string onFail)
    {
        var (place, vendor, w1, _) = ErrandFacts();
        var dial = new SetDial(); // off: the group waits held
        var runner = new CommandRunner(CommandRegistry.Default, dial, NullLogSink.Instance);
        var group = runner.SubmitGroup([new CommandItem($"go {place}", "g.1", "go"), new CommandItem($"buy {w1} 1 {vendor}", "g.2", "buy")], "g", "director", "desk", dryRun: false, onFail, front: false, lifeUtc: dial.Utc.AddSeconds(1));
        Assert.Equal(["held:not-running", "queued"], group.Entries.Select(e => e.Name));

        dial.Utc = dial.Utc.AddSeconds(2);
        runner.Tick();

        Assert.Equal([(CommandEntryState.Cancelled, "expired"), (CommandEntryState.Cancelled, "expired")], States(group));
    }

    [Fact]
    public void A_death_on_the_go_leg_leaves_a_give_never_reached_plain_and_the_retry_asks_it_with_its_go()
    {
        var target = PlaceStands.Targets.First(t => t.Stand is not null).Key; // a catalog quest step's NPC in a travel place
        var takes = 0;
        var (rig, runner, keys) = ErrandRig((spec, r) => ++takes == 1
            ? new ScriptedRun(spec.Name, step =>
            {
                if (step == 0)
                {
                    r.World.Trip.Vendor.H.R.Bus.Publish(new PlayerDied("You have been slain on the errand!", 0, DeathNoticeSource.VictimNotification));
                }

                return null; // the death drops the station on the go's step
            }, () => $"key={spec.Arguments[JourneyPlans.QuestArgument]} from=home steps=0/2 done=no ok=no fail=none")
            : ErrandEnds(spec, ok: true, "steps=2/2 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none"));
        var group = ErrandGroup(runner, CommandRunner.OnFailStopGroup, $"go npc {target}", $"give {target} {ErrandWare}");

        Assert.True(ErrandFrames(rig, runner, () => group.Entries.All(e => e.Final), frames: 80000));

        Assert.Equal(["order.g.1", "order.g.1"], keys); // the one retry
        Assert.Equal([(CommandEntryState.Done, "done"), (CommandEntryState.Done, "done")], States(group));
        Assert.Equal(["g.1", "g.2"], group.Entries[0].Order!.Errand!.Items.Select(i => i.Id)); // the retry asked the give with its go
        Assert.Equal((1, 0), (group.Entries[0].Cuts, group.Entries[1].Cuts)); // the give's step was never reached: no cut is counted on it
        rig.Host.Dispose();
    }

    [Fact]
    public void A_cut_after_the_quest_reached_a_give_ends_it_resume_uncertain_and_its_go_is_not_walked_alone()
    {
        var target = PlaceStands.Targets.First(t => t.Stand is not null).Key;
        var takes = 0;
        CommandEntry? lead = null;
        var (rig, runner, keys) = ErrandRig((spec, r) => ++takes == 1
            ? new ScriptedRun(spec.Name, step =>
            {
                if (step == 1)
                {
                    r.World.Trip.Vendor.H.R.Bus.Publish(new PlayerDied("You have been slain on the errand!", 0, DeathNoticeSource.VictimNotification));
                }

                return null;
            }, () => $"key={spec.Arguments[JourneyPlans.QuestArgument]} from=home steps=1/2 done=no ok=no fail=none")
            : ErrandEnds(spec, ok: true, "steps=2/2 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none"));
        var group = ErrandGroup(runner, CommandRunner.OnFailStopGroup, $"go npc {target}", $"give {target} {ErrandWare}");
        lead = group.Entries[0];

        Assert.True(ErrandFrames(rig, runner, () => group.Entries.All(e => e.Final), frames: 80000, perFrame: () =>
        {
            if (lead.State == CommandEntryState.Running && lead.Order is { ShownStep: null } order)
            {
                order.ShownStep = 1; // the scripted station is no quest run: the test writes the step the scenario reads from one (QuestRun.CurrentStep), the give's
            }
        }));

        Assert.Equal(["order.g.1"], keys); // never walked again
        Assert.Equal([(CommandEntryState.Cancelled, "go-alone:no-purpose"), (CommandEntryState.Failed, CommandRunner.ResumeUncertain)], States(group));
        Assert.Contains($"item g.2 (give) ended failed:{CommandRunner.ResumeUncertain} before the go was asked", lead.Detail, StringComparison.Ordinal);
        rig.Host.Dispose();
    }

    [Fact]
    public void A_book_give_never_asked_is_asked_at_its_take_and_one_saved_taken_ends_resume_uncertain()
    {
        var target = PlaceStands.Targets.First(t => t.Stand is not null).Key;
        var store = BookOf(0, Saved("d1", $"give {target} {ErrandWare}", CommandEntryState.Queued, "queued"), Saved("d2", $"give {target} {ErrandWare + 1}", CommandEntryState.Running, "taken", number: 2));
        var dial = new SetDial { Mode = AutopilotMode.Running }; // no scenario: an order asked of it is refused not-running

        var runner = new CommandRunner(CommandRegistry.Default, dial, NullLogSink.Instance, new OrderBookBinding(store, BookName, BookBoot));
        var (queued, taken) = (runner.Queued[0], runner.Queued[1]);
        runner.Tick();

        Assert.Equal((CommandEntryState.Refused, "not-running", 1), (queued.State, queued.Name, queued.Attempts)); // asked: it never began
        Assert.Equal((CommandEntryState.Failed, CommandRunner.ResumeUncertain), (taken.State, taken.Name)); // taken when the process ended: it may have given
    }

    [Fact]
    public void A_book_give_fused_under_a_go_never_asked_is_asked_with_its_go()
    {
        var target = PlaceStands.Targets.First(t => t.Stand is not null).Key;
        var store = BookOf(
            0,
            Saved("g.1", $"go npc {target}", CommandEntryState.Queued, "queued", group: "g", item: 1),
            Saved("g.2", $"give {target} {ErrandWare}", CommandEntryState.Queued, "queued", number: 2, group: "g", item: 2));
        var dial = new SwapDial { Scenario = new ApWorld(Den, output).Autopilot(new AutopilotOptions()), CharacterName = BookName };

        var runner = new CommandRunner(CommandRegistry.Default, dial, NullLogSink.Instance, new OrderBookBinding(store, BookName, BookBoot));
        var (lead, give) = (runner.Queued[0], runner.Queued[1]);
        runner.Tick();

        Assert.False(give.Final);
        Assert.Equal(CommandEntryState.Waiting, lead.State);
        Assert.Equal(["g.1", "g.2"], lead.Order!.Errand!.Items.Select(i => i.Id));
    }

    [Fact]
    public void A_lone_go_is_refused_go_alone_no_purpose_and_the_rows_line_check_refuses_by_name()
    {
        var (place, _, _, _) = ErrandFacts();
        var runner = new CommandRunner(CommandRegistry.Default, new SetDial(), NullLogSink.Instance);

        var alone = runner.Submit("go " + place, "chat", person: true);
        Assert.Equal((CommandEntryState.Refused, "go-alone:no-purpose"), (alone.State, alone.Name));
        Assert.Contains("it is the group's last item", alone.Detail, StringComparison.Ordinal);

        var nowhere = runner.Submit("go no-such-place", "chat", person: true);
        Assert.Equal((CommandEntryState.Refused, "unknown-place"), (nowhere.State, nowhere.Name)); // the go row's own catalog check, through the runner's Read
        Assert.Empty(runner.Queued);
    }

    [Fact]
    public void The_errand_items_dedupe_keys_name_the_kind_and_every_argument_and_a_go_has_none()
    {
        var (place, vendor, w1, w2) = ErrandFacts();
        var runner = new CommandRunner(CommandRegistry.Default, new SetDial(), NullLogSink.Instance);

        var group = ErrandGroup(runner, CommandRunner.OnFailStopGroup, $"go {place}", $"buy {w1} 1 {vendor}", $"equip 0x8000ABCD");

        var ware = w1.ToString(CultureInfo.InvariantCulture);
        Assert.Equal([null, $"buy|{ware}|1|{vendor}", "equip|0x8000abcd"], group.Entries.Select(e => e.Intent));
        var more = runner.SubmitGroup([new CommandItem($"buy {w1} 2", "h.1", "buy")], "h", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        Assert.Null(more.Refusal); // another count is another order
        var again = runner.SubmitGroup([new CommandItem($"buy {w1} 1 {vendor}", "i.1", "buy")], "i", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        Assert.Equal("same-intent:g.2", again.Refusal); // a model's true repeat of a live item

        // a second errand to the same town, and one group that goes back to a town, are not repeats: the go serves the act after it
        var town = runner.SubmitGroup([new CommandItem($"go {place}", "j.1", "go"), new CommandItem($"buy {w2} 1 {vendor}", "j.2", "buy"), new CommandItem($"go {place}", "j.3", "go"), new CommandItem($"buy {w2} 3 {vendor}", "j.4", "buy")], "j", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        Assert.Null(town.Refusal);
    }

    [Fact]
    public void A_replaced_run_is_asked_again_with_the_errand_items()
    {
        var (place, vendor, w1, _) = ErrandFacts();
        var first = new ApWorld(Den, output).Autopilot(new AutopilotOptions());
        var dial = new SwapDial { Scenario = first };
        var runner = new CommandRunner(CommandRegistry.Default, dial, NullLogSink.Instance);
        var group = ErrandGroup(runner, CommandRunner.OnFailStopGroup, $"go {place}", $"buy {w1} 1 {vendor}");
        var asked = group.Entries[0].Order!;
        Assert.Same(asked, first.Order);

        var fresh = new ApWorld(Den, output).Autopilot(new AutopilotOptions());
        dial.Scenario = fresh;
        runner.Tick();

        var again = group.Entries[0].Order!;
        Assert.NotSame(asked, again);
        Assert.Same(again, fresh.Order);
        Assert.Equal((ScenarioOrderKind.Errand, "order.g.1"), (again.Kind, again.Arg));
        Assert.Equal(["g.1", "g.2"], again.Errand!.Items.Select(i => i.Id));
    }

    [Fact]
    public void A_book_round_trip_marks_the_fusion_again_over_the_live_items()
    {
        var (place, vendor, w1, w2) = ErrandFacts();
        var store = BookOf(
            0,
            Saved("g.1", $"go {place}", CommandEntryState.Running, "taken", group: "g", item: 1),
            Saved("g.2", $"buy {w1} 1 {vendor}", CommandEntryState.Running, "fused:g.1", number: 2, group: "g", item: 2),
            Saved("g.3", $"buy {w2} 1 {vendor}", CommandEntryState.Running, "fused:g.1", number: 3, group: "g", item: 3));

        var runner = new CommandRunner(CommandRegistry.Default, new SetDial(), NullLogSink.Instance, new OrderBookBinding(store, BookName, BookBoot));

        var (lead, second, third) = (runner.Queued[0], runner.Queued[1], runner.Queued[2]);
        Assert.Equal(["g.1", "g.2", "g.3"], runner.Queued.Select(e => e.Id));
        Assert.Equal([second, third], lead.FuseMembers);
        Assert.Equal((lead, lead), (second.FuseLead, third.FuseLead));
        Assert.Null(lead.FuseLead);
        Assert.All(runner.Queued, e => Assert.Equal((CommandEntryState.Queued, "held:resume"), (e.State, e.Name)));
    }

    // ------------------------------------------------------------------------------------------------ B25: the dial-level take

    [Fact]
    public void A_go_and_buy_group_taken_at_home_runs_one_compiled_quest_from_home_and_ends_at_home_with_two_done_reports()
    {
        var (place, vendor, w1, _) = ErrandFacts();
        var (rig, runner, keys) = ErrandRig((spec, _) => ErrandEnds(spec, ok: true, "steps=2/2 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none"));
        var group = ErrandGroup(runner, CommandRunner.OnFailStopGroup, $"go {place}", $"buy {w1} 2 {vendor}");

        Assert.True(ErrandFrames(rig, runner, () => group.Entries.All(e => e.Final)));

        Assert.Equal([(CommandEntryState.Done, "done"), (CommandEntryState.Done, "done")], States(group));
        Assert.Equal(["order.g.1"], keys);
        var order = group.Entries[0].Order!;
        Assert.Equal(("known-state", true), (order.TakenAt, order.WentHome)); // asked in a fight: its lull sent her home, and the home known state took it
        var spec = rig.World.Factory.Made.Last(s => s.Kind == StationKinds.Quest);
        Assert.Equal(JourneyPlans.FromHome, spec.Arguments[JourneyPlans.FromArgument]);
        Assert.Equal(AutopilotPlace.Home, AutopilotScenario.Classify(rig.View.State, rig.World.Ground)); // the group ended at home
        Assert.Contains("the compiled errand order.g.1: errand-done:order.g.1", group.Entries[1].Detail, StringComparison.Ordinal);
        Assert.Equal(AutopilotMode.Running, rig.Host.Mode);
        rig.Host.Dispose();
    }

    [Fact]
    public void A_failed_compiled_errand_leaves_the_run_going_and_spends_no_watchdog_recovery()
    {
        var (place, vendor, w1, _) = ErrandFacts();
        var (rig, runner, _) = ErrandRig((spec, _) => ErrandEnds(spec, ok: false, "steps=0/2 done=no xp=+0 reward_line=0 timer=none ok=no fail=go:hop:test-edge"));
        var group = ErrandGroup(runner, CommandRunner.OnFailStopGroup, $"go {place}", $"buy {w1} 2 {vendor}");

        Assert.True(ErrandFrames(rig, runner, () => group.Entries.All(e => e.Final)));
        Assert.True(ErrandFrames(rig, runner, () => rig.Fighting()), "the run did not go on after the failed errand");

        Assert.Equal([(CommandEntryState.Failed, "go:hop:test-edge"), (CommandEntryState.Cancelled, "group-failed:g.1")], States(group));
        Assert.Equal(0, rig.Host.Scenario!.SeatCarry.WatchdogRecoveries);
        Assert.Null(rig.Host.Scenario.StopName);
        Assert.Equal(AutopilotMode.Running, rig.Host.Mode);
        rig.Host.Dispose();
    }

    [Fact]
    public void A_death_mid_errand_gets_one_retry_and_then_fails_errand_cut_again()
    {
        var (place, vendor, w1, _) = ErrandFacts();
        var deaths = 0;
        var (rig, runner, keys) = ErrandRig((spec, r) => new ScriptedRun(spec.Name, step =>
        {
            if (step == 0)
            {
                deaths++;
                r.World.Trip.Vendor.H.R.Bus.Publish(new PlayerDied("You have been slain on the errand!", 0, DeathNoticeSource.VictimNotification));
            }

            return null; // the death drops the station
        }, () => $"key={spec.Arguments[JourneyPlans.QuestArgument]} from=home steps=0/2 done=no ok=no fail=none"));
        var group = ErrandGroup(runner, CommandRunner.OnFailStopGroup, $"go {place}", $"buy {w1} 2 {vendor}");

        Assert.True(ErrandFrames(rig, runner, () => group.Entries.All(e => e.Final), frames: 80000));

        Assert.Equal(2, deaths); // the one retry, then no more
        Assert.Equal(["order.g.1", "order.g.1"], keys);
        Assert.Equal([(CommandEntryState.Failed, "errand:order.g.1" + CommandRunner.CutAgainSuffix), (CommandEntryState.Cancelled, "group-failed:g.1")], States(group));
        Assert.Equal(2, group.Entries[0].Cuts);
        rig.Host.Dispose();
    }

    [Fact]
    public void An_errand_that_leaves_her_elsewhere_ends_with_her_way_home()
    {
        var (place, vendor, w1, _) = ErrandFacts();
        var routes = Lifestone.Client.Session.Travel.TravelRoutes.Default;
        var away = PlaceStands.Vendors.First(v => v.PlaceKey is { } key && key != routes.StartPlace && v.Cell >> 16 != Lifestone.Client.Session.Scenarios.Journey.JourneyGrounds.HoltburgLandblock && v.Cell >> 16 != GroundCatalog.Get(Den).Home.LifestoneCell >> 16); // a stand the catalogs place away from home
        var (rig, runner, _) = ErrandRig((spec, r) => new ScriptedRun(spec.Name, _ =>
        {
            r.World.Trip.Vendor.StandAt(away.Cell, away.Point ?? default); // the compiled quest left her at a stand away from home
            return ScenarioStatus.Succeeded;
        }, () => $"key={spec.Arguments[JourneyPlans.QuestArgument]} from=home steps=2/2 done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none"));
        var group = ErrandGroup(runner, CommandRunner.OnFailStopGroup, $"go {place}", $"buy {w1} 2 {vendor}");

        Assert.True(ErrandFrames(rig, runner, () => group.Entries.All(e => e.Final)));
        Assert.NotEqual(AutopilotPlace.Home, AutopilotScenario.Classify(rig.View.State, rig.World.Ground)); // where the errand left her: not home
        Assert.True(ErrandFrames(rig, runner, () => AutopilotScenario.Classify(rig.View.State, rig.World.Ground) == AutopilotPlace.Home), "she never went home after the errand");

        Assert.Equal([(CommandEntryState.Done, "done"), (CommandEntryState.Done, "done")], States(group));
        var made = rig.World.Factory.Made;
        var errand = made.FindLastIndex(s => s.Kind == StationKinds.Quest);
        Assert.Contains(made.Skip(errand + 1), s => s.Name == "recall-home"); // her way home after the errand, by its station
        Assert.Null(rig.Host.Scenario!.StopName);
        rig.Host.Dispose();
    }

    // ------------------------------------------------------------------------------------------------ the owner's ruling 5: a quest order's gate reaches its report as a warning

    [Fact]
    public void A_quest_order_whose_step_gate_reads_shut_is_taken_and_its_report_names_the_gates_lines()
    {
        var quest = QuestCatalog.Get("tusk-female");
        var (index, step) = quest.Steps.Select((s, i) => (i, s)).First(p => p.s.Ground is not null);
        var rung = OrderGate.Of(LadderLoader.WarMage, step.Ground!, out _)!.Rung; // read from the ladder and the profile
        var rig = new Rig(output, Den, new AutopilotOptions());
        rig.World.Level(quest.Level?.Min ?? 1); // inside the quest's own level range: the server's portal limit, a refusal that stands
        rig.World.Factory.Script = spec => spec.Kind == StationKinds.Quest ? new ScriptedRun(spec.Name, _ => ScenarioStatus.Succeeded, () => $"key={quest.Key} from=home steps={quest.Steps.Count}/{quest.Steps.Count} done=yes xp=+0 reward_line=0 timer=saved ok=yes fail=none") : null;
        var runner = Runner(rig);
        rig.Host.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting()));

        var entry = runner.Submit("quest " + quest.Key, "desk", "q1", by: "director");
        Assert.Equal(CommandEntryState.Waiting, entry.State); // never refused for the gate
        Assert.True(RunOrders(rig, runner, () => entry.Final));

        Assert.Equal((CommandEntryState.Done, "task-done:quest:" + quest.Key), (entry.State, entry.Name));
        Assert.Contains($"; warning gate-shut:{rung}: step {index} ({QuestStepKinds.Word(step.Kind)}) on {step.Ground}: the {rung} gate reads shut live: ", entry.Detail, StringComparison.Ordinal);
        Assert.Contains(rig.World.Lines, l => l.StartsWith($"autopilot order: {entry.Label} (q1): warning gate-shut:{rung}: ", StringComparison.Ordinal));
        rig.Host.Dispose();
    }

    /// <summary>A dial that runs, whose scenario the test swaps (a replaced run).</summary>
    private sealed class SwapDial : ICommandDial
    {
        public AutopilotMode Mode => AutopilotMode.Running;

        public bool PersonHold => false;

        public bool InterruptedByOrder => false;

        public bool KillSwitch => false;

        public AutopilotScenario? Scenario { get; set; }

        public AutopilotTask Task => AutopilotTask.Job;

        public int Seats => 0;

        public double Now => 0;

        public DateTimeOffset Utc => DateTimeOffset.UnixEpoch;

        public int Level => 1;

        public uint CharacterGuid => 0x50000001;

        public string? CharacterName { get; init; }

        public bool AuditDone => true;

        public string LastDecision => "swapped by the test";

        public OrderLeases? Leases => null;

        public OrderPolicy? Policy => null;

        public (string Name, bool Worn)? Held(uint guid) => null;

        public bool MoveOnWaiting => false;

        public string? UseTask(AutopilotTask task) => null;

        public string Start(bool person) => "running";

        public string StopHere(string via) => "stopped where she stands";

        public bool PauseByOrder(string via) => false;

        public void StopHome(string via)
        {
        }

        public string? AskSeat(AutopilotTask task, string why) => "seat-rate";
    }
}
