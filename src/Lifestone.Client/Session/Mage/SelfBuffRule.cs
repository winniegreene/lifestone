using System.Collections.Immutable;
using System.Globalization;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Mage;

/// <summary>Why a line of the bot's is not one she casts herself.</summary>
public enum SelfBuffMiss
{
    /// <summary>She casts it: a spell of its family at its level or higher, landed, paid for.</summary>
    None,

    /// <summary>Her own pass holds no line by the bot's line's name.</summary>
    NoLine,

    /// <summary>Her book holds no spell of the family at the bot's level or higher.</summary>
    LevelShort,

    /// <summary>She knows such a spell, but her own skill in its school does not land it at the buff bar.</summary>
    CannotLand,

    /// <summary>She lands it, but the pack is short of a component and no shop of her ground sells it.</summary>
    NoComponents,
}

/// <summary>One line of the bot's profile, judged.</summary>
/// <param name="Bot">The bot's line.</param>
/// <param name="BotLevel">The level of the bot's spell (ACE's <c>Spell.Level</c> from its power).</param>
/// <param name="Miss">Why she does not cast it, or <see cref="SelfBuffMiss.None"/>.</param>
/// <param name="CoveredBy">Her spell that covers it, or 0.</param>
/// <param name="Why">The reading in words.</param>
public sealed record SelfBuffLine(BuffBotLine Bot, int BotLevel, SelfBuffMiss Miss, uint CoveredBy, string Why)
{
    /// <summary>True when she casts the line herself.</summary>
    public bool Covered => Miss == SelfBuffMiss.None;
}

/// <summary>The rule's answer: every line of the bot's profile judged, or a read in doubt.</summary>
/// <param name="Lines">The lines, in the profile's order.</param>
/// <param name="Doubt">What could not be read (the qualities, the book, the pack, the spell table), or null.</param>
public sealed record SelfBuffVerdict(IReadOnlyList<SelfBuffLine> Lines, string? Doubt)
{
    /// <summary>The lines she casts herself.</summary>
    public int Covered => Lines.Count(l => l.Covered);

    /// <summary>The bot's lines.</summary>
    public int Total => Lines.Count;

    /// <summary>True when every line of the bot's is one she casts herself, read with no doubt.</summary>
    public bool Holds => Doubt is null && Total > 0 && Covered == Total;

    /// <summary>The lines she must cast herself for the cut-over (<see cref="SelfBuffRule.CutOverShare"/> of <see cref="Total"/>, rounded up).</summary>
    public int CutOverNeed => SelfBuffRule.NeedFor(Total);

    /// <summary>True when she casts at least <see cref="CutOverNeed"/> of the bot's lines at its level, read with no doubt: the cut-over (the owner, 2026-11-27).</summary>
    public bool CutsOver => Doubt is null && Total > 0 && Covered >= CutOverNeed;

    /// <summary>The lines she does not cast at the bot's level, by name, in the profile's order.</summary>
    public IReadOnlyList<string> NotCovered => [.. Lines.Where(l => !l.Covered).Select(l => l.Bot.Line)];

    /// <summary>The lines she does not cover, each with its reason.</summary>
    public string Missing => string.Join("; ", Lines.Where(l => !l.Covered).Select(l => $"{l.Bot.Line} ({l.Bot.Spell}): {Token(l.Miss)}: {l.Why}"));

    /// <summary>The token of a miss, for the log.</summary>
    /// <param name="miss">The miss.</param>
    public static string Token(SelfBuffMiss miss) => miss switch
    {
        SelfBuffMiss.NoLine => "no-line",
        SelfBuffMiss.LevelShort => "level-short",
        SelfBuffMiss.CannotLand => "cannot-land",
        SelfBuffMiss.NoComponents => "no-components",
        _ => "covered",
    };
}

/// <summary>What the rule reads.</summary>
/// <param name="Bot">The profile the run asks the bot for.</param>
/// <param name="State">The live read model: her book, skills, enchantments and pack.</param>
/// <param name="Spells">The spell table (the dats').</param>
/// <param name="Her">Her buff profile.</param>
/// <param name="Bar">The cast chance a buff is cast at (<see cref="Ladder.PlanBuffChance"/>).</param>
/// <param name="AccountName">The account, whose formula a school without its focus casts on; null: the foci formula.</param>
/// <param name="Buyable">True when a shop of her ground sells the component weenie.</param>
public sealed record SelfBuffInput(BuffBotProfile Bot, GameState State, IReadOnlyDictionary<uint, SpellInfo> Spells, IBuffProfile Her, double Bar, string? AccountName, Func<uint, bool> Buyable);

/// <summary>
/// The owner's ruling of 2026-11-23: once she can cast every spell the buff bot casts on her, she stops visiting it and buffs herself wherever she is. This is the one owner of "she can cast every spell the
/// bot casts", read live (docs/session.md section 201, "She buffs herself once she casts every line of the bot's").
/// </summary>
public static class SelfBuffRule
{
    /// <summary>The owner's ruling of 2026-11-27: once she casts 75% of the bot's lines herself at the bot's level (VII), that is close enough, and she buffs herself. A policy figure, not a game fact.</summary>
    public const double CutOverShare = 0.75;

    /// <summary>The lines of <paramref name="total"/> the cut-over needs: <see cref="CutOverShare"/> of them, rounded up (21 of 28).</summary>
    /// <param name="total">The bot's lines.</param>
    public static int NeedFor(int total) => total <= 0 ? 0 : (int)Math.Ceiling(total * CutOverShare - 1e-9);

    /// <summary>The cut-over judge's line, logged at each judge's moment: the count at the bot's level, the need, and the lines she does not cast at it.</summary>
    /// <param name="verdict">The verdict.</param>
    /// <param name="mode">The option's mode (<c>report</c> or <c>on</c>).</param>
    /// <param name="moment">When it was read (the run's first read, a buff cycle).</param>
    public static string CutOverLine(SelfBuffVerdict verdict, SelfBuffCutover mode, string moment)
    {
        ArgumentNullException.ThrowIfNull(verdict);
        var c = CultureInfo.InvariantCulture;
        var head = string.Create(c, $"buff: cut-over judge ({(mode == SelfBuffCutover.On ? "on" : "report")}, {moment}): ");
        if (verdict.Doubt is { } doubt)
        {
            return head + "not read now (" + doubt + ")";
        }

        var not = verdict.NotCovered;
        return head + string.Create(c, $"she casts {verdict.Covered} of the bot's {verdict.Total} lines at level VII on her own skills (the cut-over needs {verdict.CutOverNeed}, {CutOverShare:0%}): {(verdict.CutsOver ? "past the cut-over" : "short of the cut-over")}; not at VII: {(not.Count == 0 ? "none" : verdict.Missing)}");
    }

    /// <summary>The line logged when the rule switches on.</summary>
    /// <param name="verdict">The verdict that holds.</param>
    public static string OnLine(SelfBuffVerdict verdict) =>
        string.Create(CultureInfo.InvariantCulture, $"buff: she casts every spell the bot does ({verdict.Covered} of {verdict.Total}): the bot is no longer visited for buffs");

    /// <summary>The line logged when the cut-over switches her to her own buffs while some of the bot's lines are not hers at its level.</summary>
    /// <param name="verdict">The verdict past the cut-over.</param>
    public static string CutOverOnLine(SelfBuffVerdict verdict)
    {
        ArgumentNullException.ThrowIfNull(verdict);
        return string.Create(CultureInfo.InvariantCulture, $"buff: she casts {verdict.Covered} of the bot's {verdict.Total} lines at level VII, at least the cut-over's {verdict.CutOverNeed} (the owner, 2026-11-27): the bot is no longer visited for buffs, and her own pass keeps every line up, each at the highest level she casts; not at VII: {(verdict.Covered == verdict.Total ? "none" : verdict.Missing)}");
    }

    /// <summary>The line logged when it does not hold: the missing lines and why.</summary>
    /// <param name="verdict">The verdict that does not hold.</param>
    public static string NotLine(SelfBuffVerdict verdict) =>
        string.Create(CultureInfo.InvariantCulture, $"buff: she does not cast every spell the bot does ({verdict.Covered} of {verdict.Total}): the stop at the bot stays as before; missing: {verdict.Missing}");

    /// <summary>True when a shop of <paramref name="ground"/> sells the weenie: a home vendor's ware or a town stock line.</summary>
    /// <param name="ground">The ground.</param>
    /// <param name="wcid">The weenie class id.</param>
    public static bool SoldOn(HuntingGround ground, uint wcid)
    {
        ArgumentNullException.ThrowIfNull(ground);
        return ground.PriceOf(wcid) is > 0 || ground.TownStock.Any(l => l.Wcid == wcid && l.Price > 0);
    }

    /// <summary>
    /// The rule. For each of the bot's lines: her own pass's line of that name; a spell of it her book holds whose spell table row has the bot's spell's category and a level (ACE's <c>Spell.Level</c>,
    /// <see cref="SpellFormulaRules.AceSpellLevel"/>) at least the bot's; one of those whose cast chance on her own skill reaches the bar (ACE's <c>SkillCheck.GetMagicSkillChance</c>, <see cref="GearCasts.Chance"/>);
    /// and one of those whose components the pack holds or a shop of her ground sells (<see cref="LevelFloor.ShortComponent"/>, ACE's <c>HasComponentsForSpell</c>).
    /// </summary>
    /// <param name="input">The reads.</param>
    public static SelfBuffVerdict Read(SelfBuffInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var state = input.State;
        var q = state.Self.Qualities;
        var book = state.Self.Spellbook;
        if (!q.IsKnown)
        {
            return new([], "her qualities are not read");
        }

        if (!book.IsKnown)
        {
            return new([], "her spellbook is not read");
        }

        if (!state.Self.Inventory.IsKnown)
        {
            return new([], "her pack is not read");
        }

        _ = GearInventory.CountAll(state, out var unsettled);
        if (unsettled > 0)
        {
            return new([], string.Create(CultureInfo.InvariantCulture, $"{unsettled} item(s) of her pack are not settled"));
        }

        var own = OwnEnchantments(input);
        var skills = new Dictionary<uint, (bool Ok, uint Value, string Why)>();
        var lines = new List<SelfBuffLine>(input.Bot.Lines.Count);
        foreach (var bot in input.Bot.Lines)
        {
            if (!input.Spells.TryGetValue(bot.SpellId, out var botInfo))
            {
                return new([], string.Create(CultureInfo.InvariantCulture, $"the spell table holds no row of the bot's {bot.Spell} ({bot.SpellId})"));
            }

            lines.Add(Judge(input, bot, botInfo, own, skills));
        }

        return new(lines, null);
    }

    private static SelfBuffLine Judge(SelfBuffInput input, BuffBotLine bot, SpellInfo botInfo, ImmutableArray<EnchantmentDesc> own, Dictionary<uint, (bool Ok, uint Value, string Why)> skills)
    {
        var c = CultureInfo.InvariantCulture;
        var botLevel = SpellFormulaRules.AceSpellLevel(botInfo.Power);
        var line = input.Her.LineNamed(bot.Line);
        if (line is null)
        {
            return new(bot, botLevel, SelfBuffMiss.NoLine, 0, "her own pass has no line of that name");
        }

        var book = input.State.Self.Spellbook;
        var family = new List<(ProfileSpell Spell, SpellInfo Info, int Level)>();
        foreach (var spell in line.Spells)
        {
            if (book.Knows(spell.Id) && input.Spells.TryGetValue(spell.Id, out var info) && info.Category == botInfo.Category)
            {
                family.Add((spell, info, SpellFormulaRules.AceSpellLevel(info.Power)));
            }
        }

        var reaching = family.Where(f => f.Level >= botLevel).OrderByDescending(f => f.Info.Power).ToList();
        if (reaching.Count == 0)
        {
            var best = family.OrderByDescending(f => f.Level).Select(f => f.Spell).FirstOrDefault();
            return new(bot, botLevel, SelfBuffMiss.LevelShort, 0, best is null
                ? string.Create(c, $"her book holds no spell of its family (category {botInfo.Category}); the bot casts level {Numeral(botLevel)}")
                : string.Create(c, $"her book's highest of its family is {best.Name}, level {Numeral(family.Max(f => f.Level))}; the bot casts level {Numeral(botLevel)}"));
        }

        var skillId = GearCasts.SkillOf(line.School);
        if (!skills.TryGetValue(skillId, out var skill))
        {
            var ok = GearCasts.TryCurrentSkillOver(input.State.Self.Qualities, skillId, own, out var value, out var why);
            skills[skillId] = skill = (ok, value, why);
        }

        if (!skill.Ok)
        {
            return new(bot, botLevel, SelfBuffMiss.CannotLand, 0, skill.Why);
        }

        var landing = reaching.Where(f => GearCasts.Chance(skill.Value, f.Info.Power) >= input.Bar).ToList();
        if (landing.Count == 0)
        {
            var low = reaching[^1];
            return new(bot, botLevel, SelfBuffMiss.CannotLand, 0, string.Create(c, $"{low.Spell.Name} (power {low.Info.Power}) lands at {GearCasts.Chance(skill.Value, low.Info.Power):0.00} on her own {line.School} skill {skill.Value}, under the bar {input.Bar:0.00}"));
        }

        var held = LevelFloor.HeldForAccount(input.State, line.School, input.AccountName);
        string? shortText = null;
        foreach (var f in landing)
        {
            if (held is null || !LevelFloor.ShortComponent(held, f.Info, out var need, out var weenie, out _, input.AccountName))
            {
                return new(bot, botLevel, SelfBuffMiss.None, f.Spell.Id, string.Create(c, $"{f.Spell.Name}, level {Numeral(f.Level)}, at {GearCasts.Chance(skill.Value, f.Info.Power):0.00} on skill {skill.Value}{(held is null ? "; no focus and no account: the components are not judged, as the pass does not judge them" : string.Empty)}"));
            }

            if (input.Buyable(weenie.Wcid))
            {
                return new(bot, botLevel, SelfBuffMiss.None, f.Spell.Id, string.Create(c, $"{f.Spell.Name}, level {Numeral(f.Level)}, at {GearCasts.Chance(skill.Value, f.Info.Power):0.00} on skill {skill.Value}; the pack is short of {need}, which a shop of her ground sells"));
            }

            shortText ??= string.Create(c, $"{f.Spell.Name} needs {need}, and no shop of her ground sells it");
        }

        return new(bot, botLevel, SelfBuffMiss.NoComponents, 0, shortText ?? "no component read");
    }

    /// <summary>
    /// Her enchantments with every spell of the bot's taken out, and the creature and life lines of her own pass that raise an attribute or a skill added at the highest level her book holds and her own skill
    /// lands, read again until a sweep adds nothing: the skill her own pass reaches, as its bootstrap sweep climbs (<c>BuffCycle.BootstrapSweep</c>). A line that stands already counts as it stands; a stronger
    /// one of its category wins the duel (<see cref="EnchantmentRules.Holds"/>).
    /// </summary>
    /// <param name="input">The reads.</param>
    public static ImmutableArray<EnchantmentDesc> OwnEnchantments(SelfBuffInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var q = input.State.Self.Qualities;
        var botSpells = BuffBotWire.Profiles.SelectMany(p => p.Lines).Select(l => (ushort)l.SpellId).ToHashSet();
        var own = (q.Enchantments.IsDefault ? [] : q.Enchantments).Where(e => !botSpells.Contains(e.SpellId)).ToList();
        var book = input.State.Self.Spellbook;
        var lines = input.Her.Lines.Where(l => l.Role is ProfileRole.CreatureBuff or ProfileRole.LifeBuff).ToList();
        for (var sweep = 0; sweep < 4; sweep++)
        {
            var added = false;
            foreach (var line in lines)
            {
                var set = own.ToImmutableArray();
                if (!GearCasts.TryCurrentSkillOver(q, GearCasts.SkillOf(line.School), set, out var skill, out _))
                {
                    continue;
                }

                for (var i = line.Spells.Count - 1; i >= 0; i--)
                {
                    var spell = line.Spells[i];
                    if (!book.Knows(spell.Id) || GearCasts.Chance(skill, spell.Power) < input.Bar || !input.Spells.TryGetValue(spell.Id, out var info)
                        || !BuffStatMods.BySpell.TryGetValue(spell.Id, out var mod) || !(mod.IsAttribute || mod.IsSkill))
                    {
                        continue;
                    }

                    var e = new EnchantmentDesc((ushort)spell.Id, 1, (ushort)info.Category, 0, info.Power, 0, info.Duration, 0, 0, 0, 0, mod.Type, mod.Key, (float)mod.Value, 0, default);
                    if (!EnchantmentRules.TryClassify(in e, out var bucket))
                    {
                        break;
                    }

                    e = e with { Bucket = bucket };
                    if (!own.Any(o => o.SpellCategory == e.SpellCategory && o.Bucket == e.Bucket && o.PowerLevel >= e.PowerLevel))
                    {
                        own.Add(e);
                        added = true;
                    }

                    break;
                }
            }

            if (!added)
            {
                break;
            }
        }

        return [.. own];
    }

    private static string Numeral(int level) => level >= 1 && level <= LevelFloor.Roman.Length ? LevelFloor.Roman[level - 1] : level.ToString(CultureInfo.InvariantCulture);
}
