using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Tests.Repository;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Scenarios;

/// <summary>A character file grown to another level (docs/character-file.md, "Growing a file"), on the retail tables. The source is made by hand: a swordsman as his creation leaves him, in six pieces of plate and with a shield.</summary>
public sealed class DoraGrowDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private static readonly uint[] Columns = [FighterTemplate.HeavyWeapons, FighterTemplate.MeleeDefense, FighterTemplate.Shield, FighterTemplate.Healing, FighterTemplate.ItemEnchantment, FighterTemplate.LifeMagic, FighterTemplate.CreatureEnchantment];

    private static readonly uint[] AttributeOrder = [MageTemplate.Strength, MageTemplate.Endurance, MageTemplate.Coordination, MageTemplate.Quickness, MageTemplate.Focus, MageTemplate.Self];

    /// <summary>The Item Enchantment spells of his creation (<c>starterGear.json</c>).</summary>
    private static readonly IReadOnlyList<uint> CreationSpells = [35, 49, 51, 1511];

    private static AutopilotSettings Swordsman => AutopilotSettingsFile.FirstSwordsman();

    private DoraGrow Grown(int level, int pieces = PiecesWorn) =>
        DoraGrow.Of(fixture.Dats, Swordsman, DoraCopySheet.Parse(SourceFile(Policies.Swordsman(), CreationSpells, morePieces: Math.Max(0, pieces - PiecesWorn))), level);

    /// <summary>The worn pieces of the source an armour line is charged for: five of plate and the shield. Its tunic is not enchantable.</summary>
    private const int PiecesWorn = 6;

    /// <summary>A character of level 6 as its creation left it: the ranks ACE gives free and nothing spent.</summary>
    private string SourceFile(CharacterPolicy policy, IReadOnlyList<uint> spells, IReadOnlyList<uint>? trainedLater = null, int morePieces = 0, bool buffBot = true, string? playsAs = null)
    {
        var creation = ClimberCreateScenario.PlanOf(policy.Role, fixture.Dats, buffBot);
        var intent = MageTemplate.ClimberCreationIntent("Source", HeadlessCharacter.RetailSkillClasses(fixture.Dats), creation, policy);
        var free = XpTableData.Load(fixture.Dats).TrainedSkillXpList[SpendSplit.CreationRanks];
        object Attribute(uint id, uint init) => new { id, init, ranks = 0, spent = 0 };
        object Skill(uint id, uint cls) => cls switch
        {
            HeadlessCharacter.SpecializedSkill => new { id, @class = cls, init = 10, ranks = 0, spent = 0u },
            HeadlessCharacter.TrainedSkill => new { id, @class = cls, init = 0, ranks = SpendSplit.CreationRanks, spent = free },
            _ => trainedLater?.Contains(id) == true ? new { id, @class = HeadlessCharacter.TrainedSkill, init = 0, ranks = 0, spent = 0u } : new { id, @class = cls, init = 0, ranks = 0, spent = 0u },
        };
        object Worn(uint guid, uint wcid, int type, string name, uint slot, params (string Row, string Value)[] rows) => new
        {
            guid, wcid, type, name, where = "worn", container = 0, slot, pack = false, order = 0, enchantments = 0, positions = 0, spells = Array.Empty<string>(),
            rows = rows.ToDictionary(r => r.Row, r => r.Value),
        };
        return JsonSerializer.Serialize(new
        {
            format = DoraCopySheet.FileFormat,
            version = DoraCopySheet.FileVersion,
            saved = "2026-01-01T00:00:00Z",
            source = new { name = "Source", guid = 0x50000123, level = 6, commit = "abc", playsAs },
            notCarried = Array.Empty<string>(),
            sheet = new
            {
                level = 6, totalXp = 23_500, availableXp = 23_500, skillCredits = 9,
                attributes = new[] { Attribute(1, intent.Strength), Attribute(2, intent.Endurance), Attribute(3, intent.Quickness), Attribute(4, intent.Coordination), Attribute(5, intent.Focus), Attribute(6, intent.Self) },
                vitals = new[] { Attribute(1, 0), Attribute(3, 0), Attribute(5, 0) },
                skills = intent.SkillAdvancementClasses.Select((c, id) => (Id: (uint)id, Class: c)).Where(s => s.Class > 0).Select(s => Skill(s.Id, s.Class)).ToArray(),
                spells,
                augmentations = new Dictionary<string, long> { ["int 326"] = 1 },
            },
            items = Enumerable.Range(0, morePieces).Select(i => Worn(100u + (uint)i, 1000, 2, "Piece", 0, ("int 5", "0"))).Concat(new[]
            {
                Worn(1, 33597, 2, "Hauberk", 0x1E00, ("int 5", "1000")), Worn(2, 33601, 2, "Leggings", 0x6000, ("int 5", "900")), Worn(3, 33607, 2, "Helm", 0x1, ("int 5", "300")), Worn(4, 33606, 2, "Gauntlets", 0x20, ("int 5", "300")),
                Worn(5, 33605, 2, "Sollerets", 0x100, ("int 5", "300")), Worn(6, 134, 2, "Tunic", 0xE, ("int 5", "50"), ("int 36", "9999")), Worn(7, 93, 1, "Round Shield", 0x200000, ("int 5", "400"), ("int 51", "4")),
            }),
        });
    }

    /// <summary>
    /// The sheet of a grown file beside the character that spent at every level under the same round (<see cref="SpendClimb"/>, the harness of <see cref="SwordsmanSpendTests"/>), charged for as many pieces. The level, the experience, the
    /// trained skills and the credits are the same. The ranks are a few apart, for two reasons: the live spend holds a stat to 10% of one level's experience, banks what waits and gives what the caps leave to Heavy Weapons and Melee
    /// Defense; and it gives the every-skill floor to no skill that has spent over it, where the growth adds the floor to each share.
    /// </summary>
    [RequiresDatsFact]
    public void A_file_grown_to_a_level_has_the_sheet_he_climbs_to()
    {
        var skills = SkillTableData.Load(fixture.Dats);
        string Row(string what, PlayerQualities q, int level, long earned, long unspent) => string.Create(CultureInfo.InvariantCulture,
            $"{what} | {level,2} | {earned,10:N0} | {string.Join(' ', AttributeOrder.Select(id => $"{q.Attributes[id].Start + q.Attributes[id].Ranks,3}"))} | {q.Vitals[MageTemplate.MaxHealth].Ranks,3} | {string.Join(' ', Columns.Select(id => q.Skills[id].AdvancementClass < HeadlessCharacter.TrainedSkill ? "  -" : skills.TryGetSkill(id, out var s) && SkillRules.TryBase(q, id, s.Formula, s.MinLevel, out var v) ? $"{v,3}" : "  ?"))} | {unspent:N0}");
        var climb = new SpendClimb(fixture.Dats, Policies.Swordsman(), BuffBotWire.Sword, trips: true);
        output.WriteLine("sheet | level | earned | Str End Coo Qui Foc Self | Max Health | " + string.Join(", ", Columns.Select(MageTemplate.SkillName)) + " | unspent");
        foreach (var level in new[] { 6, 12, 20, 30, 40 })
        {
            var asWorn = Grown(level);
            var grown = Grown(level, pieces: SpendClimb.Pieces(level));
            climb.To(level);
            var q = climb.Qualities;
            output.WriteLine(Row("grown", DoraCopy.QualitiesOf(asWorn.Sheet), level, asWorn.Sheet.TotalXp, asWorn.Sheet.AvailableXp));
            output.WriteLine(Row(string.Create(CultureInfo.InvariantCulture, $"  in {SpendClimb.Pieces(level)} pieces"), DoraCopy.QualitiesOf(grown.Sheet), level, grown.Sheet.TotalXp, grown.Sheet.AvailableXp));
            output.WriteLine(Row("climbed", q, level, q.TotalExperience, q.AvailableExperience));

            var sheet = grown.Sheet;
            Assert.Equal((level, q.TotalExperience, q.Ints[PlayerQualities.AvailableSkillCreditsProperty]), (sheet.Level, sheet.TotalXp, sheet.SkillCredits));
            Assert.Equal((long)grown.Growth.Plan.Remainder, sheet.AvailableXp);
            Assert.All(sheet.Attributes, a => Assert.InRange(a.Ranks - (int)q.Attributes[a.Id].Ranks, -2, 2));
            Assert.InRange(sheet.Vitals.Single(v => v.Id == MageTemplate.MaxHealth).Ranks - (int)q.Vitals[MageTemplate.MaxHealth].Ranks, 0, 2);
            Assert.All(sheet.Skills, s => Assert.Equal(q.Skills[s.Id].AdvancementClass, s.Class));
            Assert.All(sheet.Skills, s => Assert.InRange(s.Ranks - q.Skills[s.Id].Ranks, -4, 6));
        }
    }

    /// <summary>A grown file is the source's with another sheet: what it holds stays, its text says it was grown and from what, and it is a file the load takes, whose plan is the grown sheet's.</summary>
    [RequiresDatsFact]
    public void A_grown_file_says_so_keeps_every_item_and_is_loaded_as_it_stands()
    {
        var json = SourceFile(Policies.Swordsman(), CreationSpells);
        var grown = DoraGrow.Of(fixture.Dats, Swordsman, DoraCopySheet.Parse(json), 30);
        var text = grown.Json(json, "Source.json");
        using var before = JsonDocument.Parse(json);
        using var after = JsonDocument.Parse(text);
        Assert.Equal(before.RootElement.GetProperty("items").GetRawText(), JsonSerializer.Serialize(after.RootElement.GetProperty("items")));
        Assert.Equal(before.RootElement.GetProperty("saved").GetString(), after.RootElement.GetProperty("saved").GetString());
        Assert.Equal("fighter", after.RootElement.GetProperty("source").GetProperty(DoraGrow.PlaysAs).GetString());
        var block = after.RootElement.GetProperty(DoraGrow.Block);
        Assert.Equal("grown offline, not saved from a live character: Source of level 6 (saved 2026-01-01T00:00:00Z, Source.json) as the swordsman's plan has it at level 30 under the buff bot's sword round", block.GetProperty("text").GetString());
        Assert.Equal("sword", block.GetProperty("buffBotRound").GetString());

        var read = DoraCopySheet.Parse(text);
        Assert.Equal((30, grown.Sheet.TotalXp, grown.Sheet.AvailableXp, grown.Sheet.SkillCredits), (read.Level, read.TotalXp, read.AvailableXp, read.SkillCredits));
        Assert.Equal(grown.Sheet.Attributes, read.Attributes);
        Assert.Equal(grown.Sheet.Vitals, read.Vitals);
        Assert.Equal(grown.Sheet.Skills, read.Skills);
        var order = DoraOrder.Of(fixture.Dats, Policies.Swordsman(), 30, copy: read with { CreatedWithBuffBot = true });
        Assert.Equal("tusker-abode", order.Ground.Key);
        Assert.Equal(grown.Sheet.Spells, order.Plan.Spells);
        Assert.Equal(grown.Growth.Trained.Order(), order.Plan.Train.Select(t => t.Skill).Order());
        Assert.Equal(7, order.Plan.Built.Count);

        // What --dora-plan prints: his creation, the sheet the file ends with, his spells by name, what he wears by slot, and the ground of the level.
        var lines = order.Lines(fixture.Dats);
        Assert.Equal("kind: the swordsman (plays_as = fighter), on the ladder 'fighter'", lines[0]);
        Assert.Contains("specialised Melee Defense, Heavy Weapons; trained ", lines[1], StringComparison.Ordinal);
        Assert.Contains(lines, l => l.StartsWith("experience: level 30, 5,834,900 earned", StringComparison.Ordinal) && l.EndsWith("trains Creature Enchantment (8 credits), Life Magic (12 credits)", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("skills (ranks): ", StringComparison.Ordinal) && l.Contains("Heavy Weapons 237 (111)", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("spells: ", StringComparison.Ordinal) && l.Contains("Impenetrability IV", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("worn: ", StringComparison.Ordinal) && l.Contains("Round Shield (93 at 0x200000)", StringComparison.Ordinal));
        Assert.Contains("ground: 'tusker-abode'; bound at the lifestone of " + order.Ground.Home.Town, lines);
    }

    /// <summary>The spells are the creation's and the learn plan's, each from the level the plan calls a trip for it, and no more: what the source learned past the level is left out by name.</summary>
    [RequiresDatsFact]
    public void The_spells_are_the_learn_plans_by_the_level_and_no_more()
    {
        const uint ImpenetrabilityII = 1482, ImpenetrabilityIII = 1483, ImpenetrabilityIV = 1484; // scriveners.json, the line Impenetrability
        var six = Grown(6);
        Assert.Equal([.. CreationSpells.Append(ImpenetrabilityII).Append(1512u).Order()], six.Sheet.Spells);
        Assert.Empty(six.Dropped);
        var forty = Grown(40);
        Assert.All(new[] { (ImpenetrabilityII, 5), (ImpenetrabilityIII, 18), (ImpenetrabilityIV, 27) }, l => Assert.Contains(l, forty.Learned));
        Assert.Equal(forty.Learned.Count, forty.Learned.DistinctBy(l => l.Spell).Count());
        Assert.Equal(CreationSpells.Count + forty.Learned.Count, forty.Sheet.Spells.Count);

        var ahead = DoraGrow.Of(fixture.Dats, Swordsman, DoraCopySheet.Parse(SourceFile(Policies.Swordsman(), [.. CreationSpells, ImpenetrabilityIV])), 6);
        Assert.Equal([ImpenetrabilityIV], ahead.Dropped);
        Assert.Equal(six.Sheet.Spells, ahead.Sheet.Spells);
    }

    /// <summary>A war mage's file grows by her own plan: the credits of her order, no rank a swordsman's shares would buy, and the free ranks of her creation at least.</summary>
    [RequiresDatsFact]
    public void A_mages_file_grows_by_her_plan()
    {
        var grown = DoraGrow.Of(fixture.Dats, AutopilotSettingsFile.FirstClimber(), DoraCopySheet.Parse(SourceFile(Policies.Climber(), [27, 86, 28, 64, 58, 75, 92, 23, 24, 5, 6, 25])), 20);
        Assert.Equal([MageTemplate.ManaConversion, MageTemplate.ItemEnchantment], grown.Growth.Trained.Order()); // the buff bot's order, which her file has on
        var skills = grown.Sheet.Skills.ToDictionary(s => s.Id);
        Assert.Equal((HeadlessCharacter.SpecializedSkill, 10u, grown.Growth.RanksOf(MageStatKind.Skill, MageTemplate.WarMagic)), (skills[MageTemplate.WarMagic].Class, skills[MageTemplate.WarMagic].Init, skills[MageTemplate.WarMagic].Ranks));
        Assert.Equal(SpendSplit.CreationRanks, skills[MageTemplate.Jump].Ranks);
        Assert.True(skills[FighterTemplate.HeavyWeapons].Class < HeadlessCharacter.TrainedSkill);
        var free = XpTableData.Load(fixture.Dats).TrainedSkillXpList[SpendSplit.CreationRanks] * (long)MageTemplate.CreationTrained.Count; // what her creation pays for is specialised, with no free rank
        Assert.Equal(grown.Sheet.TotalXp + free, grown.Sheet.AvailableXp + grown.Sheet.Attributes.Concat(grown.Sheet.Vitals).Concat(grown.Sheet.Skills).Sum(s => (long)s.Spent));
        Assert.Contains("the war mage's plan", grown.Text("x.json"), StringComparison.Ordinal);
    }

    /// <summary>
    /// The launcher's plan of a file (<c>tools/dora.ps1 -FromFile -Plan</c>) starts nothing and says the file's kind in the settings it would write: a swordsman's file names his, a file that names none is a war mage's. The sources have no
    /// settings file, so neither asks the buff bot. The built host prints the whole plan, or refuses by name; a host that is not this tree's is not asked, and the launcher says so.
    /// </summary>
    [RequiresDatsFact]
    public void The_launchers_plan_of_a_file_is_its_kinds_and_starts_nothing()
    {
        var folder = Directory.CreateTempSubdirectory("lifestone-dora-file-").FullName;
        try
        {
            (int ExitCode, string Output) Plan(string json, params string[] more)
            {
                var path = Path.Combine(folder, "file.json");
                File.WriteAllText(path, json);
                return DoraScriptTests.Pwsh(["-File", RepositoryFiles.PathOf("tools", "dora.ps1"), "-FromFile", path, "-Tag", "plan-of-a-file", "-Plan", .. more]);
            }

            var json = SourceFile(Policies.Swordsman(), CreationSpells);
            var his = Plan(DoraGrow.Of(fixture.Dats, Swordsman, DoraCopySheet.Parse(json), 30).Json(json, "Source.json"), "-Hunt", "tusker-abode");
            output.WriteLine(his.Output);
            Assert.Equal(0, his.ExitCode);
            Assert.Contains("[Settings] plays_as = fighter (as Source's character file has it)", his.Output, StringComparison.Ordinal);
            Assert.Contains("grown offline, not saved from a live character: Source of level 6", his.Output, StringComparison.Ordinal);
            Assert.Contains("--scenario=dora-build --account=dora --dora-level=30 --record-session=cache/dora/plan-of-a-file/sessions --dora-file=cache/dora/plan-of-a-file/character.json --fresh-character --settings-file=", his.Output, StringComparison.Ordinal);
            Assert.Contains("--autopilot-buff-bot=off", his.Output, StringComparison.Ordinal);
            Assert.Contains("-Plan: nothing was started", his.Output, StringComparison.Ordinal);
            Assert.False(Directory.Exists(RepositoryFiles.PathOf("cache", "dora", "plan-of-a-file")));

            var hers = Plan(SourceFile(Policies.Climber(), [27, 86, 28, 64], buffBot: false));
            Assert.Equal(0, hers.ExitCode);
            Assert.Contains("[Settings] plays_as = climber (her template's: Source names none)", hers.Output, StringComparison.Ordinal);
            if (his.Output.Contains("host: its plan of the file is not printed: stale-build", StringComparison.Ordinal))
            {
                return;
            }

            Assert.Contains("host: plan: kind: the swordsman (plays_as = fighter), on the ladder 'fighter'", his.Output, StringComparison.Ordinal);
            Assert.Contains("host: plan: ground: 'tusker-abode'", his.Output, StringComparison.Ordinal);
            Assert.Contains("host: plan: kind: the war mage (plays_as = climber)", hers.Output, StringComparison.Ordinal);
            var unnamed = Plan(json); // a swordsman's file that names no kind, with no settings file of his: a war mage cannot be created as he was
            Assert.Equal(1, unnamed.ExitCode);
            Assert.Contains("TODO(dora-copy-specialise): Source has Melee Defense specialised, and her creation does not specialise it", unnamed.Output, StringComparison.Ordinal);
            Assert.Contains("REFUSED: the host refuses the file (exit code 2)", unnamed.Output, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary><c>tools/character-file.ps1 grow</c> end to end: the new file is the host's, of the kind the source names, and the source is not changed. A host that is not this tree's is refused by name before anything is written.</summary>
    [RequiresDatsFact]
    public void The_script_grows_a_file_by_its_sources_kind()
    {
        var folder = Directory.CreateTempSubdirectory("lifestone-grow-").FullName;
        try
        {
            var (source, grown) = (Path.Combine(folder, "Source.json"), Path.Combine(folder, "Source-12.json"));
            var json = SourceFile(Policies.Swordsman(), CreationSpells, playsAs: "fighter");
            File.WriteAllText(source, json);
            (int ExitCode, string Output) Grow(params string[] more) => DoraScriptTests.Pwsh(["-File", RepositoryFiles.PathOf("tools", "character-file.ps1"), "grow", .. more]);
            Assert.Contains("REFUSED: grow needs -File <file> and -Level <level>", Grow("-File", source).Output, StringComparison.Ordinal);
            var ran = Grow("-File", source, "-Level", "12", "-Out", grown);
            output.WriteLine(ran.Output);
            if (ran.Output.Contains("REFUSED: stale-build", StringComparison.Ordinal))
            {
                Assert.False(File.Exists(grown));
                return;
            }

            Assert.Equal(0, ran.ExitCode);
            Assert.Equal(json, File.ReadAllText(source));
            var read = DoraCopySheet.Parse(File.ReadAllText(grown));
            Assert.Equal((12, 7), (read.Level, read.Items.Count));
            using var after = JsonDocument.Parse(File.ReadAllText(grown));
            Assert.Equal("grown offline, not saved from a live character: Source of level 6 (saved 2026-01-01T00:00:00Z, Source.json) as the swordsman's plan has it at level 12 with no buff bot", after.RootElement.GetProperty(DoraGrow.Block).GetProperty("text").GetString());
            Assert.Contains("exists; a grow never overwrites a file", Grow("-File", source, "-Level", "12", "-Out", grown).Output, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>What a growth is refused for, by name.</summary>
    [RequiresDatsFact]
    public void A_growth_is_refused_by_name()
    {
        string Refusal(int level, string file) => Assert.Throws<ArgumentException>(() => DoraGrow.Of(fixture.Dats, Swordsman, DoraCopySheet.Parse(file), level)).Message;
        var plain = SourceFile(Policies.Swordsman(), CreationSpells);
        Assert.Equal("level 0 is outside the swordsman's ladder, which covers 1 to 126", Refusal(0, plain));
        Assert.Equal("level 127 is outside the swordsman's ladder, which covers 1 to 126", Refusal(127, plain));
        Assert.Equal("level 8 is under Source's trained skills: the swordsman's credits train Life Magic from level 9 on", Refusal(8, SourceFile(Policies.Swordsman(), CreationSpells, trainedLater: [FighterTemplate.LifeMagic])));
        Assert.Equal("TODO(dora-grow-skill): Source has War Magic trained, and the swordsman's plan never trains it", Refusal(40, SourceFile(Policies.Swordsman(), CreationSpells, trainedLater: [MageTemplate.WarMagic])));
        Assert.StartsWith("TODO(dora-copy-specialise): Source has Healing specialised", Refusal(40, plain.Replace("\"id\":21,\"class\":2", "\"id\":21,\"class\":3", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.Contains("her creation specialises Melee Defense", Assert.Throws<ArgumentException>(() => DoraGrow.Of(fixture.Dats, Swordsman, DoraCopySheet.Parse(SourceFile(Policies.Climber(), [])), 20)).Message, StringComparison.Ordinal);
    }
}
