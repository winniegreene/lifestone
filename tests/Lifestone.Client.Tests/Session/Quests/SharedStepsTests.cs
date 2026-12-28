using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Tests.Session.Quests;

/// <summary>What two quest files share: an entry of <c>steps</c> that stands for a run of another file's steps, and a recall that is only the way home (docs/session.md section 58).</summary>
public sealed class SharedStepsTests
{
    private const string Shares = """{ "steps_of": "atlan-wand", "from_step": 5, "to_step": 8 }""";

    private static JsonObject File() => JsonNode.Parse(ErrandCompiler.Json(QuestCatalog.Get("tusk-female")))!.AsObject();

    private static Quest Read(JsonObject file) => QuestCatalog.Parse("tusk-female.json", file.ToJsonString());

    [Fact]
    public void An_entry_stands_for_the_other_files_steps_and_each_step_has_its_own_number()
    {
        var file = File();
        var own = file["steps"]!.AsArray().Count;
        file["steps"]!.AsArray().Insert(0, JsonNode.Parse(Shares));
        file["steps"]!.AsArray().Add(JsonNode.Parse("""{ "steps_of": "atlan-wand", "from_step": 25, "to_step": 25 }"""));
        var (quest, wand, alone) = (Read(file), QuestCatalog.Get("atlan-wand"), QuestCatalog.Get("tusk-female"));

        Assert.Equal(4 + own + 1, quest.Steps.Count);
        Assert.Equal(Enumerable.Range(0, quest.Steps.Count), quest.Steps.Select(s => s.Index));
        Assert.Equal(wand.Steps.Skip(5).Take(4).Append(wand.Steps[25]).Select(AtZero), quest.Steps.Take(4).Append(quest.Steps[^1]).Select(AtZero));
        Assert.Equal(alone.Steps.Select(AtZero), quest.Steps.Skip(4).Take(own).Select(AtZero));

        static string AtZero(QuestStep step) => ErrandCompiler.Json(QuestCatalog.Get("tusk-female") with { Steps = [step with { Index = 0 }] });
    }

    [Theory]
    [InlineData("""{ "steps_of": "atlan-wond", "from_step": 5, "to_step": 8 }""", "$.steps[0].steps_of")]
    [InlineData("""{ "steps_of": 7, "from_step": 5, "to_step": 8 }""", "$.steps[0].steps_of")]
    [InlineData("""{ "steps_of": "atlan-wand", "to_step": 8 }""", "$.steps[0].from_step")]
    [InlineData("""{ "steps_of": "atlan-wand", "from_step": 26, "to_step": 26 }""", "$.steps[0].from_step")]
    [InlineData("""{ "steps_of": "atlan-wand", "from_step": 5, "to_step": 4 }""", "$.steps[0].to_step")]
    [InlineData("""{ "steps_of": "atlan-wand", "from_step": 5, "to_step": 26 }""", "$.steps[0].to_step")]
    [InlineData("""{ "steps_of": "atlan-wand", "from_step": 5, "to_step": 8, "kind": "go" }""", "$.steps[0].kind")]
    public void A_bad_entry_is_refused_by_its_path(string entry, string path)
    {
        var file = File();
        file["steps"]!.AsArray().Insert(0, JsonNode.Parse(entry));

        Assert.Contains(path + " ", Assert.Throws<QuestFileException>(() => Read(file)).Message, StringComparison.Ordinal);
    }

    /// <summary>What the wand's and the sword's files share is cited from the wand's, which writes it: where the item of each of its steps comes from, and where whom it is used on stands.</summary>
    [Fact]
    public void What_two_files_share_is_cited_where_it_is_written()
    {
        var steps = QuestCatalog.Get("atlan-wand").Steps;
        var cited = steps.Select(s => s.Item?.Wcid).OfType<uint>().Select(w => ItemSources.Of(w, "quest", out var refusal)?.Source ?? refusal!.Detail)
            .Concat(PlaceStands.Targets.Where(t => steps.Any(s => s.Target?.Wcid == t.Wcid)).Select(t => t.Source)).ToList();

        Assert.Contains(cited, c => c.Contains("atlan-wand", StringComparison.Ordinal));
        Assert.DoesNotContain(cited, c => c.Contains("atlan-sword", StringComparison.Ordinal));
    }

    /// <summary>A recall that is only the way home asks no spell of who goes home by command; any other recall does, and so does each of them of who casts it.</summary>
    [Fact]
    public void Only_a_way_home_goes_by_command()
    {
        var homes = QuestCatalog.Get("atlan-wand").Steps.Where(s => s.Kind == QuestStepKind.Recall).ToList();
        Assert.Equal(2, homes.Count);
        Assert.All(homes, s => Assert.Equal((true, true, false), (s.Home, s.GoesByCommand(CharacterRole.Fighter), s.GoesByCommand(CharacterRole.WarMage))));
        Assert.All(homes, s => Assert.False((s with { Home = false }).GoesByCommand(CharacterRole.Fighter)));

        var file = File();
        file["steps"]!.AsArray().Insert(0, JsonNode.Parse(Shares));
        var walk = Read(file) with { For = null };
        Assert.Equal((null, null), (QuestOffer.WhyNot(walk, CharacterRole.WarMage), QuestOffer.WhyNot(walk, CharacterRole.Fighter)));
        var cast = walk with { Steps = [.. walk.Steps.Select(s => s with { Home = false })] };
        Assert.Equal((null, "one of its steps is a recall by spell, and no spell is cast in the field"), (QuestOffer.WhyNot(cast, CharacterRole.WarMage), QuestOffer.WhyNot(cast, CharacterRole.Fighter)));
    }

    [Theory]
    [InlineData(0, "home", "true", "$.steps[0].home")] // a go step
    [InlineData(5, "home", "false", "$.steps[5].home")]
    [InlineData(5, "home", "\"yes\"", "$.steps[5].home")]
    [InlineData(5, "spell", "2645", "$.steps[5].home")] // the Portal Recall goes to the last portal
    public void A_way_home_is_Lifestone_Recall_and_says_only_true(int step, string field, string value, string path)
    {
        var file = JsonNode.Parse(ErrandCompiler.Json(QuestCatalog.Get("atlan-wand")))!.AsObject();
        Assert.True(QuestCatalog.Parse("atlan-wand.json", file.ToJsonString()).Steps[5].Home); // the writer keeps the field
        file["steps"]![step]![field] = JsonNode.Parse(value);

        Assert.Contains(path + " ", Assert.Throws<QuestFileException>(() => QuestCatalog.Parse("atlan-wand.json", file.ToJsonString())).Message, StringComparison.Ordinal);
    }
}
