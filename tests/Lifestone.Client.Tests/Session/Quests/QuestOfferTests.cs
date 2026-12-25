using System.Text.Json.Nodes;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Tests.Session.Quests;

/// <summary>
/// Which quests a character is given (docs/session.md section 80, "Whom a quest is for"): the war mage's list stands as recorded, the swordsman's leaves out what he cannot do, each with its reason, and a file's <c>for</c> says
/// the rest.
/// </summary>
public sealed class QuestOfferTests
{
    /// <summary>The files of the war mage's list, in its order. A file for another kind of character never joins it.</summary>
    private static readonly string[] Hers =
    [
        "academy-skip", "academy", "aidene-iron-spined-chittick-kill-task", "atlan-wand", "blood-shreth-kill-task", "burun-history", "diamond-heart-trade", "four-stones-of-jojii", "kleeoh-waterfall-access", "lady-aerfalle-easy",
        "lubziklan-stolen-goods", "massein-mosswart-kill-task", "minor-shivering-stone", "minor-smoldering-stone", "minor-sparking-stone", "minor-stinging-stone", "nen-ai-pet-drudge", "oorjit-crystalline-wisp-kill-task",
        "pathwarden", "repaired-shadow-stone", "rothe-tumerok-kill-task", "shield-of-yanshi", "tusk-armored", "tusk-crimsonback", "tusk-female", "tusk-goldenback", "tusk-guard", "tusk-liberator", "tusk-male", "tusk-rampager",
        "tusk-redeemer", "tusk-slave", "tusker-guard-kill-task", "worcer-heirlooms", "zahir-elemental-kill-task",
    ];

    private static IEnumerable<string> Keys(IEnumerable<Quest> quests) => quests.Select(q => q.Key);

    [Fact]
    public void The_war_mages_list_is_the_recorded_one_and_the_swordsmans_leaves_out_what_he_cannot_do()
    {
        string[] downgrades = [.. Keys(DowngradeSkills.Quests)];
        Assert.Equal([.. Hers, .. downgrades], Keys(QuestCatalog.For(CharacterRole.WarMage)));

        var his = CharacterRole.Fighter;
        const string Recall = "one of its steps is a recall by spell, and no spell is cast in the field";
        Assert.Equal(
            [
                ("atlan-wand", "it asks for War Magic, a skill that is never trained"),
                ("burun-history", Recall),
                ("diamond-heart-trade", Recall),
                ("lady-aerfalle-easy", Recall),
                ("repaired-shadow-stone", Recall),
            ],
            QuestCatalog.NotFor(his).Select(n => (n.Quest.Key, n.Why)));
        Assert.Equal([.. Hers.Except(QuestCatalog.NotFor(his).Select(n => n.Quest.Key)), .. downgrades], Keys(QuestCatalog.For(his)).Where(k => Hers.Contains(k) || downgrades.Contains(k)));
        Assert.All(new[] { CharacterRole.WarMage, his }, role => Assert.Equal(Keys(QuestCatalog.All).Order(StringComparer.Ordinal), Keys(QuestCatalog.For(role)).Concat(QuestCatalog.NotFor(role).Select(n => n.Quest.Key)).Order(StringComparer.Ordinal)));
    }

    /// <summary>A file with no step or ladder of its own to go by: one walk to a place.</summary>
    private static JsonObject File(string key = "tusk-female") => JsonNode.Parse(ErrandCompiler.Json(QuestCatalog.Get(key)))!.AsObject();

    private static Quest Read(JsonObject file, string key = "tusk-female") => QuestCatalog.Parse(key + ".json", file.ToJsonString());

    private static (string? Her, string? His) WhyNot(Quest quest) => (QuestOffer.WhyNot(quest, CharacterRole.WarMage), QuestOffer.WhyNot(quest, CharacterRole.Fighter));

    [Fact]
    public void A_file_names_whom_it_is_for_by_an_attack_or_a_skill_and_the_rest_is_read_from_its_steps()
    {
        Assert.Equal((null, null), WhyNot(Read(File())));

        var swing = File();
        swing["for"] = JsonNode.Parse("""{ "attack": "swing", "source": "a test" }""");
        Assert.Equal(("it is made for a character that fights with a melee weapon", null), WhyNot(Read(swing)));

        var heavy = File();
        heavy["for"] = JsonNode.Parse("""{ "skills": ["Heavy Weapons"], "source": "a test" }""");
        Assert.Equal(("it asks for Heavy Weapons, a skill that is never trained", null), WhyNot(Read(heavy)));

        var nobody = File();
        nobody["for"] = JsonNode.Parse("""{ "attack": "bolt", "skills": ["Void Magic", "Alchemy", "Two Handed Combat"], "source": "a test" }""");
        Assert.Equal(("it asks for Void Magic and Two Handed Combat, a skill that is never trained", "it is made for a character that fights with war spells"), WhyNot(Read(nobody)));
        var back = QuestCatalog.Parse("tusk-female.json", ErrandCompiler.Json(Read(nobody))).For!;
        Assert.Equal((RoleAttack.WarBolt, "Void Magic, Alchemy, Two Handed Combat", "a test"), (back.Attack!.Value, string.Join(", ", back.Skills.Select(id => GameExaminePanel.SkillName((int)id))), back.Source));

        // What the steps and the ladder say themselves needs no key: the made item's skill, a recipe's, a lock's, a quest's own needs_skill.
        var wand = QuestCatalog.Get("atlan-wand");
        Assert.Equal([MageTemplate.WarMagic, MageTemplate.Alchemy], QuestOffer.SkillsOf(wand));
        Assert.Equal([MageTemplate.Lockpick], QuestOffer.SkillsOf(QuestCatalog.Get("lady-aerfalle-easy")));
        Assert.All(new[] { MageTemplate.Alchemy, MageTemplate.Lockpick, MageTemplate.ArcaneLore }, skill => Assert.All(new[] { CharacterRole.WarMage, CharacterRole.Fighter }, role => Assert.True(role.MayTrain(skill))));
        Assert.False(CharacterRole.WarMage.MayTrain(MageTemplate.MeleeDefense));
        Assert.True(CharacterRole.Fighter.MayTrain(MageTemplate.MeleeDefense));
    }

    [Theory]
    [InlineData("""{ "skill": 44, "base": 325 }""", 44, 325, null)]
    [InlineData("""{ "level": 60 }""", 0, 0, 60)]
    [InlineData("""{ "skill": 44, "base": 325, "level": 60 }""", 44, 325, 60)]
    public void A_wield_rule_asks_a_base_skill_a_level_or_both_and_reads_back_from_its_written_file(string wield, uint skill, uint raw, int? level)
    {
        var file = File();
        file["ladder"] = JsonNode.Parse("""{ "from_level": 60, "before_level": 126, "once": true }""");
        file["ladder"]!["wield"] = JsonNode.Parse(wield);
        file["ladder"]!["wield"]!["wcid"] = 46091;
        var quest = Read(file);
        var expected = new QuestWield(46091, skill, raw) { Level = level };
        Assert.Equal(expected, quest.Ladder!.Wield);
        Assert.Equal(expected, QuestCatalog.Parse("tusk-female.json", ErrandCompiler.Json(quest)).Ladder!.Wield);
    }

    [Theory]
    [InlineData("for", """{ "source": "a test" }""", "$.for")]
    [InlineData("for", """{ "attack": "fists", "source": "a test" }""", "$.for.attack")]
    [InlineData("for", """{ "skills": [], "source": "a test" }""", "$.for.skills")]
    [InlineData("for", """{ "skills": ["Swords"], "source": "a test" }""", "$.for.skills[0]")]
    [InlineData("for", """{ "attack": "swing" }""", "$.for.source")]
    [InlineData("for", """{ "attack": "swing", "name": "someone", "source": "a test" }""", "$.for.name")]
    [InlineData("wield", """{ "wcid": 46091 }""", "$.ladder.wield.skill")]
    [InlineData("wield", """{ "wcid": 46091, "skill": 44 }""", "$.ladder.wield.base")]
    [InlineData("wield", """{ "wcid": 46091, "level": 0 }""", "$.ladder.wield.level")]
    [InlineData("wield", """{ "wcid": 46091, "base": 325, "level": 60 }""", "$.ladder.wield.base")]
    public void The_loader_refuses_a_bad_for_or_wield_by_path(string key, string value, string path)
    {
        var file = File();
        if (key == "wield")
        {
            file["ladder"] = JsonNode.Parse("""{ "from_level": 60, "before_level": 126, "once": true }""");
            file["ladder"]!["wield"] = JsonNode.Parse(value);
        }
        else
        {
            file[key] = JsonNode.Parse(value);
        }

        Assert.Contains(path + " ", Assert.Throws<QuestFileException>(() => Read(file)).Message, StringComparison.Ordinal);
    }
}
