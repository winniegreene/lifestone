using System.Globalization;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Mage;

/// <summary>What the spell plan says of one line's scroll (<see cref="ScrivenerLearnPlan.Needs"/>).</summary>
public enum LearnNeedKind
{
    /// <summary>The book lacks the target level, the character can read it (ACE's <c>CanReadScroll</c>) and a scrivener of the ground's home town sells it: a trip buys and reads it.</summary>
    Due,

    /// <summary>The book holds the target level, or a level over it that serves the line (<see cref="ScrivenerLearnPlan.HeldLevel{T}"/>).</summary>
    Known,

    /// <summary>The line's school is not trained.</summary>
    Untrained,

    /// <summary>No level of the line reaches the plan's chance on the current skill (and the line has no rung floor).</summary>
    NoLevel,

    /// <summary>The target level is not readable yet: the current skill is under its power less ACE's margin of 50 (bought once ACE lets the character read it).</summary>
    SkillShort,

    /// <summary>
    /// No scrivener of the ground's home town sells the target level (D40: V at the Master Scriveners' towns, VI at the Grand Masters'): the resupply's learn goes there by the Town Network (M6 4 t4a, closes
    /// <c>m6-scrivener-town-network</c>: <c>Scenarios.Journey.TownNetworkTrip</c> chooses the town of <see cref="LearnNeed.Towns"/>), or names the stop when no town is admitted.
    /// </summary>
    OffHome,

    /// <summary>M6 7 AK (the owner: Armor Self IV and Bludgeoning Protection Self IV first, no question): the line waits: the coin is saved for <see cref="Ladder.FirstScrolls"/>.</summary>
    Saving,

    /// <summary>
    /// M6 item 14 S3: the buff bot casts the line at level VII while its stop applies to the run (<see cref="BuffBotCover"/>): the spell plan calls no trip for it. M6 14 own buffs (the owner, 2026-11-17: she relies on her self-buffs):
    /// her own level of it is the every-spell rule's (<see cref="EverySpellPlan"/>: her bootstrap right after the gates, read on her own bootstrap), bought on her trips as her coin allows.
    /// </summary>
    BotCovers,

    /// <summary>M6 14 (<c>m6-banes</c>): the line is planned from a later character level (<see cref="ScrivenerLine.FromLevel"/>: the six other armour banes): named with the level, nothing bought until she reaches it.</summary>
    Later,

    /// <summary>A caster aura with no suitable caster or a debuff that only helps physical attacks. The plan records the reason and schedules no purchase.</summary>
    NoGain,
}

/// <summary>One level of a line the shops sell (<see cref="ScrivenerLearnPlan.ShopLevels"/>): its spell, and its power when a table the plan holds gives it.</summary>
/// <param name="SpellId">The spell id.</param>
/// <param name="Power">The spell's power (ACE's cast difficulty), or null when neither the catalog nor the climber's profile holds the spell.</param>
public readonly record struct ShopLevel(uint SpellId, uint? Power);

/// <summary>A spell required at the next opening of an enabled daily hunt.</summary>
public sealed record DailySpell(string Quest, string Line, int Level, int Opens);

/// <summary>One line's answer of the plan: the line, the target level and its spell (null when none), the kind and the numbers, and the towns that sell the target.</summary>
/// <param name="Line">The catalog line.</param>
/// <param name="Target">The target level (0 when none).</param>
/// <param name="Spell">The target level's spell, or null.</param>
/// <param name="Kind">What the plan says.</param>
/// <param name="Why">The numbers (skill, chance, power, the rung's floor).</param>
/// <param name="Towns">The towns whose catalog scriveners sell the target (empty when none).</param>
public sealed record LearnNeed(ScrivenerLine Line, int Target, ScrivenerSpell? Spell, LearnNeedKind Kind, string Why, IReadOnlyList<string> Towns)
{
    internal int? VisitTier { get; init; }

    /// <summary>
    /// M6 sprint (<c>m6-gate-learn-floor</c>, docs/session.md section 194): the rung whose gate wants this line learned at a level at or under the plan's (a gate due at her level whose line her book holds at no level at or over the
    /// gate's), or null. The plan's level and order are unchanged; the counters ask such needs first and pay them from the whole purse (<see cref="LogisticsCounters.LearnDue"/>), and the trip buys them from the whole purse.
    /// </summary>
    public string? Gate { get; init; }

    /// <summary>
    /// M6 sprint (<c>m6-gate-learn-floor</c>): the gate's own level of the line when the plan's is higher (<see cref="Gate"/> set) and that level is readable and sold at home, or null: what the counters and the trip buy in the
    /// plan's place when the whole purse does not pay the gates' plan levels and does pay theirs (one scroll of the gate's level before the plan's; the plan's level is due again once it is in the book).
    /// </summary>
    public ScrivenerSpell? GateSpell { get; init; }
}

/// <summary>
/// M6 item 1 c (D41, D40): the scrolls the spell plan learns on a ground's town trips, beside the ground's own <c>learn</c> list. The lines are the bolt line of the rung's element (<see cref="SpellPlan.BoltLineNames"/>) and the debuff lines the
/// fight can use (the element's vulnerability and Magic Yield Other), each only while its school is trained. A line's target is the highest
/// level whose chance on the CURRENT skill (<see cref="GearCasts.TryCurrentSkill"/>, the buffs counted, as ACE reads it) is at least the ladder's <see cref="Ladder.PlanCastChance"/>, never below the rung's plan level for the bolt line
/// (<see cref="LadderRung.SpellLevel"/>'s min), within the catalog's levels (I to VI; VII is the loot's, slice e). Only that level is bought, once the book holds no level that serves it (<see cref="HeldLevel{T}"/>) and ACE lets the character read it (<c>Player.CanReadScroll</c>, Player_Skills.cs 458-471 @95ef426d: <c>ResupplyRun.CanRead</c>); a scroll already in the pack is read, not bought again (the
/// resupply's step). The rung is <see cref="RungOf(Ladder, string, int, bool)"/>'s.
/// </summary>
/// <remarks>
/// M6 7 X (spells are the armor; r2b: level 10, 49 health, Armor Self I, dead to a Female Tusker in 5 s): the plan also learns the protective lines by the same rule: Armor Self, the protection line of each damage type the ground's targets carry
/// (<see cref="IncomingElements"/>, the profile's <c>damage_types</c>: data, never a constant) and the recovery lines the catalog lists (those whose value pays: Mana Renewal Self). The protective lines come after the bolt and before the
/// debuffs, ordered by the value of the step per coin (<see cref="ProtectiveValue"/>); a recovery line comes last and never calls a trip by itself (<see cref="LogisticsCounters.LearnDue"/>).
/// <para>M6 7 AD (the dance needs no Mana Conversion: ACE only discounts the cost with it, <c>Creature_Magic.cs:41-44</c> @95ef426d; r3d, level 10: dead at 8 mana with 52 stamina unused): Stamina to Mana Self comes right after the bolt, the cheapest thing on the list
/// (50 pyreals at I) and what the mana of every rung under 32 waits on. Its level is <see cref="DanceTarget"/>, not the highest at the chance. At level 10, with no Mana Conversion, Revitalize Self did not pay: a stamina point costs 0.6 mana at I, 0.92 at II, 0.89 at III and a press gives back 0.45 to 0.55.
/// M6 14 (the owner, 2026-11-14: at her level the potions go; with Mana Conversion trained, Revitalize Self then Stamina to Mana Self restores her mana): those numbers were right for level 10, and the rule now reads them live: Revitalize Self
/// (<see cref="ScrivenerLineKind.Revitalize"/>) stands right after the press, and a level of it joins the plan only when one round nets mana on her state (<see cref="RevitalizeTarget"/>: its mean boost cut to her standing stamina, through the best press, over its own
/// expected cost on her Mana Conversion), the level that nets the most; otherwise the line is named with its numbers and nothing is bought. Once a level she can pay is in the book, <c>Journey.StaminaDance.Covers</c> lets the potions go.</para>
/// <para>M6 7 AN: the "always push the next level" rule stops at these two lines on the numbers: at her size a press nets +15.6 at I, +8.5 at II, +1.3 at III and -5.8 at IV from stamina 57 (0.45 S - 10 at I), and a press plus Revitalize I is about -1 per two casts, so neither a higher
/// Stamina to Mana nor any Revitalize Self is pushed there (<see cref="DanceTarget"/> and <see cref="RevitalizeTarget"/> read it live, the higher levels come back at a stamina and a Mana Conversion where they net more). The coin's order after <see cref="Ladder.FirstScrolls"/> and the bootstrap: the drains and the heal she fights with
/// (<see cref="ScrivenerLineKind.Sustain"/>, 50 to 250 pyreals), then the regeneration lines (<see cref="ScrivenerLineKind.Recovery"/>, the owner: before more Item scrolls), then the rest.</para>
/// <para>M6 14 (<c>m6-life-through</c>, the owner's rule of 2026-11-12: an attacker her bolt cannot reach is fought with Life Magic; live that day a Tusker Crimsonback behind a torch hit her while every bolt met the torch,
/// and she knew no Harm Other): Harm Other (<see cref="ScrivenerLineKind.Attack"/>) stands right after the drains and the heal. One level is bought (<see cref="HomeFirstNeed"/>): the highest at the plan's chance on her
/// standing Life Magic that a scrivener of the ground's home town sells, so a level V the skill casts never leaves her with no Harm Other while Holtburg sells IV; once the home's level is in the book, the higher one
/// is the Town Network's, as any line's.</para>
/// <para>M6 14 (<c>m6-banes</c>, the owner's order of 2026-11-12): the item armor lines are eight: Impenetrability, Bludgeon Bane and the six other banes (Piercing, Blade, Lightning, Flame, Frost, Acid; the catalog's I to VI).
/// Each is read at the buff bar on the skill her pass reaches and bought by Harm Other's rule (<see cref="HomeFirstNeed"/>): Holtburg's Scrivener of Item Magic sells every level IV, the Master Scriveners of Item Magic level V
/// and the Grand Masters level VI, so a skill that casts V never leaves her without a line while IV is on sale at home; V and VI are the Town Network's once IV is in the book. The plan's level is one she can cast
/// (<see cref="ArmorLevelInReach"/>): a level whose scarab no vendor of the ground's trips sells is not bought; on a Holtburg ground with no town stock that is level V (the Gold Scarab), so IV stands as her level there. M6 item 14 (m6-goldscarab):
/// a ground whose town stock buys the scarab on the way out (the Gold and the Pyreal Scarab at Uziz: the Cave, the Cavern, the Abode, the Habitat, the Quarters, the Barracks) has it in reach, so V and VI are her levels there as her skill allows. Her components come with each scroll
/// (<c>ResupplyRun</c>'s scroll kit, the foci formula while she holds the Foci of Artifice: the level's scarab and its Prismatic Tapers; ACE <c>SpellFormula.GetFociFormula</c>, Entity/SpellFormula.cs:339-381 @95ef426d).
/// The six are planned from the catalog's <c>from_level</c> (<see cref="ScrivenerLine.FromLevel"/>, 32: the first level of the rung whose band ends at the level 40 the owner's order names); under it each answers
/// <see cref="LearnNeedKind.Later"/>: on the tusker rungs before it they would cut nothing (every target there deals bludgeon), while six more scrolls a level and six more casts a pass at home are coin and minutes a level 16 to 31 mage is short of.</para>
/// <para>M6 14 (<c>m6-caster</c>; the owner, 2026-11-13: the caster she wields is buffed with her own item magic, the buff bot casts none of it): the caster auras (<see cref="ScrivenerLineKind.CasterAura"/>: Spirit Drinker, Hermetic Link,
/// Defender) come after the item armor lines and before the debuffs: every line that keeps her alive first. Their order is the file's, by what each adds to her hour at the ladder's <c>caster_score</c> weights (Spirit Drinker V: +5% bolt
/// damage on a caster of the bolt's element, about 2.5%; Hermetic Link V: x1.5 on the Wand's 0.06, about 0.6%; Defender V: +0.13 melee defence, about 0.3%). Each is read at the buff bar on the standing skill and bought by the banes' rule
/// (<see cref="HomeFirstNeed"/>: Holtburg's Scrivener of Item Magic sells IV, the Master Scriveners V, the Grand Masters VI), and planned only while it adds to a caster she holds (<see cref="CasterGain"/>, else
/// <see cref="LearnNeedKind.NoGain"/>).</para>
/// </remarks>
public static class ScrivenerLearnPlan
{
    /// <summary>
    /// The travel spells her travel rule casts, in the catalog's order, which the plan buys, each at the buff bar on the live skill (<see cref="IsBuffLine"/>): Lifestone Recall and Lifestone Tie (the tie only serves the recall,
    /// ACE's LinkedLifestone, WorldObject_Magic.cs:966-976 @95ef426d), then Primary Portal Recall 48 (power 100) and Primary Portal Tie 47 (power 150), all Item Enchantment (scriveners.json). ACE's
    /// <c>HandleCastSpell_PortalLink</c> (WorldObject_Magic.cs:955-1024 @95ef426d) ties a portal whose use requirements she meets and that is not NoTie; the rule ties where the profile's entry is tieable
    /// (<see cref="Scenarios.Journey.RungRoute"/>'s tie leg) and recalls while the tie stands (<see cref="Autopilot.AutopilotTravelRule.Out"/>). Portal Recall and the secondary tie are cast by no rule of hers and stay unbought.
    /// </summary>
    public static IReadOnlyList<string> TravelLines { get; } = ["Lifestone Recall", "Lifestone Tie", "Primary Portal Recall", "Primary Portal Tie"];

    /// <summary>
    /// M6 item 14 (the den run): the two travel lines the order adds, read before every other line (<see cref="LinesFor"/>'s <c>orderLines</c>): Primary Portal Tie 47 (power 150) and Primary Portal Recall 48 (power 100), both Item
    /// Enchantment and both sold by the Journeyman Scrivener of Item Magic 20213 (scriveners.json). They are travel lines of every climb too (<see cref="TravelLines"/>); the order reads them first.
    /// </summary>
    public static IReadOnlyList<string> DenRunLines { get; } = ["Primary Portal Tie", "Primary Portal Recall"];

    // Only the Upper Level order adds the untied return. Keep it off the
    // ordinary level-up travel list and out of the two portal ties.
    internal static IReadOnlyList<string> UpperLevelLines { get; } = ["Portal Recall"];

    /// <summary>The catalog's levels of a line (I to VI); VII is the loot's (D4).</summary>
    public const int CatalogLevels = 6;

    /// <summary>The element-free debuff lines considered for purchases and carried scrolls.</summary>
    public static IReadOnlyList<string> PlainDebuffLines { get; } = ["Imperil Other", "Vulnerability Other", "Magic Yield Other"];

    /// <summary>
    /// The rung the spell plan plans for on <paramref name="groundKey"/> at <paramref name="level"/>: the one answer the trip's plan, the counters' learn trigger, the held scrolls, the every-spell step and the scroll keep all read
    /// (docs/session.md section 68). A rung that names the ground first: the ground it plays (<see cref="PlayedGround"/>) or, M6 redoubt, its outdoor fallback (<see cref="RungFallback"/>), the one whose band holds the level when
    /// several do. A ground no rung names (an alternate, a trial's or a job's ground) is, for a character the ladder builds (<paramref name="climber"/>, <see cref="CharacterPolicy.PlaysLadder"/>), the rung of her level, the rung
    /// owner's (<see cref="Autopilot.RungOwner.LevelRung"/>): she hunts it on her way up, so that rung's lines are hers there. For any other character, or an unread level, it is null, and the ground's own list stands (BSD Mage's den).
    /// </summary>
    /// <param name="ladder">The ladder.</param>
    /// <param name="groundKey">The ground's profile key.</param>
    /// <param name="level">The character's level.</param>
    /// <param name="climber">True for a character the ladder builds; false (the default) for any other.</param>
    public static LadderRung? RungOf(Ladder ladder, string groundKey, int level, bool climber = false)
    {
        ArgumentNullException.ThrowIfNull(ladder);
        var naming = ladder.Rungs.Where(r => string.Equals(PlayedGround(r), groundKey, StringComparison.Ordinal) || RungFallback.Names(r, groundKey)).ToList();
        return naming.FirstOrDefault(r => r.Band.Holds(level)) ?? naming.LastOrDefault(r => r.Band.From <= level) ?? naming.FirstOrDefault()
            ?? (climber && level >= 1 ? Autopilot.RungOwner.LevelRung(ladder, level, questDone: null) : null);
    }

    /// <summary><see cref="RungOf(Ladder, string, int, bool)"/> for the session's character: her level and her policy, read from <paramref name="state"/>.</summary>
    /// <param name="ladder">The ladder.</param>
    /// <param name="groundKey">The ground's profile key.</param>
    /// <param name="state">The session's read model.</param>
    public static LadderRung? RungOf(Ladder ladder, string groundKey, GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return RungOf(ladder, groundKey, state.Self.Qualities.Level, state.Policy.PlaysLadder);
    }

    /// <summary>
    /// The ground a rung plays: its own ground when that profile exists (not pending), else its first alternate whose profile exists, else null (a quest rung, or nothing to play yet). A ground listed only as a later alternate (the den, the
    /// Holding rung's second) is not a ladder ground here, so BSD Mage's den trips are unchanged.
    /// </summary>
    /// <param name="rung">The rung.</param>
    public static string? PlayedGround(LadderRung rung)
    {
        ArgumentNullException.ThrowIfNull(rung);
        return !rung.Pending && rung.GroundKey is { } own ? own : rung.Alternates.FirstOrDefault(a => !a.Pending)?.GroundKey;
    }

    /// <summary>ACE's <c>DamageType</c> bits by war element (ACE.Entity/Enum/DamageType.cs:12-18 @95ef426d).</summary>
    private static readonly (uint Bit, string Element)[] DamageBits = [(0x1, "slash"), (0x2, "pierce"), (0x4, "bludgeon"), (0x8, "cold"), (0x10, "fire"), (0x20, "acid"), (0x40, "electric")];

    /// <summary>
    /// M6 7 X: the elements of the damage the ground's targets deal (the OR of the <see cref="GroundRole.Target"/> rows' <see cref="GroundTarget.DamageTypes"/>, the profile's <c>damage_types</c>, whose 0x0004 is bludgeon); an avoided creature
    /// is not fought and does not count. Empty when no target says (the outdoor outskirts' creatures carry no such field: their rung learns no protection line, <c>TODO(m6-outskirts-damage-types)</c>, logged by the trip).
    /// </summary>
    /// <param name="ground">The ground.</param>
    public static IReadOnlyList<string> IncomingElements(HuntingGround ground)
    {
        ArgumentNullException.ThrowIfNull(ground);
        var mask = 0u;
        foreach (var target in ground.Targets)
        {
            if (target.Role == GroundRole.Target)
            {
                mask |= target.DamageTypes;
            }
        }

        return [.. DamageBits.Where(b => (mask & b.Bit) != 0).Select(b => b.Element)];
    }

    /// <summary>The lines the plan learns on <paramref name="rung"/>: the element's bolt line, Stamina to Mana Self, Revitalize Self (M6 14), the bootstrap, Armor Self and the protection lines of <see cref="IncomingElements"/>, the sustain lines, the regeneration lines, the other self buffs, the item armor lines (the catalog's order: Impenetrability, Bludgeon Bane, then the six other banes), the element's vulnerability and <see cref="PlainDebuffLines"/> (each that the catalog holds).</summary>
    /// <param name="rung">The rung.</param>
    /// <param name="catalog">The scrivener catalog.</param>
    /// <param name="ground">The rung's ground, or null to read it from the catalog of grounds (<see cref="PlayedGround"/>).</param>
    /// <param name="orderLines">M6 item 14: the travel lines an order adds (<see cref="DenRunLines"/>), first in the list, or null: none. M6 14 the element line: also the bolt lines a job needs (<see cref="JobBolt.Needs"/>), learned by the same rule as the rung's.</param>
    /// <param name="role">The role that learns them: a buff line it does not cast on itself (<see cref="CharacterRole.Casts"/>) is left out. A role that casts nothing in the field (<see cref="CharacterRole.CastsInTheField"/>) learns what it casts on itself and nothing else: a recall in its book would be tried on every way home. Null (the default): the war mage's, whose profile casts every one the catalog lists.</param>
    public static IReadOnlyList<ScrivenerLine> LinesFor(LadderRung rung, ScrivenerCatalog catalog, HuntingGround? ground = null, IReadOnlyList<string>? orderLines = null, CharacterRole? role = null)
    {
        ArgumentNullException.ThrowIfNull(rung);
        ArgumentNullException.ThrowIfNull(catalog);
        var lines = new List<ScrivenerLine>();
        if (orderLines is { Count: > 0 })
        {
            lines.AddRange(orderLines.Select(catalog.Line).OfType<ScrivenerLine>().Where(l => l.Kind is ScrivenerLineKind.Travel or ScrivenerLineKind.Bolt)); // M6 item 14: the order's scrolls first; M6 14 the element line: and the bolt line a job needs (JobBolt)
        }

        if (rung.Element is { } element)
        {
            lines.AddRange(catalog.Lines.Where(l => l.Kind == ScrivenerLineKind.Bolt && l.Element == element));
        }

        lines.AddRange(catalog.Lines.Where(l => l.Kind == ScrivenerLineKind.Dance));
        lines.AddRange(catalog.Lines.Where(l => l.Kind == ScrivenerLineKind.Revitalize)); // M6 14 (the owner, 2026-11-14): the dance's stamina, right after the press; a level only when a round nets mana (RevitalizeTarget)
        lines.AddRange(catalog.Lines.Where(l => l.Kind == ScrivenerLineKind.SelfBuff && BuffReach.Bootstrap.Contains(l.Name, StringComparer.Ordinal))); // M6 7 AK: the owner's: the bootstrap first
        lines.AddRange(catalog.Lines.Where(l => l.Kind == ScrivenerLineKind.Armor));
        var played = ground ?? (PlayedGround(rung) is { } key ? GroundCatalog.TryGet(key) : null);
        if (played is not null)
        {
            var incoming = IncomingElements(played);
            lines.AddRange(catalog.Lines.Where(l => l.Kind == ScrivenerLineKind.Protection && incoming.Contains(l.Element ?? string.Empty, StringComparer.Ordinal)));
        }

        lines.AddRange(catalog.Lines.Where(l => l.Kind == ScrivenerLineKind.Travel && TravelLines.Contains(l.Name, StringComparer.Ordinal))); // Lifestone Recall and Tie, then the primary portal tie and recall: right after the protections the first scrolls name, before the drains
        lines.AddRange(catalog.RoleLines.Concat(catalog.Lines).Where(l => l.Kind == ScrivenerLineKind.Sustain)); // M6 7 AN: the brief's coin order: Drain Health I and II, Drain Stamina I, Heal Self II
        lines.AddRange(catalog.Lines.Where(l => l.Kind == ScrivenerLineKind.Attack)); // M6 14 (m6-life-through): Harm Other, with the drains she fights with
        lines.AddRange(catalog.Lines.Where(l => l.Kind == ScrivenerLineKind.Recovery)); // M6 7 AN (the owner): right after the two Life IVs and the bootstrap, before more Item scrolls
        lines.AddRange(catalog.RoleLines.Concat(catalog.Lines).Where(l => l.Kind == ScrivenerLineKind.SelfBuff && !BuffReach.Bootstrap.Contains(l.Name, StringComparer.Ordinal))); // the mastery a role attacks with, then the file's order: the masteries, the attributes, Invulnerability
        lines.AddRange(catalog.Lines.Where(l => l.Kind == ScrivenerLineKind.ItemArmor));
        lines.AddRange(catalog.Lines.Where(l => l.Kind == ScrivenerLineKind.CasterAura)); // M6 14 (m6-caster): after every line that keeps her alive, before the debuffs; the file's order: Spirit Drinker, Hermetic Link, Defender (by what each adds to her hour)

        if (rung.Element is { } debuffElement)
        {
            lines.AddRange(catalog.Lines.Where(l => l.Kind == ScrivenerLineKind.Debuff && l.Element == debuffElement));
        }

        foreach (var name in PlainDebuffLines)
        {
            if (catalog.Line(name) is { } line)
            {
                lines.Add(line);
            }
        }

        role ??= CharacterRole.WarMage;
        var roleLines = catalog.RoleLines;
        bool ForTheField(ScrivenerLine line) => line.Kind == ScrivenerLineKind.Travel || (!IsBuffLine(line.Kind) && !roleLines.Contains(line));
        return [.. lines.Distinct().Where(l => (role.CastsInTheField && ForTheField(l)) || role.Casts(catalog.LineSpells(l.Name).Select(s => s.SpellId)))]; // a job's bolt line that is also the rung's is one line
    }

    /// <summary>The elements of <see cref="IncomingElements"/> the catalog holds no protection line for, which the plan cannot learn (logged by the trip). The catalog sells all seven elements' lines, so this is empty unless the catalog loses one.</summary>
    /// <param name="ground">The ground.</param>
    /// <param name="catalog">The scrivener catalog.</param>
    public static IReadOnlyList<string> UncoveredElements(HuntingGround ground, ScrivenerCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(catalog);
        return [.. IncomingElements(ground).Where(e => !catalog.Lines.Any(l => l.Kind == ScrivenerLineKind.Protection && l.Element == e))];
    }

    /// <summary>The plan's answer for every line of the rung (see the class remarks). Allocates: call it on a trip or when the inputs changed, not per frame.</summary>
    /// <param name="ground">The ground (its home town).</param>
    /// <param name="rung">The rung (<see cref="RungOf(Ladder, string, int, bool)"/>).</param>
    /// <param name="chance">The plan's chance (<see cref="Ladder.PlanCastChance"/>).</param>
    /// <param name="q">The player's qualities.</param>
    /// <param name="book">The spellbook.</param>
    /// <param name="catalog">The scrivener catalog.</param>
    /// <param name="ladder">M6 7 AK: the ladder whose buff bar (<see cref="Ladder.PlanBuffChance"/>) reads the buff lines on the skill the bootstrap reaches (<see cref="BuffReach"/>) and whose <see cref="Ladder.FirstScrolls"/> the coin is saved for; null: the plan of before.</param>
    /// <param name="botCovers">
    /// The bot's profile that covers her lines for the run (<see cref="BuffBotCover.Covering"/>: the profile the run asks the bot for, while the cover is on): each line it casts answers <see cref="LearnNeedKind.BotCovers"/> (never due, so never bought or read), the first scrolls it casts are no
    /// goal the coin is saved for, and her own buff lines (the item lines, the travel lines) are read on the skill that profile's lines give (<see cref="BuffReach.WalkUnder"/>). Null (the default): no line is the bot's.
    /// </param>
    /// <param name="orderLines">M6 item 14: the travel lines an order adds, read first (<see cref="DenRunLines"/>), or null: none.</param>
    /// <param name="casters">M6 14 (<c>m6-caster</c>): what the caster auras add to the casters she holds (<see cref="CasterGain.Of"/>), or null: not read, so none of the three is bought (named).</param>
    /// <param name="dailySpells">Missing prerequisites read on this town visit. They never call a recall from the field.</param>
    /// <param name="role">The role that learns them (<see cref="LinesFor"/>). Null (the default): the war mage's.</param>
    public static IReadOnlyList<LearnNeed> Needs(HuntingGround ground, LadderRung rung, double chance, PlayerQualities q, Spellbook book, ScrivenerCatalog catalog, Ladder? ladder = null, BuffBotProfile? botCovers = null, IReadOnlyList<string>? orderLines = null, CasterGain? casters = null, IReadOnlyList<DailySpell>? dailySpells = null, CharacterRole? role = null)
    {
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(q);
        ArgumentNullException.ThrowIfNull(book);
        role ??= CharacterRole.WarMage;
        var needs = new List<LearnNeed>();
        var reach = ladder is null ? null : BuffReach.WalkUnder(q, ladder.PlanBuffChance, (line, level) => role.Buffs.LineNamed(line) is not null && catalog.LineSpells(line).Any(s => s.Level == level), botCovers, role.PlansCountInnate);
        var standing = ladder is null ? null : Standing(q, book, catalog, ladder, botCovers, role); // the stable inputs, one read for every line
        var stable = standing is null || ladder is null ? null : new StableRead(standing, BuffReach.StandingBoost(standing, ladder.PlanBuffChance, EnduranceLine, (l, level) => BookHolds(book, catalog, l, level), botCovers), role);
        foreach (var line in LinesFor(rung, catalog, ground, orderLines, role))
        {
            if (botCovers is not null && BuffBotCover.Covers(botCovers, line.Name))
            {
                needs.Add(new LearnNeed(line, 0, null, LearnNeedKind.BotCovers, BuffBotCover.Note(botCovers, line.Name), []));
                continue;
            }

            // FightDebuffs scores both at zero for a war mage. Elemental vulnerabilities still help her bolts.
            if (line.Kind == ScrivenerLineKind.Debuff && line.Name is "Imperil Other" or "Vulnerability Other")
            {
                needs.Add(new LearnNeed(line, 0, null, LearnNeedKind.NoGain, "only improves melee or missile attacks", []));
                continue;
            }

            if (line.Kind == ScrivenerLineKind.CasterAura && (casters ?? CasterGain.Unread).NoGain(line.Name) is { } noGain)
            {
                // M6 14 (m6-caster): an aura that adds to no caster she holds is not bought: named, nothing spent
                needs.Add(new LearnNeed(line, 0, null, LearnNeedKind.NoGain, noGain, []));
                continue;
            }

            if (line.FromLevel is { } from && q.Level < from)
            {
                // M6 14 (m6-banes): a line planned from a later level: named, never due, so the low rungs' coin order and pass are as before
                needs.Add(new LearnNeed(line, 0, null, LearnNeedKind.Later, string.Create(CultureInfo.InvariantCulture, $"planned from level {from} (scriveners.json from_level; she is level {q.Level}): no dedicated trip before then"), []));
                continue;
            }

            var steps = reach?.Steps.Where(s => s.Line == line.Name).ToList();
            if (steps is { Count: > 1 })
            {
                // the bootstrap climbs by its own steps: each level it stands on is a scroll of its own, unless a level she holds serves it on the skill that step is cast on (Need's held read)
                needs.AddRange(steps.Select(s => Need(ground, rung, chance, q, book, catalog, line, ladder, reach, s.Level, stable)).Where(n => n.Kind != LearnNeedKind.Known));
                continue;
            }

            if (line.Kind == ScrivenerLineKind.Sustain)
            {
                // M6 7 AN: every level up to the plan's is a scroll of its own, lowest first (Drain Health I and II): the top level alone would leave a fresh book without I.
                // M6 sprint (live 2026-11-19 03:16-03:23 UTC, run 4, level 9, Life Magic 158 standing): every level the catalog holds was planned, capped only by what ACE lets her read, so the plan bought Heal Self IV (cast
                // chance 0.636) and Drain Health Other IV (her level at the plan's 0.95 was II) and sent her by the Town Network to Dryreach for Heal Self V (chance 0.050, 10,000 pyreals, its Gold Scarabs not held). Now the
                // levels stop at the plan's level on her skill (Need's target at the plan's chance), level I at the least. Each level is a tool of its own (the fight takes the level that fits), so no other level serves it.
                var top = Math.Max(1, Need(ground, rung, chance, q, book, catalog, line, ladder, reach, 0, stable).Target);
                var missing = catalog.LineSpells(line.Name).Where(s => s.Level <= top).Select(s => Need(ground, rung, chance, q, book, catalog, line, ladder, reach, s.Level, stable, alone: true)).Where(n => n.Kind != LearnNeedKind.Known).ToList();
                if (missing.Count > 0)
                {
                    needs.AddRange(missing);
                    continue;
                }
            }

            var need = line.Kind is ScrivenerLineKind.Attack or ScrivenerLineKind.ItemArmor or ScrivenerLineKind.CasterAura ? HomeFirstNeed(ground, rung, chance, q, book, catalog, line, ladder, reach, stable) : Need(ground, rung, chance, q, book, catalog, line, ladder, reach, 0, stable);
            need = GateFloor(ground, rung, chance, q, book, catalog, line, ladder, reach, stable, need); // M6 sprint (m6-gate-learn-floor): tagged with the gate that wants it, its own level the fallback
            needs.Add(line.Kind == ScrivenerLineKind.CasterAura && casters is not null ? need with { Why = need.Why + "; it adds to her caster: " + casters.On(line.Name) } : need);
        }

        List<LearnNeed> dailyRemote = [];
        if (dailySpells is { Count: > 0 })
        {
            foreach (var daily in dailySpells.OrderBy(d => d.Opens).ThenByDescending(d => d.Level))
            {
                if (catalog.Line(daily.Line) is not { } line ||
                    dailyRemote.Any(n => n.Line == line && n.Target >= daily.Level) ||
                    catalog.LineSpells(daily.Line).FirstOrDefault(s => s.Level == daily.Level) is not { } spell ||
                    (botCovers is not null && BuffBotCover.Covers(botCovers, line.Name)) ||
                    !GearCasts.TryCurrentSkill(q, GearCasts.SkillOf(line.School), out var skill, out _))
                {
                    continue;
                }

                var (planSkill, planChance) = CastPlan(line, standing?.SkillOf(line.School) ?? skill, chance, ladder, reach, role);
                if (SpellPlan.Chance(planSkill, spell.Power) < planChance ||
                    (line.Kind == ScrivenerLineKind.ItemArmor && ArmorLevelInReach(ground, daily.Level, out _) is var cap and > 0 && cap < daily.Level))
                {
                    continue;
                }

                var why = $"daily {daily.Quest} at level {daily.Opens} needs {spell.Name} or higher";
                var existing = needs.FindIndex(n => n.Line == line && n.Target >= daily.Level &&
                    (n.VisitTier is not null || n.Kind is LearnNeedKind.Due or LearnNeedKind.OffHome or LearnNeedKind.Known));
                if (existing >= 0)
                {
                    var planned = needs[existing] with { Why = $"{why}. {needs[existing].Why}" };
                    if (planned.Kind == LearnNeedKind.OffHome && daily.Opens <= q.Level + 1)
                    {
                        needs.RemoveAt(existing);
                        dailyRemote.Add(planned);
                    }
                    else
                    {
                        needs[existing] = planned;
                    }
                    continue;
                }

                var need = Need(ground, rung, chance, q, book, catalog, line, ladder, reach, daily.Level, stable);
                if (need.Kind is not (LearnNeedKind.Due or LearnNeedKind.OffHome)) continue;

                // Earlier than the level before it opens, only use an already funded visit to this seller.
                if (daily.Opens > q.Level + 1)
                {
                    need = need with { Kind = LearnNeedKind.Later, VisitTier = daily.Level };
                }

                // Item armour has one target. Replace the home substitute (or the
                // not-yet-planned line) instead of buying it alongside the required rank.
                if (line.Kind == ScrivenerLineKind.ItemArmor)
                {
                    needs.RemoveAll(n => n.Line == line && n.Target < daily.Level && n.Kind is LearnNeedKind.Due or LearnNeedKind.Later);
                }

                var destination = need.Kind == LearnNeedKind.OffHome ? dailyRemote : needs;
                destination.Add(need with { Why = $"{why}. {need.Why}" });
            }
        }

        var sorted = ByValue(needs, ground, book, catalog);
        // Only one remote town is visited per trip. Include ordinary upgrades
        // that also satisfy a daily, without disturbing the order of home gates.
        if (dailyRemote.Count > 0)
        {
            var first = sorted.FindIndex(n => n.Kind == LearnNeedKind.OffHome);
            sorted.InsertRange(first < 0 ? sorted.Count : first, dailyRemote);
        }

        return ladder is null || reach is null ? sorted : SavedFor(sorted, ground, rung, chance, q, book, catalog, ladder, reach, botCovers, stable);
    }

    /// <summary>
    /// M6 sprint (<c>m6-gate-learn-floor</c>, docs/session.md section 194; sprint run 5, cache/m6/sprint/run5/step3-levelup.log 2026-11-19 14:51:05 to 15:09:45 UTC: at level 10 the burrow gate read "Impenetrability III learned: NOT
    /// MET (not in the book)" and "Bludgeon Bane III learned: NOT MET" 38 times, and the counters said "learn held back: 8 scroll(s) are wanted (20000 pyreals; the first Lifestone Recall, 1000) and the purse 2231 does not pay the next 2
    /// inside the trip's share (60%)" at 15:02:58; both level III scrolls are Value 20 (ace_world weenies 2843 and 2793, weenie_properties_int type 19, read-only SELECT), 1,000 pyreals at Holtburg's scriveners as Lifestone Recall's Value
    /// 20 is (the 15:21:39 learn lines), so the 2,051 to 2,231 she held paid both, while the plan's IV (Value 100, 5,000 each) did not; she stayed 1,120 s on the 5-9 rung): a due need of a line that a gate due at her level wants learned
    /// at the plan's level or under, with no level at or over the gate's in her book (<see cref="GateWant"/>), is tagged with that gate (<see cref="LearnNeed.Gate"/>); when the plan's level is higher, the gate's own level, readable and
    /// sold at home, rides along (<see cref="LearnNeed.GateSpell"/>) for the counters and the trip to buy when the whole purse pays it and not the plan's. The plan's level, kind and order are never changed here (the first scrolls'
    /// saving, the bootstrap's steps and the banes' home-first rule stand), and a need under the gate's level (her skill does not reach it at the bar) or not due is left as it is. A line the buff bot covers never comes here (it answers
    /// <see cref="LearnNeedKind.BotCovers"/> before).
    /// </summary>
    private static LearnNeed GateFloor(HuntingGround ground, LadderRung rung, double chance, PlayerQualities q, Spellbook book, ScrivenerCatalog catalog, ScrivenerLine line, Ladder? ladder, BuffReachResult? reach, StableRead? stable, LearnNeed need)
    {
        if (ladder is null || need.Kind != LearnNeedKind.Due || GateWant(ladder, q.Level, catalog, line, book) is not { } want || need.Target < want.Level)
        {
            return need;
        }

        if (need.Target == want.Level)
        {
            return need with { Gate = want.Gate }; // the plan's reason stands as it is: the trip's and the counters' lines say the gate's part (GateNote)
        }

        var floor = Need(ground, rung, chance, q, book, catalog, line, ladder, reach, want.Level, stable);
        return need with { Gate = want.Gate, GateSpell = floor is { Kind: LearnNeedKind.Due, Spell: { } gateSpell } ? gateSpell : null };
    }

    /// <summary>M6 sprint (<c>m6-gate-learn-floor</c>): a gate need's part in words, for the trip's and the counters' lines (the plan's own reason is left as it is), or empty for a need no gate wants.</summary>
    /// <param name="need">The need.</param>
    public static string GateNote(LearnNeed need)
    {
        ArgumentNullException.ThrowIfNull(need);
        return need.Gate is not { } gate
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture, $"; the {gate} gate wants {need.Line.Name} learned at this level or under, and her book holds no level of it at or over the gate's: asked first, from the whole purse{(need.GateSpell is { } s ? $"; {s.Name} in its place when the whole purse pays the gate's level and not the plan's" : string.Empty)} (m6-gate-learn-floor)");
    }

    /// <summary>
    /// M6 sprint (<c>m6-gate-learn-floor</c>): the highest level a gate due at <paramref name="level"/> (a gate whose rung's band starts at or under it, <see cref="Ladder.Gates"/>) wants <paramref name="line"/> learned at, where her book holds
    /// no level of the line at or over it (<see cref="RungGateRule.BookKnows"/>), with that gate's rung; null when none. The gate's line and the catalog's are matched by their spells (<see cref="RungGateRule.LineOf"/> on the climber's
    /// profile). Pure.
    /// </summary>
    /// <param name="ladder">The ladder.</param>
    /// <param name="level">Her level.</param>
    /// <param name="catalog">The scrivener catalog.</param>
    /// <param name="line">The catalog line.</param>
    /// <param name="book">Her spellbook.</param>
    public static (string Gate, int Level)? GateWant(Ladder ladder, int level, ScrivenerCatalog catalog, ScrivenerLine line, Spellbook book)
    {
        ArgumentNullException.ThrowIfNull(ladder);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(book);
        var ids = catalog.LineSpells(line.Name).Select(s => s.SpellId).ToHashSet();
        if (ids.Count == 0)
        {
            return null;
        }

        var knows = RungGateRule.BookKnows(BuffProfiles.Climber, book.Knows);
        (string Gate, int Level)? best = null;
        foreach (var gate in ladder.Gates)
        {
            if (ladder.Rungs.FirstOrDefault(r => r.Key == gate.Rung) is not { } gateRung || gateRung.Band.From > level)
            {
                continue; // a gate she has not reached yet
            }

            foreach (var gateLine in gate.Lines)
            {
                if (BuffProfiles.Climber.LineNamed(gateLine.Line) is null && !BuffProfiles.Climber.BuffOrder.Any(l => string.Equals(l.DatRoot, gateLine.Line, StringComparison.Ordinal)))
                {
                    continue; // RungGateRule.LineOf names it loudly where the gate is read
                }

                var profile = RungGateRule.LineOf(BuffProfiles.Climber, gateLine.Line);
                if (!profile.Spells.Any(s => ids.Contains(s.Id)) || knows(gateLine.Line, gateLine.Level) || (best is { } b && b.Level >= gateLine.Level))
                {
                    continue;
                }

                best = (gate.Rung, gateLine.Level);
            }
        }

        return best;
    }

    /// <summary>The stable inputs of one plan read: the standing skills, the standing Endurance line's points and the role.</summary>
    private sealed record StableRead(BuffReachResult Skills, int EnduranceBoost, CharacterRole Role);

    /// <summary>
    /// M6 14 T (live, 2026-11-12 05:23 UTC: the visit's plan read Stamina to Mana Self II as the target, at Life Magic 206 and a stamina of 89; the visit then spent 69,280 experience, and 80 s later the counters read level III, at 210 and 92, and
    /// called a trip the visit had just not served): what the plan reads a line's level on. Never the enchantments on her at the moment of the read (a buff that lapsed, one not yet cast, a creature's debuff), which differ between the
    /// counters' read in the field and the trip's read in town: her raw attributes, ranks and vitae with the lines she keeps standing (<see cref="BuffReach.WalkUnder"/>: the buff bot's where it covers her and its round casts them, else the levels
    /// her own book holds). The counters and the trip both come here through <see cref="Needs"/>, so the same character gives the same answer; what still moves it is hers and lasting: a rank, a level, a scroll read, the vitae.
    /// </summary>
    /// <param name="q">The player's qualities.</param>
    /// <param name="book">The spellbook.</param>
    /// <param name="catalog">The scrivener catalog.</param>
    /// <param name="ladder">The ladder (its buff bar).</param>
    /// <param name="bot">The buff bot's profile that covers its lines (<see cref="BuffBotCover.Covering"/>), or null (the default) while none does.</param>
    /// <param name="role">The character's role (<see cref="CharacterRole.PlansCountInnate"/>). Null (the default): the war mage's.</param>
    /// <returns>The standing skills, or null when Focus or Self is not read (the caller then reads the current skill, as before).</returns>
    public static BuffReachResult? Standing(PlayerQualities q, Spellbook book, ScrivenerCatalog catalog, Ladder ladder, BuffBotProfile? bot = null, CharacterRole? role = null)
    {
        ArgumentNullException.ThrowIfNull(q);
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(ladder);
        return BuffReach.WalkUnder(q, ladder.PlanBuffChance, (line, level) => BookHolds(book, catalog, line, level), bot, (role ?? CharacterRole.WarMage).PlansCountInnate);
    }

    /// <summary>The walk's probe of one level (<see cref="BuffReach.Walk"/> takes the highest it casts at the bar itself), so the level alone is asked.</summary>
    private static bool BookHolds(Spellbook book, ScrivenerCatalog catalog, string line, int level) => HeldLevel(book.Knows, ShopLevels(catalog, line), static l => l.SpellId, level, level) > 0;

    /// <summary>The line of the stamina's attribute buff, which she keeps standing as the others.</summary>
    public const string EnduranceLine = "Endurance Self";

    /// <summary>
    /// The stamina's maximum the dance line's level is read on (<see cref="BuffReach.TryStandingMaximum"/>): with the Endurance line she keeps standing (<see cref="BuffReach.StandingBoost"/>), never the stamina she holds. False when the
    /// vital is not read.
    /// </summary>
    /// <param name="q">The player's qualities.</param>
    /// <param name="enduranceBoost">The standing Endurance line's points.</param>
    /// <param name="max">The standing maximum.</param>
    public static bool TryStandingStamina(PlayerQualities q, int enduranceBoost, out uint max) => BuffReach.TryStandingMaximum(q, MageTemplate.MaxStamina, MageTemplate.Endurance, enduranceBoost, out max);

    /// <summary>True for a line read on the bootstrap's skill at the buff bar.</summary>
    /// <param name="kind">The line's kind.</param>
    public static bool IsBuffLine(ScrivenerLineKind kind) => kind is ScrivenerLineKind.SelfBuff or ScrivenerLineKind.ItemArmor or ScrivenerLineKind.Armor or ScrivenerLineKind.Protection or ScrivenerLineKind.Recovery or ScrivenerLineKind.Travel or ScrivenerLineKind.CasterAura; // M6 7 AS: the travel lines are read at the buff bar too; M6 14 (m6-caster): the caster auras

    /// <summary>
    /// M6 7 AK (the owner: Armor Self IV and Bludgeoning Protection Self IV before any other level III or IV scroll, no question; on a short purse she saves for them): once every goal of <see cref="Ladder.FirstScrolls"/> casts at the bar on the skill the catalog's levels reach, its
    /// missing goals stand right after the bolt and the dance, in the file's order, and every other due line waits (<see cref="LearnNeedKind.Saving"/>, named) until none is missing. A goal is missing when its own need is not known: a level she
    /// holds at or over it serves it as it serves any need (<see cref="HeldLevel{T}"/>).
    /// </summary>
    private static List<LearnNeed> SavedFor(IReadOnlyList<LearnNeed> sorted, HuntingGround ground, LadderRung rung, double chance, PlayerQualities q, Spellbook book, ScrivenerCatalog catalog, Ladder ladder, BuffReachResult reach, BuffBotProfile? botCovers = null, StableRead? stable = null)
    {
        // M6 item 14 S3: a first scroll the buff bot casts is no goal: nothing is saved for a scroll that is never bought (every goal covered: the list stands as sorted).
        var goals = ladder.FirstScrolls.Where(g => !(botCovers is not null && BuffBotCover.Covers(botCovers, g.Line))).Select(g => (Goal: g, Line: catalog.Line(g.Line), Spell: catalog.LineSpells(g.Line).FirstOrDefault(s => s.Level == g.Level))).Where(g => g.Line is not null && g.Spell is not null).ToList();
        var missing = goals.Select(g => (g.Spell, Need: Need(ground, rung, chance, q, book, catalog, g.Line!, ladder, reach, g.Goal.Level, stable))).Where(g => g.Need.Kind != LearnNeedKind.Known).ToList();
        var inReach = goals.Count > 0 && goals.All(g => SpellPlan.Chance(reach.SkillOf(g.Line!.School), g.Spell!.Power) >= ladder.PlanBuffChance);
        if (missing.Count == 0 || !inReach)
        {
            return [.. sorted];
        }

        var ids = goals.Select(g => g.Spell!.SpellId).ToHashSet();
        var total = missing.Sum(g => ground.PriceOf(g.Spell!.ScrollWcid) ?? 0);
        var note = string.Create(CultureInfo.InvariantCulture, $"saving for {string.Join(", ", missing.Select(g => g.Spell!.Name))}: {total:N0} pyreals, the owner's first scrolls");
        static bool Ahead(LearnNeed n) => n.Line.Kind is ScrivenerLineKind.Bolt or ScrivenerLineKind.Dance && n.Target <= 2; // the cheap lines she fights with; "any other level III or IV scroll" waits, Flame Bolt III among them
        var head = sorted.Where(Ahead).ToList();
        head.AddRange(missing.Select(g => g.Need));
        head.AddRange(sorted.Where(n => !Ahead(n) && (n.Spell is null || !ids.Contains(n.Spell.SpellId))).Select(n => n.Kind == LearnNeedKind.Due ? n with { Kind = LearnNeedKind.Saving, Why = n.Why + ": " + note } : n));
        return head;
    }

    /// <summary>M6 7 X: the protective lines (their block stands where <see cref="LinesFor"/> puts it) in the order of the value of the step per coin, highest first; a tie keeps the catalog's order, a line with no step last.</summary>
    private static List<LearnNeed> ByValue(List<LearnNeed> needs, HuntingGround ground, Spellbook book, ScrivenerCatalog catalog)
    {
        static bool Protective(LearnNeed n) => n.Line.Kind is ScrivenerLineKind.Armor or ScrivenerLineKind.Protection;
        var first = needs.FindIndex(Protective);
        if (first < 0)
        {
            return needs;
        }

        double Value(LearnNeed n)
        {
            if (n.Spell is not { } spell)
            {
                return 0;
            }

            var price = spell.Sellers.Select(s => ground.VendorOf(s.VendorWcid)?.Sells.FirstOrDefault(w => w.Wcid == spell.ScrollWcid)?.Price).FirstOrDefault(p => p is not null)
                ?? (catalog.ScrivenerOf(spell.Sellers[0].VendorWcid)?.PriceOf(spell.ScrollValue) ?? 0);
            return ProtectiveValue.PerCoin(ProtectiveValue.Gain(catalog.LineSpells(n.Line.Name), spell, book), price);
        }

        var block = needs.Where(Protective).OrderByDescending(Value).ToList();
        needs.RemoveAll(Protective);
        needs.InsertRange(first, block);
        return needs;
    }

    /// <summary>
    /// The line's target level on the current skill: the highest level whose chance is at least <paramref name="chance"/>, never under the line's <paramref name="floor"/> (the rung's plan level for the bolt line). The one rule the buy
    /// (<see cref="Need"/>) and the keep rule (<see cref="ScrollKeepRule"/>, M6 1 fix 1-R3) share.
    /// </summary>
    /// <param name="skill">The current skill.</param>
    /// <param name="chance">The plan's chance.</param>
    /// <param name="powers">The line's powers, I first (the catalog's levels I to VI).</param>
    /// <param name="floor">The line's floor (0: none).</param>
    public static int TargetLevel(uint skill, double chance, IReadOnlyList<uint> powers, int floor) => Math.Max(SpellPlan.LevelAt(skill, chance, powers), floor);

    /// <summary>
    /// M6 7 AD: the level of the dance line to hold: of the levels up to <paramref name="top"/> (the plan's chance on the standing skill, the 95% rule), the one whose press nets the most mana (<see cref="ManaOrder.NetYield"/>) from the stamina's standing maximum (<see cref="TryStandingStamina"/>, M6 14 T), the lower on a tie; 0 when
    /// none nets any. A higher level costs more than it adds at a low stamina: at 50 stamina I nets 12.5, II 5, III -2.5; II passes I at 110 stamina (I's cap of 50 drained), and from there the highest level at 160 or more. The price does not enter: a rest's presses pay any of these scrolls
    /// in the first hour.
    /// </summary>
    /// <param name="spells">The line's spells, I first.</param>
    /// <param name="top">The highest level at the plan's chance.</param>
    /// <param name="q">The player's qualities (the stamina's standing maximum; the Mana Conversion, 0 when untrained).</param>
    /// <param name="note">The numbers, for the need's <see cref="LearnNeed.Why"/>.</param>
    /// <param name="enduranceBoost">M6 14 T: the points of the Endurance line she keeps standing (<see cref="BuffReach.StandingBoost"/>); 0: none.</param>
    public static int DanceTarget(IReadOnlyList<ScrivenerSpell> spells, int top, PlayerQualities q, out string note, int enduranceBoost = 0)
    {
        ArgumentNullException.ThrowIfNull(spells);
        ArgumentNullException.ThrowIfNull(q);
        note = string.Empty;
        if (top <= 0)
        {
            return 0;
        }

        if (!TryStandingStamina(q, enduranceBoost, out var staminaMax) || staminaMax == 0)
        {
            note = "; the stamina is not read: level I, the cheapest press";
            return 1;
        }

        ManaOrder.TryManaConversion(q, out var conversion);
        var (best, bestNet) = (0, 0.0);
        for (var i = 0; i < top && i < spells.Count && i < BuffStatMods.StaminaToManaBaseMana.Count; i++)
        {
            if (BuffStatMods.TransferOf(spells[i].SpellId) is not { } row)
            {
                continue;
            }

            var level = new DanceLevel(spells[i].SpellId, BuffStatMods.StaminaToManaBaseMana[i], spells[i].Power, row);
            var net = ManaOrder.NetYield(in level, staminaMax, conversion);
            if (net > bestNet)
            {
                (best, bestNet) = (i + 1, net);
            }
        }

        note = string.Create(CultureInfo.InvariantCulture, $"; at stamina {staminaMax} (the standing maximum) level {Numeral(best)} nets the most, {bestNet:0.#} a press");
        return best;
    }

    /// <summary>
    /// M6 14 (the owner, 2026-11-14: at her level the potions go; with Mana Conversion trained, Revitalize Self then Stamina to Mana Self restores her mana quickly, with no potion at all): the level of Revitalize Self to hold. Of the levels up to
    /// <paramref name="top"/> (the plan's chance on her standing Life Magic, as <see cref="DanceTarget"/> reads the press's), the one whose round nets the most mana: the level restores its mean boost (<see cref="BuffStatMods.Revitalize"/>, ACE's roll in
    /// [boost, boost + variance]), cut to the stamina's standing maximum (<see cref="TryStandingStamina"/>); the best press of <paramref name="presses"/> up to <paramref name="pressTop"/> then nets from that stamina
    /// (<see cref="ManaOrder.NetYield"/>: the give less the press's expected cost); and the round pays the level's own expected cost on her Mana Conversion (<see cref="ManaConversionModel.ExpectedCost"/> over its base mana,
    /// <see cref="BuffStatMods.RevitalizeBaseMana"/>: a Life Magic self spell's <c>GearCasts.ManaCeiling</c>). The lower level on a tie; 0 when no level's round nets any, so the line stays off and <paramref name="note"/> says why with the numbers
    /// (at level 10, with no Mana Conversion, every round loses: I restores 25 stamina for 15 mana and a press gives back about 11 for it). The same arithmetic as <c>Journey.StaminaDance.Covers</c>, which then lets the potions go once the level is in her book.
    /// </summary>
    /// <param name="spells">The Revitalize Self spells, I first.</param>
    /// <param name="top">The highest level at the plan's chance.</param>
    /// <param name="presses">The Stamina to Mana Self spells, I first.</param>
    /// <param name="pressTop">The press's highest level at the plan's chance.</param>
    /// <param name="q">The player's qualities (the stamina's standing maximum; the Mana Conversion, 0 when untrained).</param>
    /// <param name="note">The numbers, for the need's <see cref="LearnNeed.Why"/>.</param>
    /// <param name="enduranceBoost">The points of the Endurance line she keeps standing (<see cref="BuffReach.StandingBoost"/>); 0: none.</param>
    public static int RevitalizeTarget(IReadOnlyList<ScrivenerSpell> spells, int top, IReadOnlyList<ScrivenerSpell> presses, int pressTop, PlayerQualities q, out string note, int enduranceBoost = 0)
    {
        ArgumentNullException.ThrowIfNull(spells);
        ArgumentNullException.ThrowIfNull(presses);
        ArgumentNullException.ThrowIfNull(q);
        var c = CultureInfo.InvariantCulture;
        note = string.Empty;
        if (top <= 0)
        {
            return 0;
        }

        if (!TryStandingStamina(q, enduranceBoost, out var staminaMax) || staminaMax == 0)
        {
            note = "; the stamina is not read: a round of the dance is not weighed on a guess, so no level";
            return 0;
        }

        var levels = new List<(int Level, DanceLevel Press)>();
        for (var i = 0; i < pressTop && i < presses.Count && i < BuffStatMods.StaminaToManaBaseMana.Count; i++)
        {
            if (BuffStatMods.TransferOf(presses[i].SpellId) is { } row)
            {
                levels.Add((i + 1, new DanceLevel(presses[i].SpellId, BuffStatMods.StaminaToManaBaseMana[i], presses[i].Power, row)));
            }
        }

        if (levels.Count == 0)
        {
            note = "; no Stamina to Mana Self level stands at the plan's chance: no press for the stamina, so no level";
            return 0;
        }

        ManaOrder.TryManaConversion(q, out var conversion);
        var (best, bestNet, bestRestored, bestCost, bestPress, bestPressNet) = (0, 0.0, 0u, 0.0, 0, 0.0);
        var rounds = new List<string>();
        for (var i = 0; i < top && i < spells.Count && i < BuffStatMods.RevitalizeBaseMana.Count; i++)
        {
            if (BuffStatMods.BoostOf(spells[i].SpellId) is not { } boost)
            {
                continue;
            }

            var restored = (uint)Math.Min(staminaMax, Math.Round((boost.Boost + boost.Max) / 2.0)); // the mean of ACE's roll, cut at the maximum as the vital update cuts it
            var cost = ManaConversionModel.ExpectedCost(BuffStatMods.RevitalizeBaseMana[i], spells[i].Power, conversion);
            var (press, pressNet) = (0, double.MinValue);
            foreach (var (level, dance) in levels)
            {
                var net = ManaOrder.NetYield(in dance, restored, conversion);
                if (net > pressNet)
                {
                    (press, pressNet) = (level, net);
                }
            }

            var round = pressNet - cost;
            rounds.Add(string.Create(c, $"{Numeral(i + 1)} {round:+0.#;-0.#;0}"));
            if (round > bestNet)
            {
                (best, bestNet, bestRestored, bestCost, bestPress, bestPressNet) = (i + 1, round, restored, cost, press, pressNet);
            }
        }

        var each = string.Join(", ", rounds);
        note = best > 0
            ? string.Create(c, $"; a round on Mana Conversion {conversion} at stamina {staminaMax} (the standing maximum): Revitalize Self {Numeral(best)} restores {bestRestored} stamina for an expected {bestCost:0.#} mana, then Stamina to Mana Self {Numeral(bestPress)} nets {bestPressNet:0.#} from it: {bestNet:0.#} mana a round, the most ({each})")
            : string.Create(c, $"; no round nets mana on Mana Conversion {conversion} at stamina {staminaMax} (the standing maximum): the stamina a level restores gives back less through the best press than the level costs ({each}), so Revitalize Self stays off");
        return best;
    }

    /// <summary>
    /// M6 14 (<c>m6-life-through</c>): the need of an attack line (Harm Other), and, M6 14 (<c>m6-banes</c>, the owner's order of 2026-11-12: every armour protection on her armour before the Direlands), of an item armor line
    /// (Impenetrability and the seven banes): a line she must not be without while the plan's level waits for a trip to another town. The line's own answer first (<see cref="Need"/>: the highest level at the plan's chance,
    /// an attack line's on the standing skill at the combat bar, an armor line's at the buff bar). When that level is sold only
    /// off home, the highest level under it that a scrivener of the home town sells is bought first (named with the level it stands in for); with that one in the book, the off-home answer stands and the Town Network
    /// fetches the higher level as it does any line's. With no level under it sold at home, the off-home answer as it is.
    /// </summary>
    private static LearnNeed HomeFirstNeed(HuntingGround ground, LadderRung rung, double chance, PlayerQualities q, Spellbook book, ScrivenerCatalog catalog, ScrivenerLine line, Ladder? ladder, BuffReachResult? reach, StableRead? stable)
    {
        var own = Need(ground, rung, chance, q, book, catalog, line, ladder, reach, 0, stable);
        if (line.Kind is ScrivenerLineKind.ItemArmor or ScrivenerLineKind.CasterAura && own.Target > 0 && ArmorLevelInReach(ground, own.Target, out var scarab) is var castable and > 0 && castable < own.Target)
        {
            // M6 14 (m6-banes): a level she could not cast is not the plan's: the level under it whose scarab her trips sell, named with the scarab that is missing
            var capped = Need(ground, rung, chance, q, book, catalog, line, ladder, reach, castable, stable);
            own = capped with { Why = string.Create(CultureInfo.InvariantCulture, $"{capped.Why}; level {Numeral(own.Target)} burns a {scarab} no vendor of this ground's trips sells, so she could not cast it: the plan's level is {Numeral(castable)} (TODO(m6-armor-scarab-reach))") };
        }
        if (own.Kind != LearnNeedKind.OffHome || own.Spell is not { } far)
        {
            return own;
        }

        var home = catalog.LineSpells(line.Name).LastOrDefault(s => s.Level < far.Level && s.Sellers.Any(seller => ground.VendorOf(seller.VendorWcid) is not null) && catalog.TownsSelling(s).Contains(ground.Home.Town, StringComparer.Ordinal));
        if (home is null)
        {
            return own;
        }

        var stand = Need(ground, rung, chance, q, book, catalog, line, ladder, reach, home.Level, stable);
        if (stand.Kind == LearnNeedKind.Known)
        {
            return own; // the home's level, or one she holds over it, is in the book: the off-home level is the Town Network's
        }

        return stand with { Why = string.Create(CultureInfo.InvariantCulture, $"{stand.Why}; the plan's level {Numeral(far.Level)} is sold only at {string.Join(", ", own.Towns)}: the highest level {ground.Home.Town} sells is bought first") };
    }

    /// <summary>The skill and the chance a line is read at: the buff bar for a line cast out of a fight, which every line is of a role that casts nothing in the field.</summary>
    private static (uint Skill, double Chance) CastPlan(ScrivenerLine line, uint skill, double chance, Ladder? ladder, BuffReachResult? reach, CharacterRole? role) =>
        ladder is not null && reach is not null && (IsBuffLine(line.Kind) || role is { CastsInTheField: false })
            ? (Math.Max(skill, reach.SkillOf(line.School)), ladder.PlanBuffChance)
            : (skill, chance);

    /// <summary>One line's need. <paramref name="forced"/> above 0 asks for that level (a bootstrap step, a sustain level, a first scroll, a gate's or the home's level); <paramref name="alone"/> marks a level that is a tool of its own, which no other level serves.</summary>
    private static LearnNeed Need(HuntingGround ground, LadderRung rung, double chance, PlayerQualities q, Spellbook book, ScrivenerCatalog catalog, ScrivenerLine line, Ladder? ladder = null, BuffReachResult? reach = null, int forced = 0, StableRead? stable = null, bool alone = false)
    {
        var c = CultureInfo.InvariantCulture;
        if (!GearCasts.TryCurrentSkill(q, GearCasts.SkillOf(line.School), out var skill, out var noSkill))
        {
            return new LearnNeed(line, 0, null, LearnNeedKind.Untrained, noSkill, []);
        }

        if (line.NeedsSkill is { } needed && (!q.TryGetSkill(needed, out var neededSkill) || neededSkill.AdvancementClass < Contracts.SkillRules.TrainedClass))
        {
            return new LearnNeed(line, 0, null, LearnNeedKind.Untrained, string.Create(c, $"{MageTemplate.SkillName(needed)} is not trained: the line is not learned yet"), []);
        }

        var currentSkill = skill;
        var read = "current";
        uint? standingSkill = null;
        if (stable is not null)
        {
            skill = stable.Skills.SkillOf(line.School); // M6 14 T: the skill with the lines she keeps standing, the same number in the field and in town; never what is on her at the moment of the read
            standingSkill = skill;
            read = "standing";
        }

        (skill, chance) = CastPlan(line, skill, chance, ladder, reach, stable?.Role);

        var spells = catalog.LineSpells(line.Name);
        var level = SpellPlan.LevelAt(skill, chance, [.. spells.Select(s => s.Power)]);
        var floor = line.Kind == ScrivenerLineKind.Bolt ? Math.Min(rung.SpellLevel.Min, spells.Count) : 0;
        var target = TargetLevel(skill, chance, [.. spells.Select(s => s.Power)], floor);
        var danceNote = string.Empty;
        if (line.Kind == ScrivenerLineKind.Dance)
        {
            target = DanceTarget(spells, target, q, out danceNote, stable?.EnduranceBoost ?? 0);
        }
        else if (line.Kind == ScrivenerLineKind.Revitalize)
        {
            // M6 14 (the owner, 2026-11-14): the press this round funds is the dance line's, its levels up to the plan's chance on that line's own skill (both are Life Magic in the catalog, so the same number)
            var dance = catalog.Lines.FirstOrDefault(l => l.Kind == ScrivenerLineKind.Dance);
            IReadOnlyList<ScrivenerSpell> presses = dance is null ? [] : catalog.LineSpells(dance.Name);
            var pressSkill = dance is null || dance.School == line.School ? skill : stable?.Skills.SkillOf(dance.School) ?? (GearCasts.TryCurrentSkill(q, GearCasts.SkillOf(dance.School), out var own, out _) ? own : 0);
            var top = target;
            target = RevitalizeTarget(spells, target, presses, TargetLevel(pressSkill, chance, [.. presses.Select(s => s.Power)], 0), q, out danceNote, stable?.EnduranceBoost ?? 0);
            if (target == 0 && top > 0 && RevitalizeOwed(q, out var owed))
            {
                // The owner, 2026-11-24: from level 36, or with Mana Conversion trained, her stamina comes from her own Revitalize Self, never a rest (Vitals.RestPolicy)
                target = top;
                danceNote += "; " + owed;
            }
        }

        if (forced > 0)
        {
            target = forced;
        }

        var numbers = string.Create(c, $"{line.School} skill {skill} ({read}), plan chance {chance:0.00}: level {Numeral(level)} at the chance{(floor > 0 ? $", rung {rung.Key}'s floor {Numeral(floor)}" : string.Empty)}{danceNote}");
        if (target == 0)
        {
            return new LearnNeed(line, 0, null, LearnNeedKind.NoLevel, numbers + ": no level", []);
        }

        var spell = spells[target - 1];
        var why = string.Create(c, $"{numbers}: target {spell.Name} (power {spell.Power}, chance {SpellPlan.Chance(skill, spell.Power):0.000})");
        int held;
        if (!alone && line.Kind == ScrivenerLineKind.Bolt && line.Element is { } element &&
            WarSpellData.BoltLineIds.TryGetValue(element, out var bolts) && bolts.Count >= target && bolts[target - 1] == spell.SpellId)
        {
            // Shops stop at VI. The combat line includes the named VII and VIII spells too.
            held = HeldLevel(book.Knows, bolts, static id => id, target, SpellPlan.LevelAt(Math.Max(currentSkill, skill), chance));
        }
        else
        {
            var levels = ShopLevels(catalog, line.Name);
            var heldTop = alone ? target : stable?.Skills.LevelOf(line.Name) ?? TopAtChance(levels, skill, chance);
            held = HeldLevel(book.Knows, levels, static l => l.SpellId, target, heldTop);
        }

        if (held > 0)
        {
            return new LearnNeed(line, target, spell, LearnNeedKind.Known, why + (held == target ? ": the book holds it" : string.Create(c, $": the book holds level {Numeral(held)}, over it and at the plan's chance: no lower level is bought")), []);
        }

        var towns = catalog.TownsSelling(spell);
        // A shop's list ends before some spells learned from loot. After the switch from Koji, the
        // unbuffed climb can also miss a higher spell she is already able to renew in the field.
        // Use the live skill only to rule out a downgrade. A projected future skill cannot do that.
        if (!alone && IsBuffLine(line.Kind))
        {
            var family = (stable?.Role.Buffs ?? BuffProfiles.Climber).BuffOrder.FirstOrDefault(l => l.Spells.Count >= target && l.Spells[target - 1].Id == spell.SpellId);
            if (family is not null)
            {
                foreach (var higher in family.Spells.Skip(target))
                {
                    if (book.Knows(higher.Id) && SpellPlan.Chance(currentSkill, higher.Power) >= chance)
                    {
                        return new LearnNeed(line, target, spell, LearnNeedKind.Known, why + string.Create(c, $": she knows {higher.Name} and can cast it at current skill {currentSkill}: no lower level is bought"), []);
                    }
                }
            }
        }

        var canRead = standingSkill is { } stood ? Scenarios.Journey.ResupplyRun.CanRead(stood, line.School, spell.Power, out var readable) : Scenarios.Journey.ResupplyRun.CanRead(q, line.School, spell.Power, out readable);
        if (canRead != Scenarios.Journey.LearnReason.None)
        {
            return new LearnNeed(line, target, spell, LearnNeedKind.SkillShort, why + ": not readable yet (" + readable + ")", towns);
        }

        return towns.Contains(ground.Home.Town, StringComparer.Ordinal) && spell.Sellers.Any(s => ground.VendorOf(s.VendorWcid) is not null)
            ? new LearnNeed(line, target, spell, LearnNeedKind.Due, why + ": " + readable + "; sold at " + ground.Home.Town, towns)
            : new LearnNeed(line, target, spell, LearnNeedKind.OffHome, why + ": " + readable + "; sold only at " + string.Join(", ", towns) + ", not at the home " + ground.Home.Town, towns);
    }

    /// <summary>
    /// The one read of "does she hold a level of this line, at or over <paramref name="from"/>, that serves": the lowest level from <paramref name="from"/> up to <paramref name="top"/> whose spell the book holds, else 0
    /// (docs/session.md section 68). The level asked always counts; the caller's rule sets the top. The plan's is <see cref="TopAtChance"/>, and for a bootstrap line the level her own pass climbs to over her book
    /// (<see cref="BuffReachResult.LevelOf"/>). A sustain level and the walk's probe are their own top. A gate's is the line's last level (<see cref="RungGateRule.BookKnows"/>).
    /// </summary>
    /// <typeparam name="T">The level's type.</typeparam>
    /// <param name="knows">Whether the book holds a spell id.</param>
    /// <param name="levels">The line's levels, I first (index = level less one).</param>
    /// <param name="spellOf">A level's spell id.</param>
    /// <param name="from">The level asked (1 or more; under 1 nothing is held).</param>
    /// <param name="top">The highest level that serves it.</param>
    public static int HeldLevel<T>(Func<uint, bool> knows, IReadOnlyList<T> levels, Func<T, uint> spellOf, int from, int top)
    {
        ArgumentNullException.ThrowIfNull(knows);
        ArgumentNullException.ThrowIfNull(levels);
        ArgumentNullException.ThrowIfNull(spellOf);
        for (var level = from; from >= 1 && level <= Math.Max(from, top) && level <= levels.Count; level++)
        {
            if (knows(spellOf(levels[level - 1])))
            {
                return level;
            }
        }

        return 0;
    }

    /// <summary>
    /// The levels of <paramref name="line"/> the shops sell, I first: the catalog's own levels with their pinned powers, then the scriveners' levels over them (<see cref="ScrivenerCatalog.Stock"/>: the catalog lists the attribute lines to IV, the
    /// shops sell V and VI), each with the power of the climber's profile row of its spell (<see cref="BuffProfiles.Climber"/>, pinned against the SpellTable by <c>BsdProfileSpellsTests</c>).
    /// </summary>
    /// <param name="catalog">The scrivener catalog.</param>
    /// <param name="line">The catalog line's name.</param>
    public static IReadOnlyList<ShopLevel> ShopLevels(ScrivenerCatalog catalog, string line)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var levels = new List<ShopLevel>(CatalogLevels);
        foreach (var spell in catalog.LineSpells(line))
        {
            levels.Add(new ShopLevel(spell.SpellId, spell.Power));
        }

        foreach (var spell in catalog.Stock.LineSpells(line))
        {
            if (spell.Level == levels.Count + 1)
            {
                levels.Add(new ShopLevel(spell.SpellId, BuffProfiles.Climber.Spell(spell.SpellId)?.Power));
            }
        }

        return levels;
    }

    /// <summary>
    /// The plan's top for <see cref="HeldLevel{T}"/>: the highest of <paramref name="levels"/> she casts at <paramref name="chance"/> on <paramref name="skill"/>, 0 with none. M6 1 fix 1-R3: a level over it never stands in for the plan's own
    /// level, so a looted scroll she cannot cast at the chance hides nothing, and the fight's cap casts the highest level the book holds at or under it. Under it a held level serves the line: the buff pass and the fight cast the best level
    /// the book holds at the chance (<c>FightScenario.FillDanceLevels</c>). A level whose power no table here gives is never counted: nothing is judged castable on a guess.
    /// </summary>
    /// <param name="levels">The line's levels (<see cref="ShopLevels"/>).</param>
    /// <param name="skill">The skill the level is cast on.</param>
    /// <param name="chance">The plan's chance.</param>
    public static int TopAtChance(IReadOnlyList<ShopLevel> levels, uint skill, double chance)
    {
        ArgumentNullException.ThrowIfNull(levels);
        for (var level = levels.Count; level >= 1; level--)
        {
            if (levels[level - 1].Power is { } power && SpellPlan.Chance(skill, power) >= chance)
            {
                return level;
            }
        }

        return 0;
    }

    /// <summary>
    /// True when Revitalize Self is owed whether a round nets mana or not: she may not lie down to recharge at her next level (<see cref="Vitals.RestPolicy.MayLieDown"/>: level
    /// <see cref="Vitals.RestPolicy.LieDownUnderLevel"/> or over, or Mana Conversion trained), so her stamina comes from her own Revitalize Self. One level early, so a town visit buys it before the level that needs it.
    /// </summary>
    /// <param name="q">Her qualities.</param>
    /// <param name="why">The reason in words.</param>
    public static bool RevitalizeOwed(PlayerQualities q, out string why)
    {
        ArgumentNullException.ThrowIfNull(q);
        why = string.Empty;
        if (!q.IsKnown || !q.TryGetInt(PlayerQualities.LevelProperty, out var level))
        {
            return false;
        }

        var trained = q.TryGetSkill(MageTemplate.ManaConversion, out var skill) && skill.AdvancementClass >= SkillRules.TrainedClass;
        if (!trained && level + 1 < Vitals.RestPolicy.LieDownUnderLevel)
        {
            return false;
        }

        why = string.Create(CultureInfo.InvariantCulture, $"owed at level {level}{(trained ? " with Mana Conversion trained" : string.Empty)}: from level {Vitals.RestPolicy.LieDownUnderLevel}, or with Mana Conversion, she rests for no stamina and Revitalize Self is her own means");
        return true;
    }

    /// <summary>
    /// M6 14 (<c>m6-banes</c>; the brief's "with its components": she casts by foci, so check what each level burns): the highest level of an item armor line, at most <paramref name="level"/>, that she can cast on the foci formula
    /// with what the ground's trips sell: level n of Impenetrability and of every bane burns the scarab of its level and Prismatic Tapers (the SpellTable's formulas through ACE's <c>SpellFormula.GetFociFormula</c>,
    /// Entity/SpellFormula.cs:339-381 @95ef426d: Lead, Iron, Copper, Silver, Gold, Pyreal at I to VI; <c>ArmourBanesDatTests</c> pins it), and a cast needs the scarab in the pack (<c>HasComponentsForSpell</c>, Player_Magic.cs:1227-1248).
    /// Holtburg's Archmage sells the Lead, Iron, Copper and Silver Scarabs; the Gold Scarab (687) and the Pyreal Scarab (690) are sold only by archmages of other towns (the world's create lists, read 2026-11-12: Zisaha of Fort
    /// Tethana among them), and no home trip of a Holtburg ground buys them, so on a ground with no town stock for it level V stays out of her reach whatever her skill: <c>TODO(m6-armor-scarab-reach)</c>. M6 item 14 (m6-goldscarab):
    /// a scarab the ground buys in another town on the way out (<see cref="HuntingGround.TownStockOf"/>: the profile's <c>town_stock</c>) is in reach as one a home vendor sells is; the TODO stays for a ground with neither. 0 when no level up to
    /// <paramref name="level"/> has its scarab on sale (a ground whose vendors list none: nothing is capped on a guess).
    /// </summary>
    /// <param name="ground">The ground (its vendors' <c>sells</c> and its town stock).</param>
    /// <param name="level">The level the plan's chance gives (1 to 6).</param>
    /// <param name="missing">The scarab of <paramref name="level"/> when no vendor of the ground sells it ("Gold Scarab 687"), else empty.</param>
    public static int ArmorLevelInReach(HuntingGround ground, int level, out string missing)
    {
        ArgumentNullException.ThrowIfNull(ground);
        missing = string.Empty;
        for (var l = Math.Min(level, CatalogLevels); l >= 1; l--)
        {
            if (!Lifestone.Data.Magic.ComponentWeenies.TryGetByComponent((uint)l, out var scarab))
            {
                return 0; // the component map names every scarab; an unknown one caps nothing
            }

            if (ground.VendorSelling(scarab.Wcid) is not null || ground.TownStockOf(scarab.Wcid) is not null)
            {
                return l;
            }

            if (l == level)
            {
                missing = string.Create(CultureInfo.InvariantCulture, $"{scarab.Name} {scarab.Wcid}");
            }
        }

        return 0;
    }

    /// <summary>The level's numeral (I to VI), or "none".</summary>
    /// <param name="level">0 to 6.</param>
    public static string Numeral(int level) => level switch
    {
        1 => "I",
        2 => "II",
        3 => "III",
        4 => "IV",
        5 => "V",
        6 => "VI",
        7 => "VII", // M6 14 (D135): the Holding's gate names the buff bot's level VII lines
        8 => "VIII",
        _ => "none",
    };
}
