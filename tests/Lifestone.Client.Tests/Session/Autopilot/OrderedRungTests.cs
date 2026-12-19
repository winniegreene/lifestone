using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Vitals;
using Lifestone.Net.Messages;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The ordered hunt in the rung choice (docs/instructions.md section 3, the hunt row; the owner's ruling that an order may risk her, docs/autopilot-rules.md): <see cref="RungOwner.OrderedHuntRefusal"/> refuses only the facts an
/// order cannot run against and names the risks as warnings; <see cref="RungOwner.Decide"/> takes the ordered ground after a trial and before the kill task, outside the vitae hold and the entry fallback, fights by her own rung
/// (the top rung past the ladder) and keeps the reason it displaced. Every ground and level is a test argument, and every expected rung, band, gate and portal is read here from the ladder file and the ground profiles.
/// </summary>
public sealed class OrderedRungTests(ITestOutputHelper output)
{
    private const string Id = "g7.1";
    private const string Lodge = "tusker-lodge";
    private const string Armory = "tusker-armory";
    private const string Quarters = "tusker-quarters";
    private const string Cave = "tusker-cave";
    private const string Abode = "tusker-abode";
    private const string Temple = "tusker-temple-20-40";

    private static Ladder L => LadderLoader.WarMage;

    private static PlayerQualities Trained()
    {
        var q = new PlayerQualities { IsKnown = true };
        q.Skills[MageTemplate.ItemEnchantment] = new SkillDesc(MageTemplate.ItemEnchantment, 21, 1, 2u, 0, 0u, 0, 0);
        return q;
    }

    private static RungAsk Ask(int level, string? run, string? ordered, bool leaving = false, Func<string, int>? active = null, bool buffs = true) =>
        new(level, null, Trained(), static (_, _) => true, buffs ? new RungBuffRead(active ?? (static _ => 8), static _ => 4) : null)
        {
            RunGround = run,
            Leaving = leaving,
            Ordered = ordered is null ? null : new OrderedHunt(Id, ordered),
        };

    private static string Token(string warning) => warning[..warning.IndexOf(": ", StringComparison.Ordinal)];

    private static LadderRung TopRung => L.Rungs[^1];

    // ------------------------------------------------------------------------------------------------ one steer builder

    [Fact]
    public void Her_own_early_switch_uses_the_destinations_combat_margin()
    {
        var ask = Ask(30, Abode, null) with { Ordered = new OrderedHunt(Id, Quarters, Self: true) };
        var pick = RungOwner.Decide(L, ask);
        Assert.True(pick.Ordered?.Steers);
        Assert.Equal(Quarters, pick.Decision.Rung?.GroundKey);
        Assert.Equal("barracks", pick.Decision.Rung?.Key);
        Assert.Equal(30, pick.HeldLevel);
    }

    [Fact]
    public void A_trophy_outranks_a_rating_switch_but_an_explicit_order_still_wins()
    {
        var ask = Ask(18, Lodge, Cave) with { TrophyDue = static key => key == "tusk-female" };
        Assert.True(RungOwner.Decide(L, ask).Ordered?.Steers);
        var own = RungOwner.Decide(L, ask with { Ordered = new OrderedHunt(Id, Cave, Self: true) });
        Assert.False(own.Ordered?.Steers);
        Assert.Equal("job:tusk-female", own.Reason);
    }

    [Fact]
    public void A_trial_keeps_the_due_trophy_job_it_displaced()
    {
        // the Female Tusk's stand is levels 16 to 29 of the Burrow's ground (tusker-burrow.json): a kill task's ground admits her only from 40 (the Barracks' portal), so the trial carries the trophy case here
        var ask = Ask(18, Lodge, null) with { TrophyDue = static key => key == "tusk-female", Trial = new LadderTrial(Cave) };
        var own = RungOwner.Decide(L, ask with { Trial = null });
        Assert.Equal("job:tusk-female", own.Reason);

        var trial = RungOwner.Decide(L, ask);

        Assert.Equal("trial:" + Cave, trial.Reason);
        Assert.Equal("job:tusk-female", trial.Displaced);
        Assert.Null(own.Displaced);
    }

    [Fact]
    public void A_kill_task_keeps_the_reason_it_displaced()
    {
        var task = new LadderKillTask(QuestCatalog.Get("tusker-guard-kill-task"));
        task.Read(new ChatLine(0, ChatKind.System, 0, null, 0, "You've killed 40 out of 500 Tusker Guards."), Lifestone.Client.Diagnostics.NullLogSink.Instance);
        var ask = Ask(55, Armory, null) with { KillTask = task };
        var own = RungOwner.Decide(L, ask with { KillTask = null });

        var steered = RungOwner.Decide(L, ask);

        Assert.Equal("kill-task:tusker-guard-kill-task", steered.Reason);
        Assert.Equal(own.Reason, steered.Displaced);
    }

    [Fact]
    public void An_empty_lease_holder_asks_exactly_what_no_holder_asks()
    {
        foreach (var (level, run) in new[] { (18, (string?)Lodge), (55, Armory), (55, null), (9, null) })
        {
            var plain = RungOwner.Decide(L, Ask(level, run, null));
            var held = RungOwner.Decide(L, Ask(level, run, null) with { Ordered = new OrderLeases().Steering });

            Assert.Equal((plain.Decision, plain.Ground, plain.HeldLevel, plain.Reason, plain.Why), (held.Decision, held.Ground, held.HeldLevel, held.Reason, held.Why));
            Assert.Null(held.Ordered);
        }
    }

    // ------------------------------------------------------------------------------------------------ the refusal: facts refuse, risks warn

    /// <summary>The rung a ground's band is judged by: the first rung naming it as its ground or an alternate, else the rung whose band holds its entry's least level; null with neither.</summary>
    private static LadderRung? GroundRung(HuntingGround? ground, string key) =>
        L.Rungs.FirstOrDefault(r => r.GroundKey == key || r.Alternates.Any(a => a.GroundKey == key))
        ?? (ground?.Entry?.MinLevel is { } min ? L.Rungs.FirstOrDefault(r => r.Band.Holds(min)) : null);

    [Fact]
    public void Every_profile_at_every_rungs_first_level_and_past_the_top_is_refused_only_for_a_fact_and_warned_for_each_risk()
    {
        var levels = L.Rungs.Select(r => r.Band.From).Append(L.TopLevel + 1).Prepend(0).ToList();
        var keys = GroundCatalog.All.Select(g => g.Key).Append("no-such-ground").ToList();
        var unfightable = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var key in keys)
        {
            var ground = GroundCatalog.TryGet(key);
            foreach (var level in levels)
            {
                var fightRung = level > L.TopLevel ? TopRung : level >= 1 ? L.RungFor(level) : null;
                var expected = level < 1 ? "level:unread"
                    : ground is null ? "unknown"
                    : ground.Entry is null && ground.Kind == GroundKind.Dungeon ? "portal:no-entry"
                    : ground.Entry is { } entry && !entry.Admits(level) ? "portal"
                    : AutopilotScenario.GroundRefusal(key) is not null ? "unfightable"
                    : fightRung is { Kind: LadderRungKind.Quest } ? "level:rung-quest:" + fightRung.Key
                    : null;
                if (expected == "unfightable")
                {
                    unfightable.Add(key);
                }

                var warnings = new List<string>();
                var refused = RungOwner.OrderedHuntRefusal(L, key, level, warnings, out var gate);

                Assert.True(expected == (refused is null ? null : Token(refused)), $"{key} at {level}: expected {expected ?? "no refusal"}, got {refused ?? "none"}");
                if (refused is not null)
                {
                    continue;
                }

                Assert.Same(OrderGate.Of(L, key, out var none), gate);
                var wanted = new List<string>();
                if (gate is null)
                {
                    wanted.Add("gate:none");
                    Assert.Contains(warnings, w => w == "gate:none: " + none);
                }

                if (GroundRung(ground, key) is { } rung && !rung.Band.Holds(level))
                {
                    wanted.Add($"level:out-of-band:{rung.Key} {rung.Band.From}-{rung.Band.To}");
                }

                if (level > L.TopLevel)
                {
                    wanted.Add($"level:off-ladder:1-{L.TopLevel}");
                    Assert.Contains(warnings, w => w.EndsWith("she fights by the top rung " + TopRung.Key, StringComparison.Ordinal));
                }

                Assert.Equal(wanted, warnings.Select(Token));
            }
        }

        output.WriteLine("unfightable profiles today: " + (unfightable.Count == 0 ? "none" : string.Join(", ", unfightable)));
    }

    [Fact]
    public void An_outdoor_ground_with_no_entry_portal_passes_where_a_dungeon_with_none_is_refused()
    {
        var outdoor = GroundCatalog.All.First(g => g.Entry is null && g.Kind == GroundKind.Outdoor && AutopilotScenario.GroundRefusal(g.Key) is null);
        var level = GroundRung(outdoor, outdoor.Key)?.Band.From ?? L.Rungs.First(r => r.Kind == LadderRungKind.Ground).Band.From;
        Assert.Null(RungOwner.OrderedHuntRefusal(L, outdoor.Key, level, new List<string>(), out _));
        Assert.StartsWith("portal: ", RungOwner.KillTaskRefusal(L, outdoor.Key, level, out _), StringComparison.Ordinal); // her own kill task keeps every rule

        if (GroundCatalog.All.FirstOrDefault(g => g.Entry is null && g.Kind == GroundKind.Dungeon) is { } dungeon)
        {
            Assert.StartsWith("portal:no-entry: ", RungOwner.OrderedHuntRefusal(L, dungeon.Key, level, new List<string>(), out _), StringComparison.Ordinal);
        }
    }

    // ------------------------------------------------------------------------------------------------ the ordered branch in Decide

    [Fact]
    public void A_host_ask_builds_the_run_on_the_ordered_ground_by_her_own_rung()
    {
        var own = RungOwner.Decide(L, Ask(55, null, null, buffs: false));

        var choice = RungOwner.Decide(L, Ask(55, null, Quarters, buffs: false));

        Assert.Equal((LadderStepKind.Hunt, Quarters, "order-hunt:" + Id), (choice.Decision.Kind, choice.Ground?.Key, choice.Reason));
        Assert.Equal(RungOwner.OrderedReason(Id), choice.Reason); // the token's one home, which the HUD reads too
        Assert.True(RungOwner.IsOrderedReason(choice.Reason, Id));
        Assert.False(RungOwner.IsOrderedReason(choice.Reason, Id + "0"));
        Assert.False(RungOwner.IsOrderedReason(own.Reason, Id));
        Assert.Equal(own.Decision.Rung!.Key, choice.Decision.Rung!.Key); // her own rung's band, bolt plan and target margin: only the ground changes
        Assert.Equal(Quarters, choice.Decision.Rung.GroundKey);
        Assert.Equal(own.HeldLevel, choice.HeldLevel);
        Assert.Equal(own.Reason, choice.Displaced);
        Assert.True(choice.Ordered is { Id: Id, Ground: Quarters, Refused: null, Steers: true, Gate: null });
        Assert.Contains("ordered=" + Id + "@" + Quarters + ":steers", choice.Line("start", Ask(55, null, Quarters, buffs: false)), StringComparison.Ordinal);
    }

    [Fact]
    public void A_run_on_another_ground_moves_there_and_a_run_on_it_hunts_on()
    {
        var moved = RungOwner.Decide(L, Ask(55, Armory, Quarters));
        Assert.Equal((LadderStepKind.Moved, "rung-moved:armory", true), (moved.Decision.Kind, moved.Decision.Stop, moved.Decision.Ok));
        Assert.Equal(Quarters, moved.Decision.Rung!.GroundKey);
        Assert.Null(moved.Ground); // a move builds no ground: the host builds it by its own ask
        Assert.True(moved.Ordered is { Steers: true });

        var on = RungOwner.Decide(L, Ask(55, Quarters, Quarters) with { MidRun = true });
        Assert.Equal((LadderStepKind.Hunt, Quarters, "order-hunt:" + Id), (on.Decision.Kind, on.Ground?.Key, on.Reason));
    }

    [Fact]
    public void A_shut_gate_at_the_way_out_is_a_warning_and_the_steer_stands()
    {
        var gate = OrderGate.Of(L, Quarters, out _)!;
        var line = gate.Lines[0].Line;

        var choice = RungOwner.Decide(L, Ask(55, Quarters, Quarters, leaving: true, active: name => name == line ? 0 : 8));

        Assert.Equal((LadderStepKind.Hunt, Quarters), (choice.Decision.Kind, choice.Ground?.Key));
        Assert.True(choice.Ordered is { Steers: true, Refused: null, Gate.Open: false });
        var warning = Assert.Single(choice.Ordered!.Warnings, w => w.StartsWith("gate-shut:", StringComparison.Ordinal));
        Assert.StartsWith($"gate-shut:{gate.Rung}: the {gate.Rung} gate's lines are read shut at the way out to {Quarters}: {line} up", warning, StringComparison.Ordinal);
        Assert.Contains(choice.Gates, g => g.Gate == gate && !g.Open);

        var open = RungOwner.Decide(L, Ask(55, Quarters, Quarters, leaving: true));
        Assert.True(open.Ordered is { Steers: true, Gate.Open: true });
        Assert.DoesNotContain(open.Ordered!.Warnings, w => w.StartsWith("gate-shut:", StringComparison.Ordinal));
    }

    [Fact]
    public void A_vitae_hold_and_a_held_approach_at_the_way_out_are_warnings_and_the_steer_stands()
    {
        var verdict = new ApproachVerdict(false, Quarters, "a test's camp of assailers", null, []);
        var ask = Ask(55, Quarters, Quarters, leaving: true) with
        {
            VitaeHeld = key => key is Quarters or "armory" ? "the vitae burn after the death on " + Quarters : null,
            Approach = ground => ground == Quarters ? verdict : null,
        };

        var choice = RungOwner.Decide(L, ask);

        Assert.Equal((LadderStepKind.Hunt, Quarters, "order-hunt:" + Id), (choice.Decision.Kind, choice.Ground?.Key, choice.Reason)); // outside the vitae hold: the rung under hers is not taken
        Assert.Contains("vitae-held:" + Quarters + ": the vitae burn after the death on " + Quarters, choice.Ordered!.Warnings);
        Assert.Contains("approach-held:" + Quarters + ": " + verdict.Held, choice.Ordered.Warnings);

        var notLeaving = RungOwner.Decide(L, ask with { Leaving = false, Approach = null, MidRun = true });
        Assert.DoesNotContain(notLeaving.Ordered!.Warnings, w => w.StartsWith("vitae-held:", StringComparison.Ordinal)); // read at the way out only

        // her own switch is no order: the same holds refuse it, and her own choice stands
        var self = RungOwner.Decide(L, ask with { Ordered = new OrderedHunt(Id, Quarters, Self: true) });
        Assert.NotEqual("order-hunt:" + Id, self.Reason);
        Assert.True(self.Ordered is { Steers: false, Refused: not null });
        Assert.StartsWith("approach-held:" + Quarters, self.Ordered!.Refused, StringComparison.Ordinal);
        var free = RungOwner.Decide(L, Ask(55, Quarters, null, leaving: true) with { Ordered = new OrderedHunt(Id, Quarters, Self: true) });
        Assert.Equal((Quarters, "order-hunt:" + Id), (free.Ground?.Key, free.Reason)); // nothing holds it: it steers as an order's hunt does, through the one rung choice
        Assert.True(RungOwner.SelfSwitchHeldBy("gate-shut:a-rung: a line", holdsReportOnly: false));
        Assert.False(RungOwner.SelfSwitchHeldBy("gate-shut:a-rung: a line", holdsReportOnly: true)); // the gates are read and reported only, as for her own rung
        Assert.False(RungOwner.SelfSwitchHeldBy("level:out-of-band:a-rung 1-2: level 3", holdsReportOnly: false)); // the rating, not the band, picks the ground
    }

    [Fact]
    public void The_entry_fallback_never_moves_an_ordered_steer()
    {
        // every gate read shut on unknown buffs at 25: her own choice is held down to a rung whose own ground's portal does not admit her, which the entry fallback moves to its outdoor ground
        var own = RungOwner.Decide(L, Ask(25, null, null, buffs: false));
        Assert.NotNull(own.EntryRefused);

        var choice = RungOwner.Decide(L, Ask(25, null, Abode, buffs: false));

        Assert.Equal((Abode, (string?)null, (string?)null), (choice.Ground?.Key, choice.Alternate, choice.EntryRefused));
        Assert.Equal(own.Decision.Rung!.Key, choice.Decision.Rung!.Key);
    }

    [Fact]
    public void The_due_trophy_job_is_displaced_and_shown()
    {
        var noJob = RungOwner.Decide(L, Ask(18, Lodge, null));
        var job = RungOwner.Decide(L, Ask(18, Lodge, null) with { TrophyDue = static key => key == "tusk-female" });
        Assert.NotEqual(noJob.Decision.Rung!.Key, job.Decision.Rung!.Key); // the job's rung is one below her band

        var choice = RungOwner.Decide(L, Ask(18, Lodge, Cave) with { TrophyDue = static key => key == "tusk-female" });

        Assert.Equal(("order-hunt:" + Id, "job:tusk-female"), (choice.Reason, choice.Displaced));
        Assert.Equal(Cave, choice.Decision.Rung!.GroundKey);
        Assert.Equal((noJob.Decision.Rung.Key, noJob.HeldLevel), (choice.Decision.Rung.Key, choice.HeldLevel)); // she fights by her band's rung, not the job's
    }

    [Fact]
    public void A_portal_that_stops_admitting_her_at_the_way_out_refuses_and_her_own_choice_stands()
    {
        var max = GroundCatalog.Get(Temple).Entry!.MaxLevel!.Value;
        var own = RungOwner.Decide(L, Ask(max + 1, Temple, null, leaving: true));

        var choice = RungOwner.Decide(L, Ask(max + 1, Temple, Temple, leaving: true));

        Assert.True(choice.Ordered is { Steers: false, Gate: null });
        Assert.StartsWith($"portal: the entry portal {GroundCatalog.Get(Temple).Entry!.Wcid} of {Temple} admits levels", choice.Ordered!.Refused, StringComparison.Ordinal);
        Assert.Equal((own.Decision, own.Reason), (choice.Decision, choice.Reason));
        Assert.Null(choice.Displaced);
    }

    [Fact]
    public void A_trial_comes_first_and_the_kill_task_waits_under_an_order()
    {
        var trial = RungOwner.Decide(L, Ask(39, Abode, Quarters) with { Trial = new LadderTrial(Quarters) });
        Assert.Equal("trial:" + Quarters, trial.Reason);
        Assert.Null(trial.Ordered);

        var task = new LadderKillTask(QuestCatalog.Get("tusker-guard-kill-task"));
        task.Read(new ChatLine(0, ChatKind.System, 0, null, 0, "You've killed 40 out of 500 Tusker Guards."), Lifestone.Client.Diagnostics.NullLogSink.Instance);
        var ordered = RungOwner.Decide(L, Ask(55, Armory, Quarters) with { KillTask = task });
        Assert.Equal("order-hunt:" + Id, ordered.Reason);
        Assert.Null(ordered.KillTask);
    }

    [Fact]
    public void Past_the_ladders_top_she_fights_by_the_top_rung_and_a_quest_rung_is_refused()
    {
        var past = L.TopLevel + 1;
        var choice = RungOwner.Decide(L, Ask(past, null, Quarters, buffs: false));
        Assert.Equal(LadderStepKind.Top, RungOwner.Decide(L, Ask(past, null, null, buffs: false)).Decision.Kind); // her own choice is the top's stop
        Assert.Equal((LadderStepKind.Hunt, TopRung.Key, Quarters), (choice.Decision.Kind, choice.Decision.Rung!.Key, choice.Ground?.Key));
        Assert.Equal(L.TopLevel, choice.HeldLevel);
        Assert.Contains(choice.Ordered!.Warnings, w => w.StartsWith($"level:off-ladder:1-{L.TopLevel}: level {past}", StringComparison.Ordinal));

        var quest = L.Rungs.First(r => r.Kind == LadderRungKind.Quest);
        var open = GroundCatalog.All.First(g => g.Entry is { } e && e.Admits(quest.Band.From) && AutopilotScenario.GroundRefusal(g.Key) is null); // a ground whose portal admits her there
        var young = RungOwner.Decide(L, Ask(quest.Band.From, null, open.Key, buffs: false) with { QuestDone = static _ => false });
        Assert.True(young.Ordered is { Steers: false });
        Assert.StartsWith($"level:rung-quest:{quest.Key}: ", young.Ordered!.Refused, StringComparison.Ordinal);
    }

    /// <summary>
    /// A quest rung whose every quest is done plays the ladder's next rung inside its band (DecideRung's quests-done rule): an order there fights by that rung, as her own choice does, at the take's read, the run's ask and the host's
    /// provisional ask alike; with a quest not done it is refused.
    /// </summary>
    [Fact]
    public void A_quest_rung_whose_quests_are_done_fights_an_order_by_the_next_rung_as_her_own_choice_does()
    {
        var quest = L.Rungs.First(r => r.Kind == LadderRungKind.Quest);
        var next = L.Rungs.SkipWhile(r => r != quest).Skip(1).First();
        var ground = next.GroundKey!;
        var level = quest.Band.To;
        Assert.Null(RungOwner.OrderedHuntRefusal(L, ground, level, new List<string>(), out _, static _ => true)); // the take's read
        Assert.StartsWith($"level:rung-quest:{quest.Key}: ", RungOwner.OrderedHuntRefusal(L, ground, level, new List<string>(), out _, key => key != quest.QuestKeys[0]), StringComparison.Ordinal);

        foreach (var ask in new[] { Ask(level, ground, ground, buffs: false) with { QuestDone = static _ => true }, Ask(level, null, ground, buffs: false) })
        {
            var own = RungOwner.Decide(L, ask with { Ordered = null });
            Assert.Equal((next.Key, AutopilotScenario.QuestsDoneReason), (own.Decision.Rung?.Key, own.Decision.Reason)); // her own choice: the next rung, inside the quest rung's band

            var choice = RungOwner.Decide(L, ask);

            Assert.True(choice.Ordered is { Steers: true, Refused: null }, $"run={ask.RunGround ?? "none"}: {choice.Ordered?.Refused}");
            Assert.Equal((next.Key, ground, "order-hunt:" + Id), (choice.Decision.Rung!.Key, choice.Decision.Rung.GroundKey, choice.Reason));
        }
    }

    /// <summary>
    /// An order that goes back to a ground that failed her (docs/autopilot-rules.md, "A ground that fails her is set aside once for a buff cycle", an order's tries): the set-aside binds the ladder and no one else, so the order
    /// still steers there and still fights it by the rung her level plays, as at the first try, while the ladder's own choice on the same ask leaves the ground for another rung.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_ground_set_aside_is_held_for_the_ladder_and_the_order_that_goes_back_to_it_fights_it_by_the_rung_her_level_plays(bool leaving)
    {
        const int level = 39;
        var band = L.RungFor(level);
        var ground = band.GroundKey!;
        var fresh = RungOwner.Decide(L, Ask(level, ground, ground, leaving));
        Assert.Equal((band.Key, ground, "order-hunt:" + Id), (fresh.Decision.Rung?.Key, fresh.Ground?.Key, fresh.Reason)); // the first try

        var holds = new ApproachHolds { Clock = () => 0 };
        holds.GiveUp(ground, "fight-retreat:" + ground + ": scripted", kind: GroundFailure.FightRetreat);
        RungAsk Asked(string? ordered) => Ask(level, ground, ordered, leaving) with
        {
            AheadHeld = holds.IsHeld,
            SetAsideOf = holds.GivenUpOf,
            Approach = leaving ? key => holds.AbandonedOf(key) is { } why ? new ApproachVerdict(true, key, key + "'s approach is survivable", null, []) { Abandoned = why } : null : null, // the way out's verdict reads the set-aside as a give-up
        };

        var ladder = RungOwner.Decide(L, Asked(null));
        Assert.NotEqual(band.Key, ladder.Decision.Rung?.Key); // the ladder leaves a ground set aside for another rung's
        Assert.True(holds.IsHeld(ground));

        var retry = RungOwner.Decide(L, Asked(ground));
        Assert.True(retry.Ordered is { Steers: true, Refused: null }, retry.Ordered?.Refused);
        Assert.Equal((band.Key, ground, "order-hunt:" + Id), (retry.Decision.Rung?.Key, retry.Ground?.Key, retry.Reason)); // the same rung and ground as the first try
        Assert.Equal(fresh.HeldLevel, retry.HeldLevel);
        Assert.True(holds.IsHeld(ground)); // and the hold stands for everything else
    }
}
