using System.Globalization;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Credentials;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>One item line of Dora's build: its weenie, the count she holds, and where the count comes from.</summary>
/// <param name="Wcid">The weenie class id.</param>
/// <param name="Count">How many she holds (a stack's count for a stackable).</param>
/// <param name="What">Its name and the rule that asks for it, for the log.</param>
/// <param name="Supply">True for a stock or town stock line: its count is capped by her pack budget (<see cref="DoraSnapshot.Caps"/>).</param>
public sealed record DoraGrant(uint Wcid, int Count, string What, bool Supply = false);

/// <summary>Dora's build (docs/session.md section 219): a build file grown to a level, with the supplies of the ladder's ground for that level.</summary>
/// <param name="Build">The build file: her six starting attributes.</param>
/// <param name="Level">The level she is granted.</param>
/// <param name="TotalXp">The XpTable's total experience for the level.</param>
/// <param name="Raises">Each stat's target ranks, in the order raised (<see cref="GrownBuild.Plan"/>).</param>
/// <param name="Train">The skills her level's credits train, in the climber's order, each with its cost.</param>
/// <param name="Untrained">The climber's later skills the credits do not reach by the level: one of them trained on her means another build.</param>
/// <param name="Items">The items she holds.</param>
/// <param name="CasterWcid">The caster she wields, or 0 when the ground's town sells none.</param>
/// <param name="GroundKey">The ground whose kit rules sized her supplies.</param>
public sealed record DoraBuildPlan(CharacterBuild Build, int Level, long TotalXp, IReadOnlyList<StatTarget> Raises, IReadOnlyList<CreditLine> Train, IReadOnlyList<uint> Untrained, IReadOnlyList<DoraGrant> Items, uint CasterWcid, string GroundKey)
{
    /// <summary>
    /// The spells she learns: every player spell, each spell a scroll in the world teaches (<see cref="ScrollSpells"/>), at every level (the owner, 2026-11-30: her casting skill decides what she can cast, so no rule
    /// gates her book by level; a spell only a creature or an item casts is none of hers).
    /// </summary>
    public IReadOnlyList<uint> Spells { get; init; } = [];

    /// <summary>
    /// Her outfit: the pieces a climber takes from the Pathwarden chest after the Academy (<see cref="DoraBuild.PathwardenOutfit"/>, the pick-ups of <c>quests/pathwarden.json</c>), held and worn by the climber's own wear
    /// rule before her buff pass. The owner, 2026-11-30: her outfit is what a climber starts in.
    /// </summary>
    public IReadOnlyList<DoraGrant> Outfit { get; init; } = [];

    /// <summary>The plan in one line, for the log.</summary>
    public string Describe() => string.Create(
        CultureInfo.InvariantCulture,
        $"dora build: '{Build.Name}' ({Build.StartLine}) at level {Level}: {TotalXp:N0} experience; trains {(Train.Count == 0 ? "nothing" : string.Join(", ", Train.Select(t => $"{MageTemplate.SkillName(t.Skill)} ({t.Cost})")))}; "
        + $"raises {string.Join(", ", Raises.Select(r => $"{r.Name} {r.Ranks}"))}; {Spells.Count} spells; outfit {string.Join(", ", Outfit.Select(i => $"{i.Wcid} ({i.What})"))}; supplies by the ground '{GroundKey}': {string.Join(", ", Items.Select(i => $"{i.Count} x {i.Wcid} ({i.What})"))}");
}

/// <summary>One stat as Dora holds it.</summary>
/// <param name="Ranks">The ranks raised.</param>
/// <param name="Spent">The experience spent on them.</param>
/// <param name="Untrained">True for a skill under trained.</param>
public readonly record struct DoraStat(int Ranks, uint Spent, bool Untrained);

/// <summary>One item Dora holds.</summary>
/// <param name="Guid">The item.</param>
/// <param name="Wcid">Its weenie.</param>
/// <param name="Stack">Its stack (1 for an item that does not stack).</param>
/// <param name="ValidLocations">Where it may be wielded or worn (ACE's ValidLocations), 0 when nowhere.</param>
/// <param name="Location">Where it is wielded or worn now, 0 in a pack.</param>
/// <param name="MaxStack">Its weenie's MaxStackSize, 0 when it does not stack or the read model has none.</param>
public readonly record struct DoraHeld(uint Guid, uint Wcid, int Stack, uint ValidLocations, uint Location, int MaxStack = 0);

/// <summary>Dora as her build's step reads her, from the read model.</summary>
/// <param name="Level">Her level.</param>
/// <param name="TotalXp">Her total experience.</param>
/// <param name="AvailableXp">The experience she holds unspent.</param>
/// <param name="Credits">Her unspent skill credits.</param>
/// <param name="Start">Each attribute's starting value, by id.</param>
/// <param name="Stats">Each stat by kind and id; a stat missing from the description is absent.</param>
/// <param name="SpellsWanted">The spells of <see cref="DoraBuildPlan.Spells"/> her book lacks.</param>
/// <param name="SpellsKnown">The spells in her book.</param>
/// <param name="Held">Everything she holds.</param>
/// <param name="Caps">
/// Per supply ware, the count her pack budget leaves it at (<see cref="DoraBuild.SupplyCaps"/>: the town trip's own budget under the loot's load line); null until it has been read, which the step asks for by
/// <see cref="DoraStepKind.Budget"/> once everything before her supplies is held.
/// </param>
/// <param name="InAcademy">True while the server still holds her as inside the Training Academy (ACE's RecallsDisabled, set at creation): no recall works until she has left by its exit.</param>
/// <param name="OutfitLeft">The outfit pieces the wear rule leaves in her pack, by weenie (<see cref="Journey.PathwardenWear.Plan"/> names what blocks each: the robe covers the feet, so the sollerets stay off a climber too).</param>
/// <param name="ForeignSpells">The spells in her book that are none of <see cref="DoraBuildPlan.Spells"/>: a spell cannot be taken out of a book, so one of them means another Dora.</param>
/// <param name="ForeignSpell">One of them, for the log; 0 when there is none.</param>
/// <param name="Bound">True once this run bound her at her home town's lifestone (the client cannot read ACE's Sanctuary, so a build binds her each time).</param>
public sealed record DoraSnapshot(int Level, long TotalXp, long AvailableXp, int Credits, IReadOnlyDictionary<uint, uint> Start, IReadOnlyDictionary<(MageStatKind Kind, uint Id), DoraStat> Stats, IReadOnlyList<uint> SpellsWanted, int SpellsKnown, IReadOnlyList<DoraHeld> Held, IReadOnlyDictionary<uint, int>? Caps = null, bool InAcademy = false, bool Bound = true, IReadOnlySet<uint>? OutfitLeft = null, int ForeignSpells = 0, uint ForeignSpell = 0);

/// <summary>What Dora's build does next.</summary>
public enum DoraStepKind
{
    /// <summary>She is not this build and cannot become it: delete her and create her again (<see cref="DoraStep.Label"/> says what differs).</summary>
    Recreate,

    /// <summary>Leave the Training Academy by its own exit (the Exit Token asked of Jonathan and given back), so the server lets her recall; it puts her in Holtburg.</summary>
    LeaveAcademy,

    /// <summary>Ask the mod's <c>xp</c> verb for <see cref="DoraStep.Amount"/>.</summary>
    Xp,

    /// <summary>Train the skill <see cref="DoraStep.Id"/> for <see cref="DoraStep.Amount"/> credits.</summary>
    Train,

    /// <summary>Spend <see cref="DoraStep.Amount"/> on <see cref="DoraStep.Raise"/>.</summary>
    Raise,

    /// <summary>Teach <see cref="DoraStep.Spells"/> (the mod's <c>spell learn</c>).</summary>
    Learn,

    /// <summary>Put the outfit piece <see cref="DoraStep.Item"/> on, by the one wear routine (what is in its way comes off first).</summary>
    Wear,

    /// <summary>Read her pack budget, so each supply line is capped as her own town trip would cap its buy; nothing is sent.</summary>
    Budget,

    /// <summary>Ask the mod's <c>item</c> verb for the weenie <see cref="DoraStep.Id"/>, a stack of <see cref="DoraStep.Amount"/>.</summary>
    Spawn,

    /// <summary>Put <see cref="DoraStep.Item"/> back in the pack: it holds the hand her caster goes in.</summary>
    Unwield,

    /// <summary>Wield <see cref="DoraStep.Item"/> where <see cref="DoraStep.Mask"/> allows.</summary>
    Wield,

    /// <summary>Bind her at her home town's lifestone: a place beside it, then its use.</summary>
    Bind,

    /// <summary>The build is whole.</summary>
    Done,

    /// <summary>The build cannot go on: <see cref="DoraStep.Label"/> says why.</summary>
    Fault,
}

/// <summary>One step of Dora's build, and its line for the log.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Label">What it does, with its numbers.</param>
/// <param name="Amount">The experience, the credits or the stack.</param>
/// <param name="Raise">The raise.</param>
/// <param name="Spells">The spells to teach.</param>
/// <param name="Id">The skill to train or the weenie to spawn.</param>
/// <param name="Item">The item to wield or to put back.</param>
/// <param name="Mask">The wield's mask.</param>
public sealed record DoraStep(DoraStepKind Kind, string Label, long Amount = 0, StatTarget? Raise = null, IReadOnlyList<uint>? Spells = null, uint Id = 0, uint Item = 0, uint Mask = 0);

/// <summary>What <see cref="DoraBuild.TieNext"/> names.</summary>
public enum DoraTieKind
{
    /// <summary>No tie is cast: her book lacks it, or the recall it serves.</summary>
    Skipped,

    /// <summary>Her mana is under the tie's: the server mod's <c>vitals</c> verb fills it (the build supplies what the tie needs; she never rests for it).</summary>
    Fill,

    /// <summary>The tie is cast now.</summary>
    Cast,

    /// <summary>The cast, or ACE's line after it, is waited for.</summary>
    Wait,

    /// <summary>ACE said the tie linked.</summary>
    Tied,

    /// <summary>The tie did not link.</summary>
    Unlinked,
}

/// <summary>A step of her Lifestone Tie.</summary>
/// <param name="Kind">What to do.</param>
/// <param name="Why">The reason, for the log.</param>
public readonly record struct DoraTie(DoraTieKind Kind, string Why);

/// <summary>
/// Dora's build, one step at a time from what she holds now (check, act, check; docs/session.md section 219). Each step is asked only while still needed, so a whole build is only verified and a half-made one gets the
/// rest, in order: the Academy's exit, the experience of her level, the skills her credits train, the raises, her spells, her outfit held and worn, her items, her caster in hand, her bind at home. Nothing she holds can be lowered, so a stat, a level or a starting attribute that is
/// not the build's asks for her re-creation. Pure, so <c>DoraBuildStepsTests</c> runs it.
/// </summary>
public static class DoraBuildSteps
{
    /// <summary>The step to send now.</summary>
    /// <param name="plan">The build.</param>
    /// <param name="xp">The dat's XpTable.</param>
    /// <param name="her">Dora as she is now.</param>
    /// <param name="played">She has played since the grants (the build's second grant pass, after her buff pass): the experience her play earned is hers, not a sign of an old copy, so the experience steps and checks are skipped.</param>
    public static DoraStep Next(DoraBuildPlan plan, XpTableData xp, DoraSnapshot her, bool played = false)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(xp);
        ArgumentNullException.ThrowIfNull(her);
        var c = CultureInfo.InvariantCulture;
        if (CharacterBuild.AttributeNames.FirstOrDefault(a => !her.Start.ContainsKey(a.Id)).Name is { } noStart)
        {
            return new(DoraStepKind.Fault, $"{noStart} is not in the character's description");
        }

        if (plan.Raises.FirstOrDefault(r => !her.Stats.ContainsKey((r.Kind, r.Id))) is { } noStat)
        {
            return new(DoraStepKind.Fault, $"{noStat.Name} is not in the character's description");
        }

        if (Differs(plan, her, played) is { } differs)
        {
            return new(DoraStepKind.Recreate, differs);
        }

        if (her.InAcademy)
        {
            // Before the experience: the exit awards some, and the grant after it asks only what is still missing.
            return new(DoraStepKind.LeaveAcademy, "leave the Training Academy by its exit: the server refuses every recall until she has (ACE's RecallsDisabled)");
        }

        if (!played && her.TotalXp < plan.TotalXp)
        {
            var ask = plan.TotalXp - her.TotalXp;
            return new(DoraStepKind.Xp, string.Create(c, $"xp {ask:N0} (level {plan.Level} is {plan.TotalXp:N0} experience, she has {her.TotalXp:N0} at level {her.Level})"), ask);
        }

        if (!played && her.Level != plan.Level)
        {
            return new(DoraStepKind.Fault, string.Create(c, $"she has the experience of level {plan.Level} ({her.TotalXp:N0}) and reads level {her.Level} (the read model and the XpTable disagree)"));
        }

        foreach (var line in plan.Train)
        {
            if (!her.Stats.TryGetValue((MageStatKind.Skill, line.Skill), out var skill))
            {
                return new(DoraStepKind.Fault, $"{MageTemplate.SkillName(line.Skill)} is not in the character's description");
            }

            if (!skill.Untrained)
            {
                continue;
            }

            return her.Credits < line.Cost
                ? new(DoraStepKind.Fault, string.Create(c, $"training {MageTemplate.SkillName(line.Skill)} costs {line.Cost} credits and she holds {her.Credits} at level {her.Level}"))
                : new(DoraStepKind.Train, string.Create(c, $"train {MageTemplate.SkillName(line.Skill)} for {line.Cost} of her {her.Credits} credits"), line.Cost, Id: line.Skill);
        }

        foreach (var r in plan.Raises)
        {
            var stat = her.Stats[(r.Kind, r.Id)];
            if (stat.Ranks >= r.Ranks)
            {
                continue;
            }

            if (stat.Untrained)
            {
                return new(DoraStepKind.Fault, $"{r.Name} is untrained, so it cannot be raised: neither her creation nor her credits bought it");
            }

            var cost = (long)r.XpRemaining(xp, stat.Spent);
            if (cost <= 0 || cost > uint.MaxValue)
            {
                return new(DoraStepKind.Fault, string.Create(c, $"{r.Name}: {stat.Ranks} of {r.Ranks} ranks but {cost:N0} experience still to spend (the read model and the XpTable disagree)"));
            }

            return cost > her.AvailableXp
                ? new(DoraStepKind.Recreate, string.Create(c, $"{r.Name} {stat.Ranks} -> {r.Ranks} costs {cost:N0} and she holds {her.AvailableXp:N0} unspent: her experience went to something the build does not raise"))
                : new(DoraStepKind.Raise, string.Create(c, $"raise {r.Name} {stat.Ranks} -> {r.Ranks} for {cost:N0} experience"), cost, r);
        }

        if (her.SpellsWanted.Count > 0)
        {
            var chunk = her.SpellsWanted.Take(PlayerTools.MaxSpellIds).ToArray();
            return new(DoraStepKind.Learn, string.Create(c, $"learn {chunk.Length} of the {her.SpellsWanted.Count} player spell(s) her book lacks ({her.SpellsKnown} known)"), Spells: chunk);
        }

        // Her outfit before her supplies, so the pack budget weighs it as held, and before her buff pass, so her armour lines land on it.
        foreach (var piece in plan.Outfit)
        {
            var held = her.Held.FirstOrDefault(h => h.Wcid == piece.Wcid);
            if (held.Guid == 0)
            {
                return new(DoraStepKind.Spawn, string.Create(c, $"item {piece.Wcid} ({piece.What}): holds 0 of 1, asks 1"), 1, Id: piece.Wcid);
            }

            if (held.Location == 0 && her.OutfitLeft?.Contains(piece.Wcid) != true)
            {
                return new(DoraStepKind.Wear, string.Create(c, $"wear {piece.Wcid} ({piece.What}, 0x{held.Guid:X8})"), Id: piece.Wcid, Item: held.Guid, Mask: held.ValidLocations);
            }
        }

        foreach (var grant in plan.Items)
        {
            if (grant.Supply && her.Caps is null)
            {
                return new(DoraStepKind.Budget, "read her pack budget before her supplies: each line is capped as her own town trip caps a buy");
            }

            // A supply line stands at the budget's count for it; a ware the budget does not cut keeps its keep.
            var count = grant.Supply && her.Caps!.TryGetValue(grant.Wcid, out var cap) ? Math.Min(grant.Count, cap) : grant.Count;
            var held = her.Held.Where(h => h.Wcid == grant.Wcid).Sum(h => h.Stack);
            if (held < count)
            {
                // One request makes one stack: never more than the weenie's MaxStackSize, read from a stack of it she holds (with none held yet the mod's own clamp sizes the first).
                var most = her.Held.Where(h => h.Wcid == grant.Wcid && h.MaxStack > 0).Select(h => h.MaxStack).FirstOrDefault();
                var ask = most > 0 ? Math.Min(count - held, most) : count - held;
                var capped = count < grant.Count ? string.Create(c, $" (its keep {grant.Count}, capped by her pack budget)") : string.Empty;
                return new(DoraStepKind.Spawn, string.Create(c, $"item {grant.Wcid} ({grant.What}): holds {held} of {count}{capped}, asks {ask}"), ask, Id: grant.Wcid);
            }
        }

        if (plan.CasterWcid != 0 && !her.Held.Any(h => h.Wcid == plan.CasterWcid && h.Location != 0))
        {
            var caster = her.Held.First(h => h.Wcid == plan.CasterWcid);
            if (caster.ValidLocations == 0)
            {
                return new(DoraStepKind.Fault, string.Create(c, $"her caster {plan.CasterWcid} (0x{caster.Guid:X8}) has no place it may be wielded"));
            }

            var inTheWay = her.Held.FirstOrDefault(h => h.Location != 0 && (h.Location & caster.ValidLocations) != 0);
            return inTheWay.Guid != 0
                ? new(DoraStepKind.Unwield, string.Create(c, $"put {inTheWay.Wcid} (0x{inTheWay.Guid:X8}) back in the pack: it is where her caster {plan.CasterWcid} goes"), Item: inTheWay.Guid)
                : new(DoraStepKind.Wield, string.Create(c, $"wield her caster {plan.CasterWcid} (0x{caster.Guid:X8})"), Item: caster.Guid, Mask: caster.ValidLocations);
        }

        if (!her.Bound)
        {
            return new(DoraStepKind.Bind, "bind her at her home town's lifestone, so a recall and a death bring her there");
        }

        return new(DoraStepKind.Done, string.Create(c, $"the build is whole: level {plan.Level}, {plan.Raises.Count} raises at their ranks, {her.SpellsKnown} spells, {plan.Items.Count} item lines"));
    }

    /// <summary>What on her is not the build's and cannot be changed (nothing is ever lowered), or null when she can still become it.</summary>
    /// <param name="plan">The build.</param>
    /// <param name="her">Dora as she is now.</param>
    /// <param name="played">She has played since the grants (the build's second grant pass, after her buff pass): the experience her play earned is hers, not a sign of an old copy, so the experience steps and checks are skipped.</param>
    public static string? Differs(DoraBuildPlan plan, DoraSnapshot her, bool played = false)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(her);
        var c = CultureInfo.InvariantCulture;
        foreach (var (name, id) in CharacterBuild.AttributeNames)
        {
            if (her.Start.TryGetValue(id, out var start) && start != plan.Build.Start[id])
            {
                return string.Create(c, $"she was created with {name} {start}, the build starts at {plan.Build.Start[id]}");
            }
        }

        if (!played && (her.Level > plan.Level || her.TotalXp > plan.TotalXp))
        {
            return string.Create(c, $"she is level {her.Level} with {her.TotalXp:N0} experience, above the build's level {plan.Level} ({plan.TotalXp:N0})");
        }

        foreach (var r in plan.Raises)
        {
            if (her.Stats.TryGetValue((r.Kind, r.Id), out var stat) && stat.Ranks > r.Ranks)
            {
                return string.Create(c, $"she has {r.Name} at {stat.Ranks} ranks, above the build's {r.Ranks}");
            }
        }

        if (her.ForeignSpells > 0)
        {
            return string.Create(c, $"her book holds {her.ForeignSpells} spell(s) that are no player spell of the build (spell {her.ForeignSpell} among them: no scroll in the world teaches it)");
        }

        foreach (var skill in plan.Untrained)
        {
            if (her.Stats.TryGetValue((MageStatKind.Skill, skill), out var stat) && !stat.Untrained)
            {
                return string.Create(c, $"she has {MageTemplate.SkillName(skill)} trained, which the build's credits do not reach by level {plan.Level}");
            }
        }

        return null;
    }
}

/// <summary>
/// Dora's build read from the dats and the grounds (docs/session.md section 219): the build file grown as <c>tools\fight-sim.ps1 grow</c> and <c>tools\dungeon-fit.ps1 -Build -Level</c> grow one
/// (<see cref="BuildGrowth"/>), and the supplies of the ladder's ground for her level.
/// </summary>
public static class DoraBuild
{
    /// <summary>The log category.</summary>
    public const string LogCategory = "dora";

    /// <summary>
    /// The build with no file: her policy's creation (<see cref="MageTemplate.ClimberCreationValue"/>, <see cref="CharacterPolicy.TestClimber"/>), which is the model climber's: the same six values the dungeon fit's own
    /// build file of Qwinnie holds (docs/dungeon-fit.md, "The check").
    /// </summary>
    public static CharacterBuild Default { get; } = new(
        "the model climber as created",
        null,
        CharacterBuild.AttributeNames.ToDictionary(a => a.Id, a => MageTemplate.ClimberCreationValue(TestAccounts.DoraCharacter, a.Id)));

    /// <summary>The plan of <paramref name="build"/> at <paramref name="level"/>.</summary>
    /// <param name="table">The dat's XpTable.</param>
    /// <param name="ladder">The ladder whose rules grow her and whose rung names her ground.</param>
    /// <param name="build">The build.</param>
    /// <param name="level">The level, 1 to the ladder's top.</param>
    /// <param name="creation">The climber's creation credits (<see cref="ClimberCreateScenario.PlanFromDats"/>, the order with no buff bot: she never visits one).</param>
    /// <param name="attributeCredits">The heritage's attribute credits (the CharGen dat's).</param>
    /// <param name="ground">The ground whose kit sizes her supplies: the ladder's ground for her level.</param>
    /// <param name="catalog">The scrivener catalog: the foci of her schools.</param>
    /// <param name="spells">The SpellTable's spells: she learns each one a scroll teaches (<see cref="ScrollSpells"/>).</param>
    public static DoraBuildPlan Plan(XpTableData table, Ladder ladder, CharacterBuild build, int level, MageTemplate.ClimberCreationPlan creation, uint attributeCredits, HuntingGround ground, ScrivenerCatalog catalog, IReadOnlyDictionary<uint, SpellInfo> spells)
    {
        ArgumentNullException.ThrowIfNull(spells);
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(ladder);
        ArgumentNullException.ThrowIfNull(build);
        ArgumentNullException.ThrowIfNull(creation);
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(catalog);
        if (build.Invalid(attributeCredits) is { } why)
        {
            throw new ArgumentException($"the build '{build.Name}' is not one ACE would create: {why}");
        }

        // The Strength floor, by the climber's rule (StrengthFloor.Want): the smallest base Strength that carries her burden under the ground's trip line. The climber reads her burden live; hers is her kit at its keeps
        // (PackBudgetRule.UnitBurdenOf; a ware it does not know weighs 0 here, and her starting outfit is not counted). The planner holds the floor to the owner's cap, and her pack budget caps what is left over.
        var items = Items(ground, catalog, creation, level, table, out var caster);
        var kitBurden = items.Sum(i => (long)i.Count * PackBudgetRule.UnitBurdenOf(i.Wcid, ground));
        var strengthWant = Math.Max((int)build.Start[MageTemplate.Strength], StrengthFloor.Want(checked((int)kitBurden), 0, StrengthFloor.LinePercent(ground.Supplies.BurdenTripPercent)));
        // TODO(dora-build-knows): the buff pushes read which buff levels her book holds (BuffReach.Push), and her book is filled after her skills; grown as with every level known, as the dungeon fit's tests grow one.
        var grown = BuildGrowth.Grow(table, ladder, build, level, creation, strengthWant, static (_, _) => true);
        var order = SkillCreditPlan.OrderOf(creation);
        var train = grown.Trained.Select(id => order.First(l => l.Skill == id)).ToArray();
        // The spend names a stat once for its floor and once for its share (Max Health, Endurance): one raise a stat, to the higher of its ranks, in the order first named.
        var raises = grown.Plan.Targets.GroupBy(t => (t.Kind, t.Id)).Select(g => g.MaxBy(t => t.Ranks)!).ToArray();
        return new DoraBuildPlan(build, level, checked((long)grown.TotalXp), raises, train, grown.Untrained, items, caster, ground.Key) { Spells = [.. ScrollSpells.Default.Ids.Where(spells.ContainsKey)], Outfit = PathwardenOutfit() };
    }

    /// <summary>
    /// The ladder's ground for the build at <paramref name="level"/>, asked of the rung's one owner (<see cref="RungOwner.Decide"/>) for the character the build makes: the skills her credits train by the level, every spell
    /// in her book and every buff line up (her own pass follows her spells), standing nowhere, with the gates read and not holding, as her runs read them (<c>gates = ignore</c>, her launcher's and Qwinnie's sprint's): her level's band and the portals' own level limits decide.
    /// </summary>
    /// <param name="table">The dat's XpTable.</param>
    /// <param name="ladder">The ladder.</param>
    /// <param name="build">The build.</param>
    /// <param name="level">The level.</param>
    /// <param name="creation">The climber's creation credits.</param>
    public static HuntingGround GroundFor(XpTableData table, Ladder ladder, CharacterBuild build, int level, MageTemplate.ClimberCreationPlan creation)
    {
        ArgumentNullException.ThrowIfNull(ladder);
        ArgumentNullException.ThrowIfNull(build);
        var grown = BuildGrowth.Grow(table, ladder, build, level, creation, (int)build.Start[MageTemplate.Strength], static (_, _) => true);
        var qualities = BuildGrowth.Qualities(build, level, grown.TotalXp, grown.Plan, creation, grown.Trained);
        const int everyLevel = 8; // every line up at the top level of the spell table: no gate of the ladder asks more
        var choice = RungOwner.Decide(ladder, new RungAsk(level, null, qualities, static (_, _) => true, new RungBuffRead(static _ => everyLevel, static _ => everyLevel)) { HoldsReportOnly = true });
        return choice.Ground ?? throw new ArgumentException($"the ladder '{ladder.Key}' gives the build no hunting ground at level {level}: {choice.Reason}: {choice.Why}");
    }

    /// <summary>
    /// Her items, by the kit rules of <paramref name="ground"/>: the caster the gear floor buys there (<see cref="GearFloor.CheapestCaster"/>: the cheapest one a vendor of the ground's home town sells, what a climber of
    /// her level buys), the foci of her trained schools the catalog's scriveners sell (the War and Life foci are in her starter pack, <see cref="CharacterPolicy.StarterFoci"/>), every stock line at its keep (components,
    /// Prismatic Tapers), every town stock line at its keep (the drinks), the ground's purse coin and the ground's own kit, if it has one. Her armour is her outfit (<see cref="DoraBuildPlan.Outfit"/>), plus a kit's worn lines. The stock lines are supplies: the scenario caps each by her pack budget (<see cref="SupplyCaps"/>).
    /// </summary>
    private static List<DoraGrant> Items(HuntingGround ground, ScrivenerCatalog catalog, MageTemplate.ClimberCreationPlan creation, int level, XpTableData table, out uint caster)
    {
        var items = new List<DoraGrant>();
        caster = 0;
        if (GearFloor.CheapestCaster(ground) is { } cheapest)
        {
            caster = cheapest.Ware.Wcid;
            items.Add(new DoraGrant(caster, 1, $"{cheapest.Ware.Name}: the cheapest caster {cheapest.Vendor.Name} of {ground.Home.Town} sells, the gear floor's buy"));
        }

        // The skills her level's credits train do not depend on her Strength: read here so the kit's burden can size the Strength floor before she is grown.
        var credits = creation.Left + (int)table.SkillCreditsThroughLevel(level, 1);
        var later = new HashSet<uint>();
        foreach (var line in SkillCreditPlan.OrderOf(creation))
        {
            if (line.Cost > credits)
            {
                break;
            }

            later.Add(line.Skill);
            credits -= line.Cost;
        }

        bool Trained(uint skill) => creation.ClassOf(skill) is not null || later.Contains(skill) || skill == MageTemplate.WarMagic;
        foreach (var focus in catalog.Foci.Where(f => Trained(GearCasts.SkillOf(f.School))))
        {
            items.Add(new DoraGrant(focus.Wcid, 1, focus.Name + ": the focus of a school she has trained"));
        }

        void Add(uint wcid, int count, string what, bool supply = true)
        {
            if (count > 0 && !items.Any(i => i.Wcid == wcid))
            {
                items.Add(new DoraGrant(wcid, count, what, supply));
            }
        }

        // A ground with a kit (a den's robe, its wand, its packs) has its gear stage verify the kit in her pack and put it on, and play grants none of it (GearScenario.NoGrant): the build does.
        foreach (var line in ground.Supplies.Kit)
        {
            Add(line.Wcid, line.Count, $"{line.Name}: the kit of '{ground.Key}' ({line.Slot})", supply: false);
        }

        // The purse before the supplies: the budget weighs what she already holds as fixed.
        Add(GearKit.PyrealWcid, ground.Supplies.Purse.Coin, $"the purse coin of '{ground.Key}'", supply: false);

        foreach (var line in ground.Supplies.Stock)
        {
            Add(line.Wcid, line.Keep, $"{line.Name}: the stock line's keep on '{ground.Key}'");
        }

        foreach (var line in ground.TownStock)
        {
            Add(line.Wcid, line.Keep, $"{line.Name}: the town stock line's keep on '{ground.Key}'");
        }

        return items;
    }

    /// <summary>
    /// Her supplies' caps: the budget a session's first town visit plans for the ground (<see cref="PackBudgetRead.Plan"/>, <see cref="PackBudgetRule.Plan"/>), read on her live state with no measure of her use, which is
    /// what the visit itself passes before its first measure (<see cref="PackRoomMemory.Measure"/> is null then): the verdict is <see cref="PackBudgetVerdict.Unmeasured"/> and nothing is cut, so every line stands at its keep.
    /// The game's start-of-run check wants exactly that (<see cref="SupplyTopUp.Read"/>: with no measure each line's target is its keep); a cut here sent her to town at once (live, the Mac, 2026-12-02 17:12:39 UTC:
    /// "Copper Scarab 18&lt;20"). Null when her Strength or her burden is not read.
    /// </summary>
    /// <param name="state">The session's read model.</param>
    /// <param name="ground">The ground whose lines are her supplies.</param>
    /// <param name="budget">The budget, for the log.</param>
    public static IReadOnlyDictionary<uint, int>? SupplyCaps(GameState state, HuntingGround ground, out PackBudget? budget)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(ground);
        budget = PackBudgetRead.Plan(state, ground, null, static _ => false, 0, null, false, out _);
        return budget?.Cuts.ToDictionary(c => c.Line.Wcid, c => c.Target);
    }

    /// <summary>The quest file her outfit is read from: the Pathwarden quest's (<c>quests/pathwarden.json</c>, the file the climber's Pathwarden station plays).</summary>
    public const string OutfitQuest = "pathwarden";

    /// <summary>The pieces the climber picks out of the Pathwarden chest, in the quest file's order (<c>quests/pathwarden.json</c>, its pick-up steps: the robe, the gauntlets, the sollerets, the trinket).</summary>
    public static IReadOnlyList<DoraGrant> PathwardenOutfit()
    {
        var pieces = Quests.QuestCatalog.Get(OutfitQuest).Steps
            .Where(s => s.Kind == Quests.QuestStepKind.PickUp && s.Item?.Wcid is not null)
            .Select(s => new DoraGrant(s.Item!.Wcid!.Value, 1, s.Item.Name + ": the Pathwarden chest's"))
            .ToArray();
        return pieces.Length > 0 ? pieces : throw new InvalidDataException("TODO(dora-outfit): quests/" + OutfitQuest + ".json names no pick-up from the Pathwarden chest");
    }

    /// <summary>ACE's PropertyBool RecallsDisabled (107: the stat Jonathan's exit emote clears, a read-only SELECT of his emote actions in ace_world, 2026-11-30; PlayerFactory.cs:394 sets it at creation).</summary>
    public const uint RecallsDisabledProperty = 107;

    /// <summary>The line ACE says when a lifestone's use binds her (the bind station reads the same words, <c>TravelStations</c>).</summary>
    public const string BoundLine = "attuned your spirit";

    /// <summary>The line ACE says when Lifestone Tie links her to a lifestone (<c>WorldObject_Magic.cs</c>:971 @95ef426d; the bind station reads the same words).</summary>
    public const string TiedLine = "linked with the life stone";

    /// <summary>How long the tie waits for ACE's line after its cast ended, in seconds (the bind station's wait for the same line, <c>TravelLeg.TextSeconds</c>).</summary>
    public const double TieLineSeconds = 5;

    /// <summary>How long the tie waits for her mana to read full after the server mod's fill, in seconds (the hand-off's own wait, <see cref="DoraBuildScenario.SettleSeconds"/>).</summary>
    public const double TieFillSeconds = DoraBuildScenario.SettleSeconds;

    /// <summary>
    /// The next step of her Lifestone Tie, cast at the lifestone she bound at. A lifestone's use sets only ACE's Sanctuary (<c>Lifestone.cs</c>:66 @95ef426d); Lifestone Recall reads LinkedLifestone, which only the tie sets
    /// (<c>WorldObject_Magic.cs</c>:972, 1089), so a build that binds and does not tie leaves her with no recall home (live 2026-12-01 13:13:32 UTC: YouMustLinkToLifestoneToRecall 0x049E).
    /// </summary>
    /// <param name="knowsTie">Her book holds Lifestone Tie.</param>
    /// <param name="knowsRecall">Her book holds Lifestone Recall, the one spell the tie serves.</param>
    /// <param name="lifestone">The lifestone near her, or 0.</param>
    /// <param name="mana">Her mana, or null when it is not read.</param>
    /// <param name="need">The tie's mana (<c>GearCasts.ManaCeiling</c>).</param>
    /// <param name="cast">The tie's cast: null before it starts, then how it stands.</param>
    /// <param name="linked">ACE's <see cref="TiedLine"/> was read since the cast began.</param>
    /// <param name="fills">The server mod's vitals fills asked for the tie so far.</param>
    /// <param name="sinceFill">The seconds since the last fill was confirmed.</param>
    /// <param name="endedSeconds">The seconds since the cast ended.</param>
    public static DoraTie TieNext(bool knowsTie, bool knowsRecall, uint lifestone, uint? mana, uint need, Casting.CastEnd? cast, bool linked, int fills, double sinceFill, double endedSeconds)
    {
        var c = CultureInfo.InvariantCulture;
        if (!knowsTie || !knowsRecall)
        {
            return new(DoraTieKind.Skipped, $"her book holds no {(knowsRecall ? "Lifestone Tie" : "Lifestone Recall")}, so no tie is cast");
        }

        if (linked)
        {
            return new(DoraTieKind.Tied, "ACE said the tie linked");
        }

        switch (cast)
        {
            case null when lifestone == 0:
                return new(DoraTieKind.Unlinked, "no lifestone is near her to cast the tie at");
            case null when mana is { } held && held < need:
                return fills switch
                {
                    0 => new(DoraTieKind.Fill, string.Create(c, $"her mana {held} is under the tie's {need}: the server mod fills her vitals")),
                    _ when sinceFill < TieFillSeconds => new(DoraTieKind.Wait, string.Create(c, $"her mana {held} is under the tie's {need} after the fill: its read is waited for, up to {TieFillSeconds:0} s")),
                    1 => new(DoraTieKind.Fill, string.Create(c, $"her mana {held} is still under the tie's {need} {TieFillSeconds:0} s after the fill: the server mod is asked once more")),
                    _ => new(DoraTieKind.Unlinked, string.Create(c, $"her mana {held} did not reach the tie's {need} after the server mod's fill and its one recovery")),
                };
            case null:
                return new(DoraTieKind.Cast, string.Create(c, $"cast Lifestone Tie at the lifestone 0x{lifestone:X8}"));
            case Casting.CastEnd.Running:
                return new(DoraTieKind.Wait, "the tie's cast is in flight");
            default:
                return endedSeconds < TieLineSeconds
                    ? new(DoraTieKind.Wait, string.Create(c, $"the tie's cast ended {cast}: ACE's line is waited for, up to {TieLineSeconds:0} s"))
                    : new(DoraTieKind.Unlinked, string.Create(c, $"the tie's cast ended {cast} and ACE did not say \"{TiedLine}\" within {TieLineSeconds:0} s"));
        }
    }

    /// <summary>Why a tie's end fails the build, or null. A hop leaves her inside a ground, where the recall home is her one way back, so a hop on a tie that did not link is refused. At home the autopilot's own bind ties her.</summary>
    /// <param name="tie">The tie's last step.</param>
    /// <param name="hop">The hop's ground key, or null with no hop.</param>
    public static string? TieFault(DoraTie tie, string? hop) =>
        hop is not null && tie.Kind is DoraTieKind.Unlinked or DoraTieKind.Skipped
            ? $"tie: {tie.Why}; the hop to '{hop}' is refused: she would stand there with no Lifestone Recall home"
            : null;

    /// <summary>
    /// The Academy's exit, from the climber's own quest file (<c>quests/academy-skip.json</c>, <see cref="Journey.AcademyStation.SkipKey"/>): Jonathan, his room, and the Exit Token he hands out on a use and takes back
    /// for the server's teleport to Holtburg. His emotes ask nothing else of her (the same SELECT): the Society Greeter's step only stamps a quest his do not read.
    /// </summary>
    /// <param name="NpcWcid">Jonathan.</param>
    /// <param name="TokenWcid">The Exit Token.</param>
    /// <param name="RoomCell">His room's cell; the Academy is instanced, so only its low word names the room.</param>
    /// <param name="RoomPoint">Where the climber stands to talk to him.</param>
    public sealed record AcademyExit(uint NpcWcid, uint TokenWcid, uint RoomCell, System.Numerics.Vector3 RoomPoint);

    /// <summary>The exit's facts read from the quest file; throws by name when the file no longer has the three steps.</summary>
    public static AcademyExit AcademyExitFacts()
    {
        var quest = Quests.QuestCatalog.Get(AcademyStation.SkipKey);
        var go = quest.Steps.FirstOrDefault(s => s.Kind == Quests.QuestStepKind.Go && s.Place?.Point is not null);
        var talk = quest.Steps.FirstOrDefault(s => s.Kind == Quests.QuestStepKind.Talk && s.Target?.Wcid is not null);
        var give = quest.Steps.LastOrDefault(s => s.Kind == Quests.QuestStepKind.Give && s.Item?.Wcid is not null);
        if (go is null || talk is null || give is null)
        {
            throw new InvalidDataException("TODO(dora-academy-exit): quests/" + AcademyStation.SkipKey + ".json no longer names the walk to Jonathan, the talk and the Exit Token's give");
        }

        return new AcademyExit(talk.Target!.Wcid!.Value, give.Item!.Wcid!.Value, go.Place!.Cell, go.Place.Point!.Value);
    }

    /// <summary>
    /// The ground <c>--dora-hop</c> names: a hand profile of the key, as in the game, else the generated ground of the grounds folder whose proof stands (<see cref="GeneratedGrounds.CheckPlaced"/>). The land
    /// graph's version is not read: the hop walks nothing, and the game checks it when the hunt is ordered. Null with <paramref name="problem"/> when no ground of the key may be used.
    /// </summary>
    /// <param name="key">The ground's key.</param>
    /// <param name="generated">The files of the key's folder in the grounds folder; null when no folder was given.</param>
    /// <param name="problem">Why there is no ground, by name.</param>
    public static HuntingGround? HopGround(string key, GeneratedGroundFiles? generated, out string? problem)
    {
        problem = null;
        if (GroundCatalog.TryGet(key) is { } hand)
        {
            return hand;
        }

        if (generated?.Profile is not { } profile)
        {
            problem = $"'{key}' is not a hunting ground's key: no hand profile has it, and {(generated is null ? "no grounds folder was given" : $"the grounds folder holds no {key}/{key}.json")}";
            return null;
        }

        if (GeneratedGrounds.CheckPlaced(key, profile, generated.Proof, out var ground) is { } why)
        {
            problem = $"'{key}' is a generated ground that may not be hopped to: {why}";
            return null;
        }

        return ground;
    }

    /// <summary>What the hop's check says of her after the place (<see cref="HopArrival"/>).</summary>
    public enum HopVerdict
    {
        /// <summary>The place's transit has not ended, or has not begun within the settle bound.</summary>
        Wait,

        /// <summary>She stands in the arrival's landblock after the transit.</summary>
        Arrived,

        /// <summary>She stands in the arrival's landblock, and no transit was seen within the settle bound: she was placed from inside it.</summary>
        ArrivedUnseen,

        /// <summary>She stands in another landblock after the transit, or after the settle bound with no transit.</summary>
        Elsewhere,
    }

    /// <summary>
    /// The hop's check, as the bind's: the place's confirmation comes before her portal space (live 2026-11-30 14:50:42 UTC, the bind's place), so where she stands counts only once a transit was seen and
    /// has ended, or once <paramref name="settleSeconds"/> passed with none.
    /// </summary>
    /// <param name="present">True when she stands in the world (<see cref="SelfTravel.Present"/>) with a position.</param>
    /// <param name="cell">Her cell.</param>
    /// <param name="arrivalCell">The ground's arrival cell.</param>
    /// <param name="transitSeen">True once she was seen out of the world after the place.</param>
    /// <param name="waitedSeconds">Seconds since the place was confirmed.</param>
    /// <param name="settleSeconds">How long a transit is waited for.</param>
    public static HopVerdict HopArrival(bool present, uint cell, uint arrivalCell, bool transitSeen, double waitedSeconds, double settleSeconds)
    {
        if (!present || (!transitSeen && waitedSeconds < settleSeconds))
        {
            return HopVerdict.Wait;
        }

        if ((cell >> 16) != (arrivalCell >> 16))
        {
            return HopVerdict.Elsewhere;
        }

        return transitSeen ? HopVerdict.Arrived : HopVerdict.ArrivedUnseen;
    }

    /// <summary>What the read model says of her three vitals at the hand-off (<see cref="ReadVitals"/>).</summary>
    public enum VitalsVerdict
    {
        /// <summary>A vital is missing from her description.</summary>
        Unknown,

        /// <summary>Each of health, stamina and mana is at its maximum.</summary>
        Full,

        /// <summary>At least one is under its maximum.</summary>
        Short,
    }

    /// <summary>The next move of the vitals step (<see cref="VitalsStep"/>).</summary>
    public enum VitalsMove
    {
        /// <summary>Read again on the next tick.</summary>
        Wait,

        /// <summary>Ask the mod's <c>vitals</c> verb.</summary>
        Send,

        /// <summary>The one named recovery: the read model still shows a vital short after the bound, so the verb is asked once more.</summary>
        Recover,

        /// <summary>She is full: the build goes on to the hop or the end.</summary>
        Done,

        /// <summary>Still short, or unread, after the bound and the recovery: the build fails by name.</summary>
        Fail,
    }

    /// <summary>Her health, stamina and mana and their maximums as the read model holds them (the maximums with her enchantments, <see cref="PlayerQualities.TryGetVitalLevels"/>).</summary>
    /// <param name="qualities">Her qualities.</param>
    /// <param name="current">The three current values.</param>
    /// <param name="max">The three maximums.</param>
    public static VitalsVerdict ReadVitals(PlayerQualities qualities, out VitalTriple current, out VitalTriple max)
    {
        ArgumentNullException.ThrowIfNull(qualities);
        current = default;
        max = default;
        if (!qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var h, out var hMax) || !qualities.TryGetVitalLevels(MageTemplate.MaxStamina, out var s, out var sMax) || !qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var m, out var mMax))
        {
            return VitalsVerdict.Unknown;
        }

        current = new VitalTriple(h, s, m);
        max = new VitalTriple(hMax, sMax, mMax);
        return h >= hMax && s >= sMax && m >= mMax ? VitalsVerdict.Full : VitalsVerdict.Short;
    }

    /// <summary>The three vitals for the log: <c>health 300 of 300, stamina 120 of 250, mana 92 of 400</c>.</summary>
    public static string VitalsText(VitalTriple current, VitalTriple max) => string.Create(
        CultureInfo.InvariantCulture,
        $"health {current.Health} of {max.Health}, stamina {current.Stamina} of {max.Stamina}, mana {current.Mana} of {max.Mana}");

    /// <summary>
    /// The vitals step's check, act, check after her buff pass and the start check: full goes on; short and not yet asked asks the mod; asked and still short waits
    /// <paramref name="settleSeconds"/> for ACE's updates, then asks once more as the one named recovery, then fails. A vital that stays unread past the bound fails.
    /// </summary>
    /// <param name="verdict">The read model's verdict now.</param>
    /// <param name="sent">True once the verb was confirmed.</param>
    /// <param name="recovered">True once the recovery was asked.</param>
    /// <param name="waitedSeconds">Seconds since the last confirmation, or since the step began when nothing was asked.</param>
    /// <param name="settleSeconds">How long ACE's updates are waited for.</param>
    public static VitalsMove VitalsStep(VitalsVerdict verdict, bool sent, bool recovered, double waitedSeconds, double settleSeconds) => verdict switch
    {
        VitalsVerdict.Full => VitalsMove.Done,
        VitalsVerdict.Unknown => waitedSeconds < settleSeconds ? VitalsMove.Wait : VitalsMove.Fail,
        _ when !sent => VitalsMove.Send,
        _ when waitedSeconds < settleSeconds => VitalsMove.Wait,
        _ => recovered ? VitalsMove.Fail : VitalsMove.Recover,
    };

    /// <summary>Her creation intent: the climber's skills at creation (<see cref="MageTemplate.ClimberCreationIntent"/>) with the build's six starting attributes.</summary>
    /// <param name="retailClasses">The heritage's own skill classes.</param>
    /// <param name="creation">The climber's creation credits.</param>
    /// <param name="build">The build.</param>
    public static CharacterCreateIntent Intent(IReadOnlyList<uint> retailClasses, MageTemplate.ClimberCreationPlan creation, CharacterBuild build)
    {
        ArgumentNullException.ThrowIfNull(build);
        return MageTemplate.ClimberCreationIntent(TestAccounts.DoraCharacter, retailClasses, creation) with
        {
            Strength = build.Start[MageTemplate.Strength],
            Endurance = build.Start[MageTemplate.Endurance],
            Quickness = build.Start[MageTemplate.Quickness],
            Coordination = build.Start[MageTemplate.Coordination],
            Focus = build.Start[MageTemplate.Focus],
            Self = build.Start[MageTemplate.Self],
        };
    }
}
