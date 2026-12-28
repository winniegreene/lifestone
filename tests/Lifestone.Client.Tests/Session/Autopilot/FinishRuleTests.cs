using System.Numerics;
using Lifestone.Client.Options;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The finish rule (<see cref="FinishRule"/>, docs/session.md section 213), pure: the wand and the villa stay open until they are done, whatever failed and however slowly they come; a goal closes undone only when the
/// stop level puts it out of reach or the launch switched it off; a complete kill task's talk holds the stop and a held trophy alone does not. The wand's rows read the ladder errand's own call
/// (<see cref="AutopilotQuestRule.LadderCalls"/>) over the test's quest records; the villa's read the schedule's own input.
/// </summary>
public sealed class FinishRuleTests
{
    private const uint Lost = 0x12340100; // on no ground and in no travel place
    private const string AsideText = "failed:quest:x, failure 1 of this run; set aside for one buff cycle and weighed again in 38 min";
    private static readonly DateTimeOffset Now = new(2026, 11, 23, 14, 0, 0, TimeSpan.Zero);
    private static readonly IReadOnlyDictionary<string, string> NoFailures = new Dictionary<string, string>(StringComparer.Ordinal);
    private static readonly FinishWand NoWand = new(false, null, false);
    private static readonly FinishVilla NoVilla = new(false, null, VillaFacts.Block1401.MinLevel, false);

    private static uint Holtburg => GroundCatalog.Get("tusker-burrow").Home.LifestoneCell;

    private static Quest Wand(int from = 65, int before = 126, uint? firstCell = null) => new()
    {
        Key = FinishRule.WandKey,
        Name = "A test wand",
        Giver = null,
        Start = new QuestPlace(firstCell ?? Holtburg, Vector3.Zero, "the errand's start"),
        Steps = [TrophyQuestTests.Step(0, QuestStepKind.Go, "go to the giver") with { Place = new QuestPlace(firstCell ?? Holtburg, Vector3.Zero, "the errand's start") }],
        Done = new QuestDone(null, "Thank you.", null),
        TimerSeconds = null,
        Sources = ["the test's own record"],
        Ladder = new QuestLadder(from, before, true),
    };

    /// <summary>The wand as the scenario reads it: the errand's own call at <paramref name="level"/>.</summary>
    private static FinishWand WandRead(int level, Quest? quest = null, bool done = false, string? aside = null, uint? cell = null, bool quests = true, bool none = false)
    {
        var wand = quest ?? Wand();
        var timers = new QuestTimers("Winnie");
        if (done)
        {
            timers.Complete(wand, Now.AddHours(-1), QuestTimers.HowReply);
        }

        var input = new TrophyQuestInput(null, [wand], timers, Now, _ => 0, level, false, cell ?? Holtburg, GroundCatalog.All, TravelRoutes.Default);
        var call = none
            ? null
            : Assert.Single(AutopilotQuestRule.LadderCalls(
                input,
                aside is null ? NoFailures : new Dictionary<string, string> { [FinishRule.WandKey] = aside }));
        return new(quests, call, call is not null && TownNetworkTrip.PlaceKeyOf(AutopilotQuestRule.FirstPlace(wand).Cell >> 16, TravelRoutes.Default) is not null);
    }

    /// <summary>The wand as the scenario reads it under a settings file whose <c>[Quests]</c> gives it <paramref name="word"/>, the errand's band that of its quest file (from 60 before 126).</summary>
    private static FinishWand WandByFile(string word, int level, bool quests = true, Quest? quest = null)
    {
        var settings = AutopilotSettingsFile.Parse($"[Quests]\n{FinishRule.WandKey} = {word}\n", null, AutopilotSettingsFile.QuestKeys()).Settings;
        var picks = AutopilotQuestPicks.OfFile(AutopilotGroundRules.Of("Autopilot-Test.ini", settings), level);
        return WandRead(level, quest ?? Wand(60, 126)) with { QuestsRunIt = quests && picks.Allows(FinishRule.WandKey), WaitsForLevel = quests ? picks.WaitsForLevel(FinishRule.WandKey) : null };
    }

    private static VillaInput VillaRead(HouseOwnership status = HouseOwnership.None, int writs = 4, int stones = 0, bool half = false, int picks = 1, long money = 2_500_000, IReadOnlyList<StoneCave>? caves = null, params VillaStep[] aside) =>
        new(Now, VillaFacts.ClimberAccountOpensVillas, VillaFacts.Block1401, status, true, 0, 0, [], VillaFacts.RentWrits, 80, new PriceHeld(money, 0, writs, picks), money, stones, half,
            new QuestTimers("finish-rule-test"), caves ?? WritFacts.Caves, 0, 5, true, aside.ToDictionary(s => s, _ => AsideText), new HashSet<VillaStep>());

    private static FinishVilla Villa(VillaInput? read, bool on = true, bool loot = true, double? perHour = null) => new(on, read, VillaFacts.Block1401.MinLevel, loot, perHour);

    private static FinishGoalVerdict Goal(FinishGoals asked, FinishGoals goal, FinishWand? wand = null, FinishVilla? villa = null, IReadOnlyList<FinishTurnIn>? turnIns = null, bool loop = true, int level = 80, int stop = 80, string? unread = null) =>
        FinishRule.Decide(new FinishInput(asked, loop, level, stop, wand ?? NoWand, villa ?? NoVilla, turnIns ?? [], unread)).Goals.Single(g => g.Goal == goal);

    private const string RollWait = "Alchemy 150 against 150 is a chance of 0.500, under 0.80 (skill 197)";

    private const string WieldWait = "base War Magic 289 is under the 290 the item it makes (46128) asks to be wielded";

    [Fact]
    public void The_wand_and_the_villa_stay_open_until_done_and_close_only_out_of_reach_or_switched_off()
    {
        const FinishGoals W = FinishGoals.Wand, V = FinishGoals.Villa, T = FinishGoals.TurnIns;
        var price = VillaFacts.Block1401.Price;
        var minLevel = VillaFacts.Block1401.MinLevel;
        var oneShort = price.Writs - 1;
        var noCaves = Array.Empty<StoneCave>();
        var trophy = new FinishTurnIn("tusk-female", false, null, null);
        var task = new FinishTurnIn("tusker-guard-kill-task", true, null, null);
        (string Row, FinishGoalVerdict Got, FinishEnd End, string Token, string? WhyHas)[] table =
        [
            // the wand
            ("wand not asked", Goal(V, W, WandRead(80)), FinishEnd.NotAsked, "not-asked", null),
            ("wand outside the level up loop", Goal(W, W, WandRead(80), loop: false), FinishEnd.Off, "not-the-level-up-loop", null),
            ("wand with the quests off", Goal(W, W, WandRead(80, quests: false)), FinishEnd.Off, "quests-off", FinishRule.WandKey),
            ("wand with no errand in the catalog", Goal(W, W, WandRead(80, none: true)), FinishEnd.Off, "no-errand", null),
            ("wand due in its band", Goal(W, W, WandRead(80)), FinishEnd.Open, "due", "level 80 is in the ladder band from 65 before 126 once"),
            ("wand due, its start waiting for its roll", Goal(W, W, WandRead(80) with { RollWait = RollWait }), FinishEnd.Open, "waits-for-roll", "her level-ups and her experience buy toward it"),
            ("wand's roll still short four levels past the stop level", Goal(W, W, WandRead(84) with { RollWait = RollWait }, level: 84), FinishEnd.Open, "waits-for-roll", RollWait),
            ("wand due, its start waiting for her vitae after a death in it", Goal(W, W, WandRead(80) with { RecoverWait = "she died in it and her vitae is 5%" }), FinishEnd.Open, "waits-to-recover", "its start waits for her vitae: she died in it and her vitae is 5%"),
            ("wand waiting for her vitae and its roll: the vitae is named", Goal(W, W, WandRead(80) with { RollWait = RollWait, RecoverWait = "she died in it" }), FinishEnd.Open, "waits-to-recover", "she died in it"),
            ("wand due, its start waiting for its wield rule", Goal(W, W, WandRead(80) with { WieldWait = WieldWait }), FinishEnd.Open, "waits-for-wield", "its start waits for its wield rule: " + WieldWait),
            ("wand waiting for its wield rule and its roll: the wield rule is named", Goal(W, W, WandRead(80) with { WieldWait = WieldWait, RollWait = RollWait }), FinishEnd.Open, "waits-for-wield", WieldWait),
            ("wand waiting for her vitae and its wield rule: the vitae is named", Goal(W, W, WandRead(80) with { WieldWait = WieldWait, RecoverWait = "she died in it" }), FinishEnd.Open, "waits-to-recover", "she died in it"),
            ("wand recorded done", Goal(W, W, WandRead(80, done: true)), FinishEnd.Done, "done-once", "recorded done 1 time(s)"),
            ("wand set aside after a failure", Goal(W, W, WandRead(80, aside: AsideText)), FinishEnd.Open, AutopilotQuestRule.SetAsideRefusal, "weighed again in 38 min"),
            ("wand's band passed undone", Goal(W, W, WandRead(80, Wand(65, 80))), FinishEnd.OutOfReach, "band-passed", "passed with the quest undone"),
            ("wand's band passed and done", Goal(W, W, WandRead(80, Wand(65, 80), done: true)), FinishEnd.Done, "band-passed-done", "recorded done"),
            ("wand's band above the stop level, read at the run's start", Goal(W, W, WandRead(20), level: 20, stop: 60), FinishEnd.OutOfReach, "below-band", "the run stops at level 60, under the errand's first level 65"),
            ("wand's band above the stop level, read at the stop", Goal(W, W, WandRead(60), level: 60, stop: 60), FinishEnd.OutOfReach, "below-band", "out of reach at this level"),
            ("wand's band not reached yet, the stop level in it", Goal(W, W, WandRead(60), level: 60), FinishEnd.Open, "below-band-yet", "level 60 is out of the ladder band"),
            ("wand with no route from where she stands", Goal(W, W, WandRead(80, cell: Lost)), FinishEnd.Open, "no-route-here", "read again as she moves"),
            ("wand whose first place is in no travel place", Goal(W, W, WandRead(80, Wand(firstCell: Lost))), FinishEnd.Open, "no-route", "is in no travel place"),

            // the villa
            ("villa not asked", Goal(W, V, villa: Villa(VillaRead())), FinishEnd.NotAsked, "not-asked", null),
            ("villa outside the level up loop", Goal(V, V, villa: Villa(VillaRead()), loop: false), FinishEnd.Off, "not-the-level-up-loop", null),
            ("villa with the track off", Goal(V, V, villa: Villa(VillaRead(), on: false)), FinishEnd.Off, "track-off", null),
            ("villa with the pack unread", Goal(V, V, villa: Villa(null)), FinishEnd.Open, "pack-unread", null),
            ("villa with the status unread", Goal(V, V, villa: Villa(VillaRead(HouseOwnership.Unknown))), FinishEnd.Open, "status-unread", null),
            ("villa owned", Goal(V, V, villa: Villa(VillaRead(HouseOwnership.Owned))), FinishEnd.Done, "owns-house", null),
            ("villa owned, the stop level under the purchase's", Goal(V, V, villa: Villa(VillaRead(HouseOwnership.Owned)), level: 20, stop: minLevel - 1), FinishEnd.Done, "owns-house", null),
            ("villa's purchase level above the stop level, the pack unread", Goal(V, V, villa: Villa(null), level: 5, stop: minLevel - 1), FinishEnd.OutOfReach, "below-purchase-level", $"under the purchase's level {minLevel}"),
            ("villa's purchase level at the stop level", Goal(V, V, villa: Villa(VillaRead(writs: price.Writs)), level: minLevel, stop: minLevel), FinishEnd.Open, "purchase-due", null),
            ("villa's purchase set aside", Goal(V, V, villa: Villa(VillaRead(writs: price.Writs, aside: VillaStep.Purchase))), FinishEnd.Open, "purchase-wait", "the villa step villa-purchase is set aside (" + AsideText),
            ("villa a writ short, a cave left", Goal(V, V, villa: Villa(VillaRead(writs: oneShort))), FinishEnd.Open, "writs-short", $"{oneShort} of {price.Writs} writs"),
            ("villa a writ short, the hand-in set aside", Goal(V, V, villa: Villa(VillaRead(writs: oneShort, aside: VillaStep.WritHandIn))), FinishEnd.Open, "writs-wait", "the villa step writ-hand-in is set aside"),
            ("villa a writ short, the fetch set aside", Goal(V, V, villa: Villa(VillaRead(writs: oneShort, aside: VillaStep.WritFetch))), FinishEnd.Open, "writs-wait", "the villa step writ-fetch is set aside"),
            ("villa a writ short, every cave set aside", Goal(V, V, villa: Villa(VillaRead(writs: oneShort, caves: noCaves))), FinishEnd.Open, "writs-wait", "every stone cave is set aside, held by creatures she cannot beat, or without a walk"),
            ("villa a writ short, its stones held, no cave", Goal(V, V, villa: Villa(VillaRead(writs: oneShort, stones: WritFacts.StonesPerWrit, caves: noCaves))), FinishEnd.Open, "writs-short", null),
            ("villa a writ short, a stone held and a half pair, no cave", Goal(V, V, villa: Villa(VillaRead(writs: oneShort, stones: WritFacts.StonesPerWrit - 1, half: true, caves: noCaves))), FinishEnd.Open, "writs-short", null),
            ("villa's lockpick short, its buy set aside", Goal(V, V, villa: Villa(VillaRead(writs: price.Writs, picks: 0, aside: VillaStep.LockpickBuy))), FinishEnd.Open, "lockpick-wait", "the villa step lockpick-buy is set aside"),
            ("villa's lockpick short", Goal(V, V, villa: Villa(VillaRead(writs: price.Writs, picks: 0))), FinishEnd.Open, "lockpick-short", null),
            ("villa's lockpick held, its buy set aside earlier", Goal(V, V, villa: Villa(VillaRead(writs: price.Writs, aside: VillaStep.LockpickBuy))), FinishEnd.Open, "purchase-due", null),
            ("villa's money short, the trend unread", Goal(V, V, villa: Villa(VillaRead(writs: price.Writs, money: price.Pyreals - 1))), FinishEnd.Open, "money-short", "the run's money trend is not read yet"),
            ("villa's money short and rising", Goal(V, V, villa: Villa(VillaRead(writs: price.Writs, money: price.Pyreals - 1), perHour: 12_345.6)), FinishEnd.Open, "money-short", "the run's money trend is +12,346 pyreals an hour"),
            ("villa's money short and flat", Goal(V, V, villa: Villa(VillaRead(writs: price.Writs, money: price.Pyreals - 1), perHour: 0)), FinishEnd.Open, "money-short", "the run's money trend is 0 pyreals an hour"),
            ("villa's money short and falling, the writs short too", Goal(V, V, villa: Villa(VillaRead(writs: oneShort, money: price.Pyreals - 1), perHour: -2000)), FinishEnd.Open, "writs-short", "-2,000 pyreals an hour"),
            ("villa's money short, the hunt not looting", Goal(V, V, villa: Villa(VillaRead(writs: price.Writs, money: price.Pyreals - 1), loot: false)), FinishEnd.Off, "loot-off", "the hunt does not loot"),
            ("villa's price held", Goal(V, V, villa: Villa(VillaRead(writs: price.Writs))), FinishEnd.Open, "purchase-due", null),

            // the turn-ins
            ("turn-ins not asked", Goal(W, T, turnIns: [task]), FinishEnd.NotAsked, "not-asked", null),
            ("turn-ins outside the level up loop", Goal(T, T, turnIns: [task], loop: false), FinishEnd.Off, "not-the-level-up-loop", null),
            ("no turn-in owed", Goal(T, T), FinishEnd.Done, "none-owed", null),
            ("the held trophies unread, nothing else owed", Goal(T, T, unread: "the pack is unread"), FinishEnd.Done, "none-owed", "the held trophies are not read (the pack is unread)"),
            ("a held due trophy alone", Goal(T, T, turnIns: [trophy]), FinishEnd.Done, "trophies-at-the-stop", "handed in on the stop's own way home: tusk-female"),
            ("a complete kill task's talk owed", Goal(T, T, turnIns: [task]), FinishEnd.Open, "owed", "tusker-guard-kill-task"),
            ("a complete kill task beside a held trophy", Goal(T, T, turnIns: [trophy, task]), FinishEnd.Open, "owed", "handed in on the stop's own way home: tusk-female"),
            ("a complete kill task set aside after a failure", Goal(T, T, turnIns: [task with { Aside = AsideText }]), FinishEnd.Open, "owed-set-aside", "weighed again in 38 min"),
            ("a complete kill task out of its quest's band", Goal(T, T, turnIns: [task with { OutOfBand = "level 80 is out of the quest's band" }]), FinishEnd.OutOfReach, "out-of-band", "out of the quest's band"),
        ];

        foreach (var (row, got, end, token, whyHas) in table)
        {
            Assert.True(got.End == end && got.Token == token, $"{row}: {got.Clause}");
            Assert.True(whyHas is null || got.Why.Contains(whyHas, StringComparison.Ordinal), $"{row}: the reason lacks '{whyHas}': {got.Why}");
        }
    }

    /// <summary>
    /// The settings file's level for the wand is a wait inside the run, not a switch: Qwinnie's run read it off at level 51 with <c>atlan-wand = 65</c> and stop 126 (one-window.log, 2026-12-07T22:43:08.724Z,
    /// <c>wand: off (quests-off)</c>). A stop level or a band that ends under the file's level puts it out of reach; the quests switched off, or the file's <c>off</c>, still switch it off.
    /// </summary>
    [Fact]
    public void The_wand_under_the_settings_files_level_waits_for_it_inside_the_run()
    {
        (string Row, string Word, int Level, int Stop, bool Quests, Quest? Quest, FinishEnd End, string Token, int? Waits, string? WhyHas)[] table =
        [
            ("level 51, the file's wand at 65, stop 126", "65", 51, 126, true, null, FinishEnd.Open, "waits-for-level", 65, "runs atlan-wand from level 65 and she is level 51"),
            ("level 65 with the file's wand at 65: it runs", "65", 65, 126, true, null, FinishEnd.Open, "due", null, "level 65 is in the ladder band"),
            ("stop 60 under the file's 65", "65", 51, 60, true, null, FinishEnd.OutOfReach, "below-file-level", null, "the run stops at level 60, under level 65"),
            ("the errand's band ends at the file's 65", "65", 51, 126, true, Wand(60, 65), FinishEnd.OutOfReach, "band-passes-first", null, "from level 65"),
            ("the ladder's quests off", "65", 51, 126, false, null, FinishEnd.Off, "quests-off", null, null),
            ("the file's wand off", "off", 51, 126, true, null, FinishEnd.Off, "quests-off", null, null),
        ];

        foreach (var (row, word, level, stop, quests, quest, end, token, waits, whyHas) in table)
        {
            var got = Goal(FinishGoals.Wand, FinishGoals.Wand, WandByFile(word, level, quests, quest), level: level, stop: stop);
            Assert.True(got.End == end && got.Token == token && got.WaitsForLevel == waits, $"{row}: {got.Clause} (waits for {got.WaitsForLevel})");
            Assert.True(whyHas is null || got.Why.Contains(whyHas, StringComparison.Ordinal), $"{row}: the reason lacks '{whyHas}': {got.Why}");
        }

        var start = FinishRule.Decide(new FinishInput(FinishGoals.Wand | FinishGoals.Villa, true, 51, 126, WandByFile("65", 51), Villa(VillaRead()), []));
        Assert.Empty(start.Unreachable); // the start's WARN names nothing
        var said = AutopilotPlain.FinishWaits(start);
        Assert.Equal("Later in this climb: the Atlan wand waits for level 65.", said);
        Assert.True(AutopilotPlain.Jargon(said) is null, $"jargon '{AutopilotPlain.Jargon(said)}' in: {said}");
    }

    [Fact]
    public void The_verdict_holds_while_a_goal_is_open_and_a_stopped_run_ends_an_open_goal_undone()
    {
        var price = VillaFacts.Block1401.Price;
        var held = FinishRule.Decide(new FinishInput(FinishGoals.All, true, 80, 80, WandRead(80), Villa(VillaRead(writs: price.Writs - 1)), []));
        Assert.True(held.Holds);
        Assert.Equal("wand=open villa=open turn-ins=done", held.Fields);
        Assert.Equal([FinishGoals.Wand, FinishGoals.Villa], held.Open.Select(g => g.Goal));
        Assert.Equal([FinishGoals.TurnIns], held.Closed.Select(g => g.Goal));
        Assert.Empty(held.Unreachable);
        Assert.StartsWith("wand: open (due): ", held.Clauses, StringComparison.Ordinal);
        Assert.Equal("wand=undone villa=undone turn-ins=done", held.StopFields);
        Assert.StartsWith("wand: undone: the run was stopped (request:test) with it at (due): ", held.StopClauses("request:test"), StringComparison.Ordinal);
        Assert.Contains("; villa: undone: the run was stopped (request:test) with it at (writs-short): ", held.StopClauses("request:test"), StringComparison.Ordinal);

        // every stone cave set aside no longer ends the hold: the villa waits for them
        var waiting = FinishRule.Decide(new FinishInput(FinishGoals.Wand | FinishGoals.Villa, true, 80, 80, WandRead(80, done: true), Villa(VillaRead(writs: price.Writs - 1, caves: [])), []));
        Assert.True(waiting.Holds);
        Assert.Equal("wand=done villa=open turn-ins=not-asked", waiting.Fields);

        var over = FinishRule.Decide(new FinishInput(FinishGoals.Wand | FinishGoals.Villa, true, 80, 80, WandRead(80, done: true), Villa(VillaRead(HouseOwnership.Owned)), []));
        Assert.False(over.Holds);
        Assert.Equal("wand=done villa=done turn-ins=not-asked", over.Fields);
        Assert.Equal(over.Fields, over.StopFields);
        Assert.Equal(2, over.Closed.Count); // a goal not asked is neither open nor closed

        var wrong = FinishRule.Decide(new FinishInput(FinishGoals.Wand | FinishGoals.Villa, true, 20, 30, WandRead(20), Villa(null), []));
        Assert.False(wrong.Holds);
        Assert.Equal("wand=out-of-reach villa=out-of-reach turn-ins=not-asked", wrong.Fields);
        Assert.Equal([FinishGoals.Wand, FinishGoals.Villa], wrong.Unreachable.Select(g => g.Goal));

        Assert.False(FinishRule.Decide(new FinishInput(FinishGoals.None, true, 80, 80, WandRead(80), Villa(VillaRead()), [new("tusker-guard-kill-task", true, null, null)])).Holds);
        Assert.False(FinishRule.Decide(new FinishInput(FinishGoals.TurnIns, true, 80, 80, NoWand, NoVilla, [new("tusk-female", false, null, null)])).Holds); // a held trophy alone holds nothing
    }

    /// <summary>A role's weapon is found by its reward in the role's own quests, whatever the errand's key. <c>all</c> means the role's own, and a weapon asked by its word stays the one asked.</summary>
    [Fact]
    public void The_weapon_goal_is_the_errand_whose_reward_is_the_roles_own()
    {
        var (mage, man) = (CharacterRole.WarMage, CharacterRole.Fighter);
        Assert.Equal((FinishGoals.Wand, FinishGoals.Sword), (FinishRule.WeaponOf(mage), FinishRule.WeaponOf(man)));
        Assert.Equal(FinishRule.WandKey, FinishRule.ErrandOf(FinishGoals.Wand, QuestCatalog.For(mage))!.Key);
        Assert.Null(FinishRule.ErrandOf(FinishGoals.Wand, QuestCatalog.For(man)));
        Assert.Null(FinishRule.ErrandOf(FinishGoals.Sword, QuestCatalog.For(mage)));
        Assert.Equal("atlan-sword", FinishRule.ErrandOf(FinishGoals.Sword, QuestCatalog.For(man))!.Key);

        var sword = SwordErrand(from: 60, before: 126);
        Assert.Same(sword, FinishRule.ErrandOf(FinishGoals.Sword, [.. QuestCatalog.For(mage), sword]));
        Assert.Null(FinishRule.ErrandOf(FinishGoals.Wand, [sword]));
        Assert.Null(FinishRule.ErrandOf(FinishGoals.Sword, [sword with { Ladder = null }])); // a quest on demand is no goal of a climb

        Assert.Equal(FinishGoals.All, FinishRule.For(FinishGoals.All, mage));
        Assert.Equal(FinishGoals.Sword | FinishGoals.Villa | FinishGoals.TurnIns, FinishRule.For(FinishGoals.All, man));
        foreach (var asked in new[] { FinishGoals.None, FinishGoals.Wand, FinishGoals.Sword, FinishGoals.Sword | FinishGoals.Villa })
        {
            Assert.Equal((asked, asked), (FinishRule.For(asked, mage), FinishRule.For(asked, man)));
        }

        Assert.Equal(FinishGoals.Sword | FinishGoals.Villa, AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(["--autopilot-finish=villa,sword"])).Finish);
        Assert.Equal("sword,villa", FinishRule.Text(FinishGoals.Sword | FinishGoals.Villa));
    }

    /// <summary>One rule for each role's weapon: whatever is known of the errand, the sword's verdict is the wand's with its own word and key.</summary>
    [Fact]
    public void The_swords_verdict_is_the_wands_with_its_own_word()
    {
        var facts = new[]
        {
            WandRead(80), WandRead(80, done: true), WandRead(20), WandRead(80, quests: false), WandRead(80) with { Call = null }, WandRead(80) with { RollWait = "a roll" }, WandRead(80) with { WieldWait = "a wield rule" },
            WandRead(80) with { RecoverWait = "her vitae" }, WandRead(80) with { WaitsForLevel = 90 }, WandRead(80) with { WaitsForLevel = 126 },
        };
        var ends = new HashSet<string>();
        foreach (var fact in facts)
        {
            var hers = FinishRule.Decide(new FinishInput(FinishGoals.Wand, true, 80, 80, fact, NoVilla, []));
            var his = FinishRule.Decide(new FinishInput(FinishGoals.Sword, true, 80, 80, fact with { Goal = FinishGoals.Sword, Errand = "atlan-sword" }, NoVilla, []));
            string Turned(string text) => text.Replace("wand", "sword", StringComparison.Ordinal);
            Assert.Equal(Turned(hers.Fields), his.Fields);
            Assert.Equal(Turned(hers.Clauses), his.Clauses);
            Assert.Equal(Turned(AutopilotPlain.FinishUnreachable(hers)), AutopilotPlain.FinishUnreachable(his));
            Assert.Equal(Turned(AutopilotPlain.FinishHold(80, hers)), AutopilotPlain.FinishHold(80, his));
            Assert.Equal(Turned(AutopilotPlain.FinishOver(hers, FinishGoals.Wand)), AutopilotPlain.FinishOver(his, FinishGoals.Sword));
            ends.Add(his.Goals[0].Token);
        }

        Assert.Equal(facts.Length, ends.Count); // each fact ends another way
    }

    /// <summary>A weapon no quest of hers makes holds nothing and is named, in the log and in plain words, beside what she can have.</summary>
    [Theory]
    [InlineData(FinishGoals.Wand, FinishGoals.Sword)]
    [InlineData(FinishGoals.Sword, FinishGoals.Wand)]
    public void Another_roles_weapon_is_refused_by_name(FinishGoals own, FinishGoals asked)
    {
        var verdict = FinishRule.Decide(new FinishInput(asked | FinishGoals.Villa, true, 80, 80, WandRead(80) with { Goal = own }, Villa(VillaRead(HouseOwnership.Owned)), []));
        Assert.False(verdict.Holds);
        Assert.Equal($"{FinishRule.Name(asked)}=off {FinishRule.Name(own)}=not-asked villa=done turn-ins=not-asked", verdict.Fields);
        Assert.StartsWith($"{FinishRule.Name(asked)}: off (no-quest): no quest of hers makes the Atlan {FinishRule.Name(asked)}; villa: done", verdict.Clauses, StringComparison.Ordinal);
        var plain = AutopilotPlain.FinishUnreachable(verdict);
        Assert.Equal($"This run cannot finish everything it was asked to: no quest of hers makes the Atlan {FinishRule.Name(asked)}.", plain);
        Assert.Null(AutopilotPlain.Jargon(plain));
        Assert.Equal(plain.Replace("hers", "his", StringComparison.Ordinal), HisWords.Of(plain));

        var none = FinishRule.Decide(new FinishInput(own, true, 80, 80, NoWand with { Goal = own, Errand = null }, NoVilla, [])); // her own, with no errand in the catalog
        Assert.Equal((FinishEnd.Off, FinishRule.NoQuest), (none.Goals[0].End, none.Goals[0].Token));
    }

    /// <summary>An errand that makes an Atlan sword.</summary>
    internal static Quest SwordErrand(int from, int before) => LadderErrandTests.Errand(from, before, key: "atlan-sword") with { Done = new QuestDone(null, "Thank you.", new QuestThing(46094, "Minor Smoldering Atlan Sword")) };

    /// <summary>docs/session.md section 212: the why first, no jargon, the counts from the verdict's own read.</summary>
    [Fact]
    public void The_hud_says_the_hold_its_end_and_a_set_aside_in_plain_words()
    {
        var price = VillaFacts.Block1401.Price;
        var held = FinishRule.Decide(new FinishInput(FinishGoals.All, true, 80, 80, WandRead(80), Villa(VillaRead(writs: price.Writs - 1)), [new("guard-a", true, null, null), new("guard-b", true, null, null)]));
        Assert.Equal($"Reached level 80. Staying out to finish: the Atlan wand; the villa ({price.Writs - 1} of {price.Writs} writs); 2 hand-ins.", AutopilotPlain.FinishHold(80, held));
        Assert.Equal("the villa (its lockpick)", Goal(FinishGoals.Villa, FinishGoals.Villa, villa: Villa(VillaRead(writs: price.Writs, picks: 0))).Plain);
        Assert.Equal($"the villa ({price.Pyreals - 1:N0} of {price.Pyreals:N0} pyreals)", Goal(FinishGoals.Villa, FinishGoals.Villa, villa: Villa(VillaRead(writs: price.Writs, money: price.Pyreals - 1))).Plain);
        Assert.Equal("1 hand-in", Goal(FinishGoals.TurnIns, FinishGoals.TurnIns, turnIns: [new("guard-a", true, null, null)]).Plain);

        var over = FinishRule.Decide(new FinishInput(FinishGoals.All, true, 80, 80, WandRead(80, done: true), Villa(VillaRead(), on: false), [new("guard-a", true, null, "out of its band")]));
        Assert.Equal("Nothing left to stay out for: the Atlan wand is done; the villa is switched off for this run; her hand-ins are out of reach at this level.", AutopilotPlain.FinishOver(over, FinishGoals.All));
        Assert.Equal("Nothing left to stay out for: the villa is switched off for this run.", AutopilotPlain.FinishOver(over, FinishGoals.Villa)); // a goal no hold stood for is not named
        Assert.Equal("Nothing left to stay out for: nothing is left to hand in.", AutopilotPlain.FinishOver(FinishRule.Decide(new FinishInput(FinishGoals.All, true, 80, 80, WandRead(80, done: true), Villa(VillaRead(HouseOwnership.Owned)), [])), FinishGoals.TurnIns));

        var wrong = FinishRule.Decide(new FinishInput(FinishGoals.Wand | FinishGoals.Villa, true, 20, 30, WandRead(20), Villa(null), []));
        Assert.Equal("This run cannot finish everything it was asked to: the Atlan wand is out of reach at this level; the villa is out of reach at this level.", AutopilotPlain.FinishUnreachable(wrong));
        Assert.Equal("Could not finish the hand-in for the villa's writs. Trying again in 38 minutes.", AutopilotPlain.SetAsideFor(AutopilotPlain.VillaStepWords(WritHandInStation.StationName), 38));
        Assert.Equal("Could not finish the Atlan wand. Trying again in 1 minute.", AutopilotPlain.SetAsideFor("the Atlan wand", 1));
        Assert.Equal("Trying the Atlan wand again.", AutopilotPlain.TryingAgain("the Atlan wand"));
        Assert.Equal("Heading home to work on the villa: it can go on now.", AutopilotPlain.FinishWork("the villa"));
        Assert.Equal("She died working on the Atlan wand and is still weakened: waiting to recover before trying it again.", AutopilotPlain.WaitsToRecover("the Atlan wand"));
        Assert.Equal("Could not finish the training for the Atlan wand. Trying again in 45 minutes.", AutopilotPlain.SetAsideFor("the training for the Atlan wand", 45));

        var sentences = new List<string> { AutopilotPlain.FinishHold(80, held), AutopilotPlain.FinishOver(over, FinishGoals.All), AutopilotPlain.FinishUnreachable(wrong), AutopilotPlain.FinishWork("the Atlan wand"), AutopilotPlain.FinishWork("a hand-in"), AutopilotPlain.WaitsToRecover("the Atlan wand"), AutopilotPlain.WaitsToRecover("a stone for the villa's writs"), AutopilotPlain.SetAsideFor("the training for the Atlan wand", 45), AutopilotPlain.TryingAgain("the training for the Atlan wand") };
        foreach (var step in Enum.GetValues<VillaStep>().Where(s => s != VillaStep.None))
        {
            sentences.Add(AutopilotPlain.SetAsideFor(AutopilotPlain.VillaStepWords(VillaSchedule.Name(step)), 45));
            sentences.Add(AutopilotPlain.TryingAgain(AutopilotPlain.VillaStepWords(VillaSchedule.Name(step))));
        }

        foreach (var wand in new[] { WandRead(80, done: true), WandRead(80, Wand(65, 80)), WandRead(80, quests: false) })
        {
            foreach (var villa in new[] { Villa(VillaRead(HouseOwnership.Owned)), Villa(VillaRead(), on: false) })
            {
                foreach (var turnIns in new FinishTurnIn[][] { [], [new("k", true, null, "out of its band")] })
                {
                    var verdict = FinishRule.Decide(new FinishInput(FinishGoals.All, true, 80, 80, wand, villa, turnIns));
                    Assert.False(verdict.Holds);
                    sentences.Add(AutopilotPlain.FinishOver(verdict, FinishGoals.All));
                }
            }
        }

        Assert.Equal(12, sentences.Count(s => s.StartsWith("Nothing left", StringComparison.Ordinal)) - 1); // every end of each goal, and the first end sentence beside them
        Assert.Equal("Skipped a stone for the villa's writs: the Blackmire Temple portal in the Facility Hub needs a quest she has not done. Trying again once she has done it.", AutopilotPlain.PortalNeedsQuest("a stone for the villa's writs", "Facility Hub: Blackmire Temple"));
        Assert.Equal("Skipped the Atlan wand: the Mayoi Portal in the Town Network needs a quest she has not done. Trying again once she has done it.", AutopilotPlain.PortalNeedsQuest("the Atlan wand", "Town Network: Mayoi Portal"));
        Assert.Equal("Skipped the Atlan wand: Holtburg's Portal to Town Network needs a quest she has not done. Trying again once she has done it.", AutopilotPlain.PortalNeedsQuest("the Atlan wand", "Holtburg's Portal to Town Network"));
        sentences.AddRange(TravelRoutes.Default.Edges.Where(e => e.QuestRestriction is not null).Select(e => AutopilotPlain.PortalNeedsQuest("a stone for the villa's writs", e.Name))); // every portal of the travel file that asks a quest
        foreach (var text in sentences)
        {
            Assert.True(AutopilotPlain.Jargon(text) is null, $"jargon '{AutopilotPlain.Jargon(text)}' in: {text}");
        }
    }

    [Fact]
    public void The_option_reads_none_all_or_a_list_and_defaults_to_none()
    {
        static AutopilotOptions Parse(params string[] args) => AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(args));
        Assert.Equal(FinishGoals.None, new AutopilotOptions().Finish);
        Assert.Equal(FinishGoals.None, Parse().Finish);
        Assert.Equal(FinishGoals.None, Parse("--autopilot-finish=none").Finish);
        Assert.Equal(FinishGoals.All, Parse("--autopilot-finish=all").Finish);
        Assert.Equal(FinishGoals.Wand | FinishGoals.TurnIns, Parse("--autopilot-finish=turn-ins,wand").Finish);
        Assert.Equal(FinishGoals.Villa, Parse("--autopilot-finish=villa").Finish);
        Assert.Empty(Parse("--autopilot-finish=wand,villa,turn-ins").Errors);
        Assert.Equal(FinishGoals.All, Parse("--autopilot-finish=wand,villa,turn-ins").Finish);
        foreach (var bad in new[] { "--autopilot-finish=wand,wand", "--autopilot-finish=house", "--autopilot-finish=", "--autopilot-finish=wand,", "--autopilot-finish=all,wand", "--autopilot-finish" })
        {
            Assert.True(Parse(bad).Errors.Count > 0, bad);
        }

        Assert.DoesNotContain("finish=", Parse().ToString(), StringComparison.Ordinal);
        Assert.Contains(" finish=wand,villa", Parse("--autopilot-finish=villa,wand").ToString(), StringComparison.Ordinal);
        Assert.Contains(" finish=all", Parse("--autopilot-finish=all").ToString(), StringComparison.Ordinal);
        Assert.True(OptionCatalog.Registry.IsKnown(AutopilotOptions.FinishOption));
        foreach (var goals in new[] { FinishGoals.None, FinishGoals.Wand, FinishGoals.Villa | FinishGoals.TurnIns, FinishGoals.All })
        {
            Assert.Equal(goals, FinishRule.Parse(FinishRule.Text(goals), out _));
        }
    }
}
