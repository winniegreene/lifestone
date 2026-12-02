using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Lifestone.Net.Messages;
using Xunit;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// What a settings file's <c>[Settings]</c> make her do (docs/session.md section 220, "In play"): <c>gates = ignore</c> skips each entry gate (the rungs' gates, a gate read shut at the way out, the portals' level limits, the
/// rating's survive verdict and portal limit) and leaves a ground's <c>never</c> word standing; <c>restock</c> over the counters' stock verdicts, <c>grant</c> refused for a cheat-free character; and the retreat count behind
/// <c>leave_after_retreats</c>. Scripted reads only. The run's own acts (the retreat kept, the ground given up, the lease ended) are <see cref="AutopilotSettingsRunTests"/>.
/// </summary>
public sealed class AutopilotSettingsPlayTests
{
    private const string File = "Autopilot-Test.ini";
    private const string Holding = "tusker-holding";
    private const string Redoubt = "holtburg-redoubt";
    private const string Outskirts = "holtburg-outskirts";

    private static Ladder L => LadderLoader.WarMage;

    private static AutopilotGroundRules Rules(AutopilotGates gates, Action<AutopilotSettings>? also = null, bool cheatFree = true)
    {
        var settings = AutopilotSettingsFile.First();
        settings.Gates = gates;
        also?.Invoke(settings);
        return AutopilotGroundRules.Of(File, settings, cheatFree: cheatFree);
    }

    /// <summary>Her qualities: War Magic specialised high, nothing else trained, so every rung gate's skill and lines read shut on a start with no buffs read.</summary>
    private static PlayerQualities Her()
    {
        var q = new PlayerQualities { IsKnown = true };
        q.Skills[MageTemplate.WarMagic] = new SkillDesc(MageTemplate.WarMagic, 340, 1, 3u, 0, 10u, 0, 0);
        return q;
    }

    // ---- gates ----

    [Theory]
    [InlineData(AutopilotGates.Check, true)]
    [InlineData(AutopilotGates.Ignore, false)]
    public void The_rung_gates_hold_her_below_her_band_only_while_gates_is_check(AutopilotGates gates, bool held)
    {
        const int level = 89;
        var choice = RungOwner.Decide(L, new RungAsk(level, null, Her(), static (_, _) => false, null) { Grounds = Rules(gates) });
        Assert.NotEmpty(choice.Gates); // the gates are read and reported either way
        Assert.Contains(choice.Gates, g => !g.Open);
        Assert.Equal(held, choice.HeldLevel < level);
        if (!held)
        {
            Assert.Equal(L.RungFor(level).Key, choice.Decision.Rung!.Key);
        }
    }

    [Theory]
    [InlineData(AutopilotGates.Check, Outskirts)]
    [InlineData(AutopilotGates.Ignore, Redoubt)]
    public void The_rungs_entry_portal_limit_sends_her_to_the_outdoor_fallback_only_while_gates_is_check(AutopilotGates gates, string ground)
    {
        // the Redoubt's portal admits levels 1 to 20 (RedoubtRungTests); she is read on its rung at 9 with a live level of 30
        var q = new PlayerQualities { IsKnown = true };
        q.Skills[MageTemplate.WarMagic] = new SkillDesc(MageTemplate.WarMagic, 100, 1, 3u, 0, 10u, 0, 0);
        var choice = RungOwner.Decide(L, new RungAsk(9, null, q, static (_, _) => true, new RungBuffRead(static _ => 8, static _ => 4)) { LiveLevel = 30, Grounds = Rules(gates) });
        Assert.Equal(ground, choice.Ground!.Key);
        Assert.Equal(gates == AutopilotGates.Check, choice.EntryRefused is not null);
    }

    public static TheoryData<string> PortalReads => ["order", "alternate", "kill task", "trial"];

    [Theory]
    [MemberData(nameof(PortalReads))]
    public void Each_portal_level_read_before_she_sets_off_refuses_only_while_gates_is_check(string read)
    {
        // the Holding's entry portal admits levels 60 and up (ArmoryLadderTests)
        string? Refusal(AutopilotGates gates)
        {
            var rules = Rules(gates);
            var ignored = rules.GatesIgnored;
            return read switch
            {
                "order" => RungOwner.OrderedHuntRefusal(L, Holding, 59, new List<string>(), out _, null, rules),
                "alternate" => RungOwner.AlternateRefusal(L.Rungs.SelectMany(r => r.Alternates).First(a => a.GroundKey == Holding), 59, ignored),
                "kill task" => RungOwner.KillTaskRefusal(L, Holding, 59, out _, ignored),
                _ => RungOwner.TrialRefusal(L, Holding, 30, out _, ignored),
            };
        }

        Assert.StartsWith("portal: ", Refusal(AutopilotGates.Check), StringComparison.Ordinal);
        Assert.False(Refusal(AutopilotGates.Ignore)?.StartsWith("portal: ", StringComparison.Ordinal) ?? false, Refusal(AutopilotGates.Ignore));
    }

    [Fact]
    public void A_never_ground_is_still_refused_with_gates_ignored()
    {
        var rules = Rules(AutopilotGates.Ignore, s => s.Grounds[Holding] = AutopilotGroundUse.Never);
        Assert.StartsWith("settings:never:", RungOwner.OrderedHuntRefusal(L, Holding, 70, new List<string>(), out _, null, rules), StringComparison.Ordinal);
        Assert.StartsWith("settings:never:", rules.Refusal(Holding, GroundTaker.Ladder), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, "known")]
    [InlineData(true, "shut")]
    public void The_ratings_pick_passes_a_ground_its_portal_shuts_only_while_gates_is_check(bool ignored, string best)
    {
        static RatedGround Ground(string key, double xp, bool open = true) => new(key, key, xp, 0, open, false, "scripted");
        var pick = GroundPickRule.Decide(RatingPlayMode.On, "known", [Ground("known", 100), Ground("shut", 1e9, open: false)], settingOff: true, toldToSwitch: false, gatesIgnored: ignored);
        Assert.Equal(best, pick.Best!.Key);
        Assert.Equal(1.0, GroundPickRule.IgnoredDeathBar); // the sums under ignore score every pack: no survive verdict passes a ground over
    }

    [Fact]
    public void Gates_ignore_is_said_once_at_the_start_with_the_reads_it_skips_and_what_stays()
    {
        Assert.DoesNotContain(Rules(AutopilotGates.Check).Notes, n => n.StartsWith("gates = ignore", StringComparison.Ordinal));
        var line = Assert.Single(Rules(AutopilotGates.Ignore).Notes, n => n.StartsWith("gates = ignore", StringComparison.Ordinal));
        foreach (var named in new[] { "rungs' gates", "level limits", "survive verdict", "never word", "every retreat, losing race, emergency heal and way out" })
        {
            Assert.Contains(named, line, StringComparison.Ordinal);
        }

        var rules = Rules(AutopilotGates.Ignore);
        Assert.True(rules.TellGatesOnce());
        Assert.False(rules.TellGatesOnce());
        Assert.False(Rules(AutopilotGates.Check).TellGatesOnce());
    }

    // ---- restock ----

    private static readonly StockLine Tapers = new(20631, "Prismatic Taper", 300, 100, 12);

    public static TheoryData<AutopilotRestock, LogisticsCause, bool, RestockMove> RestockTable => new()
    {
        { AutopilotRestock.Trip, LogisticsCause.StockLow, false, RestockMove.Trip },
        { AutopilotRestock.Stop, LogisticsCause.StockLow, true, RestockMove.Stop },
        { AutopilotRestock.Stop, LogisticsCause.StockStop, false, RestockMove.Stop },
        { AutopilotRestock.Grant, LogisticsCause.StockLow, false, RestockMove.Grant },
        { AutopilotRestock.Grant, LogisticsCause.StockStop, false, RestockMove.Grant },
        { AutopilotRestock.Grant, LogisticsCause.StockLow, true, RestockMove.Trip }, // refused for a cheat-free character
        { AutopilotRestock.Stop, LogisticsCause.Burden, false, RestockMove.Trip }, // not a stock line: the word is not read
        { AutopilotRestock.Grant, LogisticsCause.Sale, false, RestockMove.Trip },
    };

    [Theory]
    [MemberData(nameof(RestockTable))]
    public void Each_restock_word_over_a_verdict(AutopilotRestock word, LogisticsCause cause, bool cheatFree, RestockMove move)
    {
        var kind = cause == LogisticsCause.StockStop ? LogisticsKind.Stop : LogisticsKind.Trip;
        var stock = cause is LogisticsCause.StockLow or LogisticsCause.StockStop;
        var verdict = new LogisticsVerdict(kind, cause, stock ? Tapers : null, stock ? 40 : 0, stock ? 100 : 0, 0, 0);
        Assert.Equal(move, AutopilotRestockRule.Decide(word, verdict, cheatFree, out var line));
        Assert.Equal(word != AutopilotRestock.Trip && stock, line is not null);
        if (word == AutopilotRestock.Grant && cheatFree)
        {
            Assert.Contains("refused for a cheat-free character", line, StringComparison.Ordinal);
        }

        Assert.Equal("restock-stop:Prismatic_Taper", AutopilotRestockRule.StopName(Tapers));
    }

    [Theory]
    [InlineData(true, AutopilotRestock.Trip)]
    [InlineData(false, AutopilotRestock.Grant)]
    public void Grant_in_the_file_is_trip_for_a_cheat_free_character_by_name(bool cheatFree, AutopilotRestock inPlay)
    {
        var rules = Rules(AutopilotGates.Check, s => s.Restock = AutopilotRestock.Grant, cheatFree);
        Assert.Equal(inPlay, rules.Restock);
        Assert.Equal(cheatFree, rules.Notes.Contains(AutopilotRestockRule.GrantRefusedLine(File)));
        Assert.True(CharacterPolicy.For(MageTemplate.ModelClimberName).CheatFree); // a climber never may
        Assert.False(CharacterPolicy.For(Lifestone.Client.Session.Credentials.TestAccounts.DoraCharacter).CheatFree); // Dora's policy has the cheat-free guards off
    }

    /// <summary>One scripted grant: the counts read at each step, each ask's outcome (null: not completed), and what it ends in.</summary>
    public static TheoryData<string, int[], ActionOutcomeKind?[], RestockGrantState, int> GrantTable => new()
    {
        { "at its keep already: nothing asked", [300], [], RestockGrantState.Done, 0 },
        { "one ask brings it up", [40, 40, 300], [ActionOutcomeKind.Confirmed], RestockGrantState.Done, 1 },
        { "a refused ask: the recovery brings it up", [40, 40, 300], [ActionOutcomeKind.Refused, ActionOutcomeKind.Confirmed], RestockGrantState.Done, 2 },
        { "the count never rises: the recovery, then the stop", [40, 40, 40, 40, 40, 40], [ActionOutcomeKind.Confirmed, ActionOutcomeKind.Confirmed], RestockGrantState.Failed, 2 },
        { "two refusals: the stop", [40, 40, 40], [ActionOutcomeKind.Refused, ActionOutcomeKind.Refused], RestockGrantState.Failed, 2 },
    };

    [Theory]
    [MemberData(nameof(GrantTable))]
    public void A_grant_in_place_is_check_act_check_with_one_recovery_then_a_named_stop(string name, int[] counts, ActionOutcomeKind?[] outcomes, RestockGrantState end, int asks)
    {
        var grant = new RestockGrant(Tapers);
        var handles = new List<ActionHandle>();
        var asked = new List<int>();
        var now = 0.0;
        foreach (var held in counts)
        {
            grant.Step(now, held, n =>
            {
                asked.Add(n);
                var h = new ActionHandle(handles.Count + 1, ActionKind.ToolItem, ActionSource.Test, "ToolItem", now);
                if (outcomes[handles.Count] is { } kind && kind != ActionOutcomeKind.Confirmed)
                {
                    h.TryComplete(new ActionOutcome(kind), now, static (_, _) => { });
                }

                handles.Add(h);
                return h;
            });
            now += 6; // two reads pass the bound on one ask (RestockGrant.WaitSeconds)
        }

        Assert.True(end == grant.State, name);
        Assert.Equal(asks, grant.Asks);
        Assert.All(asked, n => Assert.Equal(Tapers.Keep - 40, n)); // the shortfall to the keep
        Assert.Equal(end == RestockGrantState.Failed ? "restock-grant-failed:Prismatic_Taper" : null, grant.Stop);
    }

    [Fact]
    public void A_grant_to_a_target_under_the_keep_asks_the_shortfall_to_the_target()
    {
        var grant = new RestockGrant(Tapers, 200);
        var asked = 0;
        var line = grant.Step(0, 40, n =>
        {
            asked = n;
            return new ActionHandle(1, ActionKind.ToolItem, ActionSource.Test, "ToolItem", 0);
        });

        Assert.Equal(160, asked);
        Assert.Equal("restock: grant: check before: Prismatic Taper reads 40 of its target (keep 300, cut under the burden line) 200: asks 160 of item 20631", line);
        grant.Step(1, 200, static _ => throw new InvalidOperationException("no second ask"));
        Assert.Equal(RestockGrantState.Done, grant.State);
    }

    // ---- the start under restock = grant ----

    private static readonly StockLine Copper = new(686, "Copper Scarab", 20, 5, 2);
    private static readonly StockLine Silver = new(688, "Silver Scarab", 20, 10, 10); // carried: no home vendor sells it

    /// <summary>The counters' lines as the start reads them: the tapers, the copper and the carried silver at the counts given.</summary>
    private static RestockStartLine[] StartLines(int tapers, int copper = 20, int silver = 20, bool suspended = false) =>
    [
        new(Tapers, tapers, Tapers.StopUnder, Tapers.TripUnder, false, false, suspended),
        new(Copper, copper, Copper.StopUnder, Copper.TripUnder, false, false, false),
        new(Silver, silver, Silver.StopUnder, Silver.TripUnder, true, false, false),
    ];

    /// <summary>A fit that cuts the tapers to 220 and the copper to 18.</summary>
    private static readonly StockFit Fit = new(
        StockFitVerdict.Cut, 3000, 90, 2700, 1000, 3000, 1000,
        [new(Tapers.Wcid, Tapers.Name, 0, 300, 100, 6), new(Copper.Wcid, Copper.Name, 0, 20, 5, 4), new(Silver.Wcid, Silver.Name, 0, 20, 10, 4)], [220, 18, 20]);

    private static LogisticsVerdict Low(StockLine line, int held) => new(LogisticsKind.Trip, LogisticsCause.StockLow, line, held, line.TripUnder, 0, 0);

    /// <summary>What the start does in each case: the grants (<c>name held->target</c>), and the burden said (<c>burden=</c>) or the trip still made (<c>trip=</c>).</summary>
    public static TheoryData<string, AutopilotRestock, bool, RestockStartLine[], LogisticsVerdict, TopUpLine[], string?, bool, string[]?, string?> StartTable => new()
    {
        { "trip in the file: the audit as always", AutopilotRestock.Trip, false, StartLines(40), Low(Tapers, 40), [], null, true, null, null },
        { "grant for a cheat-free character: the audit as always", AutopilotRestock.Grant, true, StartLines(40), Low(Tapers, 40), [], null, true, null, null },
        { "all at their keeps: nothing", AutopilotRestock.Grant, false, StartLines(300), LogisticsVerdict.AllWell, [], null, true, [], null },
        { "a line under its trip line: to its keep with no fit read", AutopilotRestock.Grant, false, StartLines(40), Low(Tapers, 40), [], null, false, ["Prismatic Taper 40->300"], null },
        { "a line under its trip line: to its fit", AutopilotRestock.Grant, false, StartLines(40), Low(Tapers, 40), [], null, true, ["Prismatic Taper 40->220"], null },
        { "a carried line under its stop line: granted, no buy-trip", AutopilotRestock.Grant, false, StartLines(300, silver: 4), LogisticsVerdict.AllWell, [], null, true, ["Silver Scarab 4->20"], null },
        { "a suspended line calls nothing", AutopilotRestock.Grant, false, StartLines(40, suspended: true), LogisticsVerdict.AllWell, [], null, true, [], null },
        { "the session's top-up over the trip line: to its target", AutopilotRestock.Grant, false, StartLines(300, copper: 17), LogisticsVerdict.AllWell, [new(Copper, 17, 20, "its keep")], null, false, ["Copper Scarab 17->20"], null },
        { "the session's top-up: to its target cut to its fit", AutopilotRestock.Grant, false, StartLines(300, copper: 17), LogisticsVerdict.AllWell, [new(Copper, 17, 20, "its keep")], null, true, ["Copper Scarab 17->18"], null },
        { "the session's top-up at its fit already: nothing", AutopilotRestock.Grant, false, StartLines(300, copper: 19), LogisticsVerdict.AllWell, [new(Copper, 19, 20, "its keep")], null, true, [], null },
        { "the burden over the line: said, no trip", AutopilotRestock.Grant, false, StartLines(300), new(LogisticsKind.Trip, LogisticsCause.Burden, null, 0, 0, 93, 90), [], null, true, [], "burden=burden 93% over the line 90%" },
        { "a trip that is no supply's stays a trip", AutopilotRestock.Grant, false, StartLines(300), new(LogisticsKind.Trip, LogisticsCause.Slots, null, 1, 3, 0, 0), [], null, true, [], "trip=1 free slot(s), under the floor 3" },
        { "a short gear floor stays a trip", AutopilotRestock.Grant, false, StartLines(300), LogisticsVerdict.AllWell, [], "gear floor: 1 caster(s) held, 2 wanted", true, [], null },
    };

    [Theory]
    [MemberData(nameof(StartTable))]
    public void The_start_under_grant_tops_up_in_place_says_the_burden_and_keeps_only_the_trips_that_are_no_supplys(
        string name, AutopilotRestock word, bool cheatFree, RestockStartLine[] lines, LogisticsVerdict verdict, TopUpLine[] topUp, string? floorShort, bool fitted, string[]? grants, string? said)
    {
        var burden = said?.StartsWith("burden=", StringComparison.Ordinal) == true ? said["burden=".Length..] : null;
        var trip = said?.StartsWith("trip=", StringComparison.Ordinal) == true ? said["trip=".Length..] : null;
        var start = AutopilotRestockRule.AtStart(word, cheatFree, verdict, lines, topUp, floorShort, fitted ? Fit : null);
        if (grants is null)
        {
            Assert.True(start is null, name); // the audit's own path, untouched
            return;
        }

        Assert.NotNull(start);
        Assert.True(grants.SequenceEqual(start.Grants.Select(g => $"{g.Line.Name} {g.Held}->{g.Target}")), name);
        Assert.Equal(burden, start.Burden);
        Assert.Equal(trip, start.Trip);
        Assert.Equal(trip is not null || floorShort is not null, start.TripDue);
        Assert.All(start.Grants, g => Assert.True(g.Target > Math.Max(g.Line.TripUnder, g.Line.StopUnder), $"{g.Line.Name} is granted clear of its line"));
        Assert.All(start.Grants, g => Assert.StartsWith($"restock: at the start: {g.Line.Name} {g.Held} is ", AutopilotRestockRule.StartGrantLine(g), StringComparison.Ordinal));
    }

    // ---- leave after retreats ----

    [Theory]
    [InlineData(0, 5, null)]
    [InlineData(1, 1, 1)]
    [InlineData(3, 5, 3)]
    public void The_retreats_of_one_ground_give_it_up_once_at_the_nth(int leaveAfter, int retreats, int? givenUpAt)
    {
        var count = new GroundRetreats();
        int? at = null;
        for (var i = 1; i <= retreats; i++)
        {
            if (count.Note("tusker-armory", leaveAfter) is { } line)
            {
                Assert.Null(at); // once
                at = i;
                Assert.Equal(GroundRetreats.LeftLine("tusker-armory", i), line);
            }

            count.Note("tusker-holding", leaveAfter); // another ground's retreats are its own
        }

        Assert.Equal(givenUpAt, at);
        Assert.Equal(retreats, count.Of("tusker-armory"));
        Assert.Equal("left tusker-armory after 3 retreats", GroundRetreats.LeftLine("tusker-armory", 3));
    }

    // ---- the player's sentences ----

    [Fact]
    public void Every_new_move_has_a_plain_sentence_with_no_jargon()
    {
        foreach (var text in new[]
                 {
                     AutopilotPlain.GatesIgnored,
                     AutopilotPlain.LeftAfterRetreats("the Tusker Armory", 3),
                     AutopilotPlain.RestockStops("Prismatic Taper"),
                     AutopilotPlain.RestockGranted("Prismatic Taper", 300),
                     AutopilotPlain.RestockGrantFailed("Prismatic Taper"),
                     AutopilotPlain.ItemDropped("Hawthorn", 1),
                     AutopilotPlain.ItemDropped("Pink Taper", 12),
                     AutopilotPlain.ItemDropFailed("Hawthorn"),
                     AutopilotPlain.ComponentsKeptForFocus("Creature Enchantment"),
                 })
        {
            Assert.True(AutopilotPlain.Jargon(text) is null, $"jargon '{AutopilotPlain.Jargon(text)}' in: {text}");
        }

        Assert.Equal("Low on Prismatic Tapers, and your settings say not to go to town for more: stopping here.", AutopilotPlain.RestockStops("Prismatic Taper"));
    }
}
