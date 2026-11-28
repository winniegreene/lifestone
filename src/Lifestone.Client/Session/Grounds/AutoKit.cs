using System.Globalization;
using DatReaderWriter.Enums;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Grounds;

/// <summary>Her sheet and the spell table, as the kit builder reads them.</summary>
/// <param name="WarMagic">Her current War Magic, buffs in (the dungeon-fit run's <c>sheet.json</c>).</param>
/// <param name="Book">The spells her book holds (the same file).</param>
/// <param name="Spells">The SpellTable's spells.</param>
/// <param name="CastSeconds">The server's seconds for one cast of a spell (<c>CastGesturePlanner</c> over the dats: the windups, the cast gesture and the return to ready), or null when it cannot be read.</param>
/// <param name="Source">Where the sheet came from.</param>
public sealed record AutoKitHer(uint WarMagic, IReadOnlySet<uint> Book, IReadOnlyDictionary<uint, SpellInfo> Spells, Func<SpellInfo, double?> CastSeconds, string Source)
{
    /// <summary>Her current skill of each magic school as saved (the same file), whatever buffs stood on her then; empty when not read.</summary>
    public IReadOnlyDictionary<MagicSchool, uint> Skills { get; init; } = new Dictionary<MagicSchool, uint>();

    /// <summary>The War Magic spell of a name: the one her book holds, else the lowest power, then the lowest id (the SpellTable holds item copies of a bolt under its name).</summary>
    public SpellInfo? Named(string? name) => name is null
        ? null
        : Spells.Values.Where(s => s.School == MagicSchool.WarMagic && string.Equals(s.Name, name, StringComparison.Ordinal)).OrderBy(s => Book.Contains(s.Id) ? 0 : 1).ThenBy(s => s.Power).ThenBy(s => s.Id).FirstOrDefault();
}

/// <summary>One creature kind of the dungeon, as the kit builder reads it.</summary>
/// <param name="Wcid">The kind.</param>
/// <param name="Name">Its name.</param>
/// <param name="Slots">How many slots hold it.</param>
/// <param name="Spell">The spell of her fastest kill (the run's <c>kills.json</c>).</param>
/// <param name="SecondsPerKill">Her mean seconds a kill with it, resisted and fizzled casts counted (the same file).</param>
public sealed record AutoKitKind(uint Wcid, string Name, int Slots, string? Spell, double? SecondsPerKill);

/// <summary>The kills an hour a ground's supplies are sized on.</summary>
/// <param name="KillsPerHour">The kills an hour.</param>
/// <param name="Slots">The slots killed, by kind: each slot counts the same.</param>
/// <param name="Source">Where the figure came from.</param>
public sealed record AutoKitRate(double KillsPerHour, IReadOnlyDictionary<uint, int> Slots, string Source);

/// <summary>The element chosen for a ground's spell plan.</summary>
/// <param name="Element">The element (a key of <see cref="SpellPlan.BoltLineNames"/>), or null when none could be chosen.</param>
/// <param name="Text">The choice and its numbers, or why there is none.</param>
public sealed record AutoKitElement(string? Element, string Text);

/// <summary>What the hunt's casts use of one component an hour.</summary>
/// <param name="Wcid">The component's weenie.</param>
/// <param name="Name">Its name.</param>
/// <param name="MaxStack">The most one stack holds.</param>
/// <param name="SlotsACast">The most slots of it one cast's foci formula has.</param>
/// <param name="SlotsPerHour">The slots of it the hour's casts have: what burns when every slot does.</param>
/// <param name="MeanPerHour">ACE's mean burn of it over the hour's casts.</param>
public sealed record AutoKitUse(uint Wcid, string Name, int MaxStack, int SlotsACast, double SlotsPerHour, double MeanPerHour);

/// <summary>The buff bot's lines against her own book (<see cref="AutoKit.Bot"/>).</summary>
/// <param name="Lines">The lines the bot casts on her.</param>
/// <param name="Hers">Those whose level VII Self spell her book holds and her skill casts at the buff cycle's chance.</param>
/// <param name="Seconds">How long the bot's buffs last on her: the shortest of its spells' durations.</param>
/// <param name="Missing">The lines that are not hers at level VII, by name.</param>
public sealed record AutoKitBot(int Lines, int Hers, double Seconds, IReadOnlyList<string> Missing)
{
    /// <summary>True when she casts on herself at level VII at least <see cref="AutoKit.CutOverShare"/> of the bot's lines.</summary>
    public bool CutOver => Lines > 0 && Hers >= AutoKit.CutOverShare * Lines;
}

/// <summary>The burn of a ground's hunt.</summary>
/// <param name="CastsPerHour">Her bolt casts an hour.</param>
/// <param name="Uses">What they use, by component weenie.</param>
/// <param name="Text">The working, every number with its source.</param>
public sealed record AutoKitBurn(double CastsPerHour, IReadOnlyDictionary<uint, AutoKitUse> Uses, string Text);

/// <summary>
/// The kit facts a generated ground works out for its dungeon (docs/session.md section 217.1, "The kit"): the element of its spell plan, the burn of hunting it, and the Prismatic Taper's line, which is the owner's.
/// Pure: every input is given.
/// </summary>
public static class AutoKit
{
    /// <summary>The Prismatic Tapers under which she goes to town for them, before and after the cut-over: the owner's ruling of 2026-11-27 (docs/autopilot-rules.md, "Tapers").</summary>
    public const int TaperTripUnder = 25;

    /// <summary>The Prismatic Tapers she keeps while she works with the buff bot (the same ruling). <c>TODO(taper-line-player-setting)</c>: the owner means the line to be a setting of the player's.</summary>
    public const int TaperKeepWithBot = 750;

    /// <summary>The Prismatic Tapers she keeps once she buffs herself, after the cut-over (the same ruling; <c>TODO(taper-line-player-setting)</c>). No generated ground carries it yet.</summary>
    public const int TaperKeepSelfBuffed = 1500;

    /// <summary>The share of the bot's lines she must cast on herself at level VII for the cut-over (the same ruling).</summary>
    public const double CutOverShare = 0.75;

    /// <summary>
    /// Her casts a kill beside her bolts, measured in one live run: Qwinnie in the Tusker Armory at levels 62 to 69, 2026-11-26T22:02Z to 2026-11-27T03:52Z, the 14 fights' end lines of
    /// <c>cache/m6/sprint/run-fresh-r3/step3-levelup.log</c>: 935 openers sent, 235 heals, 105 Revitalizes and 131 Stamina to Mana presses over 1,157 kills. One run's figure, used for every dungeon
    /// (<c>TODO(auto-ground-kit-other-casts)</c>); her rebuffs and her casts while travelling are not in it.
    /// </summary>
    public const double LiveOtherCastsPerKill = (935 + 235 + 105 + 131) / 1157.0;

    // ACE's SpellCategory (ACE.Entity/Enum/SpellCategory.cs:122-128 and 248-254 @95ef426d): the missiles are 117 to 123 and the streaks 243 to 249, both in this order.
    private static readonly string[] CategoryElements = ["acid", "bludgeon", "cold", "electric", "fire", "pierce", "slash"];
    private const uint FirstMissileCategory = 117, FirstStreakCategory = 243;

    private static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>The element of a war spell: its bolt line's (<see cref="BoltElement.ElementOfSpell"/>), else its category's when that is a missile's or a streak's; null for any other spell.</summary>
    public static string? ElementOf(SpellInfo spell)
    {
        ArgumentNullException.ThrowIfNull(spell);
        return BoltElement.ElementOfSpell(spell.Id)
            ?? (spell.Category - FirstMissileCategory < (uint)CategoryElements.Length ? CategoryElements[spell.Category - FirstMissileCategory]
                : spell.Category - FirstStreakCategory < (uint)CategoryElements.Length ? CategoryElements[spell.Category - FirstStreakCategory]
                : null);
    }

    /// <summary>True when her book holds a level of the element's bolt line, up to <paramref name="cap"/>, that her War Magic casts at the fight's chance: the fight's own test before it starts on a planned line (<c>FightScenario.StartElement</c>).</summary>
    public static bool Castable(string element, AutoKitHer her, int cap)
    {
        ArgumentNullException.ThrowIfNull(her);
        var ids = WarSpellData.BoltLineIds[element];
        for (var i = Math.Min(Math.Clamp(cap, 1, FightScenario.Levels), ids.Count) - 1; i >= 0; i--)
        {
            if (her.Book.Contains(ids[i]) && her.Spells.TryGetValue(ids[i], out var info) && GearCasts.Chance(her.WarMagic, info.Power) >= BuffOptions.DefaultCastChance)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The element of the plan: the one her fastest kills cast for the largest share of her casting time, each kind counted by its slots times her seconds a kill, among the elements whose bolt line she can cast
    /// (<see cref="Castable"/>). Equal shares go to the copied plan's element, then fire, as the fight's own tie does (<c>CastElement.OnGround</c>). The run holds one spell a kind, her fastest, so no kind's time with
    /// another element is known; at run time the fight changes line target by target (<c>FightScenario.ElementFor</c>), and the plan's family is only the line it starts on.
    /// </summary>
    /// <param name="kinds">The target kinds with the slots the ground hunts.</param>
    /// <param name="her">Her sheet and the spell table.</param>
    /// <param name="copiedFamily">The copied plan's family, which wins a tie.</param>
    /// <param name="cap">The highest level the plan names.</param>
    public static AutoKitElement Element(IReadOnlyList<AutoKitKind> kinds, AutoKitHer her, string? copiedFamily, int cap)
    {
        ArgumentNullException.ThrowIfNull(kinds);
        ArgumentNullException.ThrowIfNull(her);
        var first = copiedFamily is null ? null : BoltElement.ElementOf(copiedFamily);
        var shares = new Dictionary<string, double>(StringComparer.Ordinal);
        var (parts, left, total) = (new List<string>(), new List<string>(), 0.0);
        foreach (var kind in kinds.Where(k => k.Slots > 0))
        {
            if (her.Named(kind.Spell) is not { } spell || ElementOf(spell) is not { } element || kind.SecondsPerKill is not { } seconds || seconds <= 0)
            {
                left.Add($"{kind.Name} ({kind.Spell ?? "no spell"})");
                continue;
            }

            shares[element] = shares.GetValueOrDefault(element) + (kind.Slots * seconds);
            total += kind.Slots * seconds;

            // What the fight itself picks for the kind with a plain caster in her hands: the run's spell counts her own caster, so the two may differ.
            var own = BoltElement.Best(kind.Wcid, id => her.Spells.GetValueOrDefault(id), her.Book.Contains, her.WarMagic, BuffOptions.DefaultCastChance, cap, first) is { } pick && pick.Element != element
                ? $"; with a plain caster the fight's own pick is {pick.SpellName}, {pick.Element} x{N(pick.Resist)} (BoltElement.Best)"
                : string.Empty;
            parts.Add($"{kind.Slots} {kind.Name}: {spell.Name}, {element}, {N(seconds)} s a kill{own}");
        }

        var leftOut = left.Count == 0 ? string.Empty : $"; left out, no element or no seconds a kill: {string.Join(", ", left)}";
        if (total <= 0)
        {
            return new AutoKitElement(null, $"no target kind has a fastest spell with an element and seconds a kill{leftOut}");
        }

        var ranked = shares.OrderByDescending(s => Math.Round(s.Value, 6)).ThenBy(s => s.Key == first ? 0 : s.Key == "fire" ? 1 : 2).ThenBy(s => s.Key, StringComparer.Ordinal).ToArray();
        var shareText = string.Join(", ", ranked.Select(s => $"{s.Key} {N(100 * s.Value / total)}%"));
        var cannot = ranked.TakeWhile(s => !Castable(s.Key, her, cap)).Select(s => s.Key).ToArray();
        if (cannot.Length == ranked.Length)
        {
            return new AutoKitElement(null, $"her book holds no bolt line of {string.Join(", ", cannot)} she casts at {N(BuffOptions.DefaultCastChance)} up to level {cap} on War Magic {her.WarMagic}{leftOut}");
        }

        var chosen = ranked[cannot.Length].Key;
        var skipped = cannot.Length == 0 ? string.Empty : $"; {string.Join(", ", cannot)} passed over: her book holds no level of its bolt line she casts at {N(BuffOptions.DefaultCastChance)} up to level {cap}";
        return new AutoKitElement(chosen,
            $"{SpellPlan.BoltLineNames[chosen]} ({chosen}): the shares of her casting time, each kind's slots times her seconds a kill with its fastest spell: {shareText} ({string.Join("; ", parts)}; fight-sim kills, {her.Source}){skipped}{leftOut}; the run holds one spell a kind, so no kind's time with another element is known; the fight changes line target by target (FightScenario.ElementFor), and this family is the line it starts on");
    }

    /// <summary>
    /// The burn of the hunt: for each kind, its kills an hour (the rate's, split by slots) times her casts a kill (her seconds a kill over the server's seconds for one cast of her fastest spell) times what one cast's
    /// foci formula holds (<see cref="GearKit.FociFormulaCounts"/>) and what ACE burns of it on average (<see cref="GearCasts.FociBurnPerCast"/>). Null with <paramref name="why"/> when a kind's numbers are missing:
    /// a burn that leaves a kind out would size a keep too small.
    /// </summary>
    /// <param name="kinds">The kinds killed, with the slots the rate counts.</param>
    /// <param name="her">Her sheet and the spell table.</param>
    /// <param name="rate">The kills an hour.</param>
    /// <param name="why">Why there is no burn.</param>
    /// <param name="otherCastsPerKill">Her casts a kill beside her bolts (<see cref="LiveOtherCastsPerKill"/>), each counted as a cast of the kind's bolt; 0 for bolts only.</param>
    public static AutoKitBurn? Burn(IReadOnlyList<AutoKitKind> kinds, AutoKitHer her, AutoKitRate rate, out string why, double otherCastsPerKill = 0)
    {
        ArgumentNullException.ThrowIfNull(kinds);
        ArgumentNullException.ThrowIfNull(her);
        ArgumentNullException.ThrowIfNull(rate);
        var slots = kinds.Sum(k => k.Slots);
        var uses = new Dictionary<uint, AutoKitUse>();
        var (parts, casts) = (new List<string>(), 0.0);
        foreach (var kind in kinds.Where(k => k.Slots > 0))
        {
            if (her.Named(kind.Spell) is not { } spell || kind.SecondsPerKill is not { } seconds || seconds <= 0 || her.CastSeconds(spell) is not { } cast || cast <= 0)
            {
                why = $"{kind.Name} ({kind.Wcid}) has no fastest spell, no seconds a kill or no cast time ({kind.Spell ?? "no spell"})";
                return null;
            }

            var kills = rate.KillsPerHour * kind.Slots / slots;
            var perKill = (seconds / cast) + otherCastsPerKill;
            casts += kills * perKill;
            parts.Add($"{kind.Slots} {kind.Name}: {N(kills)} kills an hour x {N(perKill)} casts a kill ({N(seconds)} s a kill over {N(cast)} s a cast of {spell.Name}{(otherCastsPerKill > 0 ? $", and {N(otherCastsPerKill)} other casts" : string.Empty)})");
            foreach (var (component, n) in GearKit.FociFormulaCounts(spell.Formula))
            {
                if (!ComponentWeenies.TryGetByComponent(component, out var weenie))
                {
                    why = $"{spell.Name}'s foci formula names component {component}, which the component map does not hold";
                    return null;
                }

                var had = uses.GetValueOrDefault(weenie.Wcid) ?? new AutoKitUse(weenie.Wcid, weenie.Name, weenie.MaxStack, 0, 0, 0);
                uses[weenie.Wcid] = had with
                {
                    SlotsACast = Math.Max(had.SlotsACast, n),
                    SlotsPerHour = had.SlotsPerHour + (kills * perKill * n),
                    MeanPerHour = had.MeanPerHour + (kills * perKill * GearCasts.FociBurnPerCast(spell, component, her.WarMagic)),
                };
            }
        }

        if (casts <= 0)
        {
            why = "the rate counts no slot of a kind she kills";
            return null;
        }

        why = string.Empty;
        var burned = string.Join("; ", uses.Values.OrderBy(u => u.Wcid).Select(u => $"{u.Name} {N(u.SlotsPerHour)} slots and a mean of {N(u.MeanPerHour)} burned an hour"));
        return new AutoKitBurn(casts, uses,
            $"{N(rate.KillsPerHour)} kills an hour ({rate.Source}), each slot counted the same; {string.Join("; ", parts)} (fight-sim kills; the cast's seconds by CastGesturePlanner over the dats) = {N(casts)} casts an hour on the foci formula (GearKit.FociFormulaCounts; the mean by ACE's Spell.TryBurnComponents, ComponentLoss x CDM x Power / skill a slot, at War Magic {her.WarMagic}): {burned}. {(otherCastsPerKill > 0 ? $"The other casts a kill are her openers, heals, Revitalizes and presses of one live run (AutoKit.LiveOtherCastsPerKill, TODO(auto-ground-kit-other-casts)), each counted as a cast of the kind's bolt; her rebuffs and her casts while travelling are not counted" : $"Bolts only: her openers, heals, drains, presses and rebuffs burn the same tapers and are not counted ({HuntBurnModel.OtherCasts})")}");
    }

    /// <summary>
    /// The buff bot's lines against her book: a line is hers when her book holds its level VII Self spell (the id after the bot's Other spell, <c>BuffBotWire</c>) and her skill of its school as saved casts it at
    /// <paramref name="buffChance"/>. The bot's buffs last the shortest duration of its spells in the SpellTable: ACE lengthens a player's cast only by the caster's spell duration augmentation
    /// (AddEnchantmentResult.cs:96-99 @95ef426d), which is the caller's to add.
    /// </summary>
    /// <param name="her">Her sheet and the spell table.</param>
    /// <param name="lines">The bot's lines (<c>BuffBotWire.Default.Lines</c>).</param>
    /// <param name="buffChance">The buff cycle's chance (<see cref="Ladder.PlanBuffChance"/>).</param>
    public static AutoKitBot? Bot(AutoKitHer her, IReadOnlyList<Lifestone.ServerTools.BuffBotLine> lines, double buffChance)
    {
        ArgumentNullException.ThrowIfNull(her);
        ArgumentNullException.ThrowIfNull(lines);
        var missing = new List<string>();
        var seconds = double.PositiveInfinity;
        foreach (var line in lines)
        {
            if (!her.Spells.TryGetValue(line.SpellId, out var other) || other.Duration <= 0)
            {
                return null;
            }

            seconds = Math.Min(seconds, other.Duration);
            if (!(her.Book.Contains(line.SpellId + 1) && her.Spells.TryGetValue(line.SpellId + 1, out var self) && her.Skills.TryGetValue(self.School, out var skill) && GearCasts.Chance(skill, self.Power) >= buffChance))
            {
                missing.Add(line.Line);
            }
        }

        return lines.Count == 0 ? null : new AutoKitBot(lines.Count, lines.Count - missing.Count, seconds, missing);
    }

    /// <summary>
    /// The Prismatic Taper's line, the owner's own (the ruling of 2026-11-27, docs/autopilot-rules.md, "Tapers"): the keep is <see cref="TaperKeepWithBot"/>, or <see cref="TaperKeepSelfBuffed"/> once she buffs
    /// herself; the trip line is <see cref="TaperTripUnder"/>; the stop line one over the slots a cast needs.
    /// </summary>
    /// <param name="slotsACast">The most Prismatic Tapers one cast's foci formula holds.</param>
    /// <param name="selfBuffed">True for the line after the cut-over.</param>
    public static (int Keep, int TripUnder, int StopUnder) TaperLine(int slotsACast, bool selfBuffed = false) =>
        (selfBuffed ? TaperKeepSelfBuffed : TaperKeepWithBot, TaperTripUnder, Math.Min(TaperTripUnder, slotsACast + 1));
}
