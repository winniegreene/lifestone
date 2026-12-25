using System.Globalization;
using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M7 S5 (S3 amendment 12, docs/instructions.md section 3's quest row): the quest order's own refusal rules, by the start-quest path's one check with an order flag (<c>StartQuestRefusal(..., order: true)</c>), never a copy. The order
/// lifts the ladder band (owner ruling 2; the quest's own level range stays, the server's portal limits) and ignores the run's quest selection (owner decision 4); done-once, the timer and set-aside stand, and a step ground with no
/// profile is refused <c>no-profile</c> (a fact). For every step in the order's range that names a ground, the gate of owner decision 2 (<see cref="OrderGate"/>) is read live as the order's warning, never a refusal (owner ruling 5):
/// shut, <c>gate-shut:&lt;rung&gt;: ...</c>; no gate, <c>gate:none: ...</c>. The order's token keeps <c>not-due</c>'s next due time
/// (<see cref="AutopilotScenario.QuestOrderToken"/>). The start-quest path itself passes no flag, so its text is unchanged (<c>LadderErrandTests.StartQuest.cs</c> pins it). Over the scripted climber of <see cref="TrophyQuestTests"/>
/// (level 17, every gate line learned and standing unless a test lowers the buffs).
/// </summary>
public sealed class QuestOrderRefusalTests(ITestOutputHelper output)
{
    private const string Key = "order-refusal-test";
    private const uint Hunted = 6353; // a weenie class the hunt names (the test's own record; any wcid serves)

    private static Quest Test(QuestLadder? band = null, QuestLevel? level = null, int? timer = null, string? ground = null) => new()
    {
        Key = Key,
        Name = "A test quest",
        Giver = null,
        Start = new QuestPlace(GroundCatalog.Get("tusker-lodge").Home.LifestoneCell, Vector3.Zero, "the quest's start"),
        Steps = ground is null
            ? [TrophyQuestTests.Step(0, QuestStepKind.Go, "go to the giver") with { Place = new QuestPlace(GroundCatalog.Get("tusker-lodge").Home.LifestoneCell, Vector3.Zero, "the giver") }]
            :
            [
                TrophyQuestTests.Step(0, QuestStepKind.Go, "go to the giver") with { Place = new QuestPlace(GroundCatalog.Get("tusker-lodge").Home.LifestoneCell, Vector3.Zero, "the giver") },
                TrophyQuestTests.Step(1, QuestStepKind.HuntUntil, "hunt for it") with { Item = new QuestThing(Hunted, "the hunted item"), Count = 1, Ground = ground },
            ],
        Done = new QuestDone(null, "Thank you.", null),
        TimerSeconds = timer,
        Sources = ["the test's own record"],
        Level = level,
        Ladder = band,
    };

    /// <summary>The scripted climber with <paramref name="quest"/> as its only quest, run to its first fight so the scenario has a session; its journey context is returned for the facts and the book.</summary>
    private (ApWorld World, AutopilotScenario Autopilot, JourneyContext Context) Climber(Quest quest, AutopilotOptions? options = null, QuestTimers? timers = null, Action<JourneyContext>? prime = null)
    {
        JourneyContext? made = null;
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, tusk: false, _ => throw new InvalidOperationException("no quest station runs in these tests"), timers, prepare: x => x.Prime = c =>
        {
            prime?.Invoke(c);
            made = c;
        }, options: options);
        autopilot.TrophyQuests = [quest];
        w.Run(autopilot, a => a.State == AutopilotState.Fight || a.StopName is not null, 20000);
        Assert.Equal(AutopilotState.Fight, autopilot.State);
        return (w, autopilot, made!);
    }

    private static DateTimeOffset Now(ApWorld w) => w.Trip.View.Clock.Time.GetUtcNow();

    // ------------------------------------------------------------------------------------------------ the lifts

    [Fact]
    public void A_quest_order_lifts_the_ladder_band_and_keeps_the_quests_own_level_range()
    {
        var (w, autopilot, _) = Climber(Test(band: new QuestLadder(30, 40, Once: false))); // she is 17

        Assert.StartsWith("level-out-of-band: its ladder band is 30 to before 40", autopilot.StartQuestRefusal(Key, 17, Now(w)), StringComparison.Ordinal); // the start-quest path: unchanged
        Assert.Null(autopilot.StartQuestRefusal(Key, 17, Now(w), order: true));

        var (w2, ranged, _) = Climber(Test(band: new QuestLadder(30, 40, Once: false), level: new QuestLevel(20, null)));
        Assert.StartsWith("level-out-of-range: ", ranged.StartQuestRefusal(Key, 17, Now(w2), order: true), StringComparison.Ordinal); // the quest's own gate is not the band
    }

    [Fact]
    public void Whispering_Blade_accepts_an_explicit_order_only_when_enabled()
    {
        var quest = QuestCatalog.Get(WhisperingBlade.Key);
        var settings = AutopilotSettingsFile.First();
        var options = new AutopilotOptions
        {
            Job = AutopilotJob.LevelUp, TripAfterKills = 1, LadderQuests = false,
            GroundRules = AutopilotGroundRules.Of("Dora.ini", settings)
        };
        var (w, autopilot, _) = Climber(quest, options);
        Assert.StartsWith("not-selected:", autopilot.StartQuestRefusal(quest.Key, 17, Now(w)), StringComparison.Ordinal);
        Assert.Null(autopilot.StartQuestRefusal(quest.Key, 17, Now(w), order: true));
        settings.SetQuestWord(quest.Key, AutopilotQuestUse.Off);
        Assert.StartsWith("settings:off", autopilot.StartQuestRefusal(quest.Key, 17, Now(w), order: true), StringComparison.Ordinal);
    }

    [Fact]
    public void A_quest_order_ignores_the_runs_quest_selection()
    {
        var (w, autopilot, _) = Climber(Test(), new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1, LadderQuests = false }); // --autopilot-ladder-quests=off

        Assert.StartsWith("not-selected: --autopilot-ladder-quests=off leaves it out", autopilot.StartQuestRefusal(Key, 17, Now(w)), StringComparison.Ordinal);
        Assert.Null(autopilot.StartQuestRefusal(Key, 17, Now(w), order: true));
    }

    // ------------------------------------------------------------------------------------------------ the rules that stand

    [Fact]
    public void A_quest_order_keeps_done_once()
    {
        var (w, autopilot, _) = Climber(Test(band: new QuestLadder(30, 40, Once: true)), prime: c => c.Facts.MarkQuestDone(Key)); // a band she is under, so the ladder never calls it: only the order reaches done-once

        var why = autopilot.StartQuestRefusal(Key, 17, Now(w), order: true);

        Assert.StartsWith("done-once: ", why, StringComparison.Ordinal);
        Assert.Equal("done-once", AutopilotScenario.QuestOrderToken(why!, new QuestTimers("Winnie"), Test()));
    }

    [Fact]
    public void A_quest_orders_not_due_keeps_its_next_due_time_in_its_token()
    {
        var quest = Test(timer: 3600);
        var timers = new QuestTimers("Winnie");
        var (w, autopilot, _) = Climber(quest, timers: timers);
        var now = Now(w);
        timers.Complete(quest, now.AddMinutes(-10), QuestTimers.HowReply); // the timer runs another 50 minutes

        var why = autopilot.StartQuestRefusal(Key, 17, now, order: true);

        Assert.StartsWith("not-due: ", why, StringComparison.Ordinal);
        var due = timers.NextDue(quest)!.Value;
        Assert.Equal("not-due:" + due.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture), AutopilotScenario.QuestOrderToken(why!, timers, quest));
    }

    [Fact]
    public void A_quest_orders_token_is_the_first_word_for_the_other_refusals()
    {
        var quest = Test();
        var timers = new QuestTimers("Winnie");

        Assert.Equal("set-aside", AutopilotScenario.QuestOrderToken("set-aside: failed:quest:x:give:no-answer", timers, quest));
        Assert.Equal("level-out-of-range", AutopilotScenario.QuestOrderToken("level-out-of-range: its level gate is 20+", timers, quest));
    }

    // ------------------------------------------------------------------------------------------------ the gate of a step's ground: a warning (owner ruling 5), never a refusal

    [Fact]
    public void A_quest_orders_step_ground_whose_gate_reads_shut_is_a_warning_named_by_its_rung_never_a_refusal()
    {
        const string ground = "tusker-abode";
        var rung = RungOwner.KillTaskGate(LadderLoader.WarMage, ground)!.Rung; // read from the ladder: the rung whose ground it is
        var quest = Test(ground: ground);
        var (w, autopilot, _) = Climber(quest);
        Assert.Null(autopilot.StartQuestRefusal(Key, 17, Now(w), order: true));
        Assert.Null(autopilot.QuestOrderWarning(quest, null)); // every line learned and standing: the gate is open, nothing to warn

        autopilot.BuffsForTest = new RungBuffRead(static _ => 0, static _ => 4); // every line down
        var warning = autopilot.QuestOrderWarning(quest, null);

        Assert.Null(autopilot.StartQuestRefusal(Key, 17, Now(w), order: true)); // a shut gate is a risk: the order is not refused for it
        Assert.Null(autopilot.QuestOrderRefusal(Key));
        Assert.StartsWith($"gate-shut:{rung}: step 1 (hunt-until) on {ground}: ", warning, StringComparison.Ordinal); // <token>: <detail>, the detail naming the step and its ground
        Assert.Contains(" up (level 0 of ", warning, StringComparison.Ordinal); // the lines read shut, named with what was read
        Assert.Equal("gate-shut:" + rung, AutopilotScenario.QuestOrderToken(autopilot.QuestOrderGate(quest, null)!, new QuestTimers("Winnie"), quest));
        Assert.Null(autopilot.StartQuestRefusal(Key, 17, Now(w))); // the start-quest path reads no gate
        Assert.Null(autopilot.QuestOrderWarning(quest, "0-0")); // the order's range leaves the ground's step out
    }

    [Fact]
    public void A_quest_orders_step_ground_no_gate_holds_is_a_warning_gate_none_never_a_refusal()
    {
        const string ground = "crater-caves";
        Assert.Null(OrderGate.Of(LadderLoader.WarMage, ground, out var expected)); // read from the ladder and the profile: no gate holds it
        var quest = Test(ground: ground);
        var (w, autopilot, _) = Climber(quest);

        Assert.Null(autopilot.StartQuestRefusal(Key, 17, Now(w), order: true));
        Assert.Equal($"gate:none: step 1 (hunt-until) on {ground}: {expected}", autopilot.QuestOrderWarning(quest, null));
        Assert.Equal("gate:none", AutopilotScenario.QuestOrderToken(autopilot.QuestOrderGate(quest, null)!, new QuestTimers("Winnie"), quest));
    }

    [Fact]
    public void A_quest_order_after_a_failure_keeps_its_set_aside_and_its_retry_runs_past_the_gate_with_a_warning()
    {
        var quest = Test(ground: "crater-caves");
        var (w, autopilot, _) = Climber(quest);
        autopilot.QuestFailedForTest(Key, "failed:quest:" + Key + ":give:no-answer");

        Assert.StartsWith("set-aside: ", autopilot.StartQuestRefusal(Key, 17, Now(w), order: true), StringComparison.Ordinal);
        Assert.Equal("set-aside", autopilot.QuestOrderRefusal(Key, retry: false));
        Assert.Null(autopilot.QuestOrderRefusal(Key, retry: true)); // the retry after a cut skips set-aside once, and a gate never refuses it
        Assert.StartsWith("gate:none: ", autopilot.QuestOrderWarning(quest, null), StringComparison.Ordinal); // what the retry's take names instead
    }

    [Fact]
    public void A_quest_orders_step_ground_with_no_ground_profile_is_refused_no_profile_a_fact_the_retry_reads_too()
    {
        const string ground = "no-such-ground"; // the test's own key: the quest loader refuses it in a file, so only a quest built in memory names it
        Assert.Null(GroundCatalog.TryGet(ground));
        var quest = Test(ground: ground);
        var (w, autopilot, _) = Climber(quest);

        var why = autopilot.StartQuestRefusal(Key, 17, Now(w), order: true);

        Assert.Equal($"no-profile: step 1 (hunt-until) on {ground}: {ground} has no ground profile, so the quest station cannot hunt it", why);
        Assert.Equal("no-profile", AutopilotScenario.QuestOrderToken(why!, new QuestTimers("Winnie"), quest));
        Assert.Equal("no-profile", autopilot.QuestOrderRefusal(Key));
        Assert.Null(autopilot.StartQuestRefusal(Key, 17, Now(w))); // the start-quest path is unchanged
        autopilot.QuestFailedForTest(Key, "failed:quest:" + Key + ":give:no-answer");
        Assert.Equal("no-profile", autopilot.QuestOrderRefusal(Key, retry: true)); // the retry skips set-aside, not the fact after it
    }

    // ------------------------------------------------------------------------------------------------ the book (B16)

    [Fact]
    public void A_compiled_errand_in_the_order_quest_book_is_found_by_the_refusal()
    {
        const string book = "order.test-group.1";
        var compiled = Test() with { Key = book, Compiled = true };
        var (w, autopilot, context) = Climber(Test());
        Assert.Equal("no quest of the catalog has the key", autopilot.StartQuestRefusal(book, 17, Now(w)));

        context.OrderQuests.Put(compiled);

        Assert.Null(autopilot.StartQuestRefusal(book, 17, Now(w), order: true));
        Assert.Same(compiled, autopilot.QuestOf(book));
    }
}
