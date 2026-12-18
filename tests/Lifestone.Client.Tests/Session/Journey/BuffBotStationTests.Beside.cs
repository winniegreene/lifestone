using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The owner's ruling that she casts her own buffs while the bot casts (docs/autopilot-rules.md): the stop asks the owner of her pass for it once the bot has the word, steps it each frame of the
/// round, lets no walk back start mid-cast, ends only when both have ended, and tells the owner how both ended. Her pass here is a scripted run (a clock, no cast): what is proved is the stop's order, not a cast.
/// </summary>
public sealed partial class BuffBotStationTests
{
    /// <summary>Her pass as the owner hands it to the stop: it runs <see cref="Seconds"/> from its first step, then ends ok or failed.</summary>
    private sealed class Pass(double seconds, bool ok) : IStationRun
    {
        private double _first = double.NaN;
        private bool _ended;

        public double Seconds => seconds;

        public List<double> Steps { get; } = [];

        public string Name => "buff";

        public string Stage => _ended ? "done" : "cycle";

        public string? Failure => _ended && !ok ? "buff: scripted failure" : null;

        public double? WhereMaxMetres => null;

        public long Unmatched => 0;

        public bool Ok => _ended && ok;

        public ScenarioStatus Step(IGameSessionView session, double now)
        {
            Steps.Add(session.Clock.Now);
            if (double.IsNaN(_first))
            {
                _first = session.Clock.Now;
            }

            if (session.Clock.Now - _first < seconds)
            {
                return ScenarioStatus.Running;
            }

            _ended = true;
            return ok ? ScenarioStatus.Succeeded : ScenarioStatus.Failed;
        }

        public string VerdictFields() => _ended ? "rebuffed=yes buffs=6/6" : "rebuffed=no";
    }

    /// <summary>The owner of her pass (the autopilot, live): what it was asked and told.</summary>
    private sealed class Owner(double passSeconds = 30, bool passOk = true, bool nothing = false, double limit = 200) : IPassBesideBot
    {
        public double LimitSeconds => limit;

        public List<(double At, string Word)> Begun { get; } = [];

        public List<(bool PassOk, bool RoundLanded, string Fields)> Told { get; } = [];

        public Pass? Run { get; private set; }

        public IStationRun? Begin(IGameSessionView session, BuffBotProfile profile)
        {
            Begun.Add((session.Clock.Now, profile.Key));
            return nothing ? null : Run = new Pass(passSeconds, passOk);
        }

        public void Ended(IGameSessionView session, bool passOk, bool roundLanded, string fields) => Told.Add((passOk, roundLanded, fields));
    }

    private static int At(List<string> lines, string text) => lines.FindIndex(l => l.Contains(text, StringComparison.Ordinal));

    [Fact]
    public void Her_own_pass_begins_once_the_bot_has_the_word_runs_during_the_round_and_the_stop_ends_with_both_done()
    {
        var owner = new Owner(passSeconds: 20);
        var bot = new Bot { Beside = owner };
        var (run, status, f) = bot.Run();

        Assert.True(status == ScenarioStatus.Succeeded && run.Ok, run.Failure + " / " + run.VerdictFields());
        Assert.Equal((N, N, 1, 0, "yes"), Counts(f));
        Assert.Equal("ok", f.Groups["beside"].Value);
        var (begunAt, word) = Assert.Single(owner.Begun);
        Assert.Equal("tusker", word); // the profile told: its lines are the round's

        // Asked after the server echoed the word, and stepped while the bot was still casting: the pass's whole 20 s lay inside the round.
        var lines = bot.Log.ToList();
        Assert.True(At(lines, "told 'tusker': the server echoed it") < At(lines, "her own pass beside the round: it runs now, where she stands; the " + N + " lines of 'tusker' are the round's"));
        Assert.True(begunAt >= bot.Heard[0].At);
        Assert.True(owner.Run!.Steps[0] < bot.DoneDue, "the pass's first frame came before the bot's done line was due");
        Assert.True(owner.Run.Steps[^1] < bot.DoneDue, "the pass ended inside the round");
        Assert.InRange(Int(f, "s"), N * 4, (N * 4) + 10); // no second spent on the pass past the round
        Assert.DoesNotContain(lines, l => l.Contains("it runs to its end first", StringComparison.Ordinal));

        // The check after: once, with both ended well; then the stop's own check after, as before.
        Assert.Equal((true, true, "rebuffed=yes buffs=6/6"), Assert.Single(owner.Told));
        Assert.True(At(lines, "her own pass beside the round ended Succeeded ok=yes: rebuffed=yes buffs=6/6") < At(lines, $"check after: {N} of {N} lines are up"));
    }

    [Fact]
    public void A_pass_that_outlasts_the_round_is_waited_for_and_one_past_the_owners_limit_is_cut_by_name()
    {
        // The round takes N casts four seconds apart; this pass takes 30 s more than that.
        var owner = new Owner(passSeconds: (N * 4) + 30);
        var bot = new Bot { Beside = owner };
        var (run, status, f) = bot.Run();
        Assert.True(status == ScenarioStatus.Succeeded && run.Ok, run.Failure + " / " + run.VerdictFields());
        Assert.Equal("ok", f.Groups["beside"].Value);
        var lines = bot.Log.ToList();
        Assert.True(At(lines, "her own pass beside the round: the round ended: it runs to its end first, at most 200 s") < At(lines, "her own pass beside the round ended Succeeded ok=yes"));
        Assert.True(At(lines, "her own pass beside the round ended Succeeded ok=yes") < At(lines, $"check after: {N} of {N} lines are up"));
        Assert.True(Int(f, "s") >= (N * 4) + 30);

        // A pass that runs on past the owner's limit: cut, a warning by name, the owner told it did not end well; the round's lines landed, so the stop is ok.
        var cut = new Owner(passSeconds: 10_000, limit: 5);
        var bot2 = new Bot { Beside = cut };
        var (run2, status2, f2) = bot2.Run();
        Assert.True(status2 == ScenarioStatus.Succeeded && run2.Ok, run2.Failure + " / " + run2.VerdictFields());
        Assert.Equal("cut", f2.Groups["beside"].Value);
        Assert.Single(bot2.Log, l => l.Contains("WARNING: her own pass beside the round did not end within 5 s (rebuffed=no): it is cut here, and the pass after the stop casts what it left (m6-pass-beside-bot)", StringComparison.Ordinal));
        Assert.Equal((false, true), (cut.Told.Single().PassOk, cut.Told.Single().RoundLanded));
    }

    [Fact]
    public void With_nothing_of_hers_due_the_stop_waits_for_the_round_alone_and_with_no_owner_the_line_is_as_before()
    {
        var owner = new Owner(nothing: true);
        var bot = new Bot { Beside = owner };
        var (run, status, f) = bot.Run();
        Assert.True(status == ScenarioStatus.Succeeded && run.Ok, run.Failure + " / " + run.VerdictFields());
        Assert.Equal("none", f.Groups["beside"].Value);
        Assert.Single(owner.Begun);
        Assert.Empty(owner.Told); // no pass ran: nothing to tell
        Assert.Contains(bot.Log, l => l.Contains("her own pass beside the round: its owner names nothing of hers to cast now", StringComparison.Ordinal));

        var (plain, _, g) = new Bot().Run();
        Assert.False(g.Groups["beside"].Success);
        Assert.DoesNotContain(" beside=", plain.VerdictFields(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_walk_back_waits_for_her_pass_so_no_walk_starts_mid_cast_and_the_pass_is_asked_once()
    {
        var owner = new Owner(passSeconds: 40);
        var bot = new Bot { Beside = owner };
        bot.OutOfReachAfter[1] = 3; // three lines, then out of reach, well before the pass's 40 s
        var (run, status, f) = bot.Run();

        Assert.True(status == ScenarioStatus.Succeeded && run.Ok, run.Failure + " / " + run.VerdictFields());
        Assert.Equal((N, N, 2, 1, "yes"), Counts(f));
        Assert.Single(owner.Begun); // the second tell asks no second pass
        var lines = bot.Log.ToList();
        var wait = At(lines, "her own pass beside the round: the walk back to the bot waits for it: no walk starts mid-cast: it runs to its end first");
        var ended = At(lines, "her own pass beside the round ended Succeeded ok=yes");
        var walk = At(lines, "recovery=walk-back 1 of 2: check before:");
        Assert.True(wait >= 0 && ended > wait && walk > ended, "the pass ends, then the walk back");
        Assert.Equal(2, bot.T.Travel.Requests.Count);
        Assert.Equal((true, true), (owner.Told.Single().PassOk, owner.Told.Single().RoundLanded));
    }

    [Fact]
    public void A_round_that_stops_short_lets_her_pass_end_first_then_fails_by_name_and_tells_the_owner_it_did_not_land()
    {
        var owner = new Owner(passSeconds: 15);
        var bot = new Bot { Beside = owner, Knows = [] }; // a server mod that knows no word: its help line, no cast
        var (run, status, f) = bot.Run();

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Contains("buff-bot: word-unknown:", run.Failure, StringComparison.Ordinal);
        Assert.Equal("ok", f.Groups["beside"].Value);
        var lines = bot.Log.ToList();
        Assert.True(At(lines, "her own pass beside the round: the round stopped short: it runs to its end first") < At(lines, "her own pass beside the round ended Succeeded ok=yes"));
        Assert.Equal((true, false), (owner.Told.Single().PassOk, owner.Told.Single().RoundLanded));
        Assert.True(owner.Run!.Steps.Count > 15 * 4 / 2, "the pass was stepped to its end, not left mid-cast");
    }
}
