using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Grounds;
using Xunit;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// A proof names the walk code that made it, and a build with other walk code refuses it by name (docs/session.md section 217.4, "The walk code"). Made-up proofs of an embedded profile under another key: no dats, no
/// SQL, no walk.
/// </summary>
public sealed class GeneratedGroundsWalkCodeTests
{
    private const string Key = "auto-test-5457";
    private const string Travel = """{"places":{},"edges":[]}""";
    private static readonly string Profile = GroundCatalog.ResourceText("tusker-armory.json")!.Replace("\"key\": \"tusker-armory\"", $"\"key\": \"{Key}\"", StringComparison.Ordinal);
    private static readonly IReadOnlyDictionary<string, string> NoKey = new Dictionary<string, string>();
    private static readonly string Other = new('0', 64);

    /// <summary>The proof with its walk code set to <paramref name="walkCode"/> (null: the field taken out, as every proof made before the field).</summary>
    private static string With(string proofJson, string? walkCode)
    {
        var proof = JsonNode.Parse(proofJson)!.AsObject();
        proof.Remove(GeneratedGrounds.WalkCodeField);
        if (walkCode is not null)
        {
            proof[GeneratedGrounds.WalkCodeField] = walkCode;
        }

        return proof.ToJsonString();
    }

    [Fact]
    public void A_proof_made_by_this_build_s_walk_code_is_taken()
    {
        var proof = GeneratedGrounds.ProofJson(Key, Profile, [], true, true, NoKey, []);
        Assert.Equal(GeneratedGrounds.WalkCode, JsonNode.Parse(proof)![GeneratedGrounds.WalkCodeField]!.GetValue<string>());
        Assert.Null(GeneratedGrounds.Check(Key, Profile, proof, null, out var ground));
        Assert.Equal(Key, ground!.Key);
        Assert.Null(GeneratedGrounds.CheckPlaced(Key, Profile, proof, out _));
        Assert.Null(GeneratedGrounds.CheckPlace(Travel, GeneratedGrounds.PlaceProofJson("a-place", Travel, [], true, NoKey, []), null));
    }

    /// <summary>
    /// A passed proof of other walk code, or of none (every proof made before the field), is refused by name with the command that makes the ground again; a refusal already standing keeps its name first. The proof's
    /// own command is said when it holds one.
    /// </summary>
    [Theory]
    [InlineData(true, false, null, "stale-walk-proof: the proof was made by walk code 000000000000 and this build's is ", @"make it again: pwsh -File tools\auto-ground.ps1 -Her <character> -Dungeon 5457 -Kit <the ground whose kit she carries>")]
    [InlineData(false, false, null, "stale-walk-proof: the proof names no walk code (it was made before proofs recorded it; this build's is ", @"make it again: pwsh -File tools\auto-ground.ps1 -Her <character> -Dungeon 5457 -Kit <the ground whose kit she carries>")]
    [InlineData(true, false, @"pwsh -File tools\auto-ground.ps1 -Dungeon 5457 -Her Qwinnie -Kit tusker-armory", "stale-walk-proof: the proof was made by walk code 000000000000", @"make it again: pwsh -File tools\auto-ground.ps1 -Dungeon 5457 -Her Qwinnie -Kit tusker-armory")]
    [InlineData(true, true, null, "TODO(auto-ground-plates): 3 pressure plates; stale-walk-proof: the proof was made by walk code 000000000000", "-Dungeon 5457 -Kit <the ground whose kit she carries>")]
    public void A_ground_s_proof_made_by_other_walk_code_is_refused_by_name_with_the_command_that_makes_it_again(bool named, bool refused, string? madeBy, string starts, string ends)
    {
        var proof = With(GeneratedGrounds.ProofJson(Key, Profile, refused ? ["TODO(auto-ground-plates): 3 pressure plates"] : [], true, true, NoKey, [], madeBy), named ? Other : null);
        var why = GeneratedGrounds.Check(Key, Profile, proof, null, out var ground);
        Assert.Null(ground);
        Assert.StartsWith(starts, why, StringComparison.Ordinal);
        Assert.EndsWith(ends, why, StringComparison.Ordinal);
        Assert.Contains(GeneratedGrounds.WalkCode[..12], why, StringComparison.Ordinal);
        Assert.Equal(why, GeneratedGrounds.CheckPlaced(Key, Profile, proof, out _)); // a character placed at its arrival walks its tour: the same refusal

        var read = GeneratedGrounds.ReadFiles([new GeneratedGroundFiles(Key, Profile, proof, null)], GroundCatalog.EmbeddedKeys(), null);
        Assert.Empty(read.Grounds);
        Assert.Equal(why, read.Refused[Key]);
    }

    [Fact]
    public void A_place_s_proof_made_by_other_walk_code_is_refused_by_name()
    {
        var proof = GeneratedGrounds.PlaceProofJson("a-place", Travel, [], true, NoKey, []);
        Assert.StartsWith("stale-walk-proof: the proof was made by walk code 000000000000", GeneratedGrounds.CheckPlace(Travel, With(proof, Other), null), StringComparison.Ordinal);
        var unnamed = GeneratedGrounds.CheckPlace(Travel, With(proof, null), null);
        Assert.StartsWith("stale-walk-proof: the proof names no walk code", unnamed, StringComparison.Ordinal);
        Assert.EndsWith(@"make it again: pwsh -File tools\auto-ground.ps1 -Her <character> -Place a-place with the goals it was made with", unnamed, StringComparison.Ordinal);
    }

    /// <summary>
    /// The walk code is what the build read: every source it names is on disk with the SHA-256 it holds, and the list holds the rig, the planner, the hop, the tiles, the collision and the proofs themselves. A change to
    /// any of them is another walk code.
    /// </summary>
    [Fact]
    public void The_walk_code_is_the_hash_of_the_walk_s_sources_as_they_stand()
    {
        var files = GeneratedGrounds.WalkCodeFiles.Select(l => l.Split('=')).ToDictionary(p => p[0], p => p[1], StringComparer.Ordinal);
        foreach (var named in new[]
        {
            "Movement/Wayfinding/OfflineWalkRig.cs", "Movement/Wayfinding/NavRunner.cs", "Movement/Wayfinding/PathPlanner.cs", "Movement/Wayfinding/NavTileBuilder.cs", "Movement/Wayfinding/door-levers.json",
            "Physics/ServerObjectPhysicsHost.cs", "Session/Scenarios/Journey/PortalHopLeg.cs", "Session/Scenarios/Journey/JourneyLegPlanner.cs", "Session/Travel/travel-routes.json", "Session/Grounds/GroundRooms.cs", "Session/Grounds/Maps/MapWorld.cs",
            "../Lifestone.Data/Physics/Objects/PhysicsObj.cs", "../Lifestone.Data/World/Cells/LandblockCellSet.cs", "../../tests/Lifestone.Client.Tests/Session/Grounds/AutoGroundTests.cs",
            "../../tests/Lifestone.Client.Tests/Session/Grounds/AutoPlaceToolTests.cs",
        })
        {
            Assert.Contains(named, files.Keys);
        }

        foreach (var (path, hash) in files)
        {
            var file = RepositoryFiles.PathOf(["src", "Lifestone.Client", .. path.Split('/')]);
            Assert.True(File.Exists(file), path);
            Assert.True(string.Equals(hash, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))), StringComparison.OrdinalIgnoreCase), $"{path}: the build's hash is not the file's: build again");
        }

        Assert.Equal(64, GeneratedGrounds.WalkCode.Length);
        Assert.NotEqual(Other, GeneratedGrounds.WalkCode);
        Assert.Null(GeneratedGrounds.WalkCodeRefusal(JsonNode.Parse(With("{}", Other))!, Key, place: false, Other));
    }
}
