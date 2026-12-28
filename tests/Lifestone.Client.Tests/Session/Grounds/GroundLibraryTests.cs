using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Travel;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Grounds;

public sealed class GroundLibraryTests(ITestOutputHelper output)
{
    internal const string Key = "auto-test-5948";
    private const string Settings = "[Settings]\nrestock = trip\n";
    private readonly RecordingLogSink _log = new();
    private readonly GroundLibrary _library = new([]);
    private string _text = Settings;
    private GeneratedGroundFiles[] _files = [Bundle()];

    internal static GeneratedGroundFiles Bundle(string extra = "", string key = Key)
    {
        var profile = GroundCatalog.ResourceText("tusker-armory.json")!.Replace("\"key\": \"tusker-armory\"", $"\"key\": \"{key}\"", StringComparison.Ordinal) + extra;
        var routes = JsonNode.Parse(TravelRoutes.ResourceText()!)!["grounds"]!["tusker-armory"]!.DeepClone();
        var travel = new JsonObject { ["places"] = new JsonArray(), ["edges"] = new JsonArray(), ["ways_home"] = new JsonArray(), ["grounds"] = new JsonObject { [key] = routes } }.ToJsonString() + extra;
        return new(key, profile, GeneratedGrounds.ProofJson(key, profile, [], true, true, new Dictionary<string, string>(), [], travelJson: travel), travel);
    }

    private AutopilotSettingsLive Open()
    {
        const string file = "Autopilot-Test.ini";
        static AutopilotGroundRules Build(AutopilotSettings settings, IReadOnlySet<string> keys) =>
            AutopilotGroundRules.Of(file, settings, LadderLoader.WarMage, keys);
        var keys = _library.Active.Keys;
        return new(file, () => _text, _ => Assert.Fail("Reload wrote the file"), keys, Build, Build(AutopilotSettingsFile.Parse(Settings, keys).Settings, keys), () => _files) { Library = _library };
    }

    [Fact]
    public void The_home_decision_applies_both_changes_and_keeps_the_scenario_ground()
    {
        var live = Open();
        var world = new ApWorld(Den, output, atHome: true);
        var scenario = world.Autopilot(new AutopilotOptions().WithSettings(live));
        var ground = scenario.Ground;
        _text += "melee_defense_from_level = 80\n";
        Assert.Contains("queued", live.Reload(false, ground.Key)[0], StringComparison.Ordinal);
        world.Run(scenario, _ => live.ReadRevision == 1, frames: 10);
        Assert.Equal(1, live.ReadRevision);
        Assert.Equal(80, world.Trip.View.State.OwnerFigures.MeleeDefenseFromLevel);
        Assert.Contains(Key, _library.Active.Keys);
        Assert.Same(ground, scenario.Ground);
    }

    [Fact]
    public void A_conflicting_definition_cannot_silently_take_over_an_existing_edge()
    {
        var file = _files[0];
        var overlay = JsonNode.Parse(file.Travel!)!;
        overlay["edges"]!.AsArray().Add(new JsonObject { ["key"] = "holtburg-to-network", ["name"] = "wrong" });
        var travel = overlay.ToJsonString();
        _files = [file with { Travel = travel, Proof = GeneratedGrounds.ProofJson(Key, file.Profile!, [], true, true, new Dictionary<string, string>(), [], travelJson: travel) }];
        Assert.Contains("conflicting", Open().Reload(false)[0], StringComparison.Ordinal);
        Assert.DoesNotContain(Key, _library.Active.Keys);
    }

    [Fact]
    public void Preview_and_field_decisions_keep_the_old_catalog_until_home_then_publish_the_approved_pair()
    {
        var live = Open();
        var before = _library.Active;
        Assert.Contains(live.Reload(true), l => l.Contains(Key, StringComparison.Ordinal));
        Assert.Same(before, _library.Active);
        Assert.Equal(0, live.Revision);
        Assert.Contains("at home", live.Reload(false)[0], StringComparison.Ordinal);
        _files = [];
        Assert.Null(live.ApplyPending(_log, "test", true, out _, atHome: true));
        Assert.Null(live.ApplyPending(_log, "test", false, out _));
        Assert.Same(before, _library.Active);
        Assert.False(live.Set("Settings", "melee_defense_from_level", "80", false).Written);
        Assert.NotNull(live.ApplyPending(_log, "test", false, out _, atHome: true));
        Assert.NotEmpty(_library.Active.Routes.RoutesFor(Key));
        Assert.DoesNotContain(Key, before.Keys);
        Assert.Equal(AutopilotGroundUse.Command, live.Rules.Use(Key));
        Assert.StartsWith("settings:command:", live.Rules.Refusal(Key, GroundTaker.Rating), StringComparison.Ordinal);
        Assert.Contains("restart", live.Reload(false)[0], StringComparison.Ordinal);
        Assert.Contains(Key, _library.Active.Keys);
    }

    [Fact]
    public void The_same_save_can_authorize_a_new_ground_and_updates_never_replace_a_busy_map()
    {
        var live = Open();
        _text += $"[Grounds]\n{Key} = auto\n";
        Assert.Contains("queued", live.Reload(false)[0], StringComparison.Ordinal);
        Assert.NotNull(live.ApplyPending(_log, "test", false, out _, atHome: true));
        Assert.Empty(live.Read().Problems);
        Assert.Null(live.Rules.Refusal(Key, GroundTaker.Rating));
        var first = _library.Active;
        var old = Assert.Single(first.Generated.Grounds);
        _files = [Bundle(" ")];
        Assert.Contains("in use", live.Reload(false, Key)[0], StringComparison.Ordinal);
        Assert.Contains("queued", live.Reload(false)[0], StringComparison.Ordinal);
        Assert.Null(live.ApplyPending(_log, "test", false, out _, Key, atHome: true));
        Assert.Same(first, _library.Active);
        Assert.Contains("queued", live.Reload(false)[0], StringComparison.Ordinal);
        Assert.NotNull(live.ApplyPending(_log, "test", false, out _, "other", atHome: true));
        Assert.NotEqual(old.WalkKey, Assert.Single(_library.Active.Generated.Grounds).WalkKey);
        Assert.NotSame(first.Routes, _library.Active.Routes);
        Assert.Same(old, Assert.Single(first.Generated.Grounds));
        Assert.Contains("No live changes", live.Reload(true)[0], StringComparison.Ordinal);
    }

    [Fact]
    public void A_route_only_update_does_not_replace_the_map_or_change_an_old_route()
    {
        var live = Open();
        live.Reload(false);
        Assert.NotNull(live.ApplyPending(_log, "test", false, out _, atHome: true));
        var first = _library.Active;
        var file = _files[0];
        var travel = file.Travel!.Replace("by-facility-hub-barracks", "alternate-entry", StringComparison.Ordinal);
        _files = [file with { Travel = travel, Proof = GeneratedGrounds.ProofJson(Key, file.Profile!, [], true, true, new Dictionary<string, string>(), [], travelJson: travel) }];
        Assert.Contains("queued", live.Reload(false)[0], StringComparison.Ordinal);
        Assert.NotNull(live.ApplyPending(_log, "test", false, out _, atHome: true));
        Assert.Same(first.Generated.Grounds[0], _library.Active.Generated.Grounds[0]);
        Assert.Equal("alternate-entry", _library.Active.Routes.RoutesFor(Key)[0].Key);
        Assert.Equal("by-facility-hub-barracks", first.Routes.RoutesFor(Key)[0].Key);
    }

    [Fact]
    public void Invalid_or_stale_inputs_cannot_replace_a_working_catalog_or_apply_part_of_the_settings()
    {
        var live = Open();
        live.Reload(false);
        Assert.NotNull(live.ApplyPending(_log, "test", false, out _, atHome: true));
        var first = _library.Active;
        var rules = live.Rules;
        var file = Bundle(" ");
        var proof = JsonNode.Parse(file.Proof!)!;
        proof[GeneratedGrounds.WalkCodeField] = "old";
        _text += "melee_defense_from_level = 42\n";
        foreach (var bad in new[]
        {
            file with { Profile = file.Profile + " " }, file with { Travel = file.Travel + " " },
            file with { Proof = proof.ToJsonString() }, file with { Proof = null }, file with { Proof = "{" },
            file with { Travel = null }, file with { Proof = GeneratedGrounds.ProofJson(Key, file.Profile!, [], true, true, new Dictionary<string, string>(), []) },
        })
        {
            _files = [bad, Bundle(key: "another-1234")];
            Assert.Contains("No changes made", live.Reload(false)[0], StringComparison.Ordinal);
            Assert.Equal(1, live.Revision);
        }

        _files = [file];
        _text += "[Grounds]\nmissing = auto\n";
        Assert.Contains("failed validation", live.Reload(false)[0], StringComparison.Ordinal);
        Assert.Null(live.ApplyPending(_log, "test", false, out _, atHome: true));
        Assert.Same(first, _library.Active);
        Assert.Same(rules, live.Rules);
    }
}
