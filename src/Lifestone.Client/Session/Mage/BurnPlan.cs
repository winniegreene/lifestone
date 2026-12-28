using System.Globalization;
using DatReaderWriter.Enums;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Mage;

/// <summary>Why a spell of her book burns a component (<see cref="BurnPlan"/>).</summary>
public enum BurnUse
{
    /// <summary>A self buff of her pass she may let lapse: running out of its component skips it until the next trip.</summary>
    Skippable,

    /// <summary>A self buff a gate reads, or one of the protections and regenerations the fight keeps up: its component stays a trip trigger.</summary>
    Needed,

    /// <summary>A spell the fight casts (a debuff, a drain, a bolt, a heal, a mana line): its component stays a trip trigger.</summary>
    Fight,
}

/// <summary>One spell that burns a component in the plan.</summary>
/// <param name="Line">The line's name (the profile's, or the spell's for a fight spell).</param>
/// <param name="SpellId">The spell the plan reads: the level a pass casts, or the fight's spell.</param>
/// <param name="PerCast">The slots of the component in the spell's full formula: ACE burns at most one of a component a slot (<c>Player.TryBurnComponents</c>, Player_Magic.cs 1181-1213 @95ef426d).</param>
/// <param name="Casts">The casts of it the plan schedules before the next planned trip (<see cref="BurnPlan.CastsPerCycle"/>); 0 for a fight spell, whose casts only the measure sees.</param>
/// <param name="Use">Why it is cast.</param>
public sealed record BurnLine(string Line, uint SpellId, int PerCast, int Casts, BurnUse Use);

/// <summary>One component the plan burns: its lines and the count they burn before the next planned trip.</summary>
/// <param name="Wcid">The component's weenie class id.</param>
/// <param name="Name">The component's name.</param>
/// <param name="Lines">The spells that burn it.</param>
public sealed record BurnComponent(uint Wcid, string Name, IReadOnlyList<BurnLine> Lines)
{
    /// <summary>The most the planned casts burn: each line's slots times its casts. ACE burns a slot by chance (<c>Spell.TryBurnComponents</c>, Spell.cs 157-189 @95ef426d), so this is the bound, never a draw.</summary>
    public int Floor => Lines.Sum(l => l.PerCast * l.Casts);

    /// <summary>
    /// True when only buffs she may skip burn it: a component of the account's formula alone (<see cref="FociComponents.IsAccountOnly"/>: no foci formula, and so no bolt, names it) that no gate's line, no protection or regeneration
    /// and no fight spell burns.
    /// </summary>
    public bool SkipOnly => FociComponents.IsAccountOnly(Wcid) && Lines.Count > 0 && Lines.All(l => l.Use == BurnUse.Skippable);

    /// <summary>The buffs she may skip that burn it, by line name.</summary>
    public IReadOnlyList<string> SkippableLines => [.. Lines.Where(l => l.Use == BurnUse.Skippable).Select(l => l.Line).Distinct(StringComparer.Ordinal)];

    /// <summary>The floor in words: <c>Hermetic Link (1477) 1 a cast x 4 casts</c>, each line.</summary>
    public string FloorWords => string.Join(", ", Lines.Select(l => string.Create(CultureInfo.InvariantCulture, $"{l.Line} ({l.SpellId}) {l.PerCast} a cast x {l.Casts} cast(s){(l.Use == BurnUse.Skippable ? string.Empty : ", " + l.Use.ToString().ToLowerInvariant())}")));
}

/// <summary>What the plan reads (<see cref="BurnPlan.Read"/>). Pure: every input is given.</summary>
/// <param name="Her">Her buff profile: its buff lines are her pass.</param>
/// <param name="Spells">The SpellTable.</param>
/// <param name="Knows">True for a spell her book holds.</param>
/// <param name="HoldsFocus">True for a school whose focus she holds: that school casts the foci formula, which burns no component of the account's formula alone.</param>
/// <param name="AccountName">The account whose full formula a school without its focus casts on (<see cref="AccountFormula"/>); null: the full formula cannot be named, and <see cref="BurnPlan.Unknown"/> says so.</param>
/// <param name="Skill">Her current skill of a school, or null when it cannot be read.</param>
/// <param name="Bar">The chance a buff level must reach on her skill (<see cref="Ladder.PlanBuffChance"/>, as the pass's choice).</param>
/// <param name="GateLines">The profile names of the lines a gate reads.</param>
/// <param name="FightSpells">The spells the fight casts (<see cref="BurnPlan.FightSpellsOf"/>).</param>
/// <param name="RebuffMarginSeconds">The seconds before a line lapses at which the field renews it: the run's own (<see cref="BuffOptions.RebuffMarginSeconds"/>).</param>
public sealed record BurnPlanInput(IBuffProfile Her, IReadOnlyDictionary<uint, SpellInfo> Spells, Func<uint, bool> Knows, Func<MagicSchool, bool> HoldsFocus, string? AccountName, Func<MagicSchool, uint?> Skill, double Bar, IReadOnlySet<string> GateLines, IReadOnlyCollection<uint> FightSpells, double RebuffMarginSeconds)
{
    /// <summary>The minutes to the next planned trip: the 75 minutes of consumables (<see cref="PackBudgetRule.SupplyMinutes"/>, docs/autopilot-rules.md, "Consumables").</summary>
    public double CycleMinutes { get; init; } = PackBudgetRule.SupplyMinutes;

    /// <summary>
    /// True for a role that casts only its own buffs (<see cref="CharacterRole.CastsInTheField"/> is false): the plan is what those burn on the foci formula, so it reads the schools whose focus is held and no other. An armour line counts
    /// twice, at what he wears and at the shield in the pack (<see cref="BuffCycle"/>). None of them calls a trip.
    /// </summary>
    public bool OwnBuffsOnly { get; init; }

    /// <summary>
    /// The mana of <see cref="CycleMinutes"/>, for <see cref="OwnBuffsOnly"/>: the maximum and what comes back. The lines that turn health into stamina and give it back (<see cref="ProfileRole.HealthTransfer"/>,
    /// <see cref="ProfileRole.HealSelf"/>) have no set count of casts: what the buffs leave of this mana is the bound on them.
    /// </summary>
    public double CycleMana { get; init; }

    /// <summary>The worn pieces an armour line cast at himself is charged for (<see cref="ArmourBuffLedger.PiecesCharged"/>), for <see cref="CycleMana"/>.</summary>
    public int ArmourPieces { get; init; }
}

/// <summary>
/// The buff plan's burns of the account's full formula (docs/session.md section 194.1): for every buff line of her pass whose school has no focus, the level her skill casts at the bar, its full formula's slots and the casts
/// the plan schedules before the next planned trip; and the fight's spells of such a school, which make a component no buff's alone. Pure; built on a change, never per frame.
/// </summary>
public sealed class BurnPlan
{
    private readonly Dictionary<uint, BurnComponent> _components;

    private BurnPlan(Dictionary<uint, BurnComponent> components, string? unknown)
    {
        _components = components;
        Unknown = unknown;
        var key = 0;
        foreach (var (wcid, c) in components.OrderBy(kv => kv.Key))
        {
            key = HashCode.Combine(key, wcid, c.Floor, c.SkipOnly);
        }

        Key = HashCode.Combine(key, components.Count);
    }

    /// <summary>No plan: nothing is burned, nothing is skippable.</summary>
    public static BurnPlan Empty { get; } = new([], null);

    /// <summary>The components, by weenie class id.</summary>
    public IReadOnlyDictionary<uint, BurnComponent> Components => _components;

    /// <summary>A named TODO when the plan could not read a line (no account name for a school without its focus), else null.</summary>
    public string? Unknown { get; }

    /// <summary>A number that changes when a component's floor or its skip-only reading does.</summary>
    public int Key { get; }

    /// <summary>The floor of <paramref name="wcid"/> (<see cref="BurnComponent.Floor"/>), or 0 when the plan does not burn it. Allocation-free.</summary>
    /// <param name="wcid">The component's weenie class id.</param>
    public int FloorOf(uint wcid) => _components.TryGetValue(wcid, out var c) ? c.Floor : 0;

    /// <summary>True when the plan burns <paramref name="wcid"/> for buffs she may skip alone (<see cref="BurnComponent.SkipOnly"/>). Allocation-free once the component is read.</summary>
    /// <param name="wcid">The component's weenie class id.</param>
    public bool SkipOnly(uint wcid) => _components.TryGetValue(wcid, out var c) && c.SkipOnly;

    /// <summary>
    /// The casts of a buff line before the next planned trip: one at the pass that starts the stretch, then one each time the field renews it (<paramref name="rebuffMarginSeconds"/> before it lapses), so every
    /// <c>duration - margin</c> seconds of <paramref name="cycleMinutes"/>. A line whose duration is no longer than the margin is renewed every duration. A spell with no duration is cast once.
    /// </summary>
    /// <param name="durationSeconds">The spell's duration (the SpellTable's).</param>
    /// <param name="rebuffMarginSeconds">The field's renewal margin.</param>
    /// <param name="cycleMinutes">The minutes to the next planned trip.</param>
    public static int CastsPerCycle(double durationSeconds, double rebuffMarginSeconds, double cycleMinutes)
    {
        if (durationSeconds <= 0 || cycleMinutes <= 0)
        {
            return 1;
        }

        var every = durationSeconds > rebuffMarginSeconds ? durationSeconds - rebuffMarginSeconds : durationSeconds;
        return 1 + (int)Math.Floor(cycleMinutes * 60.0 / every);
    }

    /// <summary>
    /// The keep her measured use sizes: what she used of a component since the last visit, over <paramref name="minutes"/>, scaled to the 75 minutes (<see cref="PackBudgetRule.SupplyMinutes"/>), rounded up; 0 with no
    /// measure.
    /// </summary>
    /// <param name="use">The count used since the last visit (<see cref="PackUseMeasure.UseOf"/>).</param>
    /// <param name="minutes">The minutes of that measure.</param>
    public static int MeasuredKeep(int use, double minutes) =>
        use > 0 && minutes > 0 ? (int)Math.Min(int.MaxValue / 2, Math.Ceiling(use * PackBudgetRule.SupplyMinutes / minutes)) : 0;

    /// <summary>The plan over <paramref name="input"/>.</summary>
    /// <param name="input">What it reads.</param>
    public static BurnPlan Read(BurnPlanInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var lines = new Dictionary<uint, List<BurnLine>>();
        string? unknown = null;
        var buffMana = 0.0;
        foreach (var line in input.Her.BuffOrder)
        {
            if (!line.IsBuff || input.HoldsFocus(line.School) != input.OwnBuffsOnly || input.Skill(line.School) is not { } skill || Cast(line, input, skill) is not { } info)
            {
                continue; // the other formula, a school she cannot read, or no level her book holds that her skill casts at the bar
            }

            if (input.OwnBuffsOnly)
            {
                var (times, armour) = (CastsPerCycle(info.Duration, input.RebuffMarginSeconds, input.CycleMinutes), line.Role == ProfileRole.ItemBuffArmor);
                Add(lines, info, line.Name, times * (armour ? 2 : 1), BurnUse.Skippable, string.Empty, holdsFocus: true);
                buffMana += times * (armour ? (double)GearCasts.ManaCeiling(info, input.ArmourPieces) + info.BaseMana : info.BaseMana);
                continue;
            }

            if (string.IsNullOrEmpty(input.AccountName))
            {
                unknown ??= $"TODO(m6-burn-plan-account): {line.Name} casts the full formula (no {line.School} focus is held) and no account name was given, so its components cannot be named";
                continue;
            }

            var use = input.GateLines.Contains(line.Name) || ArenaProfile.RefreshGroupOf(line) is RefreshGroup.Protection or RefreshGroup.Regeneration ? BurnUse.Needed : BurnUse.Skippable;
            var casts = CastsPerCycle(info.Duration, input.RebuffMarginSeconds, input.CycleMinutes);
            Add(lines, info, line.Name, casts, use, input.AccountName);
        }

        if (input.OwnBuffsOnly)
        {
            AddLife(lines, input, input.CycleMana - buffMana);
        }

        foreach (var id in input.FightSpells)
        {
            if (input.OwnBuffsOnly || !input.Knows(id) || !input.Spells.TryGetValue(id, out var info) || input.HoldsFocus(info.School) || string.IsNullOrEmpty(input.AccountName))
            {
                continue;
            }

            Add(lines, info, info.Name, 0, BurnUse.Fight, input.AccountName);
        }

        var components = new Dictionary<uint, BurnComponent>();
        foreach (var (wcid, burners) in lines)
        {
            components[wcid] = new BurnComponent(wcid, ComponentWeenies.TryGetByWcid(wcid, out var w) ? w.Name : wcid.ToString(CultureInfo.InvariantCulture), burners);
        }

        return new BurnPlan(components, unknown);
    }

    /// <summary>The lines that turn health into stamina and give it back, each as often as <paramref name="mana"/> pays for one cast of all of them: two lines of one level burn alike, so the sum holds whichever is cast more.</summary>
    private static void AddLife(Dictionary<uint, List<BurnLine>> lines, BurnPlanInput input, double mana)
    {
        var life = new List<(string Name, SpellInfo Info)>();
        foreach (var line in input.Her.Lines)
        {
            if (line.Role is ProfileRole.HealthTransfer or ProfileRole.HealSelf && input.HoldsFocus(line.School) && input.Skill(line.School) is { } skill && Cast(line, input, skill) is { } info)
            {
                life.Add((line.Name, info));
            }
        }

        var casts = life.Count == 0 ? 0 : (int)Math.Max(0, mana / life.Sum(l => (double)l.Info.BaseMana));
        foreach (var (name, info) in casts == 0 ? [] : life)
        {
            Add(lines, info, name, casts, BurnUse.Skippable, string.Empty, holdsFocus: true);
        }
    }

    /// <summary>The level of <paramref name="line"/> a pass casts: the highest her book holds whose chance on <paramref name="skill"/> reaches the bar (<c>BuffCycle.Choose</c>'s rule), or null.</summary>
    private static SpellInfo? Cast(ProfileLine line, BurnPlanInput input, uint skill)
    {
        for (var i = line.Spells.Count - 1; i >= 0; i--)
        {
            var spell = line.Spells[i];
            if (input.Knows(spell.Id) && input.Spells.TryGetValue(spell.Id, out var info) && GearCasts.Chance(skill, spell.Power) >= input.Bar)
            {
                return info;
            }
        }

        return null;
    }

    private static void Add(Dictionary<uint, List<BurnLine>> lines, SpellInfo info, string name, int casts, BurnUse use, string account, bool holdsFocus = false)
    {
        foreach (var (component, slots) in AccountFormula.Counts(info, holdsFocus, account))
        {
            if (!ComponentWeenies.TryGetByComponent(component, out var weenie))
            {
                continue; // a component outside the map: the pass's own floor names it (LevelFloor)
            }

            if (!lines.TryGetValue(weenie.Wcid, out var list))
            {
                lines[weenie.Wcid] = list = [];
            }

            list.Add(new BurnLine(name, info.Id, slots, casts, use));
        }
    }

    /// <summary>The spells the fight casts: her profile's lines that are no buff (the bolts, the mana lines, the heal) and the debuffs and drains the picker offers (<see cref="DebuffRows.FromSpellTable"/>).</summary>
    /// <param name="her">Her buff profile.</param>
    /// <param name="spells">The SpellTable.</param>
    public static IReadOnlyCollection<uint> FightSpellsOf(IBuffProfile her, IReadOnlyDictionary<uint, SpellInfo> spells)
    {
        ArgumentNullException.ThrowIfNull(her);
        ArgumentNullException.ThrowIfNull(spells);
        var ids = new HashSet<uint>();
        foreach (var line in her.Lines)
        {
            if (!line.IsBuff)
            {
                ids.UnionWith(line.Spells.Select(s => s.Id));
            }
        }

        foreach (var row in DebuffRows.FromSpellTable(spells, out _).All)
        {
            ids.Add(row.Id);
        }

        return ids;
    }

    /// <summary>
    /// The profile names of the lines the gates read, of every gate whose rung's band starts at or under <paramref name="level"/> (the gate guarding her ground and those under it, as the gate lapse's guard reads them). A gate name the
    /// profile does not hold is left out here; the gate's own read names it loudly (<see cref="RungGateRule.LineOf"/>).
    /// </summary>
    /// <param name="ladder">The ladder.</param>
    /// <param name="her">Her buff profile.</param>
    /// <param name="level">Her level.</param>
    public static IReadOnlySet<string> GateLinesOf(Ladder ladder, IBuffProfile her, int level)
    {
        ArgumentNullException.ThrowIfNull(ladder);
        ArgumentNullException.ThrowIfNull(her);
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var gate in ladder.Gates)
        {
            if (ladder.Rungs.FirstOrDefault(r => r.Key == gate.Rung) is not { } rung || rung.Band.From > level)
            {
                continue;
            }

            foreach (var gateLine in gate.Lines)
            {
                if (her.LineNamed(gateLine.Line) is { } named)
                {
                    names.Add(named.Name);
                }
                else if (her.BuffOrder.FirstOrDefault(l => string.Equals(l.DatRoot, gateLine.Line, StringComparison.Ordinal)) is { } byRoot)
                {
                    names.Add(byRoot.Name);
                }
            }
        }

        return names;
    }

    /// <summary>
    /// The plan of the live state: her book, the foci her pack holds, her skills and level, her profile (<see cref="BuffProfiles.For"/>, the climber's when she has none), the ladder's gates and buff bar.
    /// </summary>
    /// <param name="state">The session's read model.</param>
    /// <param name="spells">The SpellTable.</param>
    /// <param name="accountName">The account whose full formula a school without its focus casts on.</param>
    /// <param name="rebuffMarginSeconds">The run's re-buff margin (<see cref="BuffOptions.RebuffMarginSeconds"/>).</param>
    public static BurnPlan Of(GameState state, IReadOnlyDictionary<uint, SpellInfo> spells, string? accountName, double rebuffMarginSeconds)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(spells);
        var ownBuffsOnly = !state.Policy.Role.CastsInTheField;
        if (spells.Count == 0 || !state.Self.Spellbook.IsKnown || !state.Self.Qualities.IsKnown || (ownBuffsOnly ? state.Policy.NoOwnBuffs is not null : state.Policy.StarterFoci))
        {
            return Empty; // the climber buys no full-formula component (the owner, 2026-12-10): a school without its focus waits, so no keep is sized for it
        }

        var her = BuffProfiles.For(state.Self.Name, state.Policy) ?? state.Policy.Role.Buffs;
        var ladder = LadderLoader.For(state.Policy.Role);
        var held = GearInventory.CountAll(state, out _);
        var q = state.Self.Qualities;
        return Read(new BurnPlanInput(
            her,
            spells,
            state.Self.Spellbook.Knows,
            school => AccountFormula.HoldsFocus(held, school),
            accountName,
            school => GearCasts.TryCurrentSkill(q, GearCasts.SkillOf(school), out var skill, out _) ? skill : null,
            ladder.PlanBuffChance,
            GateLinesOf(ladder, her, q.Level),
            FightSpellsOf(her, spells),
            rebuffMarginSeconds)
        {
            OwnBuffsOnly = ownBuffsOnly,
            CycleMana = (q.TryGetVitalLevels(MageTemplate.MaxMana, out _, out var maximum) ? maximum : 0) + (VitalsPolicy.Regen(VitalsPolicy.ManaAtOne, 1.0, VitalsPolicy.RegenMultipliers(q).Mana) * PackBudgetRule.SupplyMinutes * 60.0),
            ArmourPieces = ArmourBuffLedger.For(state).PiecesCharged(state),
        });
    }
}
