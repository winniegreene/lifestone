using System.Globalization;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Quartermaster;

/// <summary>One outfit's score on a ground: her experience an hour wearing it, all in with her heals, and whether she survives the ground's pack in it.</summary>
/// <param name="XpPerHour">The experience an hour; 0 when she cannot earn there in it.</param>
/// <param name="Survives">True when at most <see cref="GroundPickRule.DeathBar"/> of the fights are not won.</param>
/// <param name="Death">The share of fights not won (dead, or out of mana); 1 when the score could not read one.</param>
/// <param name="Why">The reason line with the numbers.</param>
public sealed record OutfitVerdict(double XpPerHour, bool Survives, double Death, string Why)
{
    /// <summary>
    /// The health she loses in one fight at the ground's reference pack, in health points, before her heals (<see cref="GroupRating.HealthLost"/>): the fast score's, which the exact score carries from the same outfit's fast
    /// score (<see cref="OutfitSearchJob.RunExact"/>). NaN where it is not read.
    /// </summary>
    public double HealthLost { get; init; } = double.NaN;

    internal GearValue? Gear { get; init; }

    /// <summary>The verdict as a log fragment.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"xp_h={XpPerHour:0} survives={(Survives ? "yes" : "no")} death={Death * 100:0.##}% health_lost_a_fight={(double.IsFinite(HealthLost) ? HealthLost.ToString("0", CultureInfo.InvariantCulture) : "n/a")}{(Gear is { } value ? " " + value : string.Empty)}");
}

/// <summary>
/// The health key of the outfit order (<c>--outfit-armour=on</c>; docs/rating.md, "An outfit's score"): where both outfits survive and their experience an hour is within <see cref="Margin"/> of each other, the one that loses at
/// least <see cref="Cut"/> less health a fight at the ground's reference pack is the better.
/// </summary>
/// <param name="Margin">The swap margin, in percent of the hour (<see cref="LadderWearScore.SwapMargin"/>): two rates this close are a tie on the hour.</param>
public sealed record OutfitHealthTie(double Margin)
{
    /// <summary>
    /// The least cut in the health lost a fight, in percent of the larger of the two, that breaks a tie on the hour. A policy figure, not a game fact: the owner's ruling that she leaves the robe for a found set as soon as
    /// that is a measurable improvement (docs/autopilot-rules.md, "Gear and supplies").
    /// </summary>
    public const double Cut = 5;
}

/// <summary>A ground's reference pack: the kinds and counts on her at once at its best ranked spot (docs/rating.md, "An outfit's score").</summary>
/// <param name="Ground">The ground's key.</param>
/// <param name="Kinds">Each kind with how many of it.</param>
/// <param name="Why">Where the pack came from.</param>
public sealed record OutfitPack(string Ground, IReadOnlyList<(CreatureCapabilities Kind, int Count)> Kinds, string Why)
{
    /// <summary>The seconds a kill the spot leaves her idle, after which the spot ranking judged its packs (<see cref="MapSpot.IdleSeconds"/>); 0: at the pull's lines.</summary>
    public double IdleSeconds { get; init; }

    /// <summary>True for a lone creature in place of a spot's pack (<see cref="OutfitScore.Lone"/>): the ground has no exact score then.</summary>
    public bool IsLone { get; init; }

    /// <summary>The pack's members rated on <paramref name="her"/>.</summary>
    /// <param name="her">Her sheet in the outfit.</param>
    /// <param name="times">The dats' attack times.</param>
    /// <param name="paces">The dats' paces.</param>
    public GroupMember[] Members(HerSheet her, CreatureAttackTimes times, CreaturePaces paces)
    {
        ArgumentNullException.ThrowIfNull(her);
        var members = new GroupMember[Kinds.Count];
        for (var i = 0; i < Kinds.Count; i++)
        {
            members[i] = GroupMember.Of(her, Kinds[i].Kind, times, paces, Kinds[i].Count);
        }

        return members;
    }

    /// <summary>The pack as the log prints it.</summary>
    public override string ToString() => string.Join(" + ", Kinds.Select(k => string.Create(CultureInfo.InvariantCulture, $"{k.Count} {k.Kind.Identity.Name}")));
}

/// <summary>
/// The one score of an outfit (docs/rating.md, "An outfit's score"): her experience an hour on the ground she goes to, all in with her heals, with a survival floor. An outfit qualifies when at most
/// <see cref="GroundPickRule.DeathBar"/> of the fights at the ground's pack size are not won; among those that qualify the higher rate wins; with none qualifying, the lower share not won wins. No new fight formula: the
/// rating's own (<see cref="GroupRating"/>, <see cref="RatedSpotHer"/>, <see cref="GroundPickRule.Rate"/>) on the outfit's sheet (<see cref="OutfitSheet"/>).
/// </summary>
public static class OutfitScore
{
    /// <summary>Seconds in an hour.</summary>
    private const double Hour = 3600.0;

    /// <summary>
    /// The exact score: the ground's map ranked on <paramref name="her"/> as the rating ranks it (<see cref="RatedSpotHer.Of"/> over the map's kinds at <see cref="GroundPickRule.DeathBar"/>, then <see cref="GroundPickRule.Rate"/>).
    /// One spot ranking: seconds of work, never on the game thread.
    /// </summary>
    /// <param name="her">Her sheet in the outfit.</param>
    /// <param name="body">Her name, level, legs and range skill.</param>
    /// <param name="ground">The ground.</param>
    /// <param name="map">Its map.</param>
    /// <param name="tables">The rating's tables.</param>
    public static OutfitVerdict Exact(HerSheet her, RatedBody body, HuntingGround ground, GroundMapRead map, RatingTables tables)
    {
        ArgumentNullException.ThrowIfNull(her);
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(tables);
        if (map.Map is null)
        {
            return new OutfitVerdict(0, false, 1, "no map of " + ground.Key + ": " + map.Line);
        }

        var spotHer = SpotHerOn(her, body, map.Map, tables);
        var rated = GroundPickRule.Rate(ground, map, spotHer, generated: false);
        var xp = rated.XpPerHour ?? 0;
        return rated.Survives
            ? new OutfitVerdict(xp, true, 0, string.Create(CultureInfo.InvariantCulture, $"exact on {ground.Key}: {xp:0} xp an hour, {rated.Why}"))
            : new OutfitVerdict(0, false, 1, $"exact on {ground.Key}: the ranking scores no spot or round she survives ({rated.Why}); {ExactDeathTodo}");
    }

    /// <summary>The exact score reads no death figure where she survives nothing: the spot ranking scores only the packs she survives.</summary>
    public const string ExactDeathTodo = "TODO(outfit-exact-death): the exact score reads no death figure where she survives no spot; it counts as 1";

    /// <summary>
    /// The fast score on a pack (<see cref="GroupRating.Of"/>): the pack's experience over the seconds it costs her all in. Those are the fight's seconds, her heal casts inside it at her heal's seconds, then the mana it leaves
    /// owing at her rest's mana a second (<see cref="HerSheet.RestManaPerSecond"/>), and the health it leaves missing at her heal's rate and its mana, as the spot ranking's rest (<see cref="SpotKill.RestSeconds"/>) and the simulator's
    /// all in count them. The floor is the fight won with its death figure at or under <see cref="GroundPickRule.DeathBar"/>. Allocates nothing beyond the reason line; it orders candidates and never decides a swap alone.
    /// </summary>
    /// <param name="her">Her sheet in the outfit.</param>
    /// <param name="pack">The pack, rated on that sheet.</param>
    /// <param name="start">Her vitals at the pull.</param>
    public static OutfitVerdict Fast(HerSheet her, ReadOnlySpan<GroupMember> pack, FightStart start)
    {
        ArgumentNullException.ThrowIfNull(her);
        var g = GroupRating.Of(her, pack, start, GroundPickRule.DeathBar);
        var death = RatedSpotHer.Death(in g, GroundPickRule.DeathBar);
        var survives = g.Won && death <= GroundPickRule.DeathBar;
        var xp = 0.0;
        foreach (var m in pack)
        {
            xp += Math.Max(0, m.Count) * (m.Rating.Rated ? m.Rating.Best.XpPerKill : 0);
        }

        var his = her.Swing;
        var (takes, spread) = g.Seconds > 0 && double.IsFinite(g.Seconds) ? (g.HealthLost / g.Seconds, g.HealthLostVariance / g.Seconds) : (0, 0);
        var heal = his?.HealAgainst(takes, spread, 0, her.HealthMax) ?? her.Heal;
        var fight = g.Seconds + (g.HealCasts * (heal.CastSeconds + her.LoopSeconds));
        var healed = g.HealCasts * heal.Heal * heal.CastChance;
        var missing = Math.Max(0, g.HealthLost - healed);
        var owed = Math.Max(0, start.Mana - g.ManaLeft) + (g.HealCasts * heal.Mana) + (missing * (double.IsFinite(heal.ManaPerHealth) ? heal.ManaPerHealth : 0));
        var rest = her.RestManaPerSecond > 0 ? owed / her.RestManaPerSecond : owed > 0 ? double.PositiveInfinity : 0;
        rest += missing > 0 ? (heal.PerSecond > 0 ? missing / heal.PerSecond : double.PositiveInfinity) : 0;
        if (his?.RestRates(her, takes, spread, 0) is { } back)
        {
            // one who swings owes his stamina; what his kits take of it is in what the fight leaves (SwingFight.Healed)
            owed = Math.Max(0, (Math.Clamp(start.StaminaShare, 0, 1) * her.StaminaMax) - g.StaminaLeft);
            rest = (owed > 0 ? owed / back.StaminaPerSecond : 0) + (missing > 0 ? missing / back.HealthPerSecond : 0);
        }

        var seconds = fight + rest;
        var rate = g.Won && seconds > 0 && double.IsFinite(seconds) ? xp / seconds * Hour : 0;
        return new OutfitVerdict(rate, survives, death, string.Create(CultureInfo.InvariantCulture, $"fast: {g.Verdict} ({g.Reason}), {fight:0.#} s of fight with {g.HealCasts:0.##} heals, {rest:0.#} s of rest for {owed:0} {(his is null ? "mana" : "stamina")} and {missing:0} health, {xp:0} xp: {rate:0} xp an hour; not won in {death * 100:0.##}% of fights against the bar {GroundPickRule.DeathBar * 100:0}%"))
        {
            HealthLost = g.HealthLost,
        };
    }

    /// <summary>The fast score of <paramref name="pack"/> on <paramref name="her"/> from full bars, the members rated on her sheet.</summary>
    /// <param name="her">Her sheet in the outfit.</param>
    /// <param name="pack">The ground's reference pack.</param>
    /// <param name="times">The dats' attack times.</param>
    /// <param name="paces">The dats' paces.</param>
    public static OutfitVerdict Fast(HerSheet her, OutfitPack pack, CreatureAttackTimes times, CreaturePaces paces)
    {
        ArgumentNullException.ThrowIfNull(her);
        ArgumentNullException.ThrowIfNull(pack);
        // the pack fought as the spot ranking judged it at that spot, so the floor is the exact score's: each kind rated for this fight (RatedSpotHer.ForFight), her bars at the pull's lines and what the spot's idle
        // seconds a kill give her above them, whole seconds as the ranking cuts them (RatedPacks.AfterIdle)
        var members = pack.Members(her, times, paces);
        RatedSpotHer.ForFight(her, members, times, paces);
        return Fast(her, members, SessionStart.AfterIdle(her, members, RatedSpotHer.RetreatShare, Math.Floor(Math.Max(0, pack.IdleSeconds))));
    }

    /// <summary>
    /// Orders two verdicts, the better last: the one that survives first; then, with <paramref name="tie"/>, where both survive with rates within its margin, the one that loses at least <see cref="OutfitHealthTie.Cut"/> less
    /// health a fight; then the higher rate; when neither survives, the lower death figure.
    /// </summary>
    /// <param name="a">One verdict.</param>
    /// <param name="b">The other.</param>
    /// <param name="tie">The health key (<c>--outfit-armour=on</c>), or null: the order without it.</param>
    public static int Compare(OutfitVerdict a, OutfitVerdict b, OutfitHealthTie? tie = null)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        if (a.Survives != b.Survives)
        {
            return a.Survives ? 1 : -1;
        }

        if (a.Survives && a.Gear.HasValue && b.Gear.HasValue)
        {
            return Math.Sign(Gain(b, a, tie));
        }

        var cut = HealthCut(b, a, tie);
        if (cut != 0)
        {
            return cut > 0 ? 1 : -1;
        }

        return a.Survives ? a.XpPerHour.CompareTo(b.XpPerHour) : b.Death.CompareTo(a.Death);
    }

    /// <summary>
    /// One outfit's all-around verdict from its verdicts on several grounds (docs/rating.md, "Outdoors: the all-around outfit"): it survives only when it survives on each; its rate is the geometric mean of the rates, so a
    /// change counts alike on every ground whatever that ground's hour earns; its death figure is the worst of them; its health lost a fight the sum of them.
    /// </summary>
    /// <param name="each">Each ground's key and the outfit's verdict there; at least one.</param>
    public static OutfitVerdict AllAround(IReadOnlyList<(string Ground, OutfitVerdict Verdict)> each)
    {
        ArgumentNullException.ThrowIfNull(each);
        if (each.Count == 0)
        {
            throw new ArgumentException("the all-around verdict needs one ground's verdict at least", nameof(each));
        }

        var survives = each.All(e => e.Verdict.Survives);
        var death = each.Max(e => e.Verdict.Death);
        var rate = each.Any(e => !(e.Verdict.XpPerHour > 0)) ? 0 : Math.Exp(each.Average(e => Math.Log(e.Verdict.XpPerHour)));
        // the health key compares two outfits on the same grounds, so the sum of each ground's health lost a fight orders them as the grounds' own figures do; n/a where a ground has none
        var health = each.All(e => double.IsFinite(e.Verdict.HealthLost)) ? each.Sum(e => e.Verdict.HealthLost) : double.NaN;
        return new OutfitVerdict(rate, survives, death, string.Create(CultureInfo.InvariantCulture, $"all-around over {each.Count} ground(s): {rate:0} xp an hour, the geometric mean; {string.Join("; ", each.Select(e => e.Ground + ": " + e.Verdict))}")) { HealthLost = health };
    }

    /// <summary>
    /// The gain of <paramref name="after"/> over <paramref name="before"/>, in the order of <see cref="Compare"/>: an outfit that survives over one that does not is a gain of 100, the reverse a loss of 100; where the health key
    /// decides (<see cref="ByHealth"/>), the cut in the health lost a fight, in percent of the larger; else the gain in percent of the hour; when neither survives, the cut in the death figure, in percent of the one before.
    /// </summary>
    /// <param name="before">The verdict on what she wears.</param>
    /// <param name="after">The verdict on the outfit.</param>
    /// <param name="tie">The health key (<c>--outfit-armour=on</c>), or null: the gain without it.</param>
    public static double Gain(OutfitVerdict before, OutfitVerdict after, OutfitHealthTie? tie = null)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        if (before.Survives != after.Survives)
        {
            return after.Survives ? 100 : -100;
        }

        if (!after.Survives)
        {
            return before.Death > 0 ? (before.Death - after.Death) / before.Death * 100 : 0;
        }

        if (before.Gear is { } worn && after.Gear is { } candidate)
        {
            // Log ratios keep the comparison independent of the ground's XP scale and the direction of the swap.
            var rate = RateWeight * LogChange(before.XpPerHour, after.XpPerHour);
            var health = tie is null ? 0 : 2 * LogChange(after.HealthLost, before.HealthLost);
            return Math.Round(candidate.Total - worn.Total + rate + health, 6);
        }

        var cut = HealthCut(before, after, tie);
        if (cut != 0)
        {
            return cut;
        }

        return before.XpPerHour > 0 ? ((after.XpPerHour / before.XpPerHour) - 1) * 100 : after.XpPerHour > 0 ? 100 : 0;
    }

    private const double RateWeight = 10;

    // LoreSpend compares a gear upgrade with spending the same XP on training instead.
    internal static double PointsForRateGain(double percent) => RateWeight * LogChange(100, 100 + percent);

    private static double LogChange(double from, double to) =>
        double.IsFinite(from) && double.IsFinite(to) ? Math.Log(Math.Max(1, to)) - Math.Log(Math.Max(1, from)) : 0;

    /// <summary>True when the health key decides between the two (<see cref="Compare"/>, <see cref="Gain"/>), so the gain is in percent of the health lost a fight and not of the hour.</summary>
    /// <param name="before">The verdict on what she wears.</param>
    /// <param name="after">The verdict on the outfit.</param>
    /// <param name="tie">The health key, or null.</param>
    public static bool ByHealth(OutfitVerdict before, OutfitVerdict after, OutfitHealthTie? tie)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        return before.Gear is null && before.Survives == after.Survives && HealthCut(before, after, tie) != 0;
    }

    /// <summary>
    /// The cut in the health lost a fight from <paramref name="before"/> to <paramref name="after"/>, in percent of the larger (negative when it grows), where the health key decides: both survive, both figures are read, the rates
    /// are within the tie's margin of the higher, and the cut is at least <see cref="OutfitHealthTie.Cut"/>. 0 otherwise. Symmetric: swapping the two flips the sign.
    /// </summary>
    private static double HealthCut(OutfitVerdict before, OutfitVerdict after, OutfitHealthTie? tie)
    {
        if (tie is null || !before.Survives || !after.Survives || !double.IsFinite(before.HealthLost) || !double.IsFinite(after.HealthLost))
        {
            return 0;
        }

        var high = Math.Max(before.XpPerHour, after.XpPerHour);
        var most = Math.Max(before.HealthLost, after.HealthLost);
        if (Math.Abs(before.XpPerHour - after.XpPerHour) > tie.Margin / 100 * high || most <= 0)
        {
            return 0;
        }

        var cut = (before.HealthLost - after.HealthLost) / most * 100;
        return Math.Abs(cut) >= OutfitHealthTie.Cut ? cut : 0;
    }

    /// <summary>
    /// A ground's reference pack: the kinds and counts of the pack the ranking judges where she stands at its best ranked spot on <paramref name="her"/> (<see cref="SpotRanking.StandingPack"/>: the ones that notice her and reach her; the spot's hits, one of each, when none does), worked out once a ground a visit.
    /// Where the ranking scores no spot: <see cref="Lone"/>.
    /// </summary>
    /// <param name="her">Her sheet as she stands.</param>
    /// <param name="body">Her name, level, legs and range skill.</param>
    /// <param name="ground">The ground.</param>
    /// <param name="map">Its map.</param>
    /// <param name="tables">The rating's tables.</param>
    public static OutfitPack? Pack(HerSheet her, RatedBody body, HuntingGround ground, GroundMapRead map, RatingTables tables)
    {
        ArgumentNullException.ThrowIfNull(her);
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(tables);
        return (map.Map is null ? null : Pack(SpotHerOn(her, body, map.Map, tables), ground.Key, map.Map)) ?? Lone(her, ground, tables.Times, tables.Paces);
    }

    /// <summary>
    /// The pack that judges the gear of one who swings where the ranking scores no spot for him: one creature alone, the one he does best against of the ground's own targets, or of every ground's when he survives none of those.
    /// Null for one who casts, and for one who survives none at all.
    /// </summary>
    internal static OutfitPack? Lone(HerSheet her, HuntingGround ground, CreatureAttackTimes times, CreaturePaces paces)
    {
        ArgumentNullException.ThrowIfNull(her);
        ArgumentNullException.ThrowIfNull(ground);
        if (her.Swing is null)
        {
            return null;
        }

        (OutfitPack Pack, OutfitVerdict Verdict)? best = null;
        foreach (var targets in (IEnumerable<uint>[])[ground.TargetWcids(), GroundCatalog.All.SelectMany(g => g.TargetWcids())])
        {
            foreach (var kind in targets.Distinct().Order().Select(Bestiary.Find).OfType<CreatureCapabilities>())
            {
                var pack = new OutfitPack(ground.Key, [(kind, 1)], $"{ground.Key} has no spot he survives: one {kind.Identity.Name} alone, the creature he does best against") { IsLone = true };
                var verdict = Fast(her, pack, times, paces);
                best = verdict.Survives && (best is not { } b || Compare(verdict, b.Verdict) > 0) ? (pack, verdict) : best;
            }

            if (best is not null)
            {
                break;
            }
        }

        return best?.Pack;
    }

    /// <summary>The reference pack of <paramref name="ground"/>'s map as ranked for <paramref name="spotHer"/>.</summary>
    /// <param name="spotHer">Her numbers by kind, as the ranking reads them.</param>
    /// <param name="ground">The ground's key.</param>
    /// <param name="map">Its map.</param>
    internal static OutfitPack? Pack(SpotHer spotHer, string ground, DungeonMap map)
    {
        var spot = SpotRanking.Rank(map, spotHer, 1, null, out _).BestSpots.FirstOrDefault();
        if (spot is null)
        {
            return null;
        }

        var slots = map.Slots.ToDictionary(s => s.Id);
        var standing = SpotRanking.StandingPack(map, spotHer, spot);
        var reach = standing.Count > 0;
        var counts = new SortedDictionary<uint, int>();
        foreach (var id in reach ? standing : spot.Hits.Distinct())
        {
            if (slots.TryGetValue(id, out var slot) && spotHer.Kills.TryGetValue(slot.Wcid, out var kill) && kill.Attackable)
            {
                counts[slot.Wcid] = reach ? counts.GetValueOrDefault(slot.Wcid) + 1 : 1;
            }
        }

        var kinds = counts.Select(c => (Kind: Bestiary.Find(c.Key), Count: c.Value)).Where(k => k.Kind is not null).Select(k => (k.Kind!, k.Count)).ToList();
        return kinds.Count == 0 ? null : new OutfitPack(ground, kinds, string.Create(CultureInfo.InvariantCulture, $"the best spot of {ground} on her sheet ({spot.XpPerHour:0} xp an hour, cell 0x{spot.Cell:X8}): the {(reach ? $"{standing.Count} that reach her there of the {spot.Wakes.Count} that notice her" : "slots in line, one of each")}, judged after {spot.IdleSeconds:0} s idle a kill")) { IdleSeconds = spot.IdleSeconds };
    }

    private static SpotHer SpotHerOn(HerSheet her, RatedBody body, DungeonMap map, RatingTables tables) =>
        RatedSpotHer.Of(her, body, map.Slots.Select(s => s.Wcid).Distinct().Order(), tables.Times, tables.Paces, tables.Tables, GroundPickRule.DeathBar, new RatedSpotOptions { DeathAnimSeconds = tables.DeathAnimSeconds }) with { Pace = SpotPace.MeasuredLive };
}

/// <summary>What a gear judge does with its new verdict (<c>--outfit-score</c>, <c>--outfit-search</c>, <c>--gear-keep</c>; docs/rating.md, "An outfit's score").</summary>
public enum GearJudgeMode
{
    /// <summary>The judge is not asked: the play before it.</summary>
    Off,

    /// <summary>The new verdict is written beside the old one, and the old one is acted on.</summary>
    Report,

    /// <summary>The new verdict is acted on.</summary>
    On,
}

/// <summary>
/// What the wear judges read to rank by the outfit score (<see cref="Mage.GearContext.Outfit"/>): the sheet of an outfit, the fast score on the ground's reference pack, and the exact score when it may run.
/// </summary>
/// <param name="Mode">Report or on.</param>
/// <param name="Ground">The ground's key, for the log.</param>
/// <param name="SheetOf">Her sheet wearing an outfit (every piece on her), with her Arcane Lore at the given figure (<see cref="OutfitSheet.With(HerFrame, HerTables, IReadOnlyList{Mage.WornPiece}, int?)"/>).</param>
/// <param name="Fast">The fast score of a sheet on the ground's reference pack (<see cref="OutfitScore.Fast(HerSheet, OutfitPack, CreatureAttackTimes, CreaturePaces)"/>).</param>
public sealed record OutfitTerms(GearJudgeMode Mode, string Ground, Func<IReadOnlyList<Mage.WornPiece>, int?, HerSheet> SheetOf, Func<HerSheet, OutfitVerdict> Fast)
{
    /// <summary>The exact score of a sheet on the ground (<see cref="OutfitScore.Exact"/>), or null where it may not run: one spot ranking is seconds of work, so the set judge takes the fast score then (<see cref="ExactOffTodo"/>).</summary>
    public Func<HerSheet, OutfitVerdict>? Exact { get; init; }

    /// <summary>The sheet of <see cref="SheetOf"/> read from a frame of her state (<see cref="HerFrame"/>), or null where <see cref="SheetOf"/> reads no live state.</summary>
    public Func<HerFrame, Func<IReadOnlyList<Mage.WornPiece>, int?, HerSheet>>? SheetOver { get; init; }

    /// <summary>
    /// What <see cref="Fast"/> reads besides the sheet, as one object (the ground's reference pack and the rating's tables), or null: two terms with the same key score a sheet alike, so a sheet scored at one
    /// visit is not scored again at the next while the key holds (<see cref="OutfitFastMemo"/>). Null: the scores are kept for one search.
    /// </summary>
    public object? FastKey { get; init; }

    internal GearRating? Gear { get; init; }

    /// <summary>True when the fast score stands on a lone creature, so no exact score follows it (<see cref="OutfitPack.IsLone"/>).</summary>
    internal bool Lone { get; init; }

    internal OutfitHealthTie? HealthTie { get; init; }

    /// <summary>True when a free place takes only a piece that gains: the fight prices every line the wearer has a use for, so a piece that changes nothing is no use to him.</summary>
    internal bool FillsOnGain { get; init; }

    internal string Unit => Gear is null ? "% of the hour" : "equipment points";

    internal OutfitVerdict Evaluate(IReadOnlyList<Mage.WornPiece> pieces, int? lore, out HerSheet sheet, OutfitFastMemo? memo = null, bool exact = false)
    {
        sheet = SheetOf(pieces, lore);
        var fight = memo?.Fast(this, sheet) ?? Fast(sheet);
        if (exact && Exact is not null)
        {
            fight = Exact(sheet) with { HealthLost = fight.HealthLost };
        }

        // Two outfits can make the same combat sheet and differ in workmanship or convenience spells.
        return Gear is null ? fight : fight with { Gear = Gear.Of(pieces, lore) };
    }

    /// <summary>These terms with their sheets read from <paramref name="frame"/>: on a frozen frame, they read nothing the game thread changes.</summary>
    /// <param name="frame">Her state.</param>
    public OutfitTerms Over(HerFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return this with { SheetOf = SheetOver?.Invoke(frame) ?? SheetOf, Gear = Gear?.Over(frame) };
    }

    /// <summary>Why a set is judged on the reference pack and not on the whole ground.</summary>
    public const string ExactOffTodo = "TODO(outfit-exact-off-thread): the exact score is a spot ranking, too slow for the game thread; the set judge takes the reference pack's fast score until the outfit search runs the exact one on the thinking thread";
}
