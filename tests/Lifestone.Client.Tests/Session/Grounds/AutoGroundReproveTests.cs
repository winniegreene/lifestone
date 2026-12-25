using System.Text.Json.Nodes;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary><see cref="AutoGroundReprove"/> on a ground written to a temp folder, with the walks scripted: no dats, no live data.</summary>
public sealed class AutoGroundReproveTests : IDisposable
{
    private const string Key = "auto-test-5948", MadeBy = "pwsh -File tools\\auto-ground.ps1 -Dungeon 5948 -Her Someone -Kit tusker-armory", OldWalkCode = "0A91364C0000000000000000000000000000000000000000000000000000000";
    private static readonly string Profile = GroundCatalog.ResourceText("tusker-armory.json")!.Replace("\"key\": \"tusker-armory\"", $"\"key\": \"{Key}\"", StringComparison.Ordinal);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lifestone-reprove-" + Guid.NewGuid().ToString("N"));
    private int _walked;

    private string Folder => Path.Combine(_root, "Someone", "cachekey", Key);

    private string ProofPath => Path.Combine(Folder, Key + ".proof.json");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>Writes the ground: its profile, its overlay (unless not), and a proof made for <paramref name="provedFor"/> by <paramref name="walkCode"/> (null: this build's).</summary>
    private void Ground(string[] refusals, bool? walk, bool? wayIn, string? walkCode = OldWalkCode, string? provedFor = null, bool overlay = true, Dictionary<string, string>? parts = null)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, Key + ".json"), Profile);
        if (overlay)
        {
            var routes = JsonNode.Parse(TravelRoutes.ResourceText()!)!["grounds"]!["tusker-armory"]!.DeepClone();
            File.WriteAllText(Path.Combine(Folder, Key + ".travel.json"), new JsonObject { ["places"] = new JsonArray(), ["edges"] = new JsonArray(), ["ways_home"] = new JsonArray(), ["grounds"] = new JsonObject { [Key] = routes } }.ToJsonString());
        }

        var proof = JsonNode.Parse(GeneratedGrounds.ProofJson(Key, provedFor ?? Profile, refusals, walk, wayIn, parts ?? new Dictionary<string, string> { ["level"] = "89" }, ["the old walk's line"], MadeBy))!;
        if (overlay)
        {
            proof["travel_sha256"] = GeneratedGrounds.Sha256(File.ReadAllText(Path.Combine(Folder, Key + ".travel.json")));
        }

        if (walkCode is not null)
        {
            proof[GeneratedGrounds.WalkCodeField] = walkCode;
        }

        File.WriteAllText(ProofPath, proof.ToJsonString());
    }

    private AutoGroundReprove.Walks Scripted(bool? walk, bool? wayIn) => (key, profile, overlay, level, parts, lines, _, _) =>
    {
        _walked++;
        Assert.Equal((Key, Profile, 89), (key, profile, level));
        lines.Add("the new walk's line");
        return (walk, wayIn);
    };

    private JsonNode Proof() => JsonNode.Parse(File.ReadAllText(ProofPath))!;

    [Fact]
    public void A_changed_overlay_is_walked_again_and_the_proof_names_the_exact_text_walked()
    {
        Ground([], true, true, walkCode: null);
        var path = Path.Combine(Folder, Key + ".travel.json");
        File.AppendAllText(path, " ");
        var walked = File.ReadAllText(path);
        var result = AutoGroundReprove.One(Folder, (_, _, text, _, _, _, _, _) =>
        {
            Assert.Equal(walked, text);
            File.AppendAllText(path, " ");
            return (true, true);
        }, null);
        Assert.True(result.Reproved);
        Assert.Equal(GeneratedGrounds.Sha256(walked), Proof()["travel_sha256"]!.GetValue<string>());
    }

    [Theory]
    [InlineData(new string[0], true, true, new string[0])]
    [InlineData(new[] { "TODO(auto-ground-plates): 3 pressure plates" }, true, true, new[] { "TODO(auto-ground-plates): 3 pressure plates" })]
    [InlineData(new string[0], true, false, new[] { "TODO(auto-ground-way-in-walk): the way in's walk proof did not arrive on every leg" })]
    [InlineData(new string[0], false, null, new[] { "TODO(auto-ground-body-run): the dungeon's walk proof did not arrive on every leg", "TODO(auto-ground-way-in-walk): the way in's walk proof has not run" })]
    public void A_stale_proof_is_walked_again_and_written_with_this_build_s_walk_code_and_the_same_verdict_when_nothing_else_changed(string[] generation, bool walk, bool? wayIn, string[] refusals)
    {
        Ground(generation, walk, wayIn);
        var before = Proof()["refusals"]!.AsArray().Select(r => r!.GetValue<string>()).ToArray();

        var outcome = AutoGroundReprove.One(Folder, Scripted(walk, wayIn), null);

        Assert.Equal(1, _walked);
        Assert.True(outcome.Stale);
        Assert.True(outcome.Reproved);
        var proof = Proof();
        Assert.Equal(GeneratedGrounds.WalkCode, proof[GeneratedGrounds.WalkCodeField]!.GetValue<string>());
        Assert.Equal(MadeBy, proof[GeneratedGrounds.MadeByField]!.GetValue<string>());
        Assert.Equal(GeneratedGrounds.Sha256(Profile), proof["profile_sha256"]!.GetValue<string>());
        Assert.Equal(refusals, proof["refusals"]!.AsArray().Select(r => r!.GetValue<string>()));
        Assert.Equal(before, refusals);
        Assert.Equal((walk, wayIn), (proof["walk_passed"]!.GetValue<bool>(), proof["way_in_passed"]?.GetValue<bool>()));
        Assert.Equal("the new walk's line", Assert.Single(proof["lines"]!.AsArray())!.GetValue<string>());
        Assert.Equal(refusals.Length == 0, outcome.Refusal is null);
        Assert.Equal(outcome.Refusal is null ? "re-proved: it stands" : "re-proved: refused: " + outcome.Refusal, outcome.Says);
        Assert.DoesNotContain(GeneratedGrounds.StaleWalkProof, outcome.Refusal ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void A_profile_this_build_does_not_load_is_left_as_it_is_with_the_reason_and_the_command_to_make_it_again()
    {
        var retired = Profile.Replace("\"pull_aggro_metres\"", "\"pull_rest_potions\": 1, \"pull_aggro_metres\"", StringComparison.Ordinal);
        Assert.NotEqual(Profile, retired);
        Ground([], true, true);
        File.WriteAllText(Path.Combine(Folder, Key + ".json"), retired);
        var proof = JsonNode.Parse(File.ReadAllText(ProofPath))!;
        proof["profile_sha256"] = GeneratedGrounds.Sha256(retired);
        File.WriteAllText(ProofPath, proof.ToJsonString());
        var before = File.ReadAllText(ProofPath);

        var outcome = AutoGroundReprove.One(Folder, Scripted(true, true), null);

        Assert.Equal(0, _walked);
        Assert.False(outcome.Reproved);
        Assert.Equal(before, File.ReadAllText(ProofPath));
        Assert.Contains("not re-proved: this build does not load the profile (", outcome.Says, StringComparison.Ordinal);
        Assert.Contains("pull_rest_potions", outcome.Says, StringComparison.Ordinal);
        Assert.Contains("make it again: " + MadeBy, outcome.Says, StringComparison.Ordinal);
    }

    [Fact]
    public void A_ground_that_stood_and_now_fails_its_walk_is_written_with_its_refusal()
    {
        Ground([], true, true);

        var outcome = AutoGroundReprove.One(Folder, Scripted(true, false), null);

        Assert.True(outcome.Reproved);
        Assert.Equal(GeneratedGrounds.WalkCode, Proof()[GeneratedGrounds.WalkCodeField]!.GetValue<string>());
        Assert.Equal("TODO(auto-ground-way-in-walk): the way in's walk proof did not arrive on every leg", outcome.Refusal);
    }

    /// <summary>A ground whose walk back to the arrival only a plate stops is sound: it stands, and the report names the option a run must pass (docs/session.md section 217.4, "Leaving by recall").</summary>
    [Fact]
    public void A_ground_she_leaves_by_recall_stands_and_says_what_a_run_needs()
    {
        Ground([], true, true);

        var outcome = AutoGroundReprove.One(Folder, (_, _, _, _, _, _, _, recallOnly) =>
        {
            recallOnly.Add("the plate 0x70146078 in 0x0146028F");
            return (true, true);
        }, null);

        Assert.Null(outcome.Refusal);
        Assert.Equal("re-proved: it stands (a run needs --leave-by-recall=on)", outcome.Says);
        Assert.NotNull(Proof()[LeaveByRecall.ProofField]);
    }

    [Theory]
    [InlineData("changed","not re-proved: the profile's text is not the one its proof was made for; make it again: " + MadeBy, true)]
    [InlineData("current", "not stale: its proof was made by this build's walk code, and it is left as it is", false)]
    [InlineData("no overlay", "not re-proved: no travel overlay stands beside the profile; make it again: " + MadeBy, true)]
    [InlineData("land graph", "not re-proved: its walks went by the land graph of tile version 1, and this re-prove has none: pass -LandGraph (its command: " + MadeBy + ")", true)]
    public void A_ground_that_is_not_walked_again_keeps_its_proof_and_says_why(string what, string says, bool stale)
    {
        Ground([], true, true, walkCode: what == "current" ? null : OldWalkCode, provedFor: what == "changed" ? Profile + " " : null, overlay: what != "no overlay",
            parts: what == "land graph" ? new Dictionary<string, string> { ["level"] = "89", [GeneratedGrounds.LandGraphKey] = "1" } : null);
        var before = File.ReadAllText(ProofPath);

        var outcome = AutoGroundReprove.One(Folder, Scripted(true, true), null);

        Assert.Equal(0, _walked);
        Assert.False(outcome.Reproved);
        Assert.Equal(stale, outcome.Stale);
        Assert.Equal(says, outcome.Says);
        Assert.Equal(before, File.ReadAllText(ProofPath));
        Assert.Equal(what == "current", outcome.Refusal is null);
    }

    [Fact]
    public void The_grounds_are_found_from_a_ground_s_folder_or_any_folder_above_it()
    {
        Ground([], true, true);
        File.WriteAllText(Path.Combine(_root, "Someone", "cachekey", "last.txt"), "not a ground");

        Assert.Equal([Folder], AutoGroundReprove.GroundFolders(Folder));
        Assert.Equal([Folder], AutoGroundReprove.GroundFolders(Path.Combine(_root, "Someone", "cachekey") + Path.DirectorySeparatorChar));
        Assert.Equal([Folder], AutoGroundReprove.GroundFolders(_root));
    }
}
