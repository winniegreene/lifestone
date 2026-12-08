using System.Collections.Immutable;
using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Grounds;

/// <summary>Her figures a plate crossing is priced on: her maximum health, her Magic Defense, her resistance by damage type and her health back a second.</summary>
/// <param name="MaxHealth">Her maximum health, buffs in.</param>
/// <param name="MagicDefense">Her Magic Defense, buffs in.</param>
/// <param name="Resistance">ACE's resistance factor on her by damage type, in <see cref="RatingElements"/>' order (<see cref="HerSheet.Resistance"/>).</param>
/// <param name="HealthPerSecond">Her health back a second running (<see cref="HerSheet.HealthRegen"/>: the combat and running stance).</param>
/// <param name="Source">Where the figures come from, for the log.</param>
public sealed record PlateCrossingHer(double MaxHealth, double MagicDefense, ImmutableArray<double> Resistance, double HealthPerSecond, string Source)
{
    /// <summary>Her figures from a sheet (<see cref="HerSheetFile.FromJson"/> or <see cref="HerSheetLive.FromState"/>).</summary>
    /// <param name="sheet">Her sheet.</param>
    /// <param name="source">Where the sheet comes from.</param>
    public static PlateCrossingHer FromSheet(HerSheet sheet, string source)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        return new(sheet.HealthMax, sheet.Defence.Magic ?? 0, sheet.Resistance, sheet.HealthRegen, source);
    }

    /// <summary>
    /// Her figures from her live qualities, read as <see cref="HerSheetLive.FromState"/> reads them: her maximum health, <see cref="DefenceRead.Of"/>'s Magic Defense, her protections and vulnerabilities under her natural
    /// resistance (<see cref="FightLines.ResistanceMod"/>, <see cref="HerSheet.ResistanceOn"/>) and her health regeneration at the running stance (<see cref="VitalsPolicy.Regen"/>).
    /// </summary>
    /// <param name="q">Her qualities.</param>
    public static PlateCrossingHer FromQualities(PlayerQualities q)
    {
        ArgumentNullException.ThrowIfNull(q);
        q.TryGetVitalLevels(MageTemplate.MaxHealth, out _, out var health);
        q.TryGetAttributeLevels(MageTemplate.Strength, out _, out var strength);
        q.TryGetAttributeLevels(MageTemplate.Endurance, out _, out var endurance);
        var natural = HerSheet.NaturalResistance(strength, endurance);
        var resistance = ImmutableArray.CreateBuilder<double>(RatingElements.Count);
        for (var e = 0; e < RatingElements.Count; e++)
        {
            resistance.Add(HerSheet.ResistanceOn(FightLines.ResistanceMod(q.Enchantments, FightLines.ResistanceKey(RatingElements.BitOf(e))), natural));
        }

        var (regen, _, _) = VitalsPolicy.RegenMultipliers(q);
        return new(health, DefenceRead.Of(q).Magic ?? 0, resistance.MoveToImmutable(), VitalsPolicy.Regen(VitalsPolicy.HealthAtOne, VitalsPolicy.CombatStance, regen, strength, endurance), "her live qualities");
    }
}

/// <summary>A plate crossing's price on her (<see cref="PlateCrossingPrice.Judge"/>).</summary>
/// <param name="Plate">The plate's name (<see cref="KeptPlate.Name"/>).</param>
/// <param name="Crosses">True when she may cross it.</param>
/// <param name="WorstDamage">The most a touch takes from her, every spell landing at its most; null when a spell's harm is not known.</param>
/// <param name="Line">The plate, the harm and the verdict, for the log and a refusal.</param>
public sealed record PlateCrossingVerdict(string Plate, bool Crosses, double? WorstDamage, string Line);

/// <summary>
/// What a plate she cannot go round or jump costs her when she walks over it (<c>--plate-crossing=priced</c>; docs/session.md section 217.4, "Plate crossings"). Off by default: every plate is a wall
/// (<see cref="PlateKeepOff"/>).
/// </summary>
public static class PlateCrossingPrice
{
    /// <summary>The option.</summary>
    public const string Option = "--plate-crossing";

    /// <summary>The value that turns the priced crossing on.</summary>
    public const string Priced = "priced";

    /// <summary>The proof's field naming a ground whose walk crosses a priced plate (<see cref="GeneratedGrounds.ProofJson"/>).</summary>
    public const string ProofField = "plate_crossing";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>True when <paramref name="commandLine"/> turns the priced crossing on (<c>--plate-crossing=priced</c>).</summary>
    /// <param name="commandLine">A process's command line.</param>
    public static bool On(IEnumerable<string> commandLine)
    {
        ArgumentNullException.ThrowIfNull(commandLine);
        var on = false;
        foreach (var a in commandLine)
        {
            if (a.StartsWith(Option + "=", StringComparison.Ordinal))
            {
                on = string.Equals(a[(Option.Length + 1)..], Priced, StringComparison.Ordinal);
            }
        }

        return on;
    }

    /// <summary>
    /// The price of walking over <paramref name="plate"/> on her. Every spell a touch casts (<see cref="GroundPlates.Spells"/>) is read from the server's spell table (<see cref="WarProjectileRows"/>: ACE's MinDamage and
    /// MaxDamage); a spell that is no single damage projectile there is not priced and the plate stays a wall. The worst touch is every spell landing (the resist roll taken as failed) at its MaxDamage with ACE's PvE critical
    /// (<see cref="RouteTraps.CritBound"/>, SpellProjectile.CalculateDamage: a trap has no weapon, so the default critical chance and multiplier), times her resistance to its damage type
    /// (<c>Creature.GetResistanceMod</c>); her shield's absorb and her damage resist rating, both at most 1, are left out on the safe side. The chance each lands is ACE's <c>MagicDefenseCheck</c> of the caster's ItemSpellcraft
    /// against her Magic Defense (<see cref="RouteTraps.Lands"/>), reported only. She crosses when the worst touch stays under <paramref name="cutoffShare"/> of her maximum health, or when it is under her whole health and her
    /// health back while she runs makes it good again within the trap's ResetInterval.
    /// </summary>
    /// <param name="plate">The plate's name.</param>
    /// <param name="plates">The ground's plates section.</param>
    /// <param name="her">Her figures.</param>
    /// <param name="cutoffShare">The trivial cutoff as a share of her maximum health (<see cref="Trivial.DefaultShare"/>: M6 D146 ruling 1, docs/autopilot-rules.md).</param>
    public static PlateCrossingVerdict Judge(string plate, GroundPlates plates, PlateCrossingHer her, double cutoffShare)
    {
        ArgumentNullException.ThrowIfNull(plate);
        ArgumentNullException.ThrowIfNull(plates);
        ArgumentNullException.ThrowIfNull(her);
        if (plates.Spells.Count == 0)
        {
            return new(plate, true, 0, $"{plate} ('{plates.Name}', wcid {plates.Wcid}) casts no spell on her: no harm; crossed");
        }

        var worst = 0.0;
        var parts = new List<string>();
        float? reset = null;
        foreach (var spell in plates.Spells)
        {
            if (!WarProjectileRows.TryGet(spell.Id, out var row))
            {
                return new(plate, false, null, $"{plate} ('{plates.Name}') casts {spell.Name} {spell.Id}: TODO(plate-crossing-kind): it is no single damage projectile of the server's spell table (WarProjectileRows), so its harm is not priced: a wall");
            }

            var resist = row.Element >= 0 ? her.Resistance[row.Element] : 1.0;
            var most = row.MaxDamage * RouteTraps.CritBound * resist;
            worst += most;
            var lands = spell.Spellcraft is { } sc
                ? string.Create(Inv, $"it lands {RouteTraps.Lands(sc, (int)Math.Round(her.MagicDefense), resistable: true):P1} of the time (ItemSpellcraft {sc} against her Magic Defense {her.MagicDefense:0}, ACE MagicDefenseCheck)")
                : "its caster's ItemSpellcraft is not in the plates section";
            parts.Add(string.Create(Inv, $"{spell.Name} {spell.Id}: {row.MinDamage} to {row.MaxDamage} {RatingElements.Names[Math.Max(0, row.Element)]} (WarProjectileRows), at most {most:0} on her (MaxDamage x {RouteTraps.CritBound} with a critical, x her resistance {resist:0.###}); {lands}"));
            reset = spell.ResetSeconds is { } r ? Math.Min(reset ?? r, r) : reset;
        }

        var share = her.MaxHealth > 0 ? worst / her.MaxHealth : double.PositiveInfinity;
        var refill = her.HealthPerSecond > 0 ? worst / her.HealthPerSecond : double.PositiveInfinity;
        var small = share < cutoffShare;
        var healed = worst < her.MaxHealth && reset is { } every && refill <= every;
        var verdict = small
            ? string.Create(Inv, $"under the trivial cutoff of {cutoffShare:P0}: crossed")
            : healed
                ? string.Create(Inv, $"over the trivial cutoff of {cutoffShare:P0}, and her {her.HealthPerSecond:0.00} health a second running makes it good in {refill:0} s, within the trap's ResetInterval of {reset:0} s: crossed")
                : string.Create(Inv, $"over the trivial cutoff of {cutoffShare:P0}, and {(reset is null ? "no ResetInterval is in the plates section" : worst >= her.MaxHealth ? "it is her whole health" : $"her {her.HealthPerSecond:0.00} health a second running takes {refill:0} s to make it good, past the trap's ResetInterval of {reset:0} s")}: a wall");
        return new(plate, small || healed, worst, string.Create(Inv, $"{plate} ('{plates.Name}', wcid {plates.Wcid}): a touch takes at most {worst:0} of her {her.MaxHealth:0} health ({share:P1}; {string.Join("; ", parts)}; {her.Source}); {verdict}"));
    }

    /// <summary>The verdict on each of <paramref name="kept"/> (<see cref="Judge"/>).</summary>
    /// <param name="kept">The room graph's plates (<see cref="HuntingGround.KeptPlatesOf"/>).</param>
    /// <param name="plates">The ground's plates section.</param>
    /// <param name="her">Her figures.</param>
    /// <param name="cutoffShare">The trivial cutoff.</param>
    public static IReadOnlyList<PlateCrossingVerdict> Price(IReadOnlyList<KeptPlate> kept, GroundPlates plates, PlateCrossingHer her, double cutoffShare)
    {
        ArgumentNullException.ThrowIfNull(kept);
        return [.. kept.Select(p => Judge(p.Name, plates, her, cutoffShare))];
    }

    /// <summary>
    /// Prices <paramref name="ground"/>'s plates on her live qualities and gives <paramref name="graph"/> the crossings she may take, under <c>--plate-crossing=priced</c> (the session's <see cref="WalkAwareness.PlateCrossing"/>);
    /// with the option off, or a ground without plates, the graph keeps every wall. Each verdict is logged when it is new or has changed (her buffs and her health move the price). Called by the live walks at each leg.
    /// </summary>
    /// <param name="graph">The ground's room graph.</param>
    /// <param name="ground">The ground.</param>
    /// <param name="session">The session (the option and her qualities).</param>
    /// <param name="log">Where the verdicts are logged.</param>
    /// <param name="logged">The verdict lines logged so far for this walk; updated.</param>
    public static void Apply(RoomGraph graph, HuntingGround ground, IGameSessionView session, ILogSink log, ISet<string> logged)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(logged);
        if (ground.Plates is not { } plates || graph.PlateList.Count == 0 || session.State.Objects.WalkAwareness.PlateCrossing != PlateCrossingMode.Priced)
        {
            graph.PlateCrossings = new Dictionary<string, string>(StringComparer.Ordinal);
            return;
        }

        var q = session.State.Self.Qualities;
        if (!q.IsKnown)
        {
            graph.PlateCrossings = new Dictionary<string, string>(StringComparer.Ordinal);
            if (logged.Add("unknown"))
            {
                log.Warn(LogCategory, "plate crossing: her qualities have not arrived, so no plate is priced and every plate stays a wall (--plate-crossing=priced)", new LogField("ground", ground.Key));
            }

            return;
        }

        var verdicts = Price(graph.PlateList, plates, PlateCrossingHer.FromQualities(q), Trivial.DefaultShare);
        foreach (var v in verdicts)
        {
            if (logged.Add(v.Line))
            {
                log.Info(LogCategory, "plate crossing priced (--plate-crossing=priced)", new LogField("ground", ground.Key), new LogField("plate", v.Plate), new LogField("crosses", v.Crosses), new LogField("worst", v.WorstDamage), new LogField("price", v.Line));
            }
        }

        graph.PlateCrossings = Crossings(verdicts);
    }

    private const string LogCategory = "fight";

    /// <summary>The crossings the room graph may take (<see cref="RoomGraph.PlateCrossings"/>): each plate she may cross and its price line.</summary>
    /// <param name="verdicts">The verdicts.</param>
    public static IReadOnlyDictionary<string, string> Crossings(IEnumerable<PlateCrossingVerdict> verdicts)
    {
        ArgumentNullException.ThrowIfNull(verdicts);
        return verdicts.Where(v => v.Crosses).ToDictionary(v => v.Plate, v => v.Line, StringComparer.Ordinal);
    }
}
