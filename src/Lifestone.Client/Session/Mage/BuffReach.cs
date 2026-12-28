using System.Globalization;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Net.Messages;
using DatReaderWriter.Enums;

namespace Lifestone.Client.Session.Mage;

/// <summary>One landed step of the bootstrap: the line, its level and the Creature Enchantment skill before and after it.</summary>
/// <param name="Line">The line's name.</param>
/// <param name="Level">The level chosen (1 to <see cref="BuffReach.BookTop"/>).</param>
/// <param name="Before">The Creature Enchantment skill the level was chosen on.</param>
/// <param name="After">The skill the step leaves.</param>
public sealed record BuffReachStep(string Line, int Level, uint Before, uint After);

/// <summary>What the bootstrap reaches (<see cref="BuffReach.Walk"/>).</summary>
/// <param name="Steps">The steps, in the order the pass casts them.</param>
/// <param name="Focus">The Focus Self level reached (0: none).</param>
/// <param name="Willpower">The Willpower Self level reached.</param>
/// <param name="CreatureMastery">The Creature Enchantment Mastery Self level reached.</param>
/// <param name="Creature">The Creature Enchantment skill at the end.</param>
/// <param name="Life">The Life Magic skill with its mastery at the level the end skill casts.</param>
/// <param name="War">The War Magic skill likewise.</param>
/// <param name="Item">The Item Enchantment skill likewise.</param>
public sealed record BuffReachResult(IReadOnlyList<BuffReachStep> Steps, int Focus, int Willpower, int CreatureMastery, uint Creature, uint Life, uint War, uint Item)
{
    /// <summary>The skill the bootstrap reaches in <paramref name="school"/>.</summary>
    /// <param name="school">The school.</param>
    public uint SkillOf(MagicSchool school) => school switch
    {
        MagicSchool.CreatureEnchantment => Creature,
        MagicSchool.LifeMagic => Life,
        MagicSchool.WarMagic => War,
        MagicSchool.ItemEnchantment => Item,
        _ => 0,
    };

    /// <summary>The level reached of a bootstrap line (<see cref="BuffReach.Bootstrap"/>), or null for any other line.</summary>
    /// <param name="line">The line's name.</param>
    public int? LevelOf(string line) =>
        string.Equals(line, BuffReach.Bootstrap[0], StringComparison.Ordinal) ? Focus
        : string.Equals(line, BuffReach.Bootstrap[1], StringComparison.Ordinal) ? Willpower
        : string.Equals(line, BuffReach.Bootstrap[2], StringComparison.Ordinal) ? CreatureMastery
        : null;
}

/// <summary>One step of the experience push (<see cref="BuffReach.Push"/>): the skill, the ranks the plan asks and the numbers in words.</summary>
/// <param name="Skill">The skill id.</param>
/// <param name="Ranks">The target ranks.</param>
/// <param name="Why">The goal, for the log line.</param>
public sealed record SkillPush(uint Skill, int Ranks, string Why);

/// <summary>
/// M6 7 AK (the owner, 2026-11-06: buff everything, and bootstrap; 0.75 is the bar during buffing, 0.95 stays for combat; a mage keeps pushing for stronger buffs). Pure. What the pass reaches: Focus Self, Willpower Self and Creature Enchantment Mastery Self are walked in turn, each at the
/// highest level held whose chance on the skill standing then reaches the bar, until a sweep changes nothing; every school's mastery is then the highest level the end skill casts, and each school's skill is read as ACE reads it: <c>CreatureSkill.Current</c>
/// (Entity/CreatureSkill.cs:154-195 @95ef426d): the formula over the BUFFED attributes plus InitLevel plus ranks, scaled by the vitae, then the mastery added unscaled. The cast chance is <c>GetMagicSkillChance</c> (0.75 is power + 16; 0.95 is power + 43).
/// </summary>
public static class BuffReach
{
    private static readonly Lazy<int> CatalogTop = new(() => TopOf(ScrivenerCatalog.Default));

    /// <summary>
    /// The highest level the scrivener catalog sells of every bootstrap line (<see cref="TopOf"/> over <see cref="ScrivenerCatalog.Default"/>: VI, the Grand Master Scriveners of Creature Magic's), and the highest level the
    /// plan's buff walk reads.
    /// </summary>
    public static int TopLevel => CatalogTop.Value;

    /// <summary>
    /// The highest level the experience push (<see cref="Push"/>) brings a school under the bar for. It stays at IV, under the catalog's <see cref="TopLevel"/>: past IV the push would move experience from War Magic to Item
    /// Enchantment (<c>XpSpendAccountTests</c>' replay: 112,201 to Item and 22,458 to War Magic with a push to VI, against 35,023 and 34,961 at IV). The plan buys V and VI as her skill reaches them.
    /// </summary>
    public const int PushTop = 4;

    /// <summary>M6 item 14 S3: the level the buff bot's lines stand at (VII), as <see cref="Walk"/> reports the bootstrap when the bot covers it.</summary>
    public const int BotLevel = 7;

    /// <summary>
    /// M6 14 own buffs: the highest level of a bootstrap or mastery line the walk reads from her book (VI: the scriveners' top; VII is the loot's).
    /// </summary>
    public const int BookTop = 6;

    /// <summary>The levels of a creature self line's boost (the world's spell rows, stat_Mod_Val, <see cref="BuffStatMods"/>: Focus Self V 30, VI 35, and the VII the bot casts): index = level.</summary>
    private static readonly int[] Boost = [0, 10, 15, 20, 25, 30, 35, BuffBotCover.Boost];

    /// <summary>The powers of levels I to VI of these lines (ArenaProfile's).</summary>
    private static readonly uint[] Powers = [0, 1, 50, 100, 150, 200, 250];

    /// <summary>The bootstrap's lines, in cast order.</summary>
    public static IReadOnlyList<string> Bootstrap { get; } = ["Focus Self", "Willpower Self", "Creature Enchantment Mastery Self"];

    /// <summary>The highest level <paramref name="catalog"/> sells of every bootstrap line (the lowest of the three lines' tops), at most <see cref="BookTop"/>; 0 when one is not sold.</summary>
    /// <param name="catalog">The scrivener catalog.</param>
    public static int TopOf(ScrivenerCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return Math.Min(BookTop, Bootstrap.Min(line => catalog.LineSpells(line).Select(s => s.Level).DefaultIfEmpty(0).Max()));
    }

    /// <summary>The bootstrap on <paramref name="q"/>: its raw attributes, its ranks and vitae, never the buffs that stand now (a death leaves none, a pass rebuilds them).</summary>
    /// <param name="q">The player's qualities.</param>
    /// <param name="bar">The chance a level must reach (<see cref="Ladder.PlanBuffChance"/>).</param>
    /// <param name="held">Whether a level of a line may be cast: the book's when the pass is planned, every level the catalog sells when the plan asks what to buy.</param>
    /// <param name="bot">True: the buff bot's own round (<see cref="BuffBotWire.Default"/>) stands, whose lines hold the whole bootstrap and every mastery. False (the default): her own bootstrap.</param>
    /// <returns>The result, or null when Focus or Self is not read.</returns>
    public static BuffReachResult? Walk(PlayerQualities q, double bar, Func<string, int, bool> held, bool bot = false) => WalkUnder(q, bar, held, bot ? BuffBotWire.Default : null);

    /// <summary>
    /// The bootstrap under a round of the buff bot: each bootstrap and mastery line its profile casts stands at level VII (<see cref="BotLevel"/>) with no step walked, and the lines it leaves are the character's own, walked over it. A
    /// round that casts them all leaves nothing to walk, whether Creature Enchantment is trained or not.
    /// </summary>
    /// <param name="q">The player's qualities.</param>
    /// <param name="bar">The chance a level must reach.</param>
    /// <param name="held">Whether a level of a line may be cast.</param>
    /// <param name="bot">The profile that covers its lines (<see cref="BuffBotCover.Covering"/>), or null while none does.</param>
    /// <param name="innate">True: with ACE's innate points on every skill (<see cref="SkillRules.AugBonusCurrent"/>) and what the worn pieces cast, as a cast rolls them. False (the default): without either, as the war mage's plans read hers (<see cref="CharacterRole.PlansCountInnate"/>).</param>
    /// <returns>The result, or null when Focus or Self is not read.</returns>
    public static BuffReachResult? WalkUnder(PlayerQualities q, double bar, Func<string, int, bool> held, BuffBotProfile? bot, bool innate = false)
    {
        ArgumentNullException.ThrowIfNull(q);
        ArgumentNullException.ThrowIfNull(held);
        if (!q.TryGetAttribute(MageTemplate.Focus, out var focus) || !q.TryGetAttribute(MageTemplate.Self, out var self))
        {
            return null;
        }

        if (!q.TryGetSkill(MageTemplate.CreatureEnchantment, out var creature) || creature.AdvancementClass < SkillRules.TrainedClass)
        {
            held = static (_, _) => false; // no Creature Enchantment: no bootstrap of its own to count on
        }

        bool Bots(string line) => bot is not null && BuffBotCover.Covers(bot, line);
        var vitae = q.TryGetVitae(out var v) ? v.Enchantment.StatModValue : 1.0;
        var (rawFocus, rawSelf) = ((double)(focus.Start + focus.Ranks), (double)(self.Start + self.Ranks));
        var formula = Formula(rawFocus, rawSelf);
        var creatureRest = Rest(q, MageTemplate.CreatureEnchantment, formula);
        int[] levels = [.. Bootstrap.Select(line => Bots(line) ? BotLevel : 0)];
        int OfPiece(string line) => innate ? Worn(q, line) : 0;
        int[] worn = [.. Bootstrap.Select(OfPiece)];
        int Stands(int i) => Math.Max(Boost[levels[i]], worn[i]);
        int Added(uint id, int mastery) => mastery + (innate && q.TryGetSkill(id, out var skill) ? (int)SkillRules.AugBonusCurrent(q, skill.AdvancementClass) : 0); // ACE adds both after the vitae
        uint Skill(uint id, int rest, int mastery) => (uint)Math.Max(0, Math.Round(((Formula(rawFocus + Stands(0), rawSelf + Stands(1)) + rest) * vitae) + Added(id, mastery), MidpointRounding.AwayFromZero));
        uint Creature() => Skill(MageTemplate.CreatureEnchantment, creatureRest, Stands(2));
        var steps = new List<BuffReachStep>();
        for (var sweep = 0; sweep < BookTop; sweep++)
        {
            var moved = false;
            for (var i = 0; i < 3; i++)
            {
                var before = Creature();
                var level = TopAt(before, bar, Bootstrap[i], held); // at most VI, so a line the bot stands at VII is never a step
                if (level > levels[i])
                {
                    levels[i] = level;
                    steps.Add(new BuffReachStep(Bootstrap[i], level, before, Creature()));
                    moved = true;
                }
            }

            if (!moved)
            {
                break;
            }
        }

        var end = Creature();
        uint School(uint id, MagicSchool school)
        {
            var line = MasteryOf(school);
            return Skill(id, Rest(q, id, formula), Math.Max(Boost[Bots(line) ? BotLevel : TopAt(end, bar, line, held)], OfPiece(line)));
        }

        return new BuffReachResult(steps, levels[0], levels[1], levels[2], end, School(MageTemplate.LifeMagic, MagicSchool.LifeMagic), School(MageTemplate.WarMagic, MagicSchool.WarMagic), School(MageTemplate.ItemEnchantment, MagicSchool.ItemEnchantment));
    }

    /// <summary>
    /// The standing rule (the owner: a mage keeps pushing for stronger buffs): the ranks that bring the next buff level of a school under the bar with the bootstrap the book holds, cheapest step first: Item Enchantment to III, Creature Enchantment (the bootstrap school: it lifts every other)
    /// to the next level of the bootstrap, Item Enchantment to the level after. A step is asked only when the book holds the buffs it counts on, and a skill not trained asks nothing. Life Magic reaches IV with no ranks and War Magic's bar is combat's: neither is pushed.
    /// </summary>
    /// <param name="q">The player's qualities.</param>
    /// <param name="bar">The bar.</param>
    /// <param name="knows">Whether the book holds a line's level.</param>
    /// <param name="bot">
    /// M6 item 14 S3: true while the buff bot covers its lines (<see cref="BuffBotCover.On"/>): her book holds no bootstrap, and with none the rule above asks nothing, so her item lines would never be pushed. The bot's level VII lines stand in
    /// the bootstrap's place (<see cref="BuffBotCover.Boost"/> on Focus, on Self and on the mastery): Item Enchantment, the one buff school that is hers, is pushed to III and then to <see cref="PushTop"/>; Creature Enchantment is never pushed
    /// (the bot casts its lines). A skill not trained still asks nothing.
    /// </param>
    public static IReadOnlyList<SkillPush> Push(PlayerQualities q, double bar, Func<string, int, bool> knows, bool bot = false)
    {
        ArgumentNullException.ThrowIfNull(q);
        ArgumentNullException.ThrowIfNull(knows);
        var pushes = new List<SkillPush>();
        if (!q.TryGetAttribute(MageTemplate.Focus, out var focus) || !q.TryGetAttribute(MageTemplate.Self, out var self))
        {
            return pushes;
        }

        if (bot)
        {
            if (q.TryGetSkill(MageTemplate.ItemEnchantment, out var item) && item.AdvancementClass >= SkillRules.TrainedClass)
            {
                var raw = Formula(focus.Start + focus.Ranks, self.Start + self.Ranks);
                var lift = Formula(focus.Start + focus.Ranks + BuffBotCover.Boost, self.Start + self.Ranks + BuffBotCover.Boost) - raw;
                var rest = Rest(q, MageTemplate.ItemEnchantment, raw) - (int)item.Ranks;
                var scale = q.TryGetVitae(out var botVitae) ? botVitae.Enchantment.StatModValue : 1.0;
                var over = Margin(bar);
                foreach (var goal in new[] { 3, PushTop })
                {
                    var want = RanksFor(goal, over, BuffBotCover.Boost, scale, lift + raw + rest);
                    if (want > (int)item.Ranks)
                    {
                        pushes.Add(new SkillPush(MageTemplate.ItemEnchantment, want, string.Create(CultureInfo.InvariantCulture, $"Item Enchantment base {raw + rest + want} brings level {ScrivenerLearnPlan.Numeral(goal)} under the bar {bar:0.00} with the buff bot's level VII lines up")));
                    }
                }
            }

            return pushes;
        }

        var formula = Formula(focus.Start + focus.Ranks, self.Start + self.Ranks);
        var margin = Margin(bar);

        // The bootstrap level the book holds whole: what a step counts on.
        var trio = PushTop;
        while (trio > 0 && !Bootstrap.All(l => knows(l, trio)))
        {
            trio--;
        }

        var itemMastery = PushTop;
        while (itemMastery > 0 && !knows(MasteryOf(MagicSchool.ItemEnchantment), itemMastery))
        {
            itemMastery--;
        }

        int Attribute(int level) => Formula(focus.Start + focus.Ranks + Boost[level], self.Start + self.Ranks + Boost[level]) - formula;
        void Ask(uint id, int goal, int level, int mastery)
        {
            if (level <= 0 || goal > PushTop || !q.TryGetSkill(id, out var skill) || skill.AdvancementClass < SkillRules.TrainedClass)
            {
                return;
            }

            var rest = Rest(q, id, formula) - (int)skill.Ranks;
            var vitae = q.TryGetVitae(out var v) ? v.Enchantment.StatModValue : 1.0;
            var want = RanksFor(goal, margin, Boost[mastery], vitae, Attribute(level) + formula + rest);
            if (want > (int)skill.Ranks)
            {
                pushes.Add(new SkillPush(id, want, string.Create(CultureInfo.InvariantCulture, $"{MageTemplate.SkillName(id)} base {formula + rest + want} brings level {ScrivenerLearnPlan.Numeral(goal)} under the bar {bar:0.00} with the buffs at {ScrivenerLearnPlan.Numeral(level)}")));
            }
        }

        var itemLevel = Math.Min(trio, itemMastery);
        Ask(MageTemplate.ItemEnchantment, Math.Min(itemLevel + 1, 3), itemLevel, itemMastery); // the first step: cheap, and it is the robe's armor
        Ask(MageTemplate.CreatureEnchantment, trio + 1, trio, trio);
        if (itemLevel >= 3 && trio > 3)
        {
            Ask(MageTemplate.ItemEnchantment, itemLevel + 1, itemLevel, itemMastery);
        }

        return pushes;
    }

    /// <summary>
    /// The points each line adds while a character keeps its buffs up (<see cref="StandingBoost"/>): the bot's where its profile casts the line, else the highest level the book holds that the character's own bootstrap casts over what the
    /// bot leaves standing. Without Creature Enchantment it casts none of its own. A stronger cast of a worn piece stands in its place.
    /// </summary>
    /// <param name="q">The player's qualities.</param>
    /// <param name="bar">The buff bar.</param>
    /// <param name="knows">Whether the book holds a line's level.</param>
    /// <param name="bot">The profile that covers its lines (<see cref="BuffBotCover.Covering"/>), or null while none does.</param>
    /// <returns>The points by a line's name.</returns>
    public static Func<string, int> StandingLines(PlayerQualities q, double bar, Func<string, int, bool> knows, BuffBotProfile? bot)
    {
        ArgumentNullException.ThrowIfNull(q);
        ArgumentNullException.ThrowIfNull(knows);
        var standing = q.TryGetSkill(MageTemplate.CreatureEnchantment, out var creature) && creature.AdvancementClass >= SkillRules.TrainedClass ? WalkUnder(q, bar, knows, bot, innate: true) : null;
        return line => Math.Max(StandingBoost(standing, bar, line, knows, bot), Worn(q, line));
    }

    /// <summary>The points a worn piece's own cast of the line adds: it lasts while the piece is worn. Of one family the server counts the strongest spell (<c>GetEnchantmentsTopLayer</c>, PropertiesEnchantmentRegistryExtensions.cs @95ef426d).</summary>
    private static int Worn(PlayerQualities q, string line)
    {
        var most = 0;
        if (q.Enchantments.IsDefaultOrEmpty || ArenaProfile.LineNamed(line) is not { } levels)
        {
            return most;
        }

        foreach (var on in q.Enchantments)
        {
            most = on.Duration < 0 && levels.Spells.Any(s => s.Id == on.SpellId) ? Math.Max(most, (int)on.StatModValue) : most;
        }

        return most;
    }

    /// <summary>
    /// The stamina's or the mana's maximum with the line of its attribute standing at <paramref name="boost"/> points, as ACE sums a secondary attribute (<c>CreatureVital.GetMaxValue</c> @95ef426d): the vital's start and ranks and the raw
    /// attribute, with the boost and the vitae; never the maximum with whatever enchantments are on the character now. False when the vital is not read.
    /// </summary>
    /// <param name="q">The player's qualities.</param>
    /// <param name="vital">The vital's maximum id.</param>
    /// <param name="attribute">The attribute under it, point for point: Endurance for the stamina, Self for the mana.</param>
    /// <param name="boost">The standing line's points.</param>
    /// <param name="max">The standing maximum.</param>
    public static bool TryStandingMaximum(PlayerQualities q, uint vital, uint attribute, int boost, out uint max)
    {
        ArgumentNullException.ThrowIfNull(q);
        max = 0;
        if (!q.IsKnown || !q.TryGetVital(vital, out var levels))
        {
            return false;
        }

        var under = q.TryGetAttribute(attribute, out var raw) ? raw.Start + raw.Ranks : 0; // an attribute the description lacks adds nothing, as the vital's own maximum reads it (PlayerQualities.TryGetVitalLevels)
        var vitae = q.TryGetVitae(out var v) ? v.Enchantment.StatModValue : 1.0;
        max = (uint)Math.Max(0, Math.Round((levels.Start + levels.Ranks + under + Math.Max(0, boost)) * vitae, MidpointRounding.AwayFromZero));
        return true;
    }

    /// <summary>
    /// The same rule for a role that buys its buffs' ranks before its shares (<see cref="SpendSplit.OwnBuffs"/>): for the school of each line, the ranks that bring its next levels under the bar, up to <see cref="PushTop"/>, with what
    /// stands on the character (<see cref="StandingLines"/>) and ACE's innate points on every skill (<see cref="SkillRules.AugBonusCurrent"/>). A line the bot casts asks nothing, nor does a school not trained. A level is asked only
    /// while <paramref name="pays"/> takes it, and none after one it refuses.
    /// </summary>
    /// <param name="q">The player's qualities.</param>
    /// <param name="bar">The bar.</param>
    /// <param name="lines">The lines, one a school.</param>
    /// <param name="stands">The points a line adds (<see cref="StandingLines"/>).</param>
    /// <param name="bot">The bot's profile that covers its lines (<see cref="BuffBotCover.Covering"/>), or null while none does.</param>
    /// <param name="pays">Whether a line's level is worth its ranks (the line, the ranks, the level).</param>
    /// <returns>One push a skill, to the highest level asked.</returns>
    public static IReadOnlyList<SkillPush> OwnLines(PlayerQualities q, double bar, IEnumerable<ProfileLine> lines, Func<string, int> stands, BuffBotProfile? bot, Func<ProfileLine, int, int, bool> pays)
    {
        ArgumentNullException.ThrowIfNull(q);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(stands);
        ArgumentNullException.ThrowIfNull(pays);
        var pushes = new List<SkillPush>();
        if (!q.TryGetAttribute(MageTemplate.Focus, out var focus) || !q.TryGetAttribute(MageTemplate.Self, out var self))
        {
            return pushes;
        }

        var formula = Formula(focus.Start + focus.Ranks, self.Start + self.Ranks);
        var lifted = Formula(focus.Start + focus.Ranks + stands(Bootstrap[0]), self.Start + self.Ranks + stands(Bootstrap[1]));
        var vitae = q.TryGetVitae(out var v) ? v.Enchantment.StatModValue : 1.0;
        var margin = Margin(bar);
        foreach (var line in lines)
        {
            var id = GearCasts.SkillOf(line.School);
            if ((bot is not null && BuffBotCover.Covers(bot, line.Name)) || !q.TryGetSkill(id, out var skill) || skill.AdvancementClass < SkillRules.TrainedClass)
            {
                continue;
            }

            var added = stands(MasteryOf(line.School)) + (int)SkillRules.AugBonusCurrent(q, skill.AdvancementClass); // ACE adds both after the vitae
            var rest = Rest(q, id, formula) - (int)skill.Ranks;
            SkillPush? asked = null;
            for (var goal = 2; goal <= PushTop; goal++)
            {
                var want = RanksFor(goal, margin, added, vitae, lifted + rest);
                if (want <= (int)skill.Ranks)
                {
                    continue;
                }

                if (!pays(line, want, goal))
                {
                    break;
                }

                asked = new SkillPush(id, want, string.Create(CultureInfo.InvariantCulture, $"{MageTemplate.SkillName(id)} base {formula + rest + want} brings {line.Name} {ScrivenerLearnPlan.Numeral(goal)} under the bar {bar:0.00} with what stands on the character"));
            }

            if (asked is not null)
            {
                pushes.Add(asked);
            }
        }

        return pushes;
    }

    /// <summary>The points over a spell's power at which its cast chance reaches the bar.</summary>
    private static int Margin(double bar)
    {
        var margin = 0;
        while (SpellPlan.Chance(100 + (uint)margin, 100) < bar)
        {
            margin++;
        }

        return margin;
    }

    /// <summary>The ranks that bring a level under the bar: the vitae scales the formula's part and the ranks (<paramref name="without"/> is that base without them), never what is added after it.</summary>
    private static int RanksFor(int level, int margin, int added, double vitae, int without) => (int)Math.Ceiling(((int)Powers[level] + margin - added) / vitae) - without;

    /// <summary>
    /// M6 14 T: the points a creature self line she keeps standing adds to its attribute (Endurance Self to the Endurance under her stamina), read as <see cref="Walk"/> reads the bootstrap: never from the enchantments on her now. While the buff
    /// bot covers the line (<paramref name="bot"/>'s lines, <see cref="BuffBotCover.Covers"/>), the bot's level VII boost; else the boost of the highest level she holds (<paramref name="held"/>) that the Creature Enchantment skill her bootstrap
    /// reaches (<paramref name="standing"/>) casts at <paramref name="bar"/>; 0 with none.
    /// </summary>
    /// <param name="standing">The bootstrap she keeps standing (<see cref="Walk"/> over her own book), or null.</param>
    /// <param name="bar">The buff bar.</param>
    /// <param name="line">The line (<c>Endurance Self</c>).</param>
    /// <param name="held">Whether her book holds a level of a line.</param>
    /// <param name="bot">The bot's profile that covers her lines (<see cref="BuffBotCover.Covering"/>), or null while none does.</param>
    public static int StandingBoost(BuffReachResult? standing, double bar, string line, Func<string, int, bool> held, BuffBotProfile? bot = null)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(held);
        if (bot is not null && BuffBotCover.Covers(bot, line))
        {
            return BuffBotCover.Boost;
        }

        return standing is null ? 0 : Boost[TopAt(standing.Creature, bar, line, held)];
    }

    /// <summary>The mastery line of a school.</summary>
    private static string MasteryOf(MagicSchool school) => school switch
    {
        MagicSchool.LifeMagic => "Life Magic Mastery Self",
        MagicSchool.WarMagic => "War Magic Mastery Self",
        MagicSchool.ItemEnchantment => "Item Enchantment Mastery Self",
        _ => "Creature Enchantment Mastery Self",
    };

    /// <summary>The part of a school's skill that the attributes do not give: its InitLevel and ranks (0 when untrained).</summary>
    private static int Rest(PlayerQualities q, uint skillId, int formula) =>
        GearCasts.TryBaseSkill(q, skillId, out var value) ? (int)value - formula : 0;

    private static int Formula(double focus, double self) => (int)Math.Round((focus + self) / MageTemplate.MagicSkillDivisor, MidpointRounding.AwayFromZero);

    private static int TopAt(uint skill, double bar, string line, Func<string, int, bool> held)
    {
        for (var level = BookTop; level >= 1; level--)
        {
            if (held(line, level) && SpellPlan.Chance(skill, Powers[level]) >= bar)
            {
                return level;
            }
        }

        return 0;
    }
}
