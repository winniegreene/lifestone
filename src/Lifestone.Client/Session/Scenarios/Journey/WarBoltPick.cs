using System.Globalization;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;
using DatReaderWriter.Enums;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>One school's spellbook and supplies at a decision. Range uses initial skill plus ranks, casting uses buffed skill.</summary>
internal readonly record struct AttackSpells(IReadOnlyDictionary<uint, SpellInfo> Table, Func<uint, bool> Knows,
    uint InitPlusRanks, double Chance, Func<SpellInfo, string?>? ShortOf, IReadOnlySet<uint>? Refused = null);

/// <summary>
/// The one pick of a War Magic bolt in a fight: the ground fight's castable level (<c>FightScenario.CastableLevelUnder</c>) and every fight-back off a mapped ground (the walk's <see cref="Skirmish"/>, the quest steps' kills, the
/// heal station's pre-check). Of the War Magic projectiles the book knows and the SpellTable holds, the highest power whose cast chance on the current War Magic skill (<see cref="GearCasts.Chance"/>, ACE's pre-check logistic) is at
/// least the fight's chance; when none reaches it (or the skill is not read), the lowest power. Ties go to the lower spell id. A book with no War Magic projectile is null: each caller's named stop stays its own. The fight-backs read
/// the chance from <see cref="FightChance"/>; docs/session.md section 85.
/// </summary>
public static class WarBoltPick
{
    /// <summary>
    /// The chance a bolt must reach on her live War Magic in any fight: the chance the job's fight casts at, stated once a session (<see cref="Wardrobe.KeepCastChance"/>). The level up job's is the ladder's <c>plan_cast_chance</c>
    /// (0.95: m6-plan.md D41, and D90 "0.95 stays for combat"); the command line's <c>--buff-cast-chance</c> goes over it; with no statement it is the den's fight's, <see cref="BuffOptions.DefaultCastChance"/>.
    /// </summary>
    /// <param name="state">The session's read model.</param>
    public static double FightChance(GameState state) => Wardrobe.For(state).KeepCastChance;

    // Both combat hosts use the same release conditions. The action tracker owns animation and the next send.
    internal static bool CanFollow(IGameSessionView session, ShotLedger shots, ProjectilesInFlight.Cast? cast, uint projectile, int unanswered, double healthLeft)
    {
        return cast is { Active: true, Option.Row.Kind: WarKind.Bolt, MeanHit: > 0 }
            && cast.Seen(cast.Target) == 0 && session.Clock.Now < cast.Arrival
            && healthLeft > 0 && shots.CanFollow(cast.Target, unanswered)
            && projectile != 0 && session.State.Objects.TryGet(projectile, out var bolt)
            && bolt.Velocity.Length() >= FightScenario.MinProjectileSpeed
            && (session.Actions is not ActionApi api || (!api.HandsAwaitReady() && api.HandsBusySeconds() <= 0));
    }

    internal static double BoltFactor(GameState state, uint wcid, string element) =>
        BoltFactor(CasterWar.Held(state), wcid, element);

    internal static double BoltFactor(CasterWar caster, uint wcid, string element) =>
        Bestiary.ResistOf(wcid, element) * caster.Whole(element);

    // A measured arrival can fall on the other side of a vulnerability's expiry from the book estimate.
    internal static void TrackBolt(GameState state, FightPicker picker, ProjectilesInFlight.Cast flight, uint wcid,
        uint war, double released, double wait)
    {
        flight.Until = released + wait;
        flight.Arrival = flight.Until - FightScenario.HitWaitMarginSeconds;
        var element = BoltElement.OfBolt(flight.Option.Row.Id);
        var caster = CasterWar.Held(state);
        var factor = BoltFactor(caster, wcid, element) * picker.BoltMultiplier(flight.Target, element, flight.Arrival, caster.Cleaving(element));
        flight.MeanHit = ProjectilesInFlight.DefaultModel.MeanHit(flight.Option, war, factor);
    }

    /// <summary>Cheapest known lower bolt on the same line whose lowest ordinary hit covers the remaining health.</summary>
    internal static SpellInfo? Finisher(GameState state, IReadOnlyDictionary<uint, SpellInfo> spells, SpellInfo top, uint wcid,
        double remaining, double distance, double chance, string? account, IReadOnlySet<uint> refused,
        IReadOnlySet<uint>? shortStock = null, Func<double, double>? vulnerability = null, double clock = 0)
    {
        var self = state.Self;
        if (remaining <= 0 || BoltElement.ElementOfSpell(top.Id) is not { } element
            || !WarSpellData.TryGet(top.Id, out var current) || current.Level <= 1
            || !GearCasts.TryCurrentSkill(self.Qualities, MageTemplate.WarMagic, out var war, out _)
            || !self.Qualities.TryGetSkill(MageTemplate.WarMagic, out var skill))
        {
            return null;
        }

        var caster = CasterWar.Held(state);
        var factor = BoltFactor(caster, wcid, element);
        var held = LevelFloor.HeldForAccount(state, MagicSchool.WarMagic, account);
        ManaOrder.TryManaConversion(self.Qualities, out var conversion);
        var book = new AttackSpells(spells, self.Spellbook.Knows, skill.Init + skill.Ranks, chance, ComponentFloor(held, account), refused);
        double Seconds(uint id) => CastCycleMeter.For(state).TryMean(id, out var cycle, out _) ? cycle : FightScenario.DebuffCastSeed(ProjectilesInFlight.DefaultModel.Settings);
        return CheaperFinisher(book, top, current, element, war, conversion, factor, remaining, distance, Seconds, shortStock,
            vulnerability is null ? null : at => CasterWar.VulnerabilityGain(caster.Cleaving(element), vulnerability(at)), clock);
    }

    internal static SpellInfo? CheaperFinisher(in AttackSpells book, SpellInfo top, WarSpellRow current, string element,
        uint war, uint conversion, double factor, double remaining, double distance, Func<uint, double> seconds,
        IReadOnlySet<uint>? shortStock = null, Func<double, double>? vulnerability = null, double clock = 0)
    {
        var ids = WarSpellData.BoltLineIds[element];
        double Cost(SpellInfo info) => ManaConversionModel.ExpectedCost(info.BaseMana, info.Power, conversion, (info.Flags & SpellFlags.IgnoresManaConversion) != 0);
        var cost = Cost(top);
        SpellInfo? best = null;
        for (var i = 0; i < current.Level - 1; i++)
        {
            var id = ids[i];
            if (shortStock?.Contains(id) == true || FinisherSpell(in book, id, war, distance) is not { } info
                || !WarSpellData.TryGet(id, out var row) || Cost(info) >= cost)
            {
                continue;
            }

            var multiplier = vulnerability?.Invoke(clock + seconds(id) + distance / row.SpeedMetresPerSecond) ?? 1;
            var roll = new BoltRoll(BoltElement.LineOf(row, info.Power), war, 0, factor * multiplier);
            if (roll.Finishes(remaining))
            {
                best = info;
                cost = Cost(info);
            }
        }

        return best;
    }

    private static SpellInfo? FinisherSpell(in AttackSpells book, uint id, uint skill, double distance) =>
        book.Knows(id) && book.Refused?.Contains(id) != true && book.Table.TryGetValue(id, out var info)
        && Reaches(skill, info.Power, book.Chance) && FightScenario.CastRange(info, book.InitPlusRanks) >= distance
        && book.ShortOf?.Invoke(info) is null ? info : null;

    internal static IEnumerable<(string Name, WarSpellRow Spell)> FireOptions(int cap, Func<uint, SpellInfo?> spell,
        Func<uint, bool> knows, uint skill, double chance) =>
        BoltElement.FireOptions(cap, id => knows(id) && spell(id) is { } info && Reaches(skill, info.Power, chance));

    /// <summary>The cap that lets every level of a line count, level VIII included.</summary>
    public const int NoCap = int.MaxValue;

    /// <summary>The one bar: a level is cast when its chance on the skill reaches the bar (<see cref="GearCasts.Chance"/>, ACE's pre-check logistic).</summary>
    /// <param name="skill">The current skill.</param>
    /// <param name="power">The spell's power.</param>
    /// <param name="minChance">The bar.</param>
    public static bool Reaches(uint skill, uint power, double minChance) => GearCasts.Chance(skill, power) >= minChance;

    /// <summary>
    /// The one level rule over a line: the highest index under <c>min(cap, ids.Count)</c> whose spell <paramref name="usable"/> gives (null: not usable), which <see cref="Reaches"/> the bar, and which then passes
    /// <paramref name="fits"/> (checked after the bar); -1 when none. The callers that want a bolt anyway use <see cref="Choose"/>, which casts the lowest power instead.
    /// </summary>
    /// <param name="ids">The line's spell ids, lowest level first.</param>
    /// <param name="cap">The highest level count considered, or <see cref="NoCap"/>.</param>
    /// <param name="usable">The spell of an id she may cast, or null.</param>
    /// <param name="skill">The current skill.</param>
    /// <param name="minChance">The bar.</param>
    /// <param name="fits">An extra test of a level that reached the bar, or null.</param>
    /// <param name="under">Told each usable level the walk passes that misses the bar, with its chance, or null.</param>
    public static int TopLevel(IReadOnlyList<uint> ids, int cap, Func<uint, SpellInfo?> usable, uint skill, double minChance, Func<SpellInfo, bool>? fits = null, Action<SpellInfo, double>? under = null)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(usable);
        for (var i = Math.Min(cap, ids.Count) - 1; i >= 0; i--)
        {
            if (usable(ids[i]) is not { } info)
            {
                continue;
            }

            if (!Reaches(skill, info.Power, minChance))
            {
                under?.Invoke(info, GearCasts.Chance(skill, info.Power));
            }
            else if (fits is null || fits(info))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// The Harm Other level (<see cref="VitalsMeans.HarmOther"/>, I to VII): the one pick of the Life Magic strike and the drain's harm cast, <see cref="TopLevel"/> over the whole line, with no cap.
    /// </summary>
    /// <param name="usable">The spell of an id she may cast, or null.</param>
    /// <param name="skill">Her current Life Magic.</param>
    /// <param name="minChance">The bar.</param>
    /// <param name="fits">An extra test of a level that reached the bar (the components floor, the range), or null.</param>
    /// <param name="under">Told each usable level the walk passes that misses the bar, or null.</param>
    internal static int TopHarmOther(Func<uint, SpellInfo?> usable, uint skill, double minChance, Func<SpellInfo, bool>? fits = null, Action<SpellInfo, double>? under = null) =>
        TopLevel(VitalsMeans.HarmOther, NoCap, usable, skill, minChance, fits, under);

    /// <summary>
    /// The components floor of a level pick (<see cref="LevelFloor.ShortOf"/>, ACE's <c>HasComponentsForSpell</c>, Player_Magic.cs:1227-1248 @95ef426d) as the <c>fits</c> of <see cref="TopLevel"/> reads it: the first component the
    /// pack is short of for a spell, or null when it holds them all. Null when <paramref name="held"/> is null (the pack not read): no floor.
    /// </summary>
    /// <param name="held">What the pack holds by weenie class (<see cref="LevelFloor.HeldForAccount"/>), or null.</param>
    /// <param name="accountName">The account's name, for a school the pack holds no focus of; null: the foci formula.</param>
    public static Func<SpellInfo, string?>? ComponentFloor(IReadOnlyDictionary<uint, int>? held, string? accountName) =>
        held is null ? null : info => LevelFloor.ShortOf(held, info, out var need, accountName) ? need : null;

    /// <summary>Picks the bolt; <paramref name="why"/> says which rule chose it (logged by the caller), <c>none</c> with no War Magic projectile known.</summary>
    /// <param name="table">The SpellTable (the journey's <c>Spells</c>).</param>
    /// <param name="known">The spell ids the book holds.</param>
    /// <param name="warSkill">The current War Magic skill, or null when it is not read (the lowest power is then the pick).</param>
    /// <param name="minChance">The chance a pick must reach on <paramref name="warSkill"/>.</param>
    /// <param name="why">The choice in words.</param>
    public static SpellInfo? Choose(IReadOnlyDictionary<uint, SpellInfo> table, IEnumerable<uint> known, uint? warSkill, double minChance, out string why)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(known);
        SpellInfo? best = null;
        SpellInfo? lowest = null;
        foreach (var id in known)
        {
            if (!table.TryGetValue(id, out var info) || info.School != MagicSchool.WarMagic || info.MetaSpellType != SpellType.Projectile)
            {
                continue;
            }

            if (lowest is null || info.Power < lowest.Power || (info.Power == lowest.Power && info.Id < lowest.Id))
            {
                lowest = info;
            }

            if (warSkill is { } s && Reaches(s, info.Power, minChance) && (best is null || info.Power > best.Power || (info.Power == best.Power && info.Id < best.Id)))
            {
                best = info;
            }
        }

        why = best is not null
            ? string.Create(CultureInfo.InvariantCulture, $"power {best.Power}, chance {GearCasts.Chance(warSkill!.Value, best.Power):0.00} on War Magic {warSkill}")
            : lowest is null ? "none"
            : warSkill is null ? "the lowest power: the War Magic skill is not read"
            : string.Create(CultureInfo.InvariantCulture, $"the lowest power: no bolt reaches {minChance:0.00} on War Magic {warSkill}");
        return best ?? lowest;
    }

    /// <summary>
    /// M6 6 R1F (live round 1: the run leg's fight-back cast Flame Bolt IV four times into ACE's 0x0400 "the player lacks a spell component" while a tusker beat the climber down): the fight-backs' one pick over the bolts the character can cast
    /// now, shared by the run leg (<see cref="TravelLeg"/>), the harm-heal station (<see cref="HarmHealRun"/>) and, M6 7 K, the fight (<see cref="FightScenario"/>, over its bolt line's levels). Of the War Magic projectiles the book knows and the table holds, a bolt ACE refused for a missing component on this leg
    /// (<paramref name="refused"/>) is dropped, and so is one the pack is short of a component for (<see cref="LevelFloor.ShortOf"/> over <paramref name="held"/>: the foci formula, or the account's formula with <paramref name="accountName"/> and no
    /// focus; ACE's <c>HasComponentsForSpell</c>, Player_Magic.cs:1227-1248 @95ef426d); <see cref="Choose"/> picks among the rest. <paramref name="held"/> null (the pack not read or not settled, or no War Magic focus and no account name:
    /// <see cref="LevelFloor.HeldForAccount"/>) judges no component before the cast, and says so: the refusal then drops the bolt.
    /// </summary>
    /// <param name="table">The SpellTable.</param>
    /// <param name="known">The spell ids the book holds.</param>
    /// <param name="warSkill">The current War Magic skill, or null when it is not read.</param>
    /// <param name="minChance">The chance a pick must reach on <paramref name="warSkill"/>.</param>
    /// <param name="held">What the pack holds by weenie class (<see cref="LevelFloor.HeldForAccount"/>), or null: not judged.</param>
    /// <param name="accountName">The account's name the server hashes, or null (the foci formula).</param>
    /// <param name="refused">The bolts ACE refused for a missing component on this leg.</param>
    /// <param name="why">The choice in words, with what was skipped; for a null pick, <c>none</c> or <c>no-components: ...</c>.</param>
    /// <param name="lack">Why the pick is null: <see cref="BoltLack.NoWarSpell"/> or <see cref="BoltLack.NoComponents"/>; <see cref="BoltLack.None"/> with a pick.</param>
    public static SpellInfo? ChooseCastable(
        IReadOnlyDictionary<uint, SpellInfo> table,
        IEnumerable<uint> known,
        uint? warSkill,
        double minChance,
        IReadOnlyDictionary<uint, int>? held,
        string? accountName,
        IReadOnlySet<uint> refused,
        out string why,
        out BoltLack lack)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(known);
        ArgumentNullException.ThrowIfNull(refused);
        var left = new List<uint>();
        var skipped = new List<string>();
        var any = false;
        foreach (var id in known.Distinct().Order())
        {
            if (!table.TryGetValue(id, out var info) || info.School != MagicSchool.WarMagic || info.MetaSpellType != SpellType.Projectile)
            {
                continue;
            }

            any = true;
            if (refused.Contains(id))
            {
                skipped.Add($"{info.Name} was refused for a missing component on this leg");
            }
            else if (held is not null && LevelFloor.ShortOf(held, info, out var need, accountName))
            {
                skipped.Add($"{info.Name} needs {need}");
            }
            else
            {
                left.Add(id);
            }
        }

        if (!any)
        {
            lack = BoltLack.NoWarSpell;
            why = "none";
            return null;
        }

        var judged = held is null ? "; the pack's components not judged before the cast (the pack is not read or settled, or it holds no War Magic focus and no account name is given)" : string.Empty;
        if (left.Count == 0)
        {
            lack = BoltLack.NoComponents;
            why = "no-components: " + string.Join("; ", skipped) + judged;
            return null;
        }

        var pick = Choose(table, left, warSkill, minChance, out why);
        lack = BoltLack.None;
        why += (skipped.Count == 0 ? string.Empty : "; skipped: " + string.Join("; ", skipped)) + judged;
        return pick;
    }

    /// <summary>
    /// M6 14 the element line on the road (the owner's ruling of 2026-11-16; live ladder42 20:15-20:18 UTC: the journey's fight-back cast only Ilservian's Flame): <see cref="ChooseCastable"/>, then, for a target of weenie class
    /// <paramref name="wcid"/>, the bolt line of the book that hits it hardest (<see cref="BoltElement.Lines"/>: the hunting fight's rule, the creature's resistances from the world database) among the same castable bolts; the castable pick
    /// stays when it hits as hard (a tie keeps it) or when no bolt line is castable, and with <paramref name="wcid"/> 0 (no target) or the War Magic skill not read.
    /// </summary>
    /// <param name="table">The SpellTable.</param>
    /// <param name="known">The spell ids the book holds.</param>
    /// <param name="warSkill">The current War Magic skill, or null.</param>
    /// <param name="minChance">The chance a pick must reach.</param>
    /// <param name="held">What the pack holds, or null: not judged.</param>
    /// <param name="accountName">The account's name, or null.</param>
    /// <param name="refused">The bolts refused for a component on this leg.</param>
    /// <param name="wcid">The target's weenie class, or 0.</param>
    /// <param name="why">The choice in words.</param>
    /// <param name="lack">Why the pick is null.</param>
    /// <param name="caster">The equipped caster used to compare elemental damage.</param>
    public static SpellInfo? ChooseCastableFor(
        IReadOnlyDictionary<uint, SpellInfo> table,
        IEnumerable<uint> known,
        uint? warSkill,
        double minChance,
        IReadOnlyDictionary<uint, int>? held,
        string? accountName,
        IReadOnlySet<uint> refused,
        uint wcid,
        out string why,
        out BoltLack lack,
        CasterWar? caster = null)
    {
        var knownSet = known as IReadOnlySet<uint> ?? known.ToHashSet();
        var pick = ChooseCastable(table, knownSet, warSkill, minChance, held, accountName, refused, out why, out lack);
        if (pick is null || wcid == 0 || warSkill is not { } skill)
        {
            return pick;
        }

        bool Usable(uint id) => knownSet.Contains(id) && !refused.Contains(id) && table.TryGetValue(id, out var info) && (held is null || !LevelFloor.ShortOf(held, info, out _, accountName));
        var lines = CastElement.LinesOn(wcid, id => table.TryGetValue(id, out var info) ? info : null, Usable, skill, minChance, Scenarios.FightScenario.Levels, BoltElement.ElementOfSpell(pick.Id), caster);
        if (lines.Count == 0 || lines[0].SpellId == pick.Id)
        {
            return pick;
        }

        var held_ = lines.FirstOrDefault(l => l.SpellId == pick.Id);
        if (held_ is not null && held_.Expected >= lines[0].Expected)
        {
            return pick;
        }

        why = string.Create(CultureInfo.InvariantCulture, $"the line that hits weenie {wcid} hardest: {lines[0]} over {(held_ is null ? pick.Name : held_.ToString())} (M6 14 the element line; {string.Join(", ", lines.Skip(1).Take(2))})");
        return table[lines[0].SpellId];
    }

    /// <summary>M6 6 R1F: true when a cast was refused for a missing component (ACE's 0x0400 YouDontHaveAllTheComponents, <see cref="CastAttempt.ComponentsCode"/>): the chat's refusal code or the handle's server error.</summary>
    /// <param name="handle">The cast's handle, or null.</param>
    /// <param name="chatRefusal">The WeenieError the chat carried since the cast, or 0.</param>
    public static bool IsComponentRefusal(ActionHandle? handle, uint chatRefusal = 0) =>
        chatRefusal == CastAttempt.ComponentsCode
        || handle?.Outcome is { Kind: ActionOutcomeKind.ServerError, Code: CastAttempt.ComponentsCode }
        || handle?.Outcome is { Reason: ActionReason.NoComponents };

    /// <summary>
    /// M6 6 R1F (live round 1: a fight-back cast was refused "the player is not in the magic combat mode" and the fight-back ended): the fight-backs' check before each cast, check, act, check. Check: the combat mode; magic needs nothing.
    /// Act: the magic mode asked for (<see cref="IActionApi.SetCombatMode"/>), one line. Check after: one line; the caller reads the mode (<see cref="CombatModes.Magic"/>, else its named stop) when this ends, at most
    /// <paramref name="maxSeconds"/> later.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="maxSeconds">How long the mode change may take.</param>
    /// <param name="log">The caller's log.</param>
    public static IEnumerable<ActionHandle?> MagicBeforeCast(IGameSessionView session, double maxSeconds, Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(log);
        var before = session.State.Self.Qualities.CombatMode;
        if (before == CombatModes.Magic)
        {
            yield break;
        }

        log(string.Create(CultureInfo.InvariantCulture, $"fight-back: check before the cast: the combat mode is {before}, not magic ({CombatModes.Magic}): entering the magic mode (check, act, check)"));
        var mode = session.Actions.SetCombatMode(CombatMode.Magic, ActionSource.Automation);
        var until = session.Clock.Now + maxSeconds;
        while (!(mode.IsCompleted && session.State.Self.Qualities.CombatMode == CombatModes.Magic) && session.Clock.Now < until)
        {
            yield return null;
        }

        var after = session.State.Self.Qualities.CombatMode;
        log(string.Create(CultureInfo.InvariantCulture, $"fight-back: check after the mode change: the combat mode is {after} ({(after == CombatModes.Magic ? "magic" : "NOT magic")})"));
    }
}

/// <summary>M6 6 R1F: why <see cref="WarBoltPick.ChooseCastable"/> picked nothing.</summary>
public enum BoltLack
{
    /// <summary>A bolt was picked.</summary>
    None,

    /// <summary>The book holds no War Magic projectile the table knows.</summary>
    NoWarSpell,

    /// <summary>Every War Magic projectile the book holds lacks a component (the pack's check before, or ACE's refusal on this leg).</summary>
    NoComponents,
}
