using System.Globalization;
using Lifestone.Client.Options;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>The character's turn at the bot beside another climber (<see cref="BuffBotTurn"/>): the file's writings are scripted on the rig's clock.</summary>
public sealed partial class BuffBotStationTests
{
    private static readonly DateTime Epoch = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>A bot whose customer waits for a turn: the file was written <paramref name="before"/> seconds before the visit begins (null: there is none) and is written again <paramref name="again"/> seconds after it (null: never).</summary>
    private static (Bot Bot, double Started) Turned(double? before, double? again)
    {
        var bot = new Bot();
        var started = bot.Now;
        double? Written() => again is { } next && bot.Now >= started + next ? started + next : started - before;
        bot.Prime = f => f.BuffBotTurn = new BuffBotTurn("cache/x/turn", () => Written() is { } at ? Epoch.AddSeconds(at) : null, () => Epoch.AddSeconds(bot.Now));
        return (bot, started);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(60.0, false)] // a minute old: another character may have spoken since
    [InlineData(3600.0, true)] // a paid round: the credit word is not said early either
    public void A_visit_says_nothing_to_the_bot_until_the_turn_file_is_written(double? before, bool pays)
    {
        var (bot, started) = Turned(before, again: 200);
        if (pays)
        {
            bot.Level(BuffBotWire.FeeLevel);
            bot.Credits = 1;
        }

        var (run, status, _) = bot.Run();

        Assert.True(status == ScenarioStatus.Succeeded && run.Ok, run.Failure + " / " + run.VerdictFields());
        Assert.Equal(pays ? BuffBotWire.CreditWord : "tusker", bot.Heard[0].Text);
        Assert.InRange(bot.Heard[0].At - started, 200, 200 + BuffBotTurn.PollSeconds + 2);
        Assert.InRange(bot.Facts!.BuffBotTurn!.WaitedSeconds, 190, 202);
        var file = before is { } old ? string.Create(CultureInfo.InvariantCulture, $"cache/x/turn was written {old:0} s ago") : "cache/x/turn does not exist";
        Assert.Single(bot.Log, l => l.Contains("turn: the wait begins: Koji the Enchanter serves one character at a time, and nothing is said to him until the file is written (" + file, StringComparison.Ordinal));
        Assert.Equal(["1", "2", "3"], bot.Log.Where(l => l.Contains("turn: waited ", StringComparison.Ordinal)).Select(l => l.Split("waited ")[1].Split(' ')[0]));
        Assert.Single(bot.Log, l => l.Contains("turn: it came after ", StringComparison.Ordinal));
    }

    [Fact]
    public void A_turn_file_written_under_a_minute_ago_lets_the_visit_go_on_at_once()
    {
        var (bot, started) = Turned(before: 45, again: null);
        var (run, status, _) = bot.Run();

        Assert.True(status == ScenarioStatus.Succeeded && run.Ok, run.Failure + " / " + run.VerdictFields());
        Assert.InRange(bot.Heard[0].At - started, 0, 10);
        Assert.Equal(0, bot.Facts!.BuffBotTurn!.WaitedSeconds);
        Assert.Single(bot.Log, l => l.Contains("turn: no wait: cache/x/turn was written ", StringComparison.Ordinal));
        Assert.DoesNotContain(bot.Log, l => l.Contains("turn: the wait begins", StringComparison.Ordinal));
    }

    [Fact]
    public void A_turn_that_does_not_come_ends_the_visit_by_name_and_it_is_not_tried_again()
    {
        var (bot, started) = Turned(before: 3600, again: null);
        var (run, status, _) = bot.Run(maxSeconds: BuffBotTurn.MostSeconds + 60);

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.StartsWith("turn: buff-bot: no-turn: the turn at the bot did not come within 75 min: cache/x/turn was written ", run.Failure, StringComparison.Ordinal);
        Assert.InRange(bot.Now - started, BuffBotTurn.MostSeconds, BuffBotTurn.MostSeconds + 15);
        Assert.Empty(bot.Heard);
        Assert.Equal(75, bot.Log.Count(l => l.Contains("turn: waited ", StringComparison.Ordinal)));
        Assert.True(BuffBotRule.NoTurn(run.Failure));
        Assert.False(BuffBotRule.RetryStop(run.Failure, 1, 3));
    }

    /// <summary>The turn file written at each of <paramref name="seconds"/> after the visit's begin, before it where negative; the answer is how old the file is at a time.</summary>
    private static Func<double, double> WrittenAt(Bot bot, params double[] seconds)
    {
        var started = bot.Now;
        double? Last(double now) => seconds.Where(s => started + s <= now).Select(s => (double?)(started + s)).Max();
        bot.Prime = f => f.BuffBotTurn = new BuffBotTurn("cache/x/turn", () => Last(bot.Now) is { } at ? Epoch.AddSeconds(at) : null, () => Epoch.AddSeconds(bot.Now));
        return now => now - Last(now)!.Value;
    }

    /// <summary>A round that ended short, a walk back and the trip for the fee each lie between two asks: the file of the first ask is old by the next one, and the other climber may stand at the bot by then.</summary>
    [Theory]
    [InlineData("a line missing", "tusker", "tusker")]
    [InlineData("the word unanswered", "tusker", "tusker")]
    [InlineData("out of reach", "tusker", "tusker")]
    [InlineData("a paid round out of reach", "credits", "tusker", "credits", "tusker")]
    [InlineData("the trip for the fee", "credits", "tusker")]
    public void Every_ask_for_a_round_waits_for_a_turn_of_its_own(string between, params string[] words)
    {
        const double Again = 900;
        var bot = new Bot { Dungeon = Outskirts };
        var started = bot.Now;
        var age = WrittenAt(bot, -10, Again);
        switch (between)
        {
            case "a line missing":
                bot.Casts = n => n == 1 ? Tusker.Lines.Skip(1) : Tusker.Lines; // cast first in the second round, when the lines of the first are old
                break;
            case "the word unanswered":
                bot.Dropped.Add(1);
                break;
            case "out of reach":
                bot.OutOfReachAfter[1] = N - 1;
                break;
            case "a paid round out of reach":
                bot.Level(BuffBotWire.FeeLevel);
                bot.Credits = 1;
                bot.OutOfReachAfter[2] = N - 1; // the first tell is the credit count
                break;
            default:
                bot.Level(BuffBotWire.FeeLevel);
                bot.StopOwner = new FeeOwner(bot);
                break;
        }

        var (run, status, _) = bot.Run(maxSeconds: 2 * Again);

        Assert.True(status == ScenarioStatus.Succeeded && run.Ok, run.Failure + " / " + run.VerdictFields());
        Assert.Equal(words, bot.Heard.Select(h => h.Text));
        Assert.All(bot.Heard.Select(h => h.At).Concat(bot.Given.Select(g => g.At)), at => Assert.InRange(age(at), 0, BuffBotTurn.FreshSeconds));
        Assert.InRange(bot.Heard[0].At - started, 0, 10);
        Assert.InRange(bot.Heard[^1].At - started, Again, Again + BuffBotTurn.FreshSeconds);
        Assert.Single(bot.Log, l => l.Contains("turn: the wait begins", StringComparison.Ordinal));
        Assert.InRange(bot.Facts!.BuffBotTurn!.WaitedSeconds, 1, Again); // no limit counts the later wait either
    }

    /// <summary>A visit something else cannot wait behind ends its wait at the time it is given, before the wait's own bound.</summary>
    [Fact]
    public void A_visit_given_a_time_waits_no_longer_than_that_for_its_turn()
    {
        var bot = new Bot();
        var started = bot.Now;
        WrittenAt(bot, 1000);
        var (run, status, _) = bot.Run(new BuffBotStation(turnBy: started + 600));

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.StartsWith("turn: buff-bot: no-turn: the turn at the bot did not come within 10 min: cache/x/turn does not exist", run.Failure, StringComparison.Ordinal);
        Assert.InRange(bot.Now - started, 600, 602);
        Assert.Empty(bot.Heard);
    }

    [Fact]
    public void A_turn_that_does_not_come_for_the_word_told_again_ends_the_visit_by_name()
    {
        var bot = new Bot();
        WrittenAt(bot, -10);
        bot.Dropped.Add(1);
        var (run, status, _) = bot.Run(maxSeconds: 2 * BuffBotTurn.MostSeconds);

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.StartsWith("turn: buff-bot: no-turn: the turn at the bot did not come within 75 min: cache/x/turn was written ", run.Failure, StringComparison.Ordinal);
        Assert.Single(bot.Heard);
        Assert.InRange(bot.Facts!.BuffBotTurn!.WaitedSeconds, BuffBotTurn.MostSeconds - 1, BuffBotTurn.MostSeconds + 1);
        Assert.False(BuffBotRule.RetryStop(run.Failure, 1, 3));
    }

    /// <summary>A visit for the bank alone says something to the bot only where the character banks with him.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_visit_for_the_bank_alone_waits_only_where_it_speaks(bool banks)
    {
        var (bot, started) = Turned(before: null, again: 200);
        bot.T.R.H.State.Policy = CharacterPolicy.Of(new AutopilotSettings { PlaysAs = AutopilotPlaysAs.Climber, BanksWithBuffBot = banks });
        var (run, status, _) = bot.Run(new BuffBotStation(bankOnly: true));

        Assert.True(status == ScenarioStatus.Succeeded && run.Ok, run.Failure + " / " + run.VerdictFields());
        if (banks)
        {
            Assert.InRange(bot.Heard[0].At - started, 200, 200 + BuffBotTurn.PollSeconds + 2);
        }
        else
        {
            Assert.Empty(bot.Heard);
            Assert.InRange(bot.Now - started, 0, 20);
        }
    }

    /// <summary>The host reads the file and the clock: a file counts for the minute after its writing, and a time ahead of the clock is no writing of the last minute.</summary>
    [Fact]
    public void The_turn_reads_the_file_the_command_line_names_from_the_repositorys_folder()
    {
        var root = Path.GetTempPath();
        var asked = new List<string>();
        DateTime? written = null;
        BuffBotTurn? Of(params string[] arguments) => BuffBotTurn.Of(arguments, root, path =>
        {
            asked.Add(path);
            return written;
        }, new StillClock(Epoch));

        var turn = Of(AutopilotOptions.BuffBotTurnFileOption + "=cache/turn")!;
        Assert.Equal((false, "cache/turn does not exist"), (turn.Free, turn.Words()));
        Assert.All(asked, path => Assert.Equal(Path.GetFullPath(Path.Combine(root, "cache", "turn")), path));
        foreach (var (seconds, free) in new[] { (0.0, true), (BuffBotTurn.FreshSeconds - 1, true), (BuffBotTurn.FreshSeconds, false), (3600.0, false), (-3600.0, false) })
        {
            written = Epoch.AddSeconds(-seconds);
            Assert.Equal(free, turn.Free);
        }

        Assert.Null(Of());
    }

    /// <summary>The window's first journey and its level up job are both built by <c>BuildParts</c>, and it gives the journey's facts the turn.</summary>
    [Fact]
    public void The_games_journey_parts_hold_the_turn_for_the_first_journey_and_the_job()
    {
        static string Source(string file) => File.ReadAllText(RepositoryFiles.PathOf("src", "Lifestone.Game", "scripts", "Session", file));

        Assert.Contains("context.Facts.BuffBotTurn = BuffBotTurn.Of(arguments, ScreenshotWriter.RepositoryRoot, WrittenUtc, TimeProvider.System);", Source("JourneyLegRunner.cs"), StringComparison.Ordinal);
        foreach (var file in new[] { "ClimberStartRunner.cs", "AutopilotHost.cs", "JourneyLegRunner.cs" })
        {
            Assert.Contains("BuildParts(", Source(file), StringComparison.Ordinal);
            Assert.Contains("BuffBotTurn.Refusal(", Source(file), StringComparison.Ordinal);
        }

        // a whole journey's limit leaves the wait out
        Assert.Contains("_journeyLimit + journey.TurnWaited", Source("ClimberStartRunner.cs"), StringComparison.Ordinal);
        Assert.Contains("_wholeSeconds + (_scenario?.TurnWaited ?? 0)", Source("JourneyLegRunner.cs"), StringComparison.Ordinal);
    }

    /// <summary>A clock that stands still.</summary>
    private sealed class StillClock(DateTime utc) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utc, TimeSpan.Zero);
    }

    [Fact]
    public void A_turn_file_with_no_path_or_inside_the_source_trees_is_refused()
    {
        static AutopilotOptions Parse(string argument) => AutopilotOptions.FromArguments(CommandLineArgument.ParseAll([argument]));

        Assert.Equal(["--autopilot-buff-bot-turn-file: needs a path (relative to the repository)"], Parse(AutopilotOptions.BuffBotTurnFileOption).Errors);
        var inSource = Parse(AutopilotOptions.BuffBotTurnFileOption + "=src/turn");
        Assert.Empty(inSource.Errors);
        Assert.StartsWith(AutopilotOptions.BuffBotTurnFileOption + " '", BuffBotTurn.Refusal(inSource.BuffBotTurnFile, Path.GetTempPath()), StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => BuffBotTurn.Of([AutopilotOptions.BuffBotTurnFileOption + "=src/turn"], Path.GetTempPath(), _ => null, TimeProvider.System));
        Assert.Null(BuffBotTurn.Refusal("cache/turn", Path.GetTempPath()));
    }
}
