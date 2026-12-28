using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Dat;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// A character file grown to another level, offline (docs/character-file.md, "Growing a file"): the same character with the experience, the ranks, the trained skills and the spells its role's plan gives at that level, and everything
/// it holds and wears as it is.
/// </summary>
/// <param name="Source">The file's sheet.</param>
/// <param name="Sheet">The grown sheet.</param>
/// <param name="Growth">The plan at the level (<see cref="BuildGrowth.Grow"/>).</param>
/// <param name="Policy">How the source plays, from its settings file.</param>
/// <param name="Bot">The buff bot's round the plan counts on, or null for none.</param>
/// <param name="Learned">The spells the learn plan gave on the way, each with its level.</param>
/// <param name="Dropped">The source's spells the plan does not give by the level.</param>
public sealed record DoraGrow(DoraCopySheet Source, DoraCopySheet Sheet, GrownBuild Growth, CharacterPolicy Policy, BuffBotProfile? Bot, IReadOnlyList<(uint Spell, int Level)> Learned, IReadOnlyList<uint> Dropped)
{
    /// <summary>What the grown sheet does not answer of its worn pieces, a named TODO each (<see cref="DoraItemCheck.Check"/>).</summary>
    public IReadOnlyList<string> Open { get; init; } = [];

    /// <summary>The file's block that says it was grown, and what a file of a character says of its kind (<c>source.playsAs</c>).</summary>
    public const string Block = "grown", PlaysAs = "playsAs";

    /// <summary>The field of <see cref="Block"/> that names the file the character was saved in, which a growth of a grown file keeps.</summary>
    public const string SavedFile = "savedFile";

    // The rows of an item the growth reads: PropertyInt 5 EncumbranceVal (a stack's whole burden) and 36 ResistMagic (9999 and over: not enchantable, WorldObject_Weapon.cs:532), and WeenieType 2 Clothing
    // (PropertyInt.cs and WeenieType.cs @95ef426d). ACE charges an armour line for each enchantable Clothing piece and shield worn (Creature_Magic.cs CalculateManaUsage).
    private const ushort EncumbranceInt = 5, ResistMagicInt = 36;
    private const int Clothing = 2;

    /// <summary>
    /// What the creation teaches with each school it trains, and more to a specialist (<c>starterGear.json</c>, read by PlayerFactory.cs:225-332 @95ef426d). No later level gives them, so they stand beside the learn plan's.
    /// </summary>
    private static readonly IReadOnlyDictionary<uint, (uint[] Trained, uint[] Specialised)> CreationSpells = new Dictionary<uint, (uint[], uint[])>
    {
        [MageTemplate.CreatureEnchantment] = ([1421, 17, 18], [653, 1445]),
        [MageTemplate.ItemEnchantment] = ([35, 1511, 49, 51], [1599, 37]),
        [MageTemplate.LifeMagic] = ([23, 24, 5, 6, 25], [DrainPicker.LevelI, 7]),
        [MageTemplate.WarMagic] = ([27, 86, 28, 64], [58, 75, 92]),
    };

    /// <summary>
    /// Grows <paramref name="source"/> to <paramref name="level"/> by its role's plan (<see cref="BuildGrowth"/>) with the buffs its settings file asks for. Throws an <see cref="ArgumentException"/> by name for a source no load can build
    /// (<see cref="DoraCopy.Plan"/>), a level off its role's ladder or under the Academy's award, a level whose credits do not train a skill the source has trained, and an item the grown sheet cannot hold.
    /// </summary>
    /// <param name="dats">The opened dats.</param>
    /// <param name="settings">The source's settings: its kind, its buff bot and its plan cast chance.</param>
    /// <param name="source">The file's sheet.</param>
    /// <param name="level">The level.</param>
    public static DoraGrow Of(DatSet dats, AutopilotSettings settings, DoraCopySheet source, int level)
    {
        ArgumentNullException.ThrowIfNull(dats);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(source);
        var policy = CharacterPolicy.Of(settings);
        var role = policy.Role;
        var bot = settings.BuffBot ? policy.BuffBotRound : null;
        var ladder = DoraOrder.LadderFor(role, level).WithPlanCastChance(settings.PlanCastChance);
        var creation = DoraOrder.CreationOf(dats, role, bot is not null);
        var build = DoraCopy.BuildOf(source, role);
        var table = XpTableData.Load(dats);
        var ground = DoraBuild.GroundFor(table, ladder, build, level, creation);
        var gems = DoraCopy.Plan(source, creation, DoraOrder.AttributeCredits(dats), ground.Key, role).Gems; // and its refusals: a source no load can build is not grown

        var trained = source.Skills.Where(s => s.Class >= HeadlessCharacter.TrainedSkill).Select(s => s.Id).ToHashSet();
        // Not the shield, as ArmourBuffLedger.PiecesCharged: it lies in the pack while the wand is in the hand.
        var worn = source.Items.Where(i => i.Place == CharacterItemPlace.Worn && i.WeenieType == Clothing && i.Int(ResistMagicInt) < HeldWeapon.TakesNoSpell);
        var prices = new CastPrices(SpellTableData.Load(dats).Spells.GetValueOrDefault, worn.Count());
        var burden = source.Items.Sum(i => i.Int(EncumbranceInt));
        var strength = Math.Max((int)build.Start[MageTemplate.Strength], StrengthFloor.Want(burden, 0, StrengthFloor.LinePercent(ground.Supplies.BurdenTripPercent)));
        var held = source.Spells.ToHashSet();
        var book = new Spellbook();
        foreach (var spell in CreationSpells.SelectMany(s => creation.ClassOf(s.Key) switch
        {
            HeadlessCharacter.SpecializedSkill => s.Value.Trained.Concat(s.Value.Specialised),
            HeadlessCharacter.TrainedSkill => s.Value.Trained,
            _ => [],
        }))
        {
            if (held.Contains(spell))
            {
                book.Learn(spell);
            }
        }

        bool Knows(string line, int at) => ScrivenerCatalog.Default.LineSpells(line).FirstOrDefault(s => s.Level == at) is { } spell && book.Knows(spell.SpellId);
        GrownBuild At(int l) => BuildGrowth.Grow(table, ladder, build, l, creation, strength, Knows, trained.Contains, bot, prices, id => gems.Any(g => g.Skill == id));

        // A spell is learned at the end of the level that calls for it, so a level's ranks are bought on the book of the level before, as the level-up's spend buys them.
        var learned = new List<(uint, int)>();
        GrownBuild grown;
        for (var l = 1; ; l++)
        {
            grown = At(l);
            foreach (var spell in Due(ladder, role, bot, book, build, grown))
            {
                if (book.Learn(spell))
                {
                    learned.Add((spell, l));
                }
            }

            if (l == level)
            {
                break;
            }
        }

        foreach (var id in trained.Where(id => creation.ClassOf(id) is null && !MageTemplate.CreationTrained.Contains(id) && !grown.Trained.Contains(id)))
        {
            var from = Enumerable.Range(level, ladder.TopLevel - level + 1).FirstOrDefault(l => At(l).Trained.Contains(id));
            throw new ArgumentException(from == 0
                ? $"TODO(dora-grow-skill): {source.Name} has {DoraCopy.SkillName(id)} trained, and {role.Title}'s plan never trains it"
                : string.Create(CultureInfo.InvariantCulture, $"level {level} is under {source.Name}'s trained skills: {role.Title}'s credits train {DoraCopy.SkillName(id)} from level {from} on"));
        }

        if (gems.FirstOrDefault(g => grown.Creation.ClassOf(g.Skill) != HeadlessCharacter.SpecializedSkill) is { } gem)
        {
            var from = Enumerable.Range(level, ladder.TopLevel - level + 1).First(l => At(l).Creation.ClassOf(gem.Skill) == HeadlessCharacter.SpecializedSkill);
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"level {level} is under {source.Name}'s specialised {DoraCopy.SkillName(gem.Skill)}: {role.Title}'s credits pay its gem from level {from} on"));
        }

        if (DoraBuild.AcademyFault(table, level, (long)grown.TotalXp) is { } early)
        {
            throw new ArgumentException(early);
        }

        var sheet = SheetOf(table, source, build, grown, creation, [.. book.Spells.Keys.Order()]);
        return new DoraGrow(source, sheet, grown, policy, bot, learned, [.. source.Spells.Where(s => !book.Knows(s)).Distinct()]) { Open = DoraItemCheck.Check(sheet, SkillTableData.Load(dats)) };
    }

    /// <summary>The scrolls the learn plan calls a trip for at the grown level (<see cref="LearnNeedKind.Due"/>), in the ground its rung plays.</summary>
    private static List<uint> Due(Ladder ladder, CharacterRole role, BuffBotProfile? bot, Spellbook book, CharacterBuild build, GrownBuild grown)
    {
        if (ladder.Rungs.FirstOrDefault(r => r.Band.Holds(grown.Level)) is not { } rung || ScrivenerLearnPlan.PlayedGround(rung) is not { } key || GroundCatalog.TryGet(key) is not { } ground)
        {
            return [];
        }

        var q = BuildGrowth.Known(BuildGrowth.Qualities(build, grown.Level, grown.TotalXp, grown.Plan, grown.Creation, grown.Trained));
        return [.. ladder.LearnNeeds(ground, rung, q, book, ScrivenerCatalog.Default, bot, role: role).Where(n => n.Kind == LearnNeedKind.Due).Select(n => n.Spell!.SpellId)];
    }

    /// <summary>
    /// The sheet at the plan's ranks, as ACE would save it. A skill the creation trains holds its free ranks at least, and the server counts their price as spent though they never came off the experience earned
    /// (<see cref="SpendSplit.CreationRanks"/>), so what is unspent is the experience earned and those prices less everything spent. A gem keeps the experience spent and counts its ranks on the specialised list.
    /// </summary>
    private static DoraCopySheet SheetOf(XpTableData table, DoraCopySheet source, CharacterBuild build, GrownBuild grown, MageTemplate.ClimberCreationPlan creation, IReadOnlyList<uint> spells)
    {
        var free = 0L;
        DoraCopyStat SkillAt(DoraCopyStat s)
        {
            var created = creation.ClassOf(s.Id) ?? (MageTemplate.CreationTrained.Contains(s.Id) ? HeadlessCharacter.TrainedSkill : null as uint?);
            var cls = grown.Creation.ClassOf(s.Id) ?? created ?? (grown.Trained.Contains(s.Id) ? HeadlessCharacter.TrainedSkill : s.Class);
            if (cls < HeadlessCharacter.TrainedSkill)
            {
                return s;
            }

            var specialised = cls == HeadlessCharacter.SpecializedSkill;
            var given = table.TrainedSkillXpList[created == HeadlessCharacter.TrainedSkill ? SpendSplit.CreationRanks : 0];
            var list = specialised ? table.SpecializedSkillXpList : table.TrainedSkillXpList;
            var ranks = Math.Max(list.TakeWhile(xp => xp <= given).Count() - 1, grown.RanksOf(MageStatKind.Skill, s.Id));
            free += given;
            return new DoraCopyStat(s.Id, specialised ? SpellPlan.SpecializedInitLevel : 0, ranks, Math.Max(given, list[ranks]), cls);
        }

        DoraCopyStat StatAt(DoraCopyStat s, MageStatKind kind, IReadOnlyList<uint> list) => s with { Ranks = grown.RanksOf(kind, s.Id), Spent = list[grown.RanksOf(kind, s.Id)] };
        DoraCopyStat[] attributes = [.. source.Attributes.Select(a => StatAt(a, MageStatKind.Attribute, table.AttributeXpList))];
        DoraCopyStat[] vitals = [.. source.Vitals.Select(v => StatAt(v, MageStatKind.Vital, table.VitalXpList))];
        DoraCopyStat[] skills = [.. source.Skills.Select(SkillAt)];
        var spent = attributes.Concat(vitals).Concat(skills).Sum(s => (long)s.Spent);
        var costs = SkillCreditPlan.OrderOf(creation, _ => true, build.Role).ToDictionary(l => l.Skill, l => l.Cost);
        return source with
        {
            Level = grown.Level,
            TotalXp = (long)grown.TotalXp,
            AvailableXp = (long)grown.TotalXp + free - spent,
            SkillCredits = grown.Credits - grown.Trained.Sum(id => costs[id]),
            Attributes = attributes,
            Vitals = vitals,
            Skills = skills,
            Spells = spells,
        };
    }

    /// <summary>
    /// The grown character file: <paramref name="json"/>, the source's file, with the grown sheet in place of its own, the source's kind, and the <see cref="Block"/> that says in words that it was grown and from what. The items a
    /// launcher named for it (<c>grown.items</c>) stay named there.
    /// </summary>
    /// <param name="json">The source's file.</param>
    /// <param name="file">The source's file name.</param>
    public string Json(string json, string file)
    {
        var root = JsonNode.Parse(json) as JsonObject ?? throw new FormatException("the character file is not a JSON object");
        root["sheet"] = new JsonObject
        {
            ["level"] = Sheet.Level,
            ["totalXp"] = Sheet.TotalXp,
            ["availableXp"] = Sheet.AvailableXp,
            ["skillCredits"] = Sheet.SkillCredits,
            ["attributes"] = Stats(Sheet.Attributes),
            ["vitals"] = Stats(Sheet.Vitals),
            ["skills"] = Stats(Sheet.Skills, skill: true),
            ["spells"] = new JsonArray([.. Sheet.Spells.Select(s => (JsonNode)s)]),
            ["augmentations"] = root["sheet"]?["augmentations"]?.DeepClone(),
        };
        var word = AutopilotSettingsFile.Word(Policy.PlaysAs == AutopilotPlaysAs.Other ? AutopilotPlaysAs.Climber : Policy.PlaysAs);
        if (root["source"] is JsonObject from)
        {
            from[PlaysAs] = word;
        }

        var items = root[Block]?["items"]?.DeepClone();
        root[Block] = new JsonObject
        {
            ["text"] = Text(file),
            [SavedFile] = SavedIn(file),
            ["savedLevel"] = Source.SavedLevel,
            ["file"] = file,
            ["fromLevel"] = Source.Level,
            ["level"] = Sheet.Level,
            [PlaysAs] = word,
            ["buffBotRound"] = Bot?.Key,
            ["learned"] = new JsonArray([.. Learned.Select(l => (JsonNode)new JsonObject { ["spell"] = l.Spell, ["level"] = l.Level })]),
            ["spellsLeftOut"] = new JsonArray([.. Dropped.Select(s => (JsonNode)s)]),
            ["items"] = items ?? new JsonArray(),
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n";
    }

    /// <summary>The file's own words for what it is.</summary>
    /// <param name="file">The source's file name.</param>
    public string Text(string file) => string.Create(
        CultureInfo.InvariantCulture,
        $"grown offline, not saved from a live character: {Source.Name} of level {Source.SavedLevel} (saved {Source.Saved}, {SavedIn(file)}){(Source.SavedFile.Length == 0 ? string.Empty : $", grown before to level {Source.Level} ({file}),")} as {Policy.Role.Title}'s plan has it at level {Sheet.Level} {(Bot is null ? "with no buff bot" : $"under the buff bot's {Bot.Key} round")}");

    private string SavedIn(string file) => Source.SavedFile.Length == 0 ? file : Source.SavedFile;

    private static JsonArray Stats(IReadOnlyList<DoraCopyStat> stats, bool skill = false) => new([.. stats.Select(s =>
    {
        var node = new JsonObject { ["id"] = s.Id };
        if (skill)
        {
            node["class"] = s.Class;
        }

        node["init"] = s.Init;
        node["ranks"] = s.Ranks;
        node["spent"] = s.Spent;
        return (JsonNode)node;
    })]);
}
