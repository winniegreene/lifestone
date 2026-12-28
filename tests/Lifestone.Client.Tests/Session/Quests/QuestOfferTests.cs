using System.Text.Json.Nodes;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Tests.Session.Quests;

/// <summary>
/// Which quests a character is given (docs/session.md section 58, "Whom a quest is for"): the war mage's list stands as recorded, the swordsman's leaves out what he cannot do, each with its reason, and a file's <c>for</c> says
/// the rest.
/// </summary>
public sealed class QuestOfferTests
{
    /// <summary>The files of the war mage's list, in its order. A file for another kind of character never joins it.</summary>
    private static readonly string[] Hers =
    [
        "academy-skip", "academy", "aidene-iron-spined-chittick-kill-task", "atlan-wand", "bellas-augmentation-gem", "blood-shreth-kill-task", "blue-aetheria", "burun-history", "chasing-oswald", "diamond-heart-trade",
        "four-stones-of-jojii", "golden-chest", "kleeoh-waterfall-access", "lady-aerfalle-easy", "lubziklan-stolen-goods", "massein-mosswart-kill-task", "menhir-research", "minor-shivering-stone", "minor-smoldering-stone",
        "minor-sparking-stone", "minor-stinging-stone", "monroe-stipend", "nen-ai-pet-drudge", "oorjit-crystalline-wisp-kill-task", "pathwarden", "repaired-shadow-stone", "rothe-tumerok-kill-task", "shield-of-yanshi",
        "tusk-armored", "tusk-crimsonback", "tusk-female", "tusk-goldenback", "tusk-guard", "tusk-liberator", "tusk-male", "tusk-rampager", "tusk-redeemer", "tusk-slave", "tusker-guard-kill-task", "whispering-blade",
        "worcer-heirlooms", "yellow-aetheria", "zahir-elemental-kill-task",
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

    /// <summary>
    /// Whoever offers a quest, keeps things for one or plans for one reads the character's list. The whole catalog is read only where a key, a step count, an item or a place is looked up, or before a file has said who plays.
    /// </summary>
    [Fact]
    public void Only_a_lookup_by_key_item_or_place_reads_the_whole_catalog()
    {
        string[] lookups =
        [
            "Lifestone.Client/RetailUi/Chat/ChatCommands.cs", // a chat line's key; the start refuses a quest that is not the character's
            "Lifestone.Client/Session/Autopilot/AutopilotOptions.cs", // the command line, read before the settings file
            "Lifestone.Client/Session/Autopilot/AutopilotScenario.Ladder.cs", // a rung quest's stamp and a quest's expected seconds, by key
            "Lifestone.Client/Session/Autopilot/AutopilotSettingsFile.cs", // the keys a file may hold
            "Lifestone.Client/Session/Autopilot/Commands/CommandRunner.cs", // an order's key and step count; the order's take refuses a quest that is not the character's
            "Lifestone.Client/Session/Autopilot/Instructions/InstructionKinds.cs",
            "Lifestone.Client/Session/Autopilot/Instructions/ItemSources.cs",
            "Lifestone.Client/Session/Autopilot/Instructions/Kinds/Give.cs",
            "Lifestone.Client/Session/Autopilot/Instructions/Kinds/Use.cs",
            "Lifestone.Client/Session/Autopilot/Instructions/PlaceStands.cs",
            "Lifestone.Client/Session/Mage/CorpseCoinRule.cs", // a quest's item is never left behind or sold
            "Lifestone.Client/Session/Mage/GearReturn.cs",
            "Lifestone.Client/Session/Scenarios/Journey/QuestUseHolds.cs",
            "Lifestone.Client/Session/Scenarios/Journey/ResupplyStation.cs",
            "Lifestone.Mcp/Tools/Catalog.cs",
        ];
        var src = RepositoryFiles.PathOf("src");
        var readers = System.IO.Directory.EnumerateFiles(src, "*.cs", System.IO.SearchOption.AllDirectories)
            .Select(path => (Path: System.IO.Path.GetRelativePath(src, path).Replace('\\', '/'), Text: path))
            .Where(f => !f.Path.Contains("/obj/", StringComparison.Ordinal) && !f.Path.Contains("/.godot/", StringComparison.Ordinal))
            .Where(f => System.IO.File.ReadLines(f.Text).Any(line => line.Contains("QuestCatalog.All", StringComparison.Ordinal) && !line.TrimStart().StartsWith("//", StringComparison.Ordinal)))
            .Select(f => f.Path);
        Assert.Equal(lookups, readers.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// What he is given at a level: the quests of his list whose own level gate and ladder band hold it, by the levels at which that changes. The steps they are made of ask no spell, no caster and no roll of him: he goes, talks, uses,
    /// gives, picks up and fights with his sword.
    /// </summary>
    [Fact]
    public void The_swordsmans_list_by_level()
    {
        var his = QuestCatalog.For(CharacterRole.Fighter).Where(q => q.Downgrades is null).ToList();
        var given = new HashSet<string>();
        var changes = new List<string>();
        for (var level = 1; level <= 126; level++)
        {
            var now = Keys(his.Where(q => q.Level?.Fits(level) != false && q.Ladder?.Fits(level) != false)).ToHashSet();
            var change = now.Except(given).Order(StringComparer.Ordinal).Select(k => "+" + k).Concat(given.Except(now).Order(StringComparer.Ordinal).Select(k => "-" + k)).ToList();
            given = now;
            if (change.Count > 0)
            {
                changes.Add($"{level}: {string.Join(" ", change)}");
            }
        }

        Assert.Equal(HisByLevel, changes);
        Assert.Equal(
            [QuestStepKind.Go, QuestStepKind.Talk, QuestStepKind.Use, QuestStepKind.Give, QuestStepKind.PickUp, QuestStepKind.HuntUntil, QuestStepKind.Kill, QuestStepKind.Buy, QuestStepKind.Combine, QuestStepKind.Apply, QuestStepKind.Recall, QuestStepKind.Confirm, QuestStepKind.Wear],
            his.SelectMany(q => q.Steps).Select(s => s.Kind).Distinct().Order());
        Assert.All(his.SelectMany(q => q.Steps), s => Assert.True(s is { RecipeSkill: null or MageTemplate.Alchemy, Traps: null or { Count: 0 } } && (s.Spell is null || s.Home)));
    }

    private static readonly string[] HisByLevel =
    [
        "1: +academy +academy-skip +blood-shreth-kill-task +four-stones-of-jojii +golden-chest +minor-shivering-stone +minor-sparking-stone +minor-stinging-stone +monroe-stipend +pathwarden +tusk-female +tusker-guard-kill-task",
        "5: +nen-ai-pet-drudge +tusk-male +whispering-blade +worcer-heirlooms",
        "10: -worcer-heirlooms",
        "12: +lubziklan-stolen-goods +tusk-crimsonback",
        "15: +tusk-goldenback",
        "18: -lubziklan-stolen-goods -nen-ai-pet-drudge",
        "20: +tusk-redeemer",
        "21: -four-stones-of-jojii",
        "22: +sword-of-lost-light",
        "25: +tusk-liberator",
        "30: +tusk-slave",
        "35: +massein-mosswart-kill-task",
        "40: +rothe-tumerok-kill-task +tusk-guard",
        "45: +zahir-elemental-kill-task",
        "50: +menhir-research +tusk-armored",
        "53: +aidene-iron-spined-chittick-kill-task",
        "60: +atlan-sword +tusk-rampager -sword-of-lost-light",
        "75: +blue-aetheria +minor-smoldering-stone",
        "80: +kleeoh-waterfall-access +oorjit-crystalline-wisp-kill-task",
        "90: +chasing-oswald",
        "100: +shield-of-yanshi",
        "125: +bellas-augmentation-gem",
        "126: -atlan-sword -minor-smoldering-stone",
    ];

    /// <summary>A quest's file as <see cref="ErrandCompiler"/> writes it, for a test to change.</summary>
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
        Assert.Equal(("it asks for Void Magic and Two Handed Combat, skills that are never trained", "it is made for a character that fights with war spells"), WhyNot(Read(nobody)));
        var back = QuestCatalog.Parse("tusk-female.json", ErrandCompiler.Json(Read(nobody))).For!;
        Assert.Equal((RoleAttack.WarBolt, "Void Magic, Alchemy, Two Handed Combat", "a test"), (back.Attack!.Value, string.Join(", ", back.Skills.Select(id => GameExaminePanel.SkillName((int)id))), back.Source));

        // What the steps and the ladder say themselves needs no key: the made item's skill, a recipe's, a lock's, a quest's own needs_skill.
        var wand = QuestCatalog.Get("atlan-wand");
        Assert.Equal([MageTemplate.WarMagic, MageTemplate.Alchemy], QuestOffer.SkillsOf(wand));
        Assert.Equal([MageTemplate.Lockpick], QuestOffer.SkillsOf(QuestCatalog.Get("lady-aerfalle-easy")));

        // A walk that stops to heal does it by spell (QuestRun.Traps.cs).
        var lady = QuestCatalog.Get("lady-aerfalle-easy");
        Assert.Equal((null, "one of its walks stops for a heal by spell, and no spell is cast in the field"), WhyNot(lady with { Steps = [.. lady.Steps.Where(s => s.Kind != QuestStepKind.Recall)] }));
        Assert.Equal((null, null), WhyNot(lady with { Steps = [.. lady.Steps.Where(s => s.Kind != QuestStepKind.Recall && s.Traps is null)] }));

        // One that stops after a dispel plate casts the buffs again where it stands; one that waits for its mana asks no spell.
        Quest StopsOnlyTo(QuestTrapStop stop) => lady with { Steps = [.. lady.Steps.Where(s => s.Kind != QuestStepKind.Recall).Select(s => s with { Traps = s.Traps?.Where(t => t.Stop == stop).ToList() })] };
        Assert.All(Enum.GetValues<QuestTrapStop>(), stop => Assert.Contains(StopsOnlyTo(stop).Steps, s => s.Traps is { Count: > 0 }));
        Assert.Equal((null, "one of its walks stops to cast the buffs again, and no spell is cast in the field"), WhyNot(StopsOnlyTo(QuestTrapStop.Rebuff)));
        Assert.Equal((null, null), WhyNot(StopsOnlyTo(QuestTrapStop.Mana)));

        Assert.All(new[] { MageTemplate.Alchemy, MageTemplate.Lockpick, MageTemplate.ArcaneLore }, skill => Assert.All(new[] { CharacterRole.WarMage, CharacterRole.Fighter }, role => Assert.True(role.MayTrain(skill))));
        Assert.False(CharacterRole.WarMage.MayTrain(MageTemplate.MeleeDefense));
        Assert.True(CharacterRole.Fighter.MayTrain(MageTemplate.MeleeDefense));
        Assert.All(new[] { CharacterRole.WarMage, CharacterRole.Fighter }, role => Assert.All(Enumerable.Range(1, 60).Select(id => (uint)id).Where(role.MayTrain), skill => Assert.NotEmpty(MageTemplate.SkillName(skill))));
    }

    /// <summary>
    /// The Minor Smoldering Stone is fetched for the wand's quest and the sword's alone. Who is given one of them starts the errand by the ladder's band; to who is given neither, as one of another weapon would be, it is left to
    /// an order and the villa.
    /// </summary>
    [Fact]
    public void An_errand_that_only_fetches_for_a_quest_not_given_is_not_started_by_itself()
    {
        const string Stone = "minor-smoldering-stone";
        const string Why = "no-use: minor-smoldering-stone only fetches the Minor Smoldering Stone, and the swordsman is given no quest that takes it (atlan-sword, atlan-wand)";
        var stone = QuestCatalog.Get(Stone);
        Assert.Equal(["atlan-sword", "atlan-wand"], Keys(QuestOffer.TakersOf(stone, QuestCatalog.All)));
        Assert.Empty(QuestOffer.TakersOf(stone with { Experience = new QuestExperience(100, QuestExperienceKind.Fixed, null, null, "a test") }, QuestCatalog.All)); // run for its own sake
        Assert.All(QuestCatalog.All, q => Assert.Null(QuestCatalog.NoUseFor(q.Key, CharacterRole.WarMage)));
        Assert.All(QuestCatalog.All, q => Assert.Null(QuestCatalog.NoUseFor(q.Key, CharacterRole.Fighter)));

        var otherWeapon = CharacterRole.Fighter with { SpecializedAtCreation = [FighterTemplate.MeleeDefense] };
        Assert.Equal([(Stone, Why)], QuestCatalog.All.Select(q => (q.Key, Why: QuestCatalog.NoUseFor(q.Key, otherWeapon))).Where(q => q.Why is not null).Select(q => (q.Key, q.Why!)));
        foreach (var (role, why) in new[] { (CharacterRole.WarMage, (string?)null), (CharacterRole.Fighter, null), (otherWeapon, Why) })
        {
            Assert.Equal((why, null), (AutopilotQuestPicks.OfSelection(LadderQuestSelection.On, role).Refusal(Stone), AutopilotQuestPicks.OfSelection(LadderQuestSelection.Parse(Stone, QuestCatalog.All, out _)!, role).Refusal(Stone)));
        }

        foreach (var first in new[] { AutopilotSettingsFile.FirstClimber(), AutopilotSettingsFile.FirstSwordsman() })
        {
            var rules = AutopilotGroundRules.Of("a test's file", first);
            Assert.Equal(AutopilotQuestUse.Auto, rules.QuestUse(Stone, 80));
            Assert.Equal((null, null), (rules.QuestRefusal(Stone, QuestTaker.Self, 80), rules.QuestRefusal(Stone, QuestTaker.Order, 80)));
            Assert.Equal((true, true), (AutopilotQuestPicks.OfFile(rules, 80).Selects(stone), AutopilotQuestPicks.OfFile(rules, 80).Keeps(Stone)));
        }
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
