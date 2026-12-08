using System.Text.Json.Nodes;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// A generated ground she leaves only by Lifestone Recall (<c>--leave-by-recall=off|on</c>, docs/session.md section 217.4, "Leaving by recall"): the proof names the plates whose wall alone stops the walk back from the hold
/// spot to the arrival, and a run without the option refuses the ground by name.
/// </summary>
public sealed class LeaveByRecallTests
{
    private const string PlateName = "the plate 0x70146078 in 0x0146028F";

    [Fact]
    public void A_proof_she_leaves_by_recall_needs_the_option()
    {
        var proof = JsonNode.Parse(GeneratedGrounds.ProofJson("k", "{}", [], true, true, new Dictionary<string, string>(), [], null, null, [PlateName]))!;
        Assert.Equal("--leave-by-recall=on", proof[LeaveByRecall.ProofField]!["option"]!.GetValue<string>());
        Assert.Equal(PlateName, Assert.Single(proof[LeaveByRecall.ProofField]!["plates"]!.AsArray())!.GetValue<string>());
        Assert.Null(proof[PlateCrossingPrice.ProofField]);
        Assert.Null(JsonNode.Parse(GeneratedGrounds.ProofJson("k", "{}", [], true, true, new Dictionary<string, string>(), [], null, null, []))![LeaveByRecall.ProofField]);

        const string key = "auto-test-0146";
        var profile = GroundCatalog.ResourceText("tusker-armory.json")!.Replace("\"key\": \"tusker-armory\"", $"\"key\": \"{key}\"", StringComparison.Ordinal);
        var recallOnly = GeneratedGrounds.ProofJson(key, profile, [], true, true, new Dictionary<string, string>(), [], null, null, [PlateName]);
        Assert.Equal(
            $"TODO(auto-ground-leave-by-recall): a pressure plate's wall alone ({PlateName}) stops its walk back from the hold spot to the arrival, so she leaves it only by Lifestone Recall, under --leave-by-recall=on, which this run does not have",
            GeneratedGrounds.Check(key, profile, recallOnly, null, plateCrossing: false, leaveByRecall: false, out var none));
        Assert.Null(none);
        Assert.Null(GeneratedGrounds.Check(key, profile, recallOnly, null, plateCrossing: false, leaveByRecall: true, out var ground));
        Assert.Equal(key, ground!.Key);

        // Placing her at the arrival walks nothing, so it does not ask how she leaves.
        Assert.Null(GeneratedGrounds.CheckPlaced(key, profile, recallOnly, out _));
    }

    [Theory]
    [InlineData(new[] { "--leave-by-recall=on" }, true)]
    [InlineData(new[] { "--leave-by-recall=on", "--leave-by-recall=off" }, false)]
    [InlineData(new[] { "--leave-by-recall=yes" }, false)]
    [InlineData(new[] { "--leave-by-recalls=on" }, false)]
    [InlineData(new string[0], false)]
    public void The_option_is_read_from_the_command_line_s_last_word_on_it(string[] commandLine, bool on)
    {
        Assert.Equal(on, LeaveByRecall.On(commandLine));
    }

    [Theory]
    [InlineData("on", true, 0)]
    [InlineData("off", false, 0)]
    [InlineData("yes", false, 1)]
    public void The_session_parses_the_option_and_reports_a_bad_value(string value, bool on, int errors)
    {
        var options = SessionOptions.Parse(["--leave-by-recall=" + value]);
        Assert.Equal((on, errors), (options.LeaveByRecall, options.Errors.Count));
    }
}
