using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The owner's ruling of 2026-11-23 (she carries a lot of Platinum Scarabs): with the bot holding no credit of hers and the pack under the fee line's trip line, the paid stop first makes the stop for them, through its owner
/// (<see cref="IBotStopOwner.FeeStop"/>), walks back to the bot, gives one and has the round. The owner's run here is scripted (a clock, a stack put in the pack); the buy-trip's own fee mode is <c>BuyTripTests</c>'.
/// </summary>
public sealed partial class BuffBotStationTests
{
    private const uint FeeStack = 0x80018897;

    /// <summary>The owner's fee stop as the stop is handed it: it runs <paramref name="seconds"/> from its first step, then puts <paramref name="bought"/> scarabs in the pack (none: it fails, after leaving or not, <paramref name="left"/>).</summary>
    private sealed class FeeRun(Bot bot, double seconds, int bought, bool left = true) : IStationRun
    {
        private double _first = double.NaN;
        private bool _ended;

        public string Name => BuyTripStation.StationName;

        public string Stage => _ended ? "done" : "travel";

        public string? Failure => _ended && bought == 0 ? "buy-trip:hop:holtburg-to-network: scripted" : null;

        public double? WhereMaxMetres => null;

        public long Unmatched => 0;

        public bool Ok => _ended && bought > 0;

        public ScenarioStatus Step(IGameSessionView session, double now)
        {
            if (double.IsNaN(_first))
            {
                _first = session.Clock.Now;
            }

            if (session.Clock.Now - _first < seconds)
            {
                return ScenarioStatus.Running;
            }

            if (!_ended && bought > 0)
            {
                bot.Scarabs(FeeStack, bought);
            }

            _ended = true;
            return bought > 0 ? ScenarioStatus.Succeeded : ScenarioStatus.Failed;
        }

        public string VerdictFields() => $"scarab=Platinum_Scarab town=Uziz vendor=1824 want=25 bought={(_ended ? bought : 0)} ok={(Ok ? "yes" : "no")} reason={(bought > 0 ? "bought" : left ? "hop" : "purse-short")} left={(left ? "yes" : "no")}";
    }

    /// <summary>The autopilot's part as the stop asks it: the fee stop it was asked for and how it ended.</summary>
    private sealed class FeeOwner(Bot bot, double seconds = 120, int bought = 25, bool left = true) : IBotStopOwner
    {
        public double LimitSeconds => 200;

        public List<FeeStopAsk> Asked { get; } = [];

        public List<(bool Ok, string Fields)> Ended { get; } = [];

        public IStationRun? OwnPass(IGameSessionView session, BuffBotProfile profile) => null;

        public BotLinesRead ReadBotLines(IGameSessionView session, BuffBotProfile profile) => BotLinesRead.None;

        public IStationRun? FeeStop(IGameSessionView session, FeeStopAsk ask)
        {
            Asked.Add(ask);
            return new FeeRun(bot, seconds, bought, left);
        }

        public void FeeStopEnded(IGameSessionView session, bool ok, string fields) => Ended.Add((ok, fields));
    }

    private static HuntingGround Outskirts => GroundCatalog.Get("holtburg-outskirts");

    [Fact]
    public void With_no_credit_and_no_scarab_the_stop_for_them_comes_first_then_the_give_and_the_round()
    {
        var bot = new Bot { Dungeon = Outskirts };
        bot.Level(74);
        var owner = new FeeOwner(bot);
        bot.StopOwner = owner;
        var (run, status, f) = bot.Run(maxSeconds: 900);

        Assert.True(status == ScenarioStatus.Succeeded && run.Ok, run.Failure + " / " + run.VerdictFields());
        Assert.Equal(new FeeStopAsk(0, Lifestone.Client.Session.Autopilot.AutopilotSettings.DefaultScarabTripUnder, BuffBotWire.FeeName, "Uziz"), Assert.Single(owner.Asked)); // asked once, with what the stop read
        Assert.True(Assert.Single(owner.Ended).Ok);
        Assert.Equal(("bought", 25, "paid", 1, N, "yes"), (f.Groups["feestop"].Value, Int(f, "feebought"), Fee(f), Int(f, "gave"), Int(f, "landed"), f.Groups["ok"].Value)); // the stock she needs of the ware
        Assert.Equal(["credits", "tusker"], bot.Heard.Select(h => h.Text)); // the credits asked once, then the word after the give
        Assert.Equal(FeeStack, Assert.Single(bot.Given).Item);
        var lines = bot.Log.ToList();
        Assert.Contains(lines, l => l.Contains($"fee stop: check before: the bot holds no credit of hers and she holds 0 Platinum Scarab, under the trip line {Lifestone.Client.Session.Autopilot.AutopilotSettings.DefaultScarabTripUnder}: the stop for them at Archmage Sammam al-Ashiz in Uziz first, then back to the bot", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("fee stop: check after: Platinum Scarab 0 -> 25 held", StringComparison.Ordinal));
        Assert.True(At(lines, "fee stop: check after") < At(lines, "travel back to the buff bot after the fee stop: arrived"));
        Assert.True(At(lines, "travel back to the buff bot after the fee stop: arrived") < At(lines, "give: one Platinum Scarab"));
        Assert.Equal(2, bot.T.Travel.Requests.Count(r => r.ObjectGuid == BotTestId.Guid)); // to the bot, then back to it after the fee stop
    }

    [Fact]
    public void A_fee_stop_that_buys_none_fails_the_stop_no_scarab_by_its_name_and_is_remembered_for_the_run()
    {
        var bot = new Bot { Dungeon = Outskirts };
        bot.Level(74);
        var owner = new FeeOwner(bot, seconds: 30, bought: 0);
        bot.StopOwner = owner;
        var (run, status, f) = bot.Run(maxSeconds: 900);

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Contains("buff-bot: no-scarab: level 74 pays a credit a round from 60, the bot holds none of hers and the pack holds no Platinum Scarab (8897); the stop for them bought none (buy-trip:hop:holtburg-to-network: scripted): the stop fails, and her own pass casts the bot's lines she knows before the trip goes on (m6-bot-fail-own-pass)", run.Failure, StringComparison.Ordinal);
        Assert.True(BuffBotRule.NoScarab(run.Failure));
        Assert.Equal(("failed", 0, "no"), (f.Groups["feestop"].Value, Int(f, "feebought"), f.Groups["ok"].Value));
        Assert.False(Assert.Single(owner.Ended).Ok);
        Assert.Empty(bot.Given);
        Assert.Equal(["credits"], bot.Heard.Select(h => h.Text)); // no word without a credit
    }

    [Fact]
    public void A_fee_stop_held_back_before_she_left_is_no_failed_stop_and_three_never_give_the_ware_up()
    {
        // The buy-trip's fee mode refused before leaving (purse-short: the budget past the villa's reserve does not reach the trip line): a hold-back, as a way out's is, never a failure counted toward giving the ware up.
        for (var visit = 0; visit < 3; visit++)
        {
            var bot = new Bot { Dungeon = Outskirts };
            bot.Level(74);
            bot.StopOwner = new FeeOwner(bot, seconds: 1, bought: 0, left: false);
            var (run, status, f) = bot.Run();

            Assert.Equal(ScenarioStatus.Failed, status);
            Assert.Equal("held-back", f.Groups["feestop"].Value);
            Assert.Contains("the stop for them was held back before she left (", run.Failure, StringComparison.Ordinal);
            Assert.Null(bot.Facts!.TownStockFailure(BuffBotWire.FeeWcid)); // nothing remembered: the way out's buys of the ware go on
            Assert.Equal(1, bot.T.Travel.Requests.Count(r => r.ObjectGuid == BotTestId.Guid)); // she never left the bot: no walk back
        }
    }

    [Fact]
    public void A_fee_stop_set_aside_is_not_made_and_the_give_names_it()
    {
        var bot = new Bot { Dungeon = Outskirts };
        bot.Level(74);
        var owner = new FeeOwner(bot);
        bot.StopOwner = owner;
        bot.Prime = facts =>
        {
            for (var stop = 0; stop < JourneyFacts.TownStockTries; stop++)
            {
                facts.TownStockStopBegins();
                facts.TownStockFailed(BuffBotWire.FeeWcid, "fee-stop: buy-trip:hop:holtburg-to-network: scripted");
            }
        };
        var (run, status, f) = bot.Run();

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Empty(owner.Asked); // given up: no trip
        Assert.Equal("given-up", f.Groups["feestop"].Value);
        Assert.Contains("the pack holds no Platinum Scarab (8897); the stop for them is set aside: fee-stop: buy-trip:hop:holtburg-to-network: scripted; 3 stops failed, the bound 3", run.Failure, StringComparison.Ordinal);
    }

    /// <summary>The death's stop at the bot before its rebuff (<c>DeathScenario.BuffBotBeforeRebuff</c>) as a station: running while the method holds the rebuff.</summary>
    private sealed class DeathBotStep(DeathScenario death) : IStation, IStationRun
    {
        public string Name => "death-bot";

        public StationNeeds Needs => StationNeeds.None;

        public string Stage => "bot";

        public string? Failure => null;

        public double? WhereMaxMetres => null;

        public long Unmatched => 0;

        public bool Ok => true;

        public IStationRun Start(JourneyContext context) => this;

        public ScenarioStatus Step(IGameSessionView session, double now) => death.BuffBotBeforeRebuff(session, now) ? ScenarioStatus.Running : ScenarioStatus.Succeeded;

        public string VerdictFields() => "bot=50000F14 word=tusker lines=1 landed=0 told=0 recoveries=0 s=0 min_left_s=0 fee=paid credits=- gave=0 banked=0 back=0 ok=no";
    }

    [Fact]
    public void The_deaths_stop_with_no_scarab_is_not_asked_again_at_once_and_its_rebuff_goes_on()
    {
        // The den's ware is a home stock line: no fee stop, so the stop fails no-scarab, and a try again at once could not change the pack.
        var bot = new Bot { Dungeon = GroundCatalog.Get("black-spawn-den-aluvian") };
        bot.Level(74);
        bot.T.Teleport(J3bRig.HoltburgCell); // the respawn at the lifestone, on the bot's landblock
        bot.T.View.Actions.Move.Bind(bot.Body, runByDefault: false);
        var context = bot.T.Context(f =>
        {
            f.BuffBotOn = () => true;
            f.BuffBotProfile = Tusker;
        }, bot.Dungeon);
        using var death = new DeathScenario(GearKit.Bare, bot.T.Caster.Table, new DeathOptions { Journey = context }, null, bot.T.R.H.Log);

        var (_, status) = bot.T.RunStation(new DeathBotStep(death), context, 600, perFrame: bot.Frame);

        Assert.Equal(ScenarioStatus.Succeeded, status); // the rebuff is held no more
        Assert.Equal(["credits"], bot.Heard.Select(h => h.Text)); // one stop, asked once
        Assert.Single(bot.Log, l => l.Contains("death: the buff bot's stop failed (", StringComparison.Ordinal) && l.Contains("with no scarab after the stop for them: no try again now, it cannot change the pack; the order goes on with her own whole pass (m6-buffbot-fallback)", StringComparison.Ordinal));
        Assert.DoesNotContain(bot.Log, l => l.Contains("death: the buff bot's stop failed", StringComparison.Ordinal) && l.Contains("m6-audit-bot-retry", StringComparison.Ordinal));
    }

    /// <summary>A role that casts nothing in the field has no pass of its own to go on with, and a turn that does not come is asked for once: the log says both.</summary>
    [Fact]
    public void A_swordsmans_stop_after_a_death_whose_turn_does_not_come_is_told_as_one_try_with_no_pass_of_his_own()
    {
        var bot = new Bot { Dungeon = GroundCatalog.Get("black-spawn-den-aluvian") };
        bot.Level(74);
        bot.T.Teleport(J3bRig.HoltburgCell);
        bot.T.View.State.Policy = Policies.Swordsman();
        bot.T.View.Actions.Move.Bind(bot.Body, runByDefault: false);
        var context = bot.T.Context(f =>
        {
            f.BuffBotOn = () => true;
            f.BuffBotProfile = Tusker;
            f.BuffBotTurn = new BuffBotTurn("cache/x/turn", () => null, () => DateTime.UnixEpoch);
        }, bot.Dungeon);
        using var death = new DeathScenario(GearKit.Bare, bot.T.Caster.Table, new DeathOptions { Journey = context }, null, bot.T.R.H.Log);

        var (_, status) = bot.T.RunStation(new DeathBotStep(death), context, BuffBotTurn.MostSeconds + 60, perFrame: bot.Frame);

        Assert.Equal(ScenarioStatus.Succeeded, status);
        Assert.Empty(bot.Heard);
        Assert.Single(bot.Log, l => l.Contains("death: the buff bot's stop failed (", StringComparison.Ordinal) && l.EndsWith(") after 1 try: the order goes on: TODO(fighter-own-buffs): no buff pass of its own: the swordsman casts nothing in the field (m6-buffbot-fallback)", StringComparison.Ordinal));
        Assert.DoesNotContain(bot.Log, l => l.Contains("her own", StringComparison.Ordinal));
    }

    [Fact]
    public void The_deaths_stop_is_skipped_by_name_when_she_rose_off_the_bots_landblock()
    {
        // A cut's second entry leaves her in the den's cell, 25 km from Koji: the stop's find would run there and fail absent.
        var bot = new Bot { Dungeon = GroundCatalog.Get("black-spawn-den-aluvian") };
        bot.Level(74);
        bot.T.Teleport(J3bRig.DenCell);
        var context = bot.T.Context(f =>
        {
            f.BuffBotOn = () => true;
            f.BuffBotProfile = Tusker;
        }, bot.Dungeon);
        using var death = new DeathScenario(GearKit.Bare, bot.T.Caster.Table, new DeathOptions { Journey = context }, null, bot.T.R.H.Log);

        var (_, status) = bot.T.RunStation(new DeathBotStep(death), context, 600, perFrame: bot.Frame);

        Assert.Equal(ScenarioStatus.Succeeded, status);
        Assert.Single(bot.Log, l => l.Contains("death: the buff bot is out of reach before the rebuff", StringComparison.Ordinal) && l.Contains("0x01050375", StringComparison.Ordinal));
        Assert.Empty(bot.Heard); // no stop was run: nothing told to the bot
        Assert.DoesNotContain(bot.Log, l => l.Contains("absent", StringComparison.Ordinal));
    }

    [Fact]
    public void With_scarabs_at_the_trip_line_or_a_credit_held_no_fee_stop_is_made()
    {
        var line = Outskirts.TownStockOf(BuffBotWire.FeeWcid)!;
        var at = new Bot { Dungeon = Outskirts };
        at.Level(74);
        at.Scarabs(ScarabStack, line.TripUnder);
        var owner = new FeeOwner(at);
        at.StopOwner = owner;
        var (run, status, f) = at.Run();
        Assert.True(status == ScenarioStatus.Succeeded && run.Ok, run.Failure + " / " + run.VerdictFields());
        Assert.Empty(owner.Asked);
        Assert.False(f.Groups["feestop"].Success); // no field: no stop was asked

        var credit = new Bot { Dungeon = Outskirts, Credits = 2 };
        credit.Level(74);
        var none = new FeeOwner(credit);
        credit.StopOwner = none;
        var (run2, status2, _) = credit.Run();
        Assert.True(status2 == ScenarioStatus.Succeeded && run2.Ok, run2.Failure);
        Assert.Empty(none.Asked); // the bot holds credits of hers: nothing to give, nothing to buy
    }

    [Fact]
    public void Without_an_owner_or_a_town_fee_line_the_stop_fails_no_scarab_as_before_and_says_why()
    {
        var bot = new Bot { Dungeon = Outskirts };
        bot.Level(74);
        var (run, status, f) = bot.Run();
        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Contains("the pack holds no Platinum Scarab (8897); no owner makes the stop for them on this run (no autopilot): the stop fails", run.Failure, StringComparison.Ordinal);
        Assert.Equal("no-owner", f.Groups["feestop"].Value);

        var den = new Bot { Dungeon = GroundCatalog.Get("black-spawn-den-aluvian") }; // its home stock line carries the ware and no town line does: the carried line's buy-trip, not this stop
        den.Level(74);
        den.StopOwner = new FeeOwner(den);
        var (run2, _, f2) = den.Run();
        Assert.Contains("no stop for them was due (the ground's town stock holds no fee line, or she held its trip line)", run2.Failure, StringComparison.Ordinal);
        Assert.False(f2.Groups["feestop"].Success);
    }
}
