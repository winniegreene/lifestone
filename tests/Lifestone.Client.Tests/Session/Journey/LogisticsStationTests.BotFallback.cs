using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The town trip's stop at the bot fails, whatever the reason (here the bot is not in view, the stop's <c>absent</c>): her own pass then casts the bot's lines she knows, at home, before the trip goes on; the check after names the
/// failed stop and the lines by count and by name; a pass that leaves a line she knows down gets one named recovery, then a warning names the lines and the trip goes on without them. Her pass and her read of the lines are a scripted owner
/// (<see cref="IBotStopOwner"/>); the autopilot's own read is <c>AutopilotBotStopTests</c>'.
/// </summary>
public sealed partial class LogisticsStationTests
{
    /// <summary>The bot's lines she knows here: the first three of the tuskers' profile.</summary>
    private static readonly BuffBotLine[] Hers = [.. BuffBotWire.Tusker.Lines.Take(3)];

    /// <summary>Her pass as its owner hands it to the trip: it runs <paramref name="seconds"/>, then stands her lines on her (none when <paramref name="casts"/> is false) and ends well.</summary>
    private sealed class OwnRun(Trip trip, double seconds, bool casts) : IStationRun
    {
        private double _first = double.NaN;
        private bool _cast;
        private bool _ended;

        public string Name => "buff";

        public string Stage => _ended ? "done" : "cycle";

        public string? Failure => null;

        public double? WhereMaxMetres => null;

        public long Unmatched => 0;

        public bool Ok => _ended;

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

            if (!_cast && casts)
            {
                _cast = true; // the server's enchantments are read on the next frame: the pass ends then
                foreach (var line in Hers)
                {
                    var category = (ushort)(1000 + BuffBotWire.All.Lines.ToList().IndexOf(line));
                    trip.Vendor.R.Server((p, s) => AceM3Writers.MagicUpdateEnchantment(p, s, new AceEnchantment((ushort)line.SpellId, 1, category, 0, 300, 0.0, 2700, 0x50000001, 0f, 0f, 0.0, 0x9001, 1, 0f, 0)));
                }

                return ScenarioStatus.Running;
            }

            _ended = true;
            return ScenarioStatus.Succeeded;
        }

        public string VerdictFields() => _ended ? $"rebuffed=yes buffs={(casts ? Hers.Length : 0)}/{Hers.Length}" : "rebuffed=no";
    }

    /// <summary>The owner: her pass (casting her three lines, or nothing, after <paramref name="passSeconds"/>), and her read of the bot's lines from the enchantments on her.</summary>
    private sealed class FallbackOwner(Trip trip, bool casts = true, double passSeconds = 20, double limit = 200) : IBotStopOwner
    {
        public double LimitSeconds => limit;

        public int Passes { get; private set; }
        public List<(bool Landed, bool Retry)> Attempts { get; } = [];
        public void ReportAttempt(IGameSessionView session, bool landed, bool retrying) => Attempts.Add((landed, retrying));

        public IStationRun? OwnPass(IGameSessionView session, BuffBotProfile profile)
        {
            Passes++;
            return new OwnRun(trip, passSeconds, casts);
        }

        public BotLinesRead ReadBotLines(IGameSessionView session, BuffBotProfile profile)
        {
            var on = session.State.Self.Qualities.ActiveEnchantments.Select(e => (uint)e.SpellId).ToHashSet();
            return new BotLinesRead([.. Hers.Where(l => on.Contains(l.SpellId)).Select(l => l.Line)], [.. Hers.Where(l => !on.Contains(l.SpellId)).Select(l => l.Line)], [], profile.Lines.Count - Hers.Length);
        }

        public IStationRun? FeeStop(IGameSessionView session, FeeStopAsk ask) => null;

        public void FeeStopEnded(IGameSessionView session, bool ok, string fields)
        {
        }
    }

    /// <summary>A forced trip on the den, the bot's stop applying with the tuskers' profile and no bot in view.</summary>
    private (Trip Trip, IStationRun Run, FallbackOwner Owner) BotTrip(bool casts = true, double passSeconds = 20, double limit = 200)
    {
        var trip = Make(Den);
        var owner = new FallbackOwner(trip, casts, passSeconds, limit);
        var context = trip.Context();
        context.Facts.BuffBotOn = () => true;
        context.Facts.BuffBotProfile = BuffBotWire.Tusker;
        context.Facts.BotStopOwner = owner;
        return (trip, new LogisticsStation(forced: true).Start(context), owner);
    }

    private static string Names() => string.Join(", ", Hers.Select(l => l.Line));

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    public void A_confirmed_absence_is_reported_once_and_only_transient_failures_use_the_retry_budget(int tries)
    {
        var (trip, run, owner) = BotTrip();
        trip.Vendor.State.OwnerFigures = OwnerFigures.Of(AutopilotSettingsFile.Parse($"[Settings]\ntries_before_moving_on = {tries}\n").Settings);

        Assert.Equal(ScenarioStatus.Succeeded, trip.Run(run));

        Assert.Equal(1, owner.Passes);
        Assert.Equal((false, false), Assert.Single(owner.Attempts));
        Assert.DoesNotContain(trip.Lines, l => l.Contains("m6-audit-bot-retry", StringComparison.Ordinal));
        Assert.True(BuffBotRule.RetryStop("missing two lines", tries - 1, tries));
        Assert.False(BuffBotRule.RetryStop("missing two lines", tries, tries));
    }

    [Fact]
    public void A_failed_stop_at_the_bot_is_followed_by_her_own_pass_at_home_and_the_check_after_reads_her_lines()
    {
        var (trip, run, owner) = BotTrip();
        var n = BuffBotWire.Tusker.Lines.Count;

        Assert.Equal(ScenarioStatus.Succeeded, trip.Run(run));

        var fields = run.VerdictFields();
        output.WriteLine(fields);
        Assert.Equal(1, owner.Passes);
        Assert.Equal(("failed:absent", "3/3"), (Field(fields, "bot"), Field(fields, "bot_lines_up")));
        Assert.Equal(1, trip.Lines.Count(l => l.Contains("why=find:_buff-bot:_absent:", StringComparison.Ordinal) && l.Contains("WARNING: logistics: the buff bot's stop failed", StringComparison.Ordinal)));
        var lines = trip.Lines.ToList();
        var failed = lines.FindIndex(l => l.Contains("after 1 try: her own pass casts the bot's lines she knows, here, before the trip goes on (m6-bot-fail-own-pass)", StringComparison.Ordinal));
        var before = lines.FindIndex(l => l.EndsWith($"logistics: her own pass after the failed stop: check before: 0 of the 3 lines of the bot's she knows are up; down: {Names()}; {n - 3} of its lines are not hers (her book holds no level)", StringComparison.Ordinal));
        var after = lines.FindIndex(l => l.EndsWith($"logistics: her own pass after the failed stop: check after: 3 of the 3 lines of the bot's she knows are up ({Names()}); down: none; {n - 3} of its lines are not hers (her book holds no level)", StringComparison.Ordinal));
        var visit = lines.FindIndex(l => l.Contains("WARNING: logistics: check after the visit: the counters say ", StringComparison.Ordinal) && l.Contains(", but the buff bot's stop failed (bot=", StringComparison.Ordinal) && l.Contains("why=find:_buff-bot:_absent:", StringComparison.Ordinal) && l.EndsWith($"): 3 of the 3 lines of the bot's she knows are up ({Names()}); down: none; {n - 3} of its lines are not hers (her book holds no level) (m6-bot-fail-own-pass)", StringComparison.Ordinal));
        var back = lines.FindIndex(l => l.Contains("walking: purpose=ground (logistics trip: back to", StringComparison.Ordinal));
        Assert.True(failed >= 0 && failed < before && before < after && after < visit && visit < back, $"{failed} {before} {after} {visit} {back}");
        Assert.DoesNotContain(lines, l => l.Contains("check after the visit: the counters say None: all well", StringComparison.Ordinal));
        Assert.All(Hers, l => Assert.Contains(trip.Vendor.State.Self.Qualities.ActiveEnchantments, e => e.SpellId == l.SpellId));
        Assert.Equal(TravelPurpose.Ground, trip.Travel.Requests[^1].Purpose); // the way back after her lines stood
    }

    [Fact]
    public void A_pass_that_leaves_a_line_she_knows_down_gets_one_recovery_then_the_trip_goes_on_without_it_by_name()
    {
        var (trip, run, owner) = BotTrip(casts: false);

        Assert.Equal(ScenarioStatus.Succeeded, trip.Run(run));

        Assert.Equal(2, owner.Passes); // the pass, and its one named recovery
        Assert.True(trip.Logged($"logistics: her own pass after the failed stop: recovery=pass-again: a line she knows is still down ({Names()}): the pass once more (m6-bot-fail-own-pass)"));
        var warn = Assert.Single(trip.Vendor.H.Log.Entries, e => e.Message.Contains("logistics: bot-fallback-short: the buff bot's stop failed (bot=", StringComparison.Ordinal));
        Assert.Equal(Lifestone.Client.Diagnostics.LogSeverity.Warning, warn.Severity);
        Assert.EndsWith($"and her own pass, run twice, left the lines she knows down: {Names()}: no stop, she goes on without them (m6-bot-fail-own-pass)", warn.Message, StringComparison.Ordinal);
        Assert.Null(run.Failure);
        Assert.Contains(trip.Lines, l => l.Contains("check after the visit", StringComparison.Ordinal)); // the check after names the failed stop and the lines down
        Assert.Equal(TravelPurpose.Ground, trip.Travel.Requests[^1].Purpose); // the way back to the ground without them
    }

    /// <summary>A role that casts nothing in the field has no pass to put in the bot's place: none is asked of the owner, and no line of the trip says one ran.</summary>
    [Fact]
    public void A_swordsmans_failed_stop_at_the_bot_is_followed_by_no_pass_and_the_trip_goes_on()
    {
        var (trip, run, owner) = BotTrip();
        trip.Vendor.State.Policy = Policies.Swordsman();
        foreach (var foci in GearKit.MageFociWcids)
        {
            trip.Own("Foci", foci, 0x80, 500); // the rig's sheet trains their schools: without them the check after the visit names a focus and not the bot
        }

        const string None = "TODO(fighter-own-buffs): no buff pass of its own: the swordsman casts nothing in the field (m6-bot-fail-own-pass)";

        Assert.Equal(ScenarioStatus.Succeeded, trip.Run(run));

        Assert.Equal(0, owner.Passes);
        Assert.Equal((false, false), Assert.Single(owner.Attempts));
        Assert.Equal("failed:absent", Field(run.VerdictFields(), "bot"));
        Assert.Single(trip.Lines, l => l.Contains("WARNING: logistics: the buff bot's stop failed (bot=", StringComparison.Ordinal) && l.EndsWith(") after 1 try: the trip goes on: " + None, StringComparison.Ordinal));
        Assert.Single(trip.Lines, l => l.Contains("check after the visit: ", StringComparison.Ordinal) && l.Contains(", but the buff bot's stop failed (bot=", StringComparison.Ordinal) && l.EndsWith("): " + None, StringComparison.Ordinal));
        Assert.DoesNotContain(trip.Lines, l => l.Contains("her own pass", StringComparison.Ordinal) || l.Contains("her lines of the bot's", StringComparison.Ordinal));
        Assert.Equal(TravelPurpose.Ground, trip.Travel.Requests[^1].Purpose);
    }

    [Fact]
    public void With_no_owner_of_her_pass_the_failed_stop_says_so_and_the_check_after_still_names_it()
    {
        var trip = Make(Den);
        var context = trip.Context();
        context.Facts.BuffBotOn = () => true;
        context.Facts.BuffBotProfile = BuffBotWire.Tusker;

        Assert.Equal(ScenarioStatus.Succeeded, trip.Run(new LogisticsStation(forced: true).Start(context)));

        Assert.True(trip.Logged("WARNING: logistics: no owner of her pass on this run (no autopilot): the bot's lines stand as they are; nothing is cast for them here (m6-bot-fail-own-pass)"));
        Assert.Contains(trip.Lines, l => l.Contains(", but the buff bot's stop failed (bot=", StringComparison.Ordinal) && l.Contains("her lines of the bot's could not be read", StringComparison.Ordinal));
    }

    [Fact]
    public void A_long_pass_after_the_failed_stop_runs_to_its_end_within_the_owners_bound_not_the_buff_stations_200_s()
    {
        // The autopilot's bound is the keeper's vitals pass and a climber's pass (AutopilotBotStopTests): 420 + 1,200 s. A pass of 300 s, past the buff station's own 200, is not cut.
        var (trip, run, owner) = BotTrip(passSeconds: 300, limit: 1_620);

        Assert.Equal(ScenarioStatus.Succeeded, trip.Run(run, frames: 8000));

        Assert.Equal(1, owner.Passes);
        Assert.DoesNotContain(trip.Lines, l => l.Contains("is cut here", StringComparison.Ordinal));
        Assert.True(trip.Logged("logistics: her own pass after the failed stop ended Succeeded ok=yes: rebuffed=yes buffs=3/3"));
        Assert.Equal("3/3", Field(run.VerdictFields(), "bot_lines_up"));
    }

    [Fact]
    public void A_stop_with_no_scarab_is_not_tried_again_at_once_and_her_own_pass_follows()
    {
        // The bot at his post answers the credit word with 0; she holds no Platinum Scarab and the owner makes no fee stop: no-scarab, which a try again cannot change.
        var trip = Make("holtburg-outskirts", inGround: false); // a trip begun at home: no way back to walk
        trip.Vendor.R.PrivateInt(PlayerQualities.LevelProperty, 74);
        var home = trip.Ground.Home;
        trip.Vendor.PlaceAt(BotTestId.Guid, BuffBotWire.Name, home.LifestoneCell, new System.Numerics.Vector3(BuffBotWire.X, BuffBotWire.Y, home.LifestonePoint.Z), descriptionFlags: WorldObjectTable.PlayerFlag);
        var owner = new FallbackOwner(trip);
        var context = trip.Context();
        context.Facts.BuffBotOn = () => true;
        context.Facts.BuffBotProfile = BuffBotWire.Tusker;
        context.Facts.BotStopOwner = owner;
        var run = new LogisticsStation(forced: true).Start(context);

        var heard = 0;
        var credits = 0;
        var status = ScenarioStatus.Running;
        for (var i = 0; i < 6000 && status == ScenarioStatus.Running; i++)
        {
            trip.Vendor.R.Tick(0.25);
            trip.Shops.Pump();
            trip.Xp.Pump();
            trip.Vendor.R.Tick();
            status = run.Step(trip.View, trip.Vendor.H.R.Clock.Now);
            var talks = trip.Vendor.H.Net.Of(FakeSendKind.Tell);
            for (; heard < talks.Count; heard++)
            {
                var text = talks[heard].Text!;
                trip.Vendor.H.ServerMessage($"You tell {BuffBotWire.Name}, \"{text}\"", 0x04);
                if (string.Equals(text, BuffBotWire.CreditWord, StringComparison.Ordinal))
                {
                    credits++;
                    var r = trip.Vendor.H.R;
                    r.Reducer.OnTell(r.Context, trip.Vendor.H.Header, new TellEvent(BuffBotWire.Credits(0), BuffBotWire.Name, BotTestId.Guid, VendorRig.Player, 3, 0));
                }
            }
        }

        Assert.True(status == ScenarioStatus.Succeeded, run.Failure + " | " + run.VerdictFields());
        Assert.True(credits == 1, string.Join(" | ", trip.Lines.Where(l => l.Contains("buff", StringComparison.Ordinal) || l.Contains("bot", StringComparison.Ordinal)).Take(30))); // one stop: the credit word told once
        var fields = run.VerdictFields();
        Assert.Equal("failed:no-scarab", Field(fields, "bot"));
        Assert.True(trip.Logged("with no scarab after the stop for them: no try again now, it cannot change the pack; her own pass casts the bot's lines she knows, here, before the trip goes on (m6-bot-fail-own-pass)"));
        Assert.DoesNotContain(trip.Lines, l => l.Contains("m6-audit-bot-retry", StringComparison.Ordinal));
        Assert.Equal(1, owner.Passes);
    }

    [Fact]
    public void The_stops_failure_token_is_read_from_its_text_and_no_scarab_is_named()
    {
        Assert.Equal("absent", BuffBotRule.FailureToken("find: buff-bot: absent: Koji the Enchanter is not in view"));
        Assert.Equal("no-scarab", BuffBotRule.FailureToken("give: buff-bot: no-scarab: level 74 pays a credit"));
        Assert.True(BuffBotRule.NoScarab("give: buff-bot: no-scarab: level 74 pays a credit"));
        Assert.False(BuffBotRule.NoScarab("buffs: buff-bot: lines-missing: 26 of 28"));
        Assert.Equal("failed", BuffBotRule.FailureToken(null));
        Assert.Equal("failed", BuffBotRule.FailureToken("a failure with no name"));
    }
}
