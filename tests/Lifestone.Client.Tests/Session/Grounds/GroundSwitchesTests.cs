using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Options;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>The run's laid ground switches are process-wide: the tests that lay them run alone, after the parallel collections, so no other test reads a value they set.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class GroundSwitchesCollection
{
    public const string Name = "The run's laid ground switches (not parallel)";
}

/// <summary>
/// The three switches a ground can ask of a run (<c>--leave-by-recall</c>, <c>--exit-portal-cells</c>, <c>--plate-crossing</c>; docs/session.md section 217.4): what a hand profile or a proof asks, which run is refused it by name,
/// and that every ground check reads the switches laid on the run (the session's start) and never the process's command line.
/// </summary>
[Collection(GroundSwitchesCollection.Name)]
public sealed class GroundSwitchesTests
{
    private const string Armory = "tusker-armory";

    private static HuntingGround Plain => GroundCatalog.Get(Armory);

    private static IReadOnlyList<CommandLineArgument> Parse(params string[] arguments) => CommandLineArgument.ParseAll(arguments);

    private static LiveHarness SessionMadeFrom(params string[] launch) => new(record: false, options: SessionOptions.FromArguments(Parse(["--account=test", .. launch])));

    /// <summary>A ground that asks one switch, the run that has it, and the start of the refusal a run without it gets.</summary>
    private static (HuntingGround Ground, GroundSwitches Admits, string Starts) NeedOf(string need) => need switch
    {
        "recall, hand profile" => (Plain with { LeaveByRecallPlates = [0x70146078u] }, GroundSwitches.Defaults with { LeaveByRecallOn = true }, "TODO(auto-ground-leave-by-recall): 'tusker-armory' is left only by Lifestone Recall (the pressure plate(s) 0x70146078"),
        "exit cells, hand profile" => (Plain with { ExitPortalCellsClearance = true }, GroundSwitches.Defaults with { ExitCells = ExitPortalCellsMode.Clearance }, "exit-portal-cells: 'tusker-armory' walks an exit portal's cell"),
        "priced plates, proof" => (Plain with { ProofPlateCrossings = ["a plate"] }, GroundSwitches.Defaults with { Plates = PlateCrossingMode.Priced }, "TODO(auto-ground-plate-crossing): its walk proof crosses the priced plate(s) a plate"),
        "recall, proof" => (Plain with { ProofRecallPlates = ["a plate"] }, GroundSwitches.Defaults with { LeaveByRecallOn = true }, "TODO(auto-ground-leave-by-recall): a pressure plate's wall alone (a plate)"),
        _ => throw new ArgumentOutOfRangeException(nameof(need), need, "not a need"),
    };

    public static TheoryData<string> Needs() => new() { "recall, hand profile", "exit cells, hand profile", "priced plates, proof", "recall, proof" };

    [Theory]
    [MemberData(nameof(Needs))]
    public void A_ground_that_asks_a_switch_is_refused_by_name_to_a_run_without_it_and_to_one_with_only_the_others(string need)
    {
        var (ground, admits, starts) = NeedOf(need);

        Assert.StartsWith(starts, GroundSwitches.Defaults.Refusal(ground), StringComparison.Ordinal);
        Assert.Null(admits.Refusal(ground));
        Assert.Null(GroundSwitches.Defaults.Refusal(Plain));

        // Each switch admits what it names and nothing else.
        var others = new[]
        {
            GroundSwitches.Defaults with { LeaveByRecallOn = true },
            GroundSwitches.Defaults with { ExitCells = ExitPortalCellsMode.Clearance },
            GroundSwitches.Defaults with { Plates = PlateCrossingMode.Priced },
        }.Where(s => s != admits);
        Assert.All(others, s => Assert.NotNull(s.Refusal(ground)));
    }

    [Theory]
    [InlineData("--leave-by-recall=on", true, ExitPortalCellsMode.Closed, PlateCrossingMode.Off)]
    [InlineData("--exit-portal-cells=clearance", false, ExitPortalCellsMode.Clearance, PlateCrossingMode.Off)]
    [InlineData("--plate-crossing=priced", false, ExitPortalCellsMode.Closed, PlateCrossingMode.Priced)]
    [InlineData("--exit-portal-cells=closed", false, ExitPortalCellsMode.Closed, PlateCrossingMode.Off)]
    [InlineData("--exit-portal-cells=no-go", false, ExitPortalCellsMode.Closed, PlateCrossingMode.Off)]
    [InlineData("--exit-portal-cells=yes", false, ExitPortalCellsMode.Closed, PlateCrossingMode.Off)]
    public void The_switches_of_the_arguments_are_the_session_options_parse_of_them(string argument, bool recall, ExitPortalCellsMode exit, PlateCrossingMode plates)
    {
        Assert.Equal(new GroundSwitches(recall, exit, plates), GroundSwitches.Of(Parse(argument)));
        Assert.Equal(GroundSwitches.Defaults, GroundSwitches.Of(Parse()));
    }

    /// <summary>A proof that names plates does not keep the ground out of the catalog: the catalog is read once, before any file is, so what the run's switches decide is decided where the ground is used.</summary>
    [Fact]
    public void A_ground_whose_proof_asks_a_switch_is_taken_into_the_catalog_whatever_the_run_holds()
    {
        const string key = "auto-test-5457";
        var profile = GroundCatalog.ResourceText("tusker-armory.json")!.Replace("\"key\": \"tusker-armory\"", $"\"key\": \"{key}\"", StringComparison.Ordinal);
        var proof = GeneratedGrounds.ProofJson(key, profile, [], true, true, new Dictionary<string, string>(), [], null, ["the plate A"], ["the plate B"]);

        var read = GeneratedGrounds.ReadFiles([new GeneratedGroundFiles(key, profile, proof, null)], GroundCatalog.EmbeddedKeys(), null);

        var taken = Assert.Single(read.Grounds);
        Assert.Empty(read.Refused);
        Assert.Equal(["the plate A"], taken.ProofPlateCrossings);
        Assert.Equal(["the plate B"], taken.ProofRecallPlates);
        Assert.NotNull(GroundSwitches.Defaults.Refusal(taken));
        Assert.NotNull((GroundSwitches.Defaults with { Plates = PlateCrossingMode.Priced }).Refusal(taken)); // the recall is still asked
        Assert.Null(new GroundSwitches(true, ExitPortalCellsMode.Closed, PlateCrossingMode.Priced).Refusal(taken));
    }

    /// <summary>
    /// A ground check reads the switches laid on the run: a session made from the launch's arguments lays them, and the fight's ground rule, the rating's held reason and the quest and daily rules read the same ones. The test process's
    /// own command line has none of them.
    /// </summary>
    [Fact]
    public void Every_ground_check_reads_the_switches_laid_on_the_run_and_not_the_process()
    {
        Assert.DoesNotContain(Environment.GetCommandLineArgs(), a => a.StartsWith("--leave-by-recall", StringComparison.Ordinal) || a.StartsWith("--plate-crossing", StringComparison.Ordinal) || a.StartsWith("--exit-portal-cells", StringComparison.Ordinal));
        var recall = Plain with { LeaveByRecallPlates = [0x70146078u] };
        var crossed = Plain with { ProofPlateCrossings = ["a plate"] };
        try
        {
            using (SessionMadeFrom())
            {
                Assert.Equal(GroundSwitches.Defaults, GroundSwitches.Laid);
                Assert.NotNull(FightOptions.GroundErrorOf(recall));
                Assert.NotNull(FightOptions.GroundErrorOf(crossed));
                Assert.NotNull(RatingPlay.HeldWhy(null, recall, 40));
                Assert.Null(FightOptions.GroundError(Armory)); // an embedded ground asks nothing
                Assert.Null(RungOwner.UnusableGround(Armory));
            }

            using (SessionMadeFrom("--leave-by-recall=on", "--plate-crossing=priced"))
            {
                Assert.Equal(new GroundSwitches(true, ExitPortalCellsMode.Closed, PlateCrossingMode.Priced), GroundSwitches.Laid);
                Assert.Null(FightOptions.GroundErrorOf(recall));
                Assert.Null(FightOptions.GroundErrorOf(crossed));
                Assert.Null(RatingPlay.HeldWhy(null, recall, 40));
                Assert.NotNull(FightOptions.GroundErrorOf(Plain with { ExitPortalCellsClearance = true })); // the exit cells are still asked
            }

            // The arguments being parsed decide for their own parse, whatever is laid.
            Assert.Null(FightOptions.GroundErrorOf(recall, GroundSwitches.Of(Parse("--leave-by-recall=on"))));
            Assert.NotNull(FightOptions.GroundErrorOf(recall, GroundSwitches.Of(Parse("--leave-by-recall=off"))));
        }
        finally
        {
            GroundSwitches.Lay(GroundSwitches.Defaults);
        }
    }

    [Fact]
    public void A_ground_no_profile_holds_is_refused_by_the_one_rule_the_quests_and_the_dailies_ask_and_the_rating_keeps_the_hosts_reason_first()
    {
        Assert.StartsWith("unknown: no-such-ground has no ground profile", RungOwner.UnusableGround("no-such-ground"), StringComparison.Ordinal);
        Assert.Equal("the file's word", RatingPlay.HeldWhy((_, _) => "the file's word", Plain with { ProofRecallPlates = ["a plate"] }, 40));
        Assert.Null(RatingPlay.HeldWhy((_, _) => null, Plain, 40));
    }

    /// <summary>The session says at its start each of the three that is not at its default, naming the option and the default, and says nothing for a run that has none.</summary>
    [Fact]
    public void The_bootstrap_says_each_ground_switch_not_at_its_default()
    {
        try
        {
            using var live = SessionMadeFrom("--leave-by-recall=on", "--exit-portal-cells=clearance", "--plate-crossing=priced");
            foreach (var option in new[] { LeaveByRecall.Option, ExitPortalCells.Option, PlateCrossingPrice.Option })
            {
                Assert.Single(live.Log.Entries, e => e.Message.Contains($"{option}=", StringComparison.Ordinal) && e.Message.Contains("the default is", StringComparison.Ordinal));
            }

            using var plain = SessionMadeFrom();
            Assert.DoesNotContain(plain.Log.Entries, e => e.Message.Contains("the default is", StringComparison.Ordinal));
        }
        finally
        {
            GroundSwitches.Lay(GroundSwitches.Defaults);
        }
    }
}
