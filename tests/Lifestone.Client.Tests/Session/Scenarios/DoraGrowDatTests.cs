using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Tests.Repository;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Scenarios;

/// <summary>A character file grown to another level (docs/character-file.md, "Growing a file"), on the retail tables. The source is made by hand: a swordsman with nothing spent yet, in the outfit he wears from his first town on.</summary>
public sealed class DoraGrowDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private static readonly uint[] Columns = [FighterTemplate.HeavyWeapons, FighterTemplate.MeleeDefense, FighterTemplate.Shield, FighterTemplate.Healing, FighterTemplate.ItemEnchantment, FighterTemplate.LifeMagic, FighterTemplate.CreatureEnchantment];

    private static readonly uint[] AttributeOrder = [MageTemplate.Strength, MageTemplate.Endurance, MageTemplate.Coordination, MageTemplate.Quickness, MageTemplate.Focus, MageTemplate.Self];

    /// <summary>The Item Enchantment spells of his creation (<c>starterGear.json</c>).</summary>
    private static readonly IReadOnlyList<uint> CreationSpells = [35, 49, 51, 1511];

    private static AutopilotSettings Swordsman => AutopilotSettingsFile.FirstSwordsman();

    private DoraGrow Grown(int level) => DoraGrow.Of(fixture.Dats, Swordsman, DoraCopySheet.Parse(SourceFile(Policies.Swordsman(), CreationSpells)), level);

    /// <summary>The worn pieces of the source an armour line is charged for: every one but the trinket, which is no Clothing (Creature_Magic.cs:23-32 @95ef426d), and the shield, which lies in the pack as he casts.</summary>
    private const int PiecesWorn = 7;

    /// <summary>
    /// A character of level 6 as its creation left it: the ranks ACE gives free and nothing spent. It wears what a swordsman does from his first town on, with the world's rows the growth reads (SELECT PropertyInt 5, 36 and 51 of the nine
    /// weenies: none has 36).
    /// </summary>
    private string SourceFile(CharacterPolicy policy, IReadOnlyList<uint> spells, IReadOnlyList<uint>? trainedLater = null, bool buffBot = true, string? playsAs = null)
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
            items = new[]
            {
                Worn(1, 33597, 2, "Pathwarden Plate Hauberk", 0x1E00, ("int 5", "2500")), Worn(2, 33601, 2, "Pathwarden Plate Leggings", 0x6000, ("int 5", "2000")), Worn(3, 33607, 2, "Pathwarden Helm", 0x1, ("int 5", "600")),
                Worn(4, 33606, 2, "Pathwarden Gauntlets", 0x20, ("int 5", "900")), Worn(5, 33605, 2, "Pathwarden Sollerets", 0x100, ("int 5", "540")), Worn(6, 134, 2, "Tunic", 0xE, ("int 5", "57")),
                Worn(7, 2599, 2, "Trousers", 0xC4, ("int 5", "135")), Worn(8, 93, 1, "Round Shield", 0x200000, ("int 5", "690"), ("int 51", "4")), Worn(9, 41513, 1, "Pathwarden Trinket", 0x4000000, ("int 5", "60")),
            },
        });
    }

    /// <summary>
    /// The scripts run the headless host in place and refuse one that is not this tree's (tools/lib/BuildStamp.psm1). What is left of the test would then prove nothing, so it fails with the refusal, which names the command that builds
    /// the host.
    /// </summary>
    private static void NeedsThisTreesHost(string output, string before, string? notWritten = null)
    {
        if (output.IndexOf(before + "stale-build", StringComparison.Ordinal) is var at and >= 0)
        {
            Assert.False(File.Exists(notWritten));
            Assert.Fail(output[(at + before.Length)..].Split('\n')[0].Trim());
        }
    }

    /// <summary>
    /// The sheet of a grown file beside the character that spent at every level under the same round in the same seven pieces (<see cref="SpendClimb"/>, the harness of <see cref="SwordsmanSpendTests"/>, whose own pieces are four under
    /// level 27 and seven from there on). The level, the experience, the trained skills and the credits are the same. The ranks are a few apart, for two reasons: the live spend holds a stat to 10% of one level's experience, banks what
    /// waits and gives what the caps leave to Heavy Weapons and Melee Defense; and it gives the every-skill floor to no skill that has spent over it, where the growth adds the floor to each share.
    /// </summary>
    [RequiresDatsFact]
    public void A_file_grown_to_a_level_has_the_sheet_he_climbs_to()
    {
        const uint FirstMore = 0x80000A00;
        const int Seven = 27; // the level the harness wears seven pieces from
        var skills = SkillTableData.Load(fixture.Dats);
        string Row(string what, PlayerQualities q, int level, long earned, long unspent) => string.Create(CultureInfo.InvariantCulture,
            $"{what} | {level,2} | {earned,10:N0} | {string.Join(' ', AttributeOrder.Select(id => $"{q.Attributes[id].Start + q.Attributes[id].Ranks,3}"))} | {q.Vitals[MageTemplate.MaxHealth].Ranks,3} | {string.Join(' ', Columns.Select(id => q.Skills[id].AdvancementClass < HeadlessCharacter.TrainedSkill ? "  -" : skills.TryGetSkill(id, out var s) && SkillRules.TryBase(q, id, s.Formula, s.MinLevel, out var v) ? $"{v,3}" : "  ?"))} | {unspent:N0}");
        var climb = new SpendClimb(fixture.Dats, Policies.Swordsman(), BuffBotWire.Sword, trips: true);
        var more = Enumerable.Range(0, PiecesWorn - SpendClimb.Pieces(1)).Select(i => FirstMore + (uint)i).ToList();
        foreach (var guid in more)
        {
            var piece = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: "Piece");
            climb.H.R.Reducer.OnCreateObject(climb.H.R.Context, piece with { Weenie = piece.Weenie with { ItemType = 0x2 } }, isUpdate: false);
            climb.H.R.Reducer.OnWieldObject(climb.H.R.Context, climb.H.Header, new WieldObjectEvent(guid, 0x200));
        }

        var apart = new List<string>();
        output.WriteLine("sheet | level | earned | Str End Coo Qui Foc Self | Max Health | " + string.Join(", ", Columns.Select(MageTemplate.SkillName)) + " | unspent");
        foreach (var level in new[] { 6, 12, 20, 30, 40 })
        {
            if (level >= Seven && more.Count > PiecesWorn - SpendClimb.Pieces(Seven))
            {
                climb.To(Seven - 1);
                var off = more.Skip(PiecesWorn - SpendClimb.Pieces(Seven)).ToList();
                off.ForEach(guid => climb.H.R.Reducer.OnInventoryRemoveObject(climb.H.R.Context, new InventoryRemoveObjectMsg(guid)));
                more.RemoveAll(off.Contains);
            }

            climb.To(level);
            Assert.Equal(PiecesWorn, SpendClimb.Pieces(level) + more.Count);
            var grown = Grown(level);
            var sheet = grown.Sheet;
            var q = climb.Qualities;
            output.WriteLine(Row("grown  ", DoraCopy.QualitiesOf(sheet), level, sheet.TotalXp, sheet.AvailableXp));
            output.WriteLine(Row("climbed", q, level, q.TotalExperience, q.AvailableExperience));

            Assert.Equal((level, q.TotalExperience, q.Ints[PlayerQualities.AvailableSkillCreditsProperty]), (sheet.Level, sheet.TotalXp, sheet.SkillCredits));
            Assert.Equal((long)grown.Growth.Plan.Remainder, sheet.AvailableXp);
            Assert.All(sheet.Attributes, a => Assert.InRange(a.Ranks - (int)q.Attributes[a.Id].Ranks, -2, 2));
            Assert.InRange(sheet.Vitals.Single(v => v.Id == MageTemplate.MaxHealth).Ranks - (int)q.Vitals[MageTemplate.MaxHealth].Ranks, 0, 2);
            Assert.All(sheet.Skills, s => Assert.Equal(q.Skills[s.Id].AdvancementClass, s.Class));
            apart.AddRange(sheet.Skills.Select(s => (s.Id, By: s.Ranks - q.Skills[s.Id].Ranks)).Where(s => s.By is < -4 or > 7).Select(s => string.Create(CultureInfo.InvariantCulture, $"level {level}: {MageTemplate.SkillName(s.Id)} {s.By:+0;-0}")));
        }

        Assert.Empty(apart);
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
        Assert.Equal(9, order.Plan.Built.Count);

        // What --dora-plan prints: his creation, the sheet the file ends with, his spells by name, what he wears by slot, and the ground of the level.
        var lines = order.Lines(fixture.Dats);
        Assert.Equal("kind: the swordsman (plays_as = fighter), on the ladder 'fighter'", lines[0]);
        Assert.Contains("specialised Melee Defense, Heavy Weapons; trained ", lines[1], StringComparison.Ordinal);
        Assert.Contains(lines, l => l.StartsWith("experience: level 30, 5,834,900 earned", StringComparison.Ordinal) && l.EndsWith("trains Creature Enchantment (8 credits), Life Magic (12 credits)", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("skills (ranks): ", StringComparison.Ordinal) && l.Contains("Heavy Weapons 235 (109)", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("spells: ", StringComparison.Ordinal) && l.Contains("Impenetrability III", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("worn: ", StringComparison.Ordinal) && l.Contains("Round Shield (93 at 0x200000)", StringComparison.Ordinal));
        Assert.Contains("ground: 'tusker-abode'; bound at the lifestone of " + order.Ground.Home.Town, lines);
    }

    /// <summary>A file grown again still says the level, the time and the file its character was saved at, and names the growth it was read from.</summary>
    [RequiresDatsFact]
    public void A_grown_file_grown_again_keeps_the_save_it_comes_from()
    {
        const string Save = "grown offline, not saved from a live character: Source of level 6 (saved 2026-01-01T00:00:00Z, Source.json)";
        DoraGrow Again(string file, int level) => DoraGrow.Of(fixture.Dats, Swordsman, DoraCopySheet.Parse(file), level);
        var json = SourceFile(Policies.Swordsman(), CreationSpells);
        var twelve = Again(json, 12);
        Assert.StartsWith(Save + " as the swordsman's plan has it at level 12 ", twelve.Text("Source.json"), StringComparison.Ordinal);
        var first = twelve.Json(json, "Source.json");
        var twenty = Again(first, 20);
        Assert.StartsWith(Save + ", grown before to level 12 (Source-12.json), as the swordsman's plan has it at level 20 ", twenty.Text("Source-12.json"), StringComparison.Ordinal);
        Assert.StartsWith(Save + ", grown before to level 20 (Source-20.json), as the swordsman's plan has it at level 30 ", Again(twenty.Json(first, "Source-12.json"), 30).Text("Source-20.json"), StringComparison.Ordinal);
    }

    /// <summary>An item the character cannot hold is refused by name with what it asks and what the sheet has, in the growth, whose sheet is the new level's, and in the order the plan and the build make of a file.</summary>
    [RequiresDatsFact]
    public void A_piece_the_grown_sheet_cannot_wield_is_refused_in_the_growth_and_in_the_build()
    {
        var json = SourceFile(Policies.Swordsman(), CreationSpells).Replace("\"int 51\":\"4\"", "\"int 51\":\"4\",\"int 158\":\"2\",\"int 159\":\"44\",\"int 160\":\"250\"", StringComparison.Ordinal);
        DoraGrow To(int level) => DoraGrow.Of(fixture.Dats, Swordsman, DoraCopySheet.Parse(json), level);
        const string Thirty = "Source at level 30 cannot hold the file's items: Round Shield (93), worn at 0x200000: wield: skill 44 base 235 < 250 (";
        Assert.StartsWith(Thirty, Assert.Throws<ArgumentException>(() => To(30)).Message, StringComparison.Ordinal);
        var forty = To(40);
        Assert.Empty(forty.Open);
        var policy = Policies.Swordsman();
        Assert.Equal(40, DoraOrder.Of(fixture.Dats, policy, 40, copy: forty.Sheet with { CreatedWithBuffBot = true }).Plan.Level);

        var plain = Grown(30).Sheet with { CreatedWithBuffBot = true };
        var asks = plain with { Items = forty.Sheet.Items };
        Assert.StartsWith(Thirty, Assert.Throws<ArgumentException>(() => DoraOrder.Of(fixture.Dats, policy, 30, copy: asks)).Message, StringComparison.Ordinal);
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
        Assert.Equal([(ImpenetrabilityII, 5), (ImpenetrabilityIII, 18), (ImpenetrabilityIV, 30)], forty.Learned.Where(l => l.Spell is ImpenetrabilityII or ImpenetrabilityIII or ImpenetrabilityIV));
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
            NeedsThisTreesHost(his.Output, "host: its plan of the file is not printed: ");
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
            NeedsThisTreesHost(ran.Output, "REFUSED: ", grown);
            Assert.Equal(0, ran.ExitCode);
            Assert.Equal(json, File.ReadAllText(source));
            var read = DoraCopySheet.Parse(File.ReadAllText(grown));
            Assert.Equal((12, 9), (read.Level, read.Items.Count));
            using var after = JsonDocument.Parse(File.ReadAllText(grown));
            Assert.Equal("grown offline, not saved from a live character: Source of level 6 (saved 2026-01-01T00:00:00Z, Source.json) as the swordsman's plan has it at level 12 with no buff bot", after.RootElement.GetProperty(DoraGrow.Block).GetProperty("text").GetString());
            Assert.Contains("exists; a grow never overwrites a file", Grow("-File", source, "-Level", "12", "-Out", grown).Output, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// <c>grow -Item</c> end to end, over the world's rows of a made-up sword that asks for 250 raw Heavy Weapons: at 40 it is worn in the grown file, and at 30, where the plan with no buff bot has 235, the host refuses it by name and nothing is written.
    /// </summary>
    [RequiresDatsFact]
    public void The_script_puts_an_item_of_the_world_on_the_character_it_grows()
    {
        var folder = Directory.CreateTempSubdirectory("lifestone-grow-item-").FullName;
        try
        {
            var (source, grown) = (Path.Combine(folder, "Source.json"), Path.Combine(folder, "Source-40.json"));
            File.WriteAllText(source, SourceFile(Policies.Swordsman(), CreationSpells, playsAs: "fighter"));
            var backend = CharacterFileScriptTests.StandInBackend(folder, ("ace_world", """
                @("char`t0`tthe world", "item`t501`t501`t6`tworn`t0", "int`t501`t9`t1048576", "int`t501`t158`t2", "int`t501`t159`t44", "int`t501`t160`t250", "string`t501`t1`t$(Hex 'Sword')",
                    "item`t502`t502`t1`tworn`t0", "int`t502`t9`t2097152", "string`t502`t1`t$(Hex 'Shield')")
                """));
            (int ExitCode, string Output) Grow(int level) => DoraScriptTests.Pwsh("-Command", backend + $"& '{RepositoryFiles.PathOf("tools", "character-file.ps1")}' grow -File '{source}' -Level {level} -Item '501@0x100000,502@0x200000' -Out '{grown}'; exit $LASTEXITCODE");
            var refused = Grow(30);
            output.WriteLine(refused.Output);
            NeedsThisTreesHost(refused.Output, "REFUSED: ", grown);
            Assert.Equal(1, refused.ExitCode);
            Assert.Contains("Source at level 30 cannot hold the file's items: Sword (501), worn at 0x100000: wield: skill 44 base 238 < 250 (", refused.Output, StringComparison.Ordinal);
            Assert.False(File.Exists(grown));

            var forty = Grow(40);
            Assert.True(forty.ExitCode == 0, forty.Output);
            var read = DoraCopySheet.Parse(File.ReadAllText(grown));
            Assert.Equal((40, 11), (read.Level, read.Items.Count));
            Assert.Equal([(501u, 0x100000u), (502u, 0x200000u)], read.Items.Where(i => i is { Place: CharacterItemPlace.Worn, Slot: 0x100000 or 0x200000 }).Select(i => (i.Wcid, i.Slot)).Order());
            Assert.Equal("Round Shield", Assert.Single(read.Items, i => i.Place == CharacterItemPlace.Main).Name);
            using var after = JsonDocument.Parse(File.ReadAllText(grown));
            Assert.Equal(
                ["Sword (501) at 0x100000, as the world has it", "Round Shield (93) at 0x200000 goes to the main pack", "Shield (502) at 0x200000, as the world has it"],
                after.RootElement.GetProperty(DoraGrow.Block).GetProperty("items").EnumerateArray().Select(i => i.GetString()));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// A file whose Shield a warden's gem specialized grows with it: the class, the gem's credits spent, the share of the experience on the specialized list, and everything spent and unspent still the experience earned with the creation's
    /// free ranks. A copy of the grown file uses the gem. A level whose credits do not pay for the gem is refused by name.
    /// </summary>
    [RequiresDatsFact]
    public void A_file_with_a_gem_used_grows_with_the_skill_specialized()
    {
        var file = SourceFile(Policies.Swordsman(), CreationSpells).Replace("\"id\":48,\"class\":2,\"init\":0", "\"id\":48,\"class\":3,\"init\":10", StringComparison.Ordinal);
        DoraGrow Used(int level) => DoraGrow.Of(fixture.Dats, Swordsman, DoraCopySheet.Parse(file), level);
        long Everything(DoraCopySheet s) => s.AvailableXp + s.Attributes.Concat(s.Vitals).Concat(s.Skills).Sum(x => (long)x.Spent);
        foreach (var level in new[] { 32, 40, 60 })
        {
            var (plain, grown) = (Grown(level).Sheet, Used(level));
            var used = grown.Sheet;
            Assert.All(grown.Growth.Plan.Targets.Where(t => t.Kind == MageStatKind.Skill), t => Assert.Equal(grown.Growth.Creation.ClassOf(t.Id) == HeadlessCharacter.SpecializedSkill, t.Specialized));
            var (before, after) = (plain.Skills.Single(s => s.Id == FighterTemplate.Shield), used.Skills.Single(s => s.Id == FighterTemplate.Shield));
            output.WriteLine($"level {level}: Shield {before.Ranks} ranks for {before.Spent:N0} trained, {after.Ranks} for {after.Spent:N0} specialized; credits {plain.SkillCredits} -> {used.SkillCredits}");
            Assert.Equal((HeadlessCharacter.TrainedSkill, 0u, HeadlessCharacter.SpecializedSkill, 10u), (before.Class, before.Init, after.Class, after.Init));
            Assert.True(after.Ranks > before.Ranks);
            Assert.Equal(XpTableData.Load(fixture.Dats).SpecializedSkillXpList[after.Ranks], after.Spent);
            Assert.Equal(plain.SkillCredits - 2, used.SkillCredits);
            Assert.Equal((Everything(plain), true), (Everything(used), used.AvailableXp >= 0));
        }

        var order = DoraOrder.Of(fixture.Dats, Policies.Swordsman(), 40, copy: Used(40).Sheet with { CreatedWithBuffBot = true });
        Assert.Equal([new GemLine(FighterTemplate.Shield, 2)], order.Plan.Gems);
        Assert.Contains(order.Lines(fixture.Dats), l => l.EndsWith("; specialises Shield by its warden's gem (2 credits)", StringComparison.Ordinal));
        Assert.Equal("level 31 is under Source's specialised Shield: the swordsman's credits pay its gem from level 32 on", Assert.Throws<ArgumentException>(() => Used(31)).Message);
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
        Assert.Equal("level 5 with 10,248 experience cannot be built: every character leaves the Training Academy by its exit, which gives 11,000 experience; the first level above that is 6", Refusal(5, plain));
        Assert.StartsWith("TODO(dora-copy-specialise): Source has Healing specialised", Refusal(40, plain.Replace("\"id\":21,\"class\":2", "\"id\":21,\"class\":3", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.Contains("her creation specialises Melee Defense", Assert.Throws<ArgumentException>(() => DoraGrow.Of(fixture.Dats, Swordsman, DoraCopySheet.Parse(SourceFile(Policies.Climber(), [])), 20)).Message, StringComparison.Ordinal);
        string AsAMage(string? playsAs) => Assert.Throws<ArgumentException>(() => DoraOrder.Of(fixture.Dats, Policies.TestClimber(), 6, copy: DoraCopySheet.Parse(SourceFile(Policies.Swordsman(), CreationSpells, playsAs: playsAs)))).Message;
        Assert.EndsWith("; the file does not say what kind of character Source is (source.playsAs), and it is read as the war mage's", AsAMage(null), StringComparison.Ordinal);
        Assert.EndsWith("and her creation does not specialise it (a specialisation is bought only at creation)", AsAMage("fighter"), StringComparison.Ordinal);
        Assert.StartsWith("the character file has a value of another kind than its format has there: ", Assert.Throws<FormatException>(() => DoraCopySheet.Parse(plain.Replace("\"level\":6", "\"level\":\"6\"", StringComparison.Ordinal))).Message, StringComparison.Ordinal);
        Assert.Contains("lacks Max Stamina", Assert.Throws<ArgumentException>(() => DoraGrow.Of(fixture.Dats, Swordsman, Without(s => s with { Vitals = [.. s.Vitals.Where(v => v.Id != MageTemplate.MaxStamina)] }), 20)).Message, StringComparison.Ordinal);
        Assert.Contains("lacks Melee Defense, Heavy Weapons", Assert.Throws<ArgumentException>(() => DoraGrow.Of(fixture.Dats, Swordsman, Without(s => s with { Skills = [] }), 20)).Message, StringComparison.Ordinal);
        DoraCopySheet Without(Func<DoraCopySheet, DoraCopySheet> cut) => cut(DoraCopySheet.Parse(plain));
    }

    /// <summary>The Academy's award is a floor of the experience, not of the level: a character saved at level 5 with more than it is built as saved, and one with less is refused.</summary>
    [RequiresDatsFact]
    public void A_saved_character_is_built_from_the_academys_award_on()
    {
        var saved = DoraCopySheet.Parse(SourceFile(Policies.Swordsman(), CreationSpells)) with { CreatedWithBuffBot = true, Level = 5 };
        DoraOrder At(long xp) => DoraOrder.Of(fixture.Dats, Policies.Swordsman(), 5, copy: saved with { TotalXp = xp, AvailableXp = xp });
        Assert.Equal(DoraBuild.AcademyExitAward, At(DoraBuild.AcademyExitAward).Plan.TotalXp);
        Assert.StartsWith("level 5 with 10,999 experience cannot be built", Assert.Throws<ArgumentException>(() => At(DoraBuild.AcademyExitAward - 1)).Message, StringComparison.Ordinal);
    }
}
