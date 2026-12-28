using System.Globalization;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Credentials;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>One item line of Dora's build: its weenie, the count she holds, and where the count comes from.</summary>
/// <param name="Wcid">The weenie class id.</param>
/// <param name="Count">How many she holds (a stack's count for a stackable).</param>
/// <param name="What">Its name and the rule that asks for it, for the log.</param>
/// <param name="Supply">True for a stock or town stock line: its count is capped by her supply fit (<see cref="DoraSnapshot.Caps"/>).</param>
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

    /// <summary>The source's sheet when the build is a copy of a climber (<see cref="DoraCopy.Plan"/>), else null: her own build.</summary>
    public DoraCopySheet? Copy { get; init; }

    /// <summary>For a copy, the experience each raise ends at: the source's spent on the stat (<see cref="DoraCopy.Remaining"/>); null for her own build, whose raises end at their ranks' XpTable price.</summary>
    public IReadOnlyDictionary<(MageStatKind Kind, uint Id), uint>? Spent { get; init; }

    /// <summary>
    /// For a copy, the skills the source had specialized by a warden's gem (<see cref="MageTemplate.ClimberCreationPlan.ByGem"/>). The build uses the same gem on them, before their raises: ACE then takes the same credits and counts the
    /// ranks of the same experience on the specialized list.
    /// </summary>
    public IReadOnlyList<GemLine> Gems { get; init; } = [];

    /// <summary>
    /// For a load, each item of the character file in the order the load builds them (<see cref="DoraCopySheet.Items"/>): made by the mod's <c>item build</c> from its rows and put where the file had it, and worn or wielded in
    /// the same slot when the file wore it. Empty for her own build.
    /// </summary>
    public IReadOnlyList<CharacterItem> Built => Copy?.Items ?? [];

    /// <summary>The plan in one line, for the log.</summary>
    public string Describe() => string.Create(
        CultureInfo.InvariantCulture,
        $"dora build: '{Build.Name}' ({Build.StartLine}) at level {Level}: {TotalXp:N0} experience{(Copy is { } copy ? $"; a copy of {copy.Name} (0x{copy.Guid:X8}): {Built.Count} items built from the file's rows ({Built.Count(i => i.Place == CharacterItemPlace.Worn)} worn: {string.Join(", ", Built.Where(i => i.Place == CharacterItemPlace.Worn).Select(i => $"{i.Name} at 0x{i.Slot:X}"))})" : string.Empty)}; trains {(Train.Count == 0 ? "nothing" : string.Join(", ", Train.Select(t => $"{MageTemplate.SkillName(t.Skill)} ({t.Cost})")))}{string.Concat(Gems.Select(g => $"; {g.Words()} by its warden's gem"))}; "
        + $"raises {string.Join(", ", Raises.Select(r => $"{r.Name} {r.Ranks}"))}; {Spells.Count} spells; outfit {string.Join(", ", Outfit.Select(i => $"{i.Wcid} ({i.What})"))}; supplies by the ground '{GroundKey}': {string.Join(", ", Items.Select(i => $"{i.Count} x {i.Wcid} ({i.What})"))}");
}

/// <summary>One stat as Dora holds it.</summary>
/// <param name="Ranks">The ranks raised.</param>
/// <param name="Spent">The experience spent on them.</param>
/// <param name="Untrained">True for a skill under trained.</param>
/// <param name="Specialised">True for a skill over trained.</param>
public readonly record struct DoraStat(int Ranks, uint Spent, bool Untrained, bool Specialised = false);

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
/// Per supply ware, the count her supply fit leaves it at under the ground's burden line (<see cref="DoraBuild.SupplyCaps"/>); null until it has been read, which the step asks for by
/// <see cref="DoraStepKind.Budget"/> once everything before her supplies is held.
/// </param>
/// <param name="InAcademy">True while the server still holds her as inside the Training Academy (ACE's RecallsDisabled, set at creation): no recall works until she has left by its exit.</param>
/// <param name="OutfitLeft">The outfit pieces the wear rule leaves in her pack, by weenie (<see cref="Journey.PathwardenWear.Plan"/> names what blocks each: the robe covers the feet, so the sollerets stay off a climber too).</param>
/// <param name="ForeignSpells">The spells in her book that are none of <see cref="DoraBuildPlan.Spells"/>: a spell cannot be taken out of a book, so one of them means another Dora.</param>
/// <param name="ForeignSpell">One of them, for the log; 0 when there is none.</param>
/// <param name="Bound">True once this run bound her at her home town's lifestone (the client cannot read ACE's Sanctuary, so a build binds her each time).</param>
/// <param name="KitBlocked">The ground's worn kit lines her outfit blocks, by weenie, each with the worn piece that blocks it (<see cref="DoraBuild.KitBlocked"/>): not granted.</param>
/// <param name="Clear">
/// What her pack clear removes before her supply fit (<see cref="DoraBuild.ClearOf"/>, the lines that go), in order; null until her pack has been read by the pack rules, which the step asks for by <see cref="DoraStepKind.Sort"/>.
/// </param>
/// <param name="Built">For a load, each item built this run: the file's guid of the item to the built one's.</param>
/// <param name="GemAsked">The skill whose gem has asked its question, open now or answered by this build, or 0: the gem is not used a second time while her class is on its way.</param>
public sealed record DoraSnapshot(int Level, long TotalXp, long AvailableXp, int Credits, IReadOnlyDictionary<uint, uint> Start, IReadOnlyDictionary<(MageStatKind Kind, uint Id), DoraStat> Stats, IReadOnlyList<uint> SpellsWanted, int SpellsKnown, IReadOnlyList<DoraHeld> Held, IReadOnlyDictionary<uint, int>? Caps = null, bool InAcademy = false, bool Bound = true, IReadOnlySet<uint>? OutfitLeft = null, int ForeignSpells = 0, uint ForeignSpell = 0, IReadOnlyDictionary<uint, string>? KitBlocked = null, IReadOnlyList<DoraClearLine>? Clear = null, IReadOnlyDictionary<uint, uint>? Built = null, uint GemAsked = 0);

/// <summary>One item of her main pack or side packs as her pack clear reads it.</summary>
/// <param name="Guid">The item.</param>
/// <param name="Wcid">Its weenie.</param>
/// <param name="Name">Its name.</param>
/// <param name="Stack">Its stack.</param>
/// <param name="Burden">Its burden as the server sent it (the whole stack's).</param>
/// <param name="Attuned">True when its appraisal reads it attuned: ACE refuses its drop (<c>Player.HandleActionDropItem</c>, Player_Inventory.cs:1389-1393 @95ef426d).</param>
/// <param name="Answer">The pack rules' whole answer on it (<see cref="Quartermaster.SaleVerdict.Of"/>), as the town trip's sale and drop passes ask it.</param>
/// <param name="InPackSlot">True for a side pack or a focus, which take one of the seven pack slots (ACE's ContainerCapacity) and which the sale's read leaves out.</param>
public sealed record DoraPackItem(uint Guid, uint Wcid, string Name, int Stack, int Burden, bool Attuned, Quartermaster.SaleAnswer Answer, bool InPackSlot = false);

/// <summary>What her pack clear says of one item: whether it goes, the rule that says so, and why.</summary>
/// <param name="Item">The item.</param>
/// <param name="Goes">True when the clear drops it.</param>
/// <param name="Rule">The pack rule's name, or <see cref="DoraBuild.BuildLineRule"/> or <see cref="DoraBuild.KitUnwearableRule"/>.</param>
/// <param name="Why">The reason in one line.</param>
public sealed record DoraClearLine(DoraPackItem Item, bool Goes, string Rule, string Why)
{
    /// <summary>True when the clear takes the item out with the mod's <c>item remove</c> instead of dropping it (<see cref="DoraBuild.AttunedRemoveRule"/>, <see cref="DoraBuild.PackSlotRemoveRule"/>).</summary>
    public bool Removes => Rule is DoraBuild.AttunedRemoveRule or DoraBuild.PackSlotRemoveRule;

    /// <summary>The line for the log: <c>'Academy Coat' x1 0x80000012 (burden 600): gear-loot</c>.</summary>
    public string Text => string.Create(CultureInfo.InvariantCulture, $"'{Item.Name}' x{Item.Stack} 0x{Item.Guid:X8} (burden {Item.Burden}): {Rule}");
}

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

    /// <summary>Use the gem <see cref="DoraStep.Item"/> that specializes the skill <see cref="DoraStep.Id"/>: the server asks before it takes the credits.</summary>
    UseGem,

    /// <summary>Answer yes to the question of the gem of the skill <see cref="DoraStep.Id"/>.</summary>
    AnswerGem,

    /// <summary>Spend <see cref="DoraStep.Amount"/> on <see cref="DoraStep.Raise"/>.</summary>
    Raise,

    /// <summary>Teach <see cref="DoraStep.Spells"/> (the mod's <c>spell learn</c>).</summary>
    Learn,

    /// <summary>Put the outfit piece <see cref="DoraStep.Item"/> on, by the one wear routine (what is in its way comes off first).</summary>
    Wear,

    /// <summary>Read her pack by the pack rules before her supply fit (<see cref="DoraBuild.ClearOf"/>): what they would not keep is cleared; nothing is sent.</summary>
    Sort,

    /// <summary>Drop <see cref="DoraStep.Item"/> (weenie <see cref="DoraStep.Id"/>) at her feet: the pack rules would not keep it, so her supply fit does not carry it.</summary>
    Clear,

    /// <summary>Read her supply fit, so each supply line is capped as the run's start under <c>restock = grant</c> caps it; nothing is sent.</summary>
    Budget,

    /// <summary>
    /// Take <see cref="DoraStep.Amount"/> of the supply ware <see cref="DoraStep.Id"/> off her stack <see cref="DoraStep.Item"/> onto the ground: she holds more of the line than her supply fit's target. The whole stack is dropped when
    /// it is not larger than the amount, else the amount is split off it.
    /// </summary>
    Trim,

    /// <summary>Ask the mod's <c>item build</c> verb for the character file's item <see cref="DoraStep.Item"/> (weenie <see cref="DoraStep.Id"/>, worn at <see cref="DoraStep.Mask"/> when it is worn), from its rows.</summary>
    Build,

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

/// <summary>Whether her Primary Portal Tie is cast before the hop (<see cref="DoraBuild.PortalTieOf"/>).</summary>
/// <param name="Portal">The portal to tie, or null when none is tied.</param>
/// <param name="Why">The reason, for the log.</param>
/// <param name="Refused">True when the ground has a tie and she cannot make it: the hop is refused by name.</param>
public readonly record struct DoraPortalTiePlan(GroundPortal? Portal, string Why, bool Refused = false);

/// <summary>
/// Dora's build, one step at a time from what she holds now (check, act, check; docs/session.md section 219). Each step is asked only while still needed, so a whole build is only verified and a half-made one gets the
/// rest, in order: the Academy's exit, the experience of her level, the skills her credits train, the raises, her spells, her outfit held and worn, her items (her pack cleared before her supplies), her caster in hand, her bind at home. Nothing she holds can be lowered, so a stat, a level or a starting attribute that is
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

        foreach (var gem in plan.Gems)
        {
            var name = MageTemplate.SkillName(gem.Skill);
            if (!her.Stats.TryGetValue((MageStatKind.Skill, gem.Skill), out var skill) || SpecializeSkills.Rows.FirstOrDefault(r => r.Skill == gem.Skill)?.Gem is not { Wcid: { } wcid } stone)
            {
                return new(DoraStepKind.Fault, $"{name} is to be specialized by a gem, and her description lacks the skill or {SpecializeSkills.Source} its warden");
            }

            if (skill.Specialised)
            {
                continue;
            }

            if (her.GemAsked == gem.Skill)
            {
                return new(DoraStepKind.AnswerGem, string.Create(c, $"answer yes: {name} specialized for {gem.Cost} credits"), gem.Cost, Id: gem.Skill);
            }

            if (skill.Untrained || her.Credits < gem.Cost)
            {
                return new(DoraStepKind.Fault, string.Create(c, $"{name}'s gem asks for the skill trained and {gem.Cost} credits: it is {(skill.Untrained ? "untrained" : "trained")} and she holds {her.Credits} at level {her.Level}"));
            }

            var held = her.Held.FirstOrDefault(h => h.Wcid == wcid);
            return held.Guid == 0
                ? new(DoraStepKind.Spawn, string.Create(c, $"item {wcid} ({stone.Name}): holds 0 of 1, asks 1"), 1, Id: wcid)
                : new(DoraStepKind.UseGem, string.Create(c, $"use {stone.Name} ({wcid}, 0x{held.Guid:X8})"), Id: gem.Skill, Item: held.Guid);
        }

        foreach (var r in plan.Raises)
        {
            var stat = her.Stats[(r.Kind, r.Id)];
            if (plan.Spent is null ? stat.Ranks >= r.Ranks : DoraCopy.Remaining(plan, xp, r, stat) == 0)
            {
                continue;
            }

            if (stat.Untrained)
            {
                return new(DoraStepKind.Fault, $"{r.Name} is untrained, so it cannot be raised: neither her creation nor her credits bought it");
            }

            var cost = plan.Spent is null ? (long)r.XpRemaining(xp, stat.Spent) : DoraCopy.Remaining(plan, xp, r, stat);
            if (cost <= 0 || cost > uint.MaxValue)
            {
                return new(DoraStepKind.Fault, string.Create(c, $"{r.Name}: {stat.Ranks} of {r.Ranks} ranks but {cost:N0} experience still to spend (the read model and the XpTable disagree)"));
            }

            return cost > her.AvailableXp
                ? new(DoraStepKind.Recreate, string.Create(c, $"{r.Name} {stat.Ranks} -> {r.Ranks} costs {cost:N0} and she holds {her.AvailableXp:N0} unspent: her experience went to something the build does not raise"))
                : new(DoraStepKind.Raise, string.Create(c, $"raise {r.Name} {stat.Ranks} -> {r.Ranks} for {cost:N0} experience{(plan.Spent is { } spent ? $" (to {spent[(r.Kind, r.Id)]:N0} spent, {plan.Copy!.Name}'s)" : string.Empty)}"), cost, r);
        }

        if (her.SpellsWanted.Count > 0)
        {
            var chunk = her.SpellsWanted.Take(PlayerTools.MaxSpellIds).ToArray();
            return new(DoraStepKind.Learn, string.Create(c, $"learn {chunk.Length} of the {her.SpellsWanted.Count} player spell(s) her book lacks ({her.SpellsKnown} known)"), Spells: chunk);
        }

        // Her outfit before her supplies, so the supply fit weighs it as held, and before her buff pass, so her armour lines land on it.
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

        // A load is the file and nothing else: what her creation gave her goes first, worn pieces back to the pack and then the pack clear drops the rest, so the file's items are built into a pack that has the room
        // (a main pack holds 102 items, Container.cs:527 @95ef426d, and a climber's file can hold 99 of them).
        if (plan.Copy is not null)
        {
            var mine = her.Built?.Values.ToHashSet() ?? [];
            var foreignWorn = her.Held.FirstOrDefault(h => h.Location != 0 && !mine.Contains(h.Guid));
            if (foreignWorn.Guid != 0)
            {
                return new(DoraStepKind.Unwield, string.Create(c, $"put {foreignWorn.Wcid} (0x{foreignWorn.Guid:X8}) back in the pack: {plan.Copy.Name}'s file does not wear it"), Item: foreignWorn.Guid);
            }

            if (her.Clear is null)
            {
                return new(DoraStepKind.Sort, "read her pack against the character file before her buff pass: what the file does not hold is cleared");
            }

            if (her.Clear.Count > 0)
            {
                var go = her.Clear[0];
                return new(DoraStepKind.Clear, "clear " + go.Text, Id: go.Item.Wcid, Item: go.Item.Guid);
            }
        }

        // A load's items: each built from the file's rows in the file's order (a side pack before its contents), the worn ones then worn or wielded in their slots, before her supplies so the fit weighs them and before her
        // buff pass so her armour lines land on them.
        foreach (var piece in plan.Built)
        {
            if (her.Built is null || !her.Built.TryGetValue(piece.Guid, out var made))
            {
                var where = piece.Place switch
                {
                    CharacterItemPlace.Worn => string.Create(c, $"worn at 0x{piece.Slot:X}"),
                    CharacterItemPlace.Main => string.Create(c, $"{(piece.IsPack ? "side pack" : "item")} #{piece.Order + 1} of her main pack"),
                    _ => string.Create(c, $"item #{piece.Order + 1} of side pack 0x{piece.Container:X8}"),
                };
                return new(DoraStepKind.Build, string.Create(c, $"build {plan.Copy!.Name}'s {piece.Name} (wcid {piece.Wcid}, 0x{piece.Guid:X8}), {where}, from its {piece.Rows.Count} rows"), Id: piece.Wcid, Item: piece.Guid, Mask: piece.Slot);
            }

            if (piece.Place != CharacterItemPlace.Worn)
            {
                continue;
            }

            var held = her.Held.FirstOrDefault(h => h.Guid == made);
            if (held.Guid == 0)
            {
                return new(DoraStepKind.Fault, string.Create(c, $"the built 0x{made:X8} of {piece.Name} is not among what she holds"));
            }

            if (held.Location == piece.Slot)
            {
                continue;
            }

            if ((piece.Slot & (uint)EquipMask.Selectable) == 0)
            {
                return new(DoraStepKind.Wear, string.Create(c, $"wear the built {piece.Name} ({piece.Wcid}, 0x{made:X8}) at 0x{piece.Slot:X}"), Id: piece.Wcid, Item: made, Mask: piece.Slot);
            }

            var inTheWay = her.Held.FirstOrDefault(h => h.Guid != made && h.Location != 0 && (h.Location & piece.Slot) != 0);
            return inTheWay.Guid != 0
                ? new(DoraStepKind.Unwield, string.Create(c, $"put {inTheWay.Wcid} (0x{inTheWay.Guid:X8}) back in the pack: it is where the built {piece.Name} goes"), Item: inTheWay.Guid)
                : new(DoraStepKind.Wield, string.Create(c, $"wield the built {piece.Name} ({piece.Wcid}, 0x{made:X8}) at 0x{piece.Slot:X}"), Item: made, Mask: piece.Slot);
        }

        var trimRead = false;
        foreach (var grant in plan.Items)
        {
            if (her.KitBlocked?.ContainsKey(grant.Wcid) == true)
            {
                continue; // a worn kit piece her outfit blocks is never worn, so it is not granted
            }

            if (grant.Supply && her.Caps is null)
            {
                // Her pack is cleared of what the pack rules would not keep first, so the fit reads the pack she plays with.
                if (her.Clear is null)
                {
                    return new(DoraStepKind.Sort, "read her pack by the pack rules before her supply fit: what they would not keep is cleared");
                }

                if (her.Clear.Count > 0)
                {
                    var go = her.Clear[0];
                    return new(DoraStepKind.Clear, "clear " + go.Text, Id: go.Item.Wcid, Item: go.Item.Guid);
                }

                return new(DoraStepKind.Budget, "read her supply fit before her supplies: each line is capped under the ground's burden line");
            }

            if (grant.Supply && !trimRead)
            {
                // What she holds over a fit's target goes before any line is topped up: the fit planned her without it (StockFitLine.Trims).
                trimRead = true;
                if (TrimStep(plan, her) is { } trim)
                {
                    return trim;
                }
            }

            // A supply line stands at the budget's count for it; a ware the budget does not cut keeps its keep.
            var count = grant.Supply && her.Caps!.TryGetValue(grant.Wcid, out var cap) ? Math.Min(grant.Count, cap) : grant.Count;
            var held = her.Held.Where(h => h.Wcid == grant.Wcid).Sum(h => h.Stack);
            if (held < count)
            {
                // One request makes one stack: never more than the weenie's MaxStackSize, read from a stack of it she holds (with none held yet the mod's own clamp sizes the first).
                var most = her.Held.Where(h => h.Wcid == grant.Wcid && h.MaxStack > 0).Select(h => h.MaxStack).FirstOrDefault();
                var ask = most > 0 ? Math.Min(count - held, most) : count - held;
                var capped = count < grant.Count ? string.Create(c, $" (its keep {grant.Count}, capped by her supply fit)") : string.Empty;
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

    /// <summary>
    /// The first supply line she holds over its fit's target (<see cref="DoraSnapshot.Caps"/>), as one trim: a whole stack in her packs not larger than what is over, the largest such, else the amount split off her smallest
    /// stack. Null when every supply line with a target is at it or under it. A line the fit does not size is never trimmed.
    /// </summary>
    /// <param name="plan">The build.</param>
    /// <param name="her">Dora as she is now, with her caps read.</param>
    public static DoraStep? TrimStep(DoraBuildPlan plan, DoraSnapshot her)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(her);
        if (her.Caps is null)
        {
            return null;
        }

        var c = CultureInfo.InvariantCulture;
        foreach (var grant in plan.Items)
        {
            if (!grant.Supply || !her.Caps.TryGetValue(grant.Wcid, out var cap))
            {
                continue;
            }

            var target = Math.Min(grant.Count, cap);
            var stacks = her.Held.Where(h => h.Wcid == grant.Wcid && h.Location == 0).ToList();
            var held = stacks.Sum(h => h.Stack);
            if (held <= target || stacks.Count == 0)
            {
                continue;
            }

            var over = held - target;
            var whole = stacks.Where(h => h.Stack <= over).OrderByDescending(h => h.Stack).ThenBy(h => h.Guid).FirstOrDefault();
            var stack = whole.Guid != 0 ? whole : stacks.OrderBy(h => h.Stack).ThenBy(h => h.Guid).First();
            var amount = whole.Guid != 0 ? whole.Stack : over;
            var how = whole.Guid != 0 ? string.Create(c, $"drops the stack 0x{stack.Guid:X8} of {stack.Stack}") : string.Create(c, $"splits {amount} off the stack 0x{stack.Guid:X8} of {stack.Stack} onto the ground");
            return new(DoraStepKind.Trim, string.Create(c, $"trim item {grant.Wcid} ({grant.What}): holds {held}, her supply fit's target {target}: {how}"), amount, Id: grant.Wcid, Item: stack.Guid);
        }

        return null;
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

            if (stat.Specialised && !r.Specialized)
            {
                return $"she has {r.Name} specialized, which the build has trained";
            }

            // After her buff pass a skill gains experience by use (ACE Proficiency.OnSuccessUse, Player_Magic.cs:587 for Mana Conversion on each cast): hers, as her played experience is; ranks stay strict.
            if (!played && plan.Spent is { } spent && her.Stats.TryGetValue((r.Kind, r.Id), out var copied) && copied.Spent > spent[(r.Kind, r.Id)])
            {
                return string.Create(c, $"she has {copied.Spent:N0} experience in {r.Name}, above the {spent[(r.Kind, r.Id)]:N0} {plan.Copy!.Name} has");
            }
        }

        if (her.ForeignSpells > 0)
        {
            return plan.Copy is { } source
                ? string.Create(c, $"her book holds {her.ForeignSpells} spell(s) that {source.Name}'s does not (spell {her.ForeignSpell} among them)")
                : string.Create(c, $"her book holds {her.ForeignSpells} spell(s) that are no player spell of the build (spell {her.ForeignSpell} among them: no scroll in the world teaches it)");
        }

        foreach (var skill in plan.Untrained)
        {
            if (her.Stats.TryGetValue((MageStatKind.Skill, skill), out var stat) && !stat.Untrained)
            {
                return string.Create(c, $"she has {DoraCopy.SkillName(skill)} trained, which the build's credits do not reach by level {plan.Level}");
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
    /// The build with no file: the creation her settings file gives her (<see cref="MageTemplate.ClimberCreationValue"/> over <paramref name="policy"/>), which is the model climber's with the first file of the live test character: the same six values the dungeon fit's own
    /// build file of Qwinnie holds (docs/dungeon-fit.md, "The check").
    /// </summary>
    /// <param name="policy">How she plays, from her settings file.</param>
    public static CharacterBuild DefaultFor(CharacterPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        return new(
            policy.Role == CharacterRole.WarMage ? "the model climber as created" : policy.Role.Title + " as created",
            null,
            CharacterBuild.AttributeNames.ToDictionary(a => a.Id, a => MageTemplate.ClimberCreationValue(policy, a.Id))) { Role = policy.Role };
    }

    /// <summary>The build with no file for the first file of the live test character (<see cref="AutopilotSettingsFile.FirstTestClimber"/>): <see cref="DefaultFor"/> over its policy.</summary>
    public static CharacterBuild Default { get; } = DefaultFor(CharacterPolicy.Of(AutopilotSettingsFile.FirstTestClimber()));

    /// <summary>The plan of <paramref name="build"/> at <paramref name="level"/>.</summary>
    /// <param name="table">The dat's XpTable.</param>
    /// <param name="ladder">The ladder of the build's role, whose rules grow her and whose rung names her ground.</param>
    /// <param name="build">The build.</param>
    /// <param name="level">The level, 1 to the ladder's top.</param>
    /// <param name="creation">The creation credits of the build's role (<see cref="ClimberCreateScenario.PlanOf"/>, the order with no buff bot: she never visits one).</param>
    /// <param name="attributeCredits">The heritage's attribute credits (the CharGen dat's).</param>
    /// <param name="ground">The ground whose kit sizes her supplies: the ladder's ground for her level.</param>
    /// <param name="catalog">The scrivener catalog: the foci of her schools.</param>
    /// <param name="spells">The SpellTable's spells: she learns each one a scroll teaches (<see cref="ScrollSpells"/>), but no recall in a role that casts nothing in the field.</param>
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
        // (PackBudgetRule.UnitBurdenOf; a ware it does not know weighs 0 here, and her starting outfit is not counted). The planner holds the floor to the owner's cap, and her supply fit caps what is left over.
        var role = build.Role;
        var items = Items(role, ground, catalog, creation, level, table, out var caster);
        var kitBurden = items.Sum(i => (long)i.Count * PackBudgetRule.UnitBurdenOf(i.Wcid, ground));
        var strengthWant = Math.Max((int)build.Start[MageTemplate.Strength], StrengthFloor.Want(checked((int)kitBurden), 0, StrengthFloor.LinePercent(ground.Supplies.BurdenTripPercent)));
        // TODO(dora-build-knows): the buff pushes read which buff levels her book holds (BuffReach.Push), and her book is filled after her skills; grown as with every level known, as the dungeon fit's tests grow one.
        var grown = BuildGrowth.Grow(table, ladder, build, level, creation, strengthWant, static (_, _) => true);
        var order = SkillCreditPlan.OrderOf(creation, role: role);
        var train = grown.Trained.Select(id => order.First(l => l.Skill == id)).ToArray();
        // The spend names a stat once for its floor and once for its share (Max Health, Endurance): one raise a stat, to the higher of its ranks, in the order first named.
        var raises = grown.Plan.Targets.GroupBy(t => (t.Kind, t.Id)).Select(g => g.MaxBy(t => t.Ranks)!).ToArray();
        // A recall in the book of a role that casts nothing in the field would be tried on every way home (ScrivenerLearnPlan.LinesFor).
        var notHis = role.CastsInTheField ? [] : ScrivenerLearnPlan.TravelLines.SelectMany(catalog.LineSpells).Select(s => s.SpellId).ToHashSet();
        return new DoraBuildPlan(build, level, checked((long)grown.TotalXp), raises, train, grown.Untrained, items, caster, ground.Key) { Spells = [.. ScrollSpells.Default.Ids.Where(id => spells.ContainsKey(id) && !notHis.Contains(id))], Outfit = PathwardenOutfit(role) };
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
    /// her level buys), the foci of her trained schools the catalog's scriveners sell (the foci of <see cref="CharacterRole.StarterFoci"/> are in her starter pack), every stock line at its keep (components,
    /// Prismatic Tapers), every town stock line at its keep (the drinks), the ground's purse coin and the ground's own kit, if it has one. Her armour is her outfit (<see cref="DoraBuildPlan.Outfit"/>), plus a kit's worn lines. The stock lines are supplies: the scenario caps each by her supply fit (<see cref="SupplyCaps"/>).
    /// A role that swings keeps the caster in the pack, and gets no line that only casts burn (<see cref="LogisticsCounters.IsNotCast"/>). Its weapon and shield are its creation's (<see cref="Hands"/>).
    /// </summary>
    private static List<DoraGrant> Items(CharacterRole role, HuntingGround ground, ScrivenerCatalog catalog, MageTemplate.ClimberCreationPlan creation, int level, XpTableData table, out uint caster)
    {
        var items = new List<DoraGrant>();
        caster = 0;
        if (GearFloor.CheapestCaster(ground) is { } cheapest)
        {
            caster = role.Attack == RoleAttack.WarBolt ? cheapest.Ware.Wcid : 0;
            items.Add(new DoraGrant(cheapest.Ware.Wcid, 1, $"{cheapest.Ware.Name}: the cheapest caster {cheapest.Vendor.Name} of {ground.Home.Town} sells, the gear floor's buy"));
        }

        // The skills her level's credits train do not depend on her Strength: read here so the kit's burden can size the Strength floor before she is grown.
        var credits = creation.Left + (int)table.SkillCreditsThroughLevel(level, 1);
        var later = new HashSet<uint>();
        foreach (var line in SkillCreditPlan.OrderOf(creation, role: role))
        {
            if (line.Cost > credits)
            {
                break;
            }

            later.Add(line.Skill);
            credits -= line.Cost;
        }

        bool Trained(uint skill) => creation.ClassOf(skill) is not null || later.Contains(skill) || role.SpecializedAtCreation.Contains(skill);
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

        // A ground with a kit (a den's robe, its wand, its packs) has its gear stage verify the kit in her pack and put it on, and play grants none of it (GearScenario.NoGrant): the build does. A worn line her outfit
        // blocks is skipped at the grant (DoraSnapshot.KitBlocked).
        foreach (var line in ground.Supplies.Kit)
        {
            Add(line.Wcid, line.Count, $"{line.Name}: the kit of '{ground.Key}' ({line.Slot})", supply: false);
        }

        // The purse before the supplies: the budget weighs what she already holds as fixed.
        Add(GearKit.PyrealWcid, ground.Supplies.Purse.Coin, $"the purse coin of '{ground.Key}'", supply: false);

        foreach (var line in ground.Supplies.Stock.Where(l => !LogisticsCounters.IsNotCast(l.Wcid, role, level)))
        {
            Add(line.Wcid, line.Keep, $"{line.Name}: the stock line's keep on '{ground.Key}'");
        }

        foreach (var line in ground.TownStock.Where(l => !LogisticsCounters.IsNotCast(l.Wcid, role, level)))
        {
            Add(line.Wcid, line.Keep, $"{line.Name}: the town stock line's keep on '{ground.Key}'");
        }

        return items;
    }

    /// <summary>
    /// Her supplies' caps: the supply fit under the ground's burden line (<see cref="PackBudgetRead.Fit"/>, <see cref="StockFitRule"/>), the rule the run's start applies under <c>restock = grant</c>
    /// (<see cref="AutopilotRestockRule.AtStart"/>), so what the build gives and what the run tops up agree. Each line stands at its keep where the line allows it, else is cut, each cut line still one over its trip line; the fit
    /// reads her base Strength, so it is the same after her buff pass. Every line at its keep started her over the line on tusker-temple-fort-tethana (live 2026-12-02 19:08:35 UTC, "burden 93% over the line 90%"), and
    /// the start audit sent her to town. Null when her Strength or her burden is not read.
    /// </summary>
    /// <param name="state">The session's read model.</param>
    /// <param name="ground">The ground whose lines are her supplies.</param>
    /// <param name="counters">The ground's counters, checked on <paramref name="state"/>.</param>
    /// <param name="fit">The fit, for the log.</param>
    /// <param name="trims">
    /// Her supply lines' weenies (<see cref="DoraGrant.Supply"/>): what she holds of one over its target is trimmed after the fit (<see cref="DoraStepKind.Trim"/>), so the fit plans what she will hold, not the count held as a floor.
    /// Live 2026-12-02 20:30:43 UTC on tusker-temple-fort-tethana the fit after her buff pass's needs read "5449 just clear of their trip lines; planned 10007" (Over) because the supplies granted to the first fit's targets
    /// were each its floor; with them trimmed it is the first fit's 1424 again.
    /// </param>
    public static IReadOnlyDictionary<uint, int>? SupplyCaps(GameState state, HuntingGround ground, LogisticsCounters counters, out StockFit? fit, IReadOnlySet<uint>? trims = null)
    {
        fit = PackBudgetRead.Fit(state, ground, counters, StockFitRule.GameSlowsPercent, trims is null ? null : trims.Contains); // her runs are restock = grant: the start says a burden over the sale line and calls no trip
        if (fit is null)
        {
            return null;
        }

        var caps = new Dictionary<uint, int>();
        for (var i = 0; i < fit.Lines.Count; i++)
        {
            caps[fit.Lines[i].Wcid] = fit.Targets[i];
        }

        return caps;
    }

    /// <summary>The rule name of her pack clear's keep for a line of her build (<see cref="BuildLines"/>).</summary>
    public const string BuildLineRule = "build-line";

    /// <summary>The rule name of her pack clear's drop of a worn kit piece her outfit blocks (<see cref="KitBlocked"/>).</summary>
    public const string KitUnwearableRule = "kit-unwearable";

    /// <summary>The rule name of a load's clear of an attuned item her creation gave her: ACE refuses a player's drop of it, so the mod's <c>item remove</c> takes it out of her pack.</summary>
    public const string AttunedRemoveRule = "attuned-removed";

    /// <summary>The rule name of a load's clear of a side pack or a focus her creation gave her (a Sack, the Foci): each takes one of her seven pack slots, which the file's own packs and foci need, and the mod's <c>item remove</c> takes it out.</summary>
    public const string PackSlotRemoveRule = "pack-slot-removed";

    /// <summary>
    /// The weenies her pack clear never removes: every line of her build (the caster, the foci, the kit, the purse, every supply line and every buff-pass need, <see cref="DoraBuildPlan.Items"/>; her outfit; her caster), and every
    /// stock, town stock and kit line, coin and purse note of <paramref name="ground"/>, whatever their count. The build would grant a removed one back.
    /// </summary>
    /// <param name="plan">The build, with any buff-pass needs merged (<see cref="WithNeeds"/>).</param>
    /// <param name="ground">The ground of her supplies.</param>
    public static HashSet<uint> BuildLines(DoraBuildPlan plan, HuntingGround ground)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(ground);
        var lines = new HashSet<uint>(plan.Items.Select(i => i.Wcid).Concat(plan.Outfit.Select(o => o.Wcid))) { GearKit.PyrealWcid };
        if (plan.CasterWcid != 0)
        {
            lines.Add(plan.CasterWcid);
        }

        lines.UnionWith(ground.Supplies.Stock.Select(l => l.Wcid));
        lines.UnionWith(ground.TownStock.Select(l => l.Wcid));
        lines.UnionWith(ground.Supplies.Kit.Select(l => l.Wcid));
        lines.UnionWith(ground.Supplies.Purse.Notes.Select(n => n.Wcid));
        return lines;
    }

    /// <summary>The weapons and the shields a role that swings holds, by weenie (<see cref="RoleHands"/>): its creation's own, which her pack clear leaves her, since the pack rules price no weapon for a sword's use. None for a role that casts.</summary>
    /// <param name="state">The session's read model.</param>
    public static IEnumerable<uint> Hands(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Policy.Role.Attack != RoleAttack.Swing ? [] : RoleHands.Candidates(state).Select(c => state.Objects.TryGet(c.Guid, out var o) ? o.Weenie.WeenieClassId : 0);
    }

    /// <summary>
    /// The weenies that do not come off while the build dresses her (the blockers of <see cref="PathwardenWear.Plan"/>): her outfit's, and those of the load's built items she already wears.
    /// A creation garment of a built weenie is not a built item, so it comes off for it.
    /// </summary>
    /// <param name="outfit">The outfit's weenies.</param>
    /// <param name="worn">What she wears now.</param>
    /// <param name="clones">The guids of the load's built items.</param>
    public static HashSet<uint> StaysOn(IEnumerable<uint> outfit, IReadOnlyCollection<PathwardenWear.WornPiece> worn, IEnumerable<uint> clones)
    {
        var mine = clones.ToHashSet();
        return outfit.Concat(worn.Where(w => mine.Contains(w.Guid)).Select(w => w.Wcid)).ToHashSet();
    }

    /// <summary>
    /// The one rule behind <see cref="KitBlocked"/> and the play gear step: the worn piece that keeps the kit piece <paramref name="wcid"/> from being worn (the wear rule's blocker), or null when none does or its coverage and places are not known.
    /// A held copy's own header gives its coverage and places, else the supply table's places and coverage (<see cref="GearFloor.RobeCoverage"/>: its ClothingPriority, else its ValidLocations' high bits).
    /// </summary>
    /// <param name="wcid">The kit piece's weenie.</param>
    /// <param name="worn">What she wears now.</param>
    /// <param name="outfit">Her outfit's weenies: the pieces that do not come off.</param>
    /// <param name="held">A held copy: its guid, ClothingPriority and ValidLocations; null when she holds none.</param>
    /// <param name="pinned">True for a pinned worn piece, or null: none.</param>
    public static PathwardenWear.WornPiece? KitBlockerOf(uint wcid, IReadOnlyCollection<PathwardenWear.WornPiece> worn, ISet<uint> outfit, Func<uint, (uint Guid, uint Coverage, uint Valid)?> held, Func<uint, bool>? pinned = null)
    {
        var (guid, coverage, valid) = held(wcid) ?? (0u, GearFloor.RobeCoverage(wcid), (uint)(GearKit.FloorWeenieOf(wcid)?.ValidLocations ?? 0));
        return coverage == 0 && valid == 0 ? null : PathwardenWear.Plan(guid, worn, coverage, valid, outfit, pinned).Blocker;
    }

    /// <summary>
    /// The worn kit lines of <paramref name="ground"/> her outfit blocks, each with the name of the piece in the way: the climber's wear rule (<see cref="PathwardenWear.Plan"/>, the one the step <see cref="DoraStepKind.Wear"/>
    /// reads) names a worn piece that does not come off (the Pathwarden set's own, or a pinned one) over the kit piece's parts. Such a piece is never worn, so it is not granted, and a copy she holds goes with her pack clear.
    /// On tusker-temple-fort-tethana the Dho War Master Robe (5910, ClothingPriority 0x13F00 and burden 200 by a read-only SELECT of <c>ace_world.weenie_properties_int</c> types 4 and 5) lies under the Pathwarden Robe
    /// (40439, 0x17F00), which does not come off. A kit piece she wears, and one whose coverage and places are not known, are not blocked.
    /// </summary>
    /// <param name="ground">The ground.</param>
    /// <param name="worn">What she wears now (<see cref="PathwardenWear.WornOf"/>).</param>
    /// <param name="outfit">Her outfit's weenies: the pieces that do not come off.</param>
    /// <param name="held">A held copy of a weenie: its guid, its ClothingPriority and its ValidLocations; null when she holds none.</param>
    /// <param name="pinned">True for a pinned worn piece, or null: none.</param>
    public static Dictionary<uint, string> KitBlocked(HuntingGround ground, IReadOnlyCollection<PathwardenWear.WornPiece> worn, ISet<uint> outfit, Func<uint, (uint Guid, uint Coverage, uint Valid)?> held, Func<uint, bool>? pinned = null)
    {
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(worn);
        ArgumentNullException.ThrowIfNull(outfit);
        ArgumentNullException.ThrowIfNull(held);
        var blocked = new Dictionary<uint, string>();
        foreach (var line in ground.Supplies.Kit.Where(k => k.Slot == KitSlot.Worn))
        {
            if (worn.Any(w => w.Wcid == line.Wcid))
            {
                continue;
            }

            if (KitBlockerOf(line.Wcid, worn, outfit, held, pinned) is { } blocker)
            {
                blocked[line.Wcid] = string.Create(CultureInfo.InvariantCulture, $"{line.Name} ({line.Wcid}), the kit's worn piece of '{ground.Key}': {blocker.Name} (wcid {blocker.Wcid}) covers its parts and does not come off");
            }
        }

        return blocked;
    }

    /// <summary>
    /// Her pack clear (the owner's ruling of 2026-12-02: the build makes her, so it gives her what each next step needs, and a pack of unused starter items is not hers to carry): each item of her main pack and side packs, in
    /// order, goes when the pack rules' whole answer on it is sell or drop (<see cref="Quartermaster.SaleVerdict.Of"/>, as the town trip's sale and drop passes ask it); a worn kit piece her outfit blocks goes too
    /// (<paramref name="kitBlocked"/>) unless it is attuned, pinned or kept by a standing keep. A line of her build stays (<paramref name="buildLines"/>), and so does everything the rules keep. The worn and wielded pieces are not in her packs, so they are
    /// never read here. Live 2026-12-02 20:03:00 UTC on tusker-temple-fort-tethana at level 40 the supply fit failed with 5373 burden held outside her supplies, mostly starter items she never uses.
    /// </summary>
    /// <param name="pack">Her pack's items.</param>
    /// <param name="buildLines">The weenies of her build (<see cref="BuildLines"/>).</param>
    /// <param name="kitBlocked">The worn kit lines her outfit blocks (<see cref="KitBlocked"/>).</param>
    public static List<DoraClearLine> ClearOf(IEnumerable<DoraPackItem> pack, IReadOnlySet<uint> buildLines, IReadOnlyDictionary<uint, string> kitBlocked)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(buildLines);
        ArgumentNullException.ThrowIfNull(kitBlocked);
        var lines = new List<DoraClearLine>();
        foreach (var item in pack)
        {
            if (kitBlocked.TryGetValue(item.Wcid, out var blocked))
            {
                lines.Add(item.Attuned
                    ? new DoraClearLine(item, false, "attuned-no-drop", "attuned: ACE refuses its drop (Player_Inventory.cs:1389-1393 @95ef426d)")
                    : item.Answer.Step == Quartermaster.SaleStep.OrderKept
                        ? new DoraClearLine(item, false, item.Answer.Rule, item.Answer.Detail ?? item.Answer.Verdict.Why) // a pin or a standing keep holds it
                        : new DoraClearLine(item, true, KitUnwearableRule, blocked));
            }
            else if (buildLines.Contains(item.Wcid))
            {
                lines.Add(new DoraClearLine(item, false, BuildLineRule, "a line of her build: the build would grant it back"));
            }
            else
            {
                lines.Add(new DoraClearLine(item, item.Answer.Action is PackAction.Sell or PackAction.Drop, item.Answer.Rule, item.Answer.Detail ?? item.Answer.Verdict.Why));
            }
        }

        return lines;
    }

    /// <summary>The rule name of a load's pack clear: the file does not hold the item.</summary>
    public const string NotInFileRule = "not-in-file";

    /// <summary>
    /// A load's pack clear: the character file is the whole of her, so each item of her main pack and side packs that the load did not build (what her creation gave her, before anything is built) goes. An attuned item,
    /// which ACE refuses to drop (Player_Inventory.cs:1389-1393 @95ef426d), goes by the mod's <c>item remove</c> (<see cref="AttunedRemoveRule"/>), and so does a side pack or a focus (<see cref="PackSlotRemoveRule"/>).
    /// </summary>
    /// <param name="pack">Her pack's items.</param>
    /// <param name="built">The guids of the items the load built.</param>
    public static List<DoraClearLine> PurgeOf(IEnumerable<DoraPackItem> pack, IReadOnlySet<uint> built)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(built);
        return [.. pack.Select(item => built.Contains(item.Guid)
            ? new DoraClearLine(item, false, BuildLineRule, "built from the character file")
            : item.Attuned
                ? new DoraClearLine(item, true, AttunedRemoveRule, "attuned: ACE refuses its drop (Player_Inventory.cs:1389-1393 @95ef426d), so the mod removes it")
                : item.InPackSlot
                    ? new DoraClearLine(item, true, PackSlotRemoveRule, "it takes a pack slot the file's packs and foci need, and the character file does not hold it")
                    : new DoraClearLine(item, true, NotInFileRule, "the character file does not hold it"))];
    }

    /// <summary>
    /// The components her own buff pass found the pack short of (<see cref="ComponentNeeds"/>, noted by <c>BuffCycle</c> when it skips a level for want of one), each with the count the game's own rule keeps: a component no
    /// stock line of <paramref name="ground"/> carries at <see cref="ComponentNeeds.WantOf"/> (<see cref="ComponentNeeds.PassesKept"/> passes of the lines that burn it, the shopping list's count); one a stock line carries
    /// at that line as the counters raise it (<c>LogisticsCounters.ApplyNeeds</c>: its trip line to one pass, its keep to that and the want). Live 2026-12-02 on tusker-temple-fort-tethana, whose list holds Pyreal, Platinum
    /// and Copper Scarabs: her level-40 pass logged "level IV needs Silver Scarab 688, which the pack does not hold" and "level V needs Gold Scarab 687" and fell to level III.
    /// </summary>
    /// <param name="needs">What the pass noted.</param>
    /// <param name="ground">The ground of her supplies.</param>
    public static List<DoraGrant> NeedGrants(ComponentNeeds needs, HuntingGround ground)
    {
        ArgumentNullException.ThrowIfNull(needs);
        ArgumentNullException.ThrowIfNull(ground);
        var c = CultureInfo.InvariantCulture;
        var grants = new List<DoraGrant>();
        foreach (var wcid in needs.Wcids.Order())
        {
            var want = needs.WantOf(wcid);
            var pass = needs.PassOf(wcid);
            if (want <= 0)
            {
                continue;
            }

            var name = needs.NameOf(wcid);
            if (ground.Supplies.Stock.FirstOrDefault(l => l.Wcid == wcid) is { } line && !ground.IsCarried(wcid))
            {
                var trip = Math.Max(line.TripUnder, pass);
                var keep = Math.Max(line.Keep, trip + want);
                grants.Add(new DoraGrant(wcid, keep, string.Create(c, $"{name}: her buff pass's need, {pass} a pass: the stock line raised as the counters raise it, its trip line {trip} and {ComponentNeeds.PassesKept} passes over it")));
            }
            else
            {
                grants.Add(new DoraGrant(wcid, want, string.Create(c, $"{name}: her buff pass's need, {pass} a pass: {ComponentNeeds.PassesKept} passes of the lines that burn it (no stock line of '{ground.Key}' carries it)")));
            }
        }

        return grants;
    }

    /// <summary>
    /// <paramref name="items"/> with <paramref name="needs"/> placed before the first supply line, so the supply fit after them weighs them as held: a need for a ware already among the items takes that line's place, at the
    /// higher count and no longer capped by the fit.
    /// </summary>
    /// <param name="items">The plan's items.</param>
    /// <param name="needs">The buff pass's needs (<see cref="NeedGrants"/>).</param>
    public static List<DoraGrant> WithNeeds(IReadOnlyList<DoraGrant> items, IReadOnlyList<DoraGrant> needs)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(needs);
        var merged = needs.Select(n => items.FirstOrDefault(i => i.Wcid == n.Wcid) is { } had && had.Count > n.Count ? n with { Count = had.Count } : n).ToList();
        var rest = items.Where(i => needs.All(n => n.Wcid != i.Wcid)).ToList();
        var at = rest.FindIndex(i => i.Supply);
        rest.InsertRange(at < 0 ? rest.Count : at, merged);
        return rest;
    }

    /// <summary>What her pass noted, in words, with what she holds of each: <c>Gold Scarab 687 (one pass 3, two 6; holds 6)</c>.</summary>
    /// <param name="needs">What the pass noted.</param>
    /// <param name="held">The count she holds of a ware.</param>
    public static string NeedsText(ComponentNeeds needs, Func<uint, int> held)
    {
        ArgumentNullException.ThrowIfNull(needs);
        ArgumentNullException.ThrowIfNull(held);
        return string.Join("; ", needs.Wcids.Order().Select(w => string.Create(CultureInfo.InvariantCulture, $"{needs.NameOf(w)} {w} (one pass {needs.PassOf(w)}, two {needs.WantOf(w)}; holds {held(w)})")));
    }

    /// <summary>
    /// The build's start guard (<c>DoraBuildScenario</c>, after its last grants): the run's own start under <c>restock = grant</c> (<see cref="AutopilotRestockRule.AtStart"/>) read on her as she is handed off. A start that
    /// would still make a trip fails the build by name, and so does a start refused grant; a burden over the counters' sale line is named in the note, as the run says it with no trip. Null when the run would start where she stands; <paramref name="note"/> then names any
    /// line the run would top up in place.
    /// </summary>
    /// <param name="groundKey">The ground, for the words.</param>
    /// <param name="start">The run's start read on her, or null when grant is refused for her.</param>
    /// <param name="note">The lines the run tops up in place at its start, or null when none.</param>
    public static string? StartFault(string groundKey, RestockStart? start, out string? note)
    {
        note = null;
        if (start is null)
        {
            return $"the game's start check on {groundKey}: restock = grant is refused for her (her policy is cheat-free), so a short line would send her to town";
        }

        if (start.TripDue)
        {
            return $"the game's start check on {groundKey} would still send her to town: {start.FloorShort ?? start.Trip}";
        }

        if (start.Grants.Count > 0)
        {
            note = string.Join("; ", start.Grants.Select(g => string.Create(CultureInfo.InvariantCulture, $"{g.Line.Name} {g.Held} -> {g.Target} ({g.Why})")));
        }

        if (start.Burden is { } burden)
        {
            // Under grant the run's start says a burden over the counters' sale line and calls no trip; the supply fit holds her under the line where the game slows her (StockFitRule.GameSlowsPercent).
            note = (note is null ? string.Empty : note + "; ") + "over the counters' sale line, said at the start with no trip: " + burden;
        }

        return null;
    }

    /// <summary>The quest file her outfit is read from: the Pathwarden quest's (<c>quests/pathwarden.json</c>, the file the climber's Pathwarden station plays).</summary>
    public const string OutfitQuest = "pathwarden";

    /// <summary>
    /// The pieces a climber takes out of the Pathwarden chest, in the quest file's order (<c>quests/pathwarden.json</c>, its pick-up steps: the robe, the gauntlets, the sollerets, the trinket), or its role's first armour with
    /// the pieces beside it (<see cref="ArmourSet.FirstOf"/>).
    /// </summary>
    /// <param name="role">The role, or null for the war mage's.</param>
    public static IReadOnlyList<DoraGrant> PathwardenOutfit(CharacterRole? role = null)
    {
        var picks = Quests.QuestCatalog.Get(OutfitQuest).Steps.Where(s => s.Kind == Quests.QuestStepKind.PickUp && s.Item?.Wcid is not null).Select(s => s.Item!);
        var pieces = (ArmourSet.FirstOf(role ?? CharacterRole.WarMage) is { } set ? set.PiecesWith(picks) : picks)
            .Select(i => new DoraGrant(i.Wcid!.Value, 1, i.Name + ": the Pathwarden chest's"))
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

    /// <summary>The verdict's word for the Lifestone Tie of a role that casts nothing in the field (<see cref="CharacterRole.CastsInTheField"/>): none is cast, and its way home is /lifestone or on foot. The launcher's check of her bind reads it.</summary>
    public const string TiedOnFoot = "on-foot";

    /// <summary>
    /// Why a hop cannot be made, before anything is sent, or null. A hop leaves the character inside a ground, so a way home must stand there. Lifestone Recall needs the tie the build casts at the end of its buff pass, and a
    /// character from a file gets no pass. /lifestone needs the bind alone (<see cref="CharacterRole.HomeByCommand"/>), and the launcher reads that in the shard before it starts her play.
    /// </summary>
    /// <param name="hop">The hop's ground.</param>
    /// <param name="role">The character's role.</param>
    /// <param name="fromFile">The character is a file's (<see cref="DoraBuildPlan.Copy"/>).</param>
    public static string? HopFault(HuntingGround hop, CharacterRole role, bool fromFile)
    {
        ArgumentNullException.ThrowIfNull(hop);
        ArgumentNullException.ThrowIfNull(role);
        return fromFile && !role.HomeByCommand
            ? $"TODO(dora-copy-tie): the hop to '{hop.Key}' is refused: a character from a file gets no buff pass, and the build casts Lifestone Tie at its end, so she would stand there with no Lifestone Recall home"
            : null;
    }

    /// <summary>How long the portal object is looked for after the place beside it, in seconds (the build's first tie's own wait, <see cref="PortalTieLeg.FindSeconds"/>).</summary>
    public const double PortalFindSeconds = PortalTieLeg.FindSeconds;

    /// <summary>
    /// Whether the build ties her Primary Portal Recall before the hop. The run's way back in after a recall home is the ground's Primary Portal Recall, tried once while the tie is unknown (<see cref="AutopilotTravelRule.Out"/>), and
    /// ACE sends no portal-tie property at login, so only a tie the build makes is used. Untied, the way in is the walk from the home town (live 2026-12-02 20:54:44 UTC on tusker-temple-fort-tethana, "den-travel was refused untied",
    /// then 20:59:54 UTC an Olthoi Warrior killed her on that walk). The portal is the profile's (<see cref="HuntingGround.Portal"/>: its guid, weenie, tie point and spells), the one the run's recall reads.
    /// None for no hop, an outdoor ground, a profile with no portal, an entry that cannot be tied (NoRecall) or a book without the tie or the recall. A level the entry's gate refuses is refused here by name:
    /// ACE's tie reads the portal's use requirements and refuses with YouCannotLinkToThatPortal (<c>WorldObject_Magic.cs</c>:1004-1012 @95ef426d).
    /// </summary>
    /// <param name="hop">The hop's ground, or null.</param>
    /// <param name="knowsTie">Her book holds the portal's tie spell.</param>
    /// <param name="knowsRecall">Her book holds the portal's recall spell.</param>
    /// <param name="level">Her level.</param>
    public static DoraPortalTiePlan PortalTieOf(HuntingGround? hop, bool knowsTie, bool knowsRecall, int level)
    {
        if (hop is null)
        {
            return new(null, "no hop is asked for, so no portal is tied");
        }

        if (hop.Kind == GroundKind.Outdoor)
        {
            return new(null, $"'{hop.Key}' is an outdoor ground: the run walks to its first cell and casts no portal recall for it");
        }

        if (hop.Portal is not { } portal)
        {
            return new(null, $"the profile of '{hop.Key}' names no portal: the run casts no Primary Portal Recall for it");
        }

        if (hop.Entry is { Tieable: false })
        {
            return new(null, $"the entry portal of '{hop.Key}' cannot be tied (NoRecall): the run takes its route");
        }

        if (!knowsTie || !knowsRecall)
        {
            return new(null, string.Create(CultureInfo.InvariantCulture, $"her book holds no {(knowsTie ? "Primary Portal Recall " + portal.RecallSpell : "Primary Portal Tie " + portal.TieSpell)}, so no portal is tied"));
        }

        if (RungRoute.GateRefusal("entry:" + hop.Key, level, hop.Entry?.MinLevel, hop.Entry?.MaxLevel) is { } gate)
        {
            return new(null, $"the entry portal of '{hop.Key}' refuses her level ({gate}), and ACE refuses a tie to a portal she may not use", true);
        }

        return new(portal, string.Create(CultureInfo.InvariantCulture, $"tie Primary Portal Recall to the portal of '{hop.Key}' (guid 0x{portal.Guid:X8}, weenie {portal.Wcid}) from its tie point, cell 0x{portal.FrontCell:X8}"));
    }

    /// <summary>
    /// The next step of her Primary Portal Tie, cast at the portal from its tie point after the place there, with ACE's line that it linked (<see cref="PortalTieLeg.LinkedText"/>). Her mana is filled by the server mod as the Lifestone
    /// Tie's is (<see cref="TieNext"/>). A cast that ends with no line within <see cref="TieLineSeconds"/> is cast once more as the one recovery, then the tie fails by name.
    /// </summary>
    /// <param name="portal">The portal from the profile.</param>
    /// <param name="found">The portal's object near her, or 0.</param>
    /// <param name="sinceArrived">The seconds since she stood at the tie point after the place.</param>
    /// <param name="mana">Her mana, or null when it is not read.</param>
    /// <param name="need">The tie's mana (<c>GearCasts.ManaCeiling</c>).</param>
    /// <param name="cast">The last cast: null before the first, then how it stands.</param>
    /// <param name="linked">ACE's line was read since the first cast began.</param>
    /// <param name="casts">The casts started so far.</param>
    /// <param name="fills">The server mod's vitals fills asked for the tie so far.</param>
    /// <param name="sinceFill">The seconds since the last fill was confirmed.</param>
    /// <param name="endedSeconds">The seconds since the last cast ended.</param>
    public static DoraTie PortalTieNext(GroundPortal portal, uint found, double sinceArrived, uint? mana, uint need, Casting.CastEnd? cast, bool linked, int casts, int fills, double sinceFill, double endedSeconds)
    {
        ArgumentNullException.ThrowIfNull(portal);
        var c = CultureInfo.InvariantCulture;
        if (linked)
        {
            return new(DoraTieKind.Tied, "ACE said the portal tie linked");
        }

        if (cast == Casting.CastEnd.Running)
        {
            return new(DoraTieKind.Wait, "the portal tie's cast is in flight");
        }

        if (cast is { } ended && endedSeconds < TieLineSeconds)
        {
            return new(DoraTieKind.Wait, string.Create(c, $"the portal tie's cast ended {ended}: ACE's line is waited for, up to {TieLineSeconds:0} s"));
        }

        if (cast is { } last && casts >= 2)
        {
            return new(DoraTieKind.Unlinked, string.Create(c, $"the portal tie's cast and its one recovery ended (the last {last}) and ACE did not say \"{PortalTieLeg.LinkedText}\" within {TieLineSeconds:0} s"));
        }

        if (found == 0)
        {
            return sinceArrived < PortalFindSeconds
                ? new(DoraTieKind.Wait, string.Create(c, $"the portal (guid 0x{portal.Guid:X8}, weenie {portal.Wcid}) is waited for, up to {PortalFindSeconds:0} s after the place"))
                : new(DoraTieKind.Unlinked, string.Create(c, $"no portal of weenie {portal.Wcid} is near her within {PortalFindSeconds:0} s of the place at its tie point"));
        }

        if (mana is { } held && held < need)
        {
            return fills switch
            {
                0 => new(DoraTieKind.Fill, string.Create(c, $"her mana {held} is under the portal tie's {need}: the server mod fills her vitals")),
                _ when sinceFill < TieFillSeconds => new(DoraTieKind.Wait, string.Create(c, $"her mana {held} is under the portal tie's {need} after the fill: its read is waited for, up to {TieFillSeconds:0} s")),
                1 => new(DoraTieKind.Fill, string.Create(c, $"her mana {held} is still under the portal tie's {need} {TieFillSeconds:0} s after the fill: the server mod is asked once more")),
                _ => new(DoraTieKind.Unlinked, string.Create(c, $"her mana {held} did not reach the portal tie's {need} after the server mod's fill and its one recovery")),
            };
        }

        return cast is { } before
            ? new(DoraTieKind.Cast, string.Create(c, $"recovery: the portal tie's cast ended {before} and ACE did not say \"{PortalTieLeg.LinkedText}\" within {TieLineSeconds:0} s: cast Primary Portal Tie {portal.TieSpell} at the portal 0x{found:X8} once more"))
            : new(DoraTieKind.Cast, string.Create(c, $"cast Primary Portal Tie {portal.TieSpell} at the portal 0x{found:X8}"));
    }

    /// <summary>Why a portal tie's end fails the build, or null: a hop on a tie that did not link would leave her with no way back into the ground but the walk.</summary>
    /// <param name="tie">The portal tie's last step.</param>
    /// <param name="hop">The hop's ground key.</param>
    public static string? PortalTieFault(DoraTie tie, string hop) =>
        tie.Kind == DoraTieKind.Unlinked
            ? $"portal tie: {tie.Why}; the hop to '{hop}' is refused: after a recall home her way back in would be the walk from her home town"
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

    /// <summary>
    /// The experience Jonathan gives with the way out, whole at any level: emote type 62, AwardNoShareXP, of his answer to the Exit Token (SELECT <c>weenie_properties_emote_action</c> over the emotes of weenie 29324; EmoteManager.cs:142-147
    /// @95ef426d). <c>QuestCatalogSqlTests</c> reads it from the pinned world.
    /// </summary>
    public const long AcademyExitAward = 11_000;

    /// <summary>Why no build of <paramref name="totalXp"/> experience can be made, or null: every build leaves the Academy by its exit, and experience is never taken back.</summary>
    /// <param name="xp">The XpTable, for the first level that can be built.</param>
    /// <param name="level">The build's level.</param>
    /// <param name="totalXp">The build's experience.</param>
    public static string? AcademyFault(XpTableData xp, int level, long totalXp)
    {
        ArgumentNullException.ThrowIfNull(xp);
        return totalXp >= AcademyExitAward
            ? null
            : string.Create(CultureInfo.InvariantCulture, $"level {level} with {totalXp:N0} experience cannot be built: every character leaves the Training Academy by its exit, which gives {AcademyExitAward:N0} experience; the first level above that is {xp.CharacterLevelXpList.Index().First(l => (long)l.Item >= AcademyExitAward).Index}");
    }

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

    /// <summary>Her creation intent: her role's skills at creation (<see cref="MageTemplate.ClimberCreationIntent"/>) with the build's six starting attributes, which stand in place of the policy's.</summary>
    /// <param name="retailClasses">The heritage's own skill classes.</param>
    /// <param name="creation">The creation credits of the policy's role.</param>
    /// <param name="build">The build.</param>
    /// <param name="character">The new character's name: Dora, or the name a load was given.</param>
    /// <param name="policy">How she plays, from her settings file: its role leaves skills untrained (<see cref="CharacterRole.UntrainedAtCreation"/>). Null: a character with no file.</param>
    public static CharacterCreateIntent Intent(IReadOnlyList<uint> retailClasses, MageTemplate.ClimberCreationPlan creation, CharacterBuild build, string character = TestAccounts.DoraCharacter, CharacterPolicy? policy = null)
    {
        ArgumentNullException.ThrowIfNull(build);
        return MageTemplate.ClimberCreationIntent(character, retailClasses, creation, policy ?? CharacterPolicy.Other) with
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
