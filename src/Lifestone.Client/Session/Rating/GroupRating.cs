using System.Buffers;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Rating;

/// <summary>What a fight against a group comes to.</summary>
public enum FightVerdict
{
    /// <summary>Its damage over the fight's seconds stays under the trivial cutoff (<see cref="Trivial"/>).</summary>
    Trivial,

    /// <summary>She wins without a heal: the chance her loss reaches her retreat line is at or under the bar.</summary>
    WinClean,

    /// <summary>She wins with the heals her mana pays.</summary>
    WinWithHeals,

    /// <summary>She does not win it.</summary>
    Lose,
}

/// <summary>So many creatures of one kind in a group, each rated alone.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Count">How many of the kind.</param>
/// <param name="Rating">Her bolts on one (<see cref="KindRating"/>).</param>
/// <param name="Incoming">One's damage on her (<see cref="Rating.Incoming.Of(HerSheet, CreatureCapabilities, CreatureAttackTimes, CreaturePaces, FightExposure?, bool)"/>).</param>
public readonly record struct GroupMember(CreatureCapabilities Kind, int Count, KindRating Rating, Incoming Incoming)
{
    /// <summary>What the kind casts on itself (<see cref="TargetMagic"/>), which <see cref="Rating"/> was rated with; default for a member rated without it.</summary>
    public TargetMagic Magic { get; init; }

    /// <summary>One kind rated for a group: her bolts on it with what it casts on itself, and its damage on her.</summary>
    public static GroupMember Of(HerSheet her, CreatureCapabilities kind, CreatureAttackTimes times, CreaturePaces paces, int count = 1)
    {
        ArgumentNullException.ThrowIfNull(kind);
        ArgumentNullException.ThrowIfNull(times);
        ArgumentNullException.ThrowIfNull(her);
        var magic = TargetMagic.Of(kind, times, strike: her.Swing is not null);
        return new GroupMember(kind, count, KindRating.With(her, kind, in magic), Incoming.Of(her, kind, times, paces)) { Magic = magic };
    }
}

/// <summary>Her vitals when the fight starts.</summary>
/// <param name="Health">Her health.</param>
/// <param name="Mana">Her mana.</param>
/// <param name="RetreatShare">Her retreat line as a share of her maximum health (0 to 1): the fight is lost when her health reaches it.</param>
public readonly record struct FightStart(double Health, double Mana, double RetreatShare)
{
    /// <summary>The share of her stamina bar she holds, which her presses inside the fight take their mana from (<see cref="SessionStart.PressSeconds"/>): all of it unless the caller says less.</summary>
    public double StaminaShare { get; init; } = 1;

    /// <summary>From full bars.</summary>
    public static FightStart Full(HerSheet her, double retreatShare) => new(her?.HealthMax ?? 0, her?.ManaMax ?? 0, retreatShare);
}

/// <summary>
/// A fight against a group, in closed form (docs/rating.md, "A group"). She kills the group one at a time in <see cref="TargetSwitch"/>'s order; each creature hits her until it dies, so the health she loses is the sum of
/// each one's damage a second times the second it dies (the weighted-completion sum). The chance the loss reaches her retreat line is the summed hits' skewed tail (<see cref="TailMath"/>); with her heals it is the chance
/// of a burst between two heals, or, for a fight that worst case refuses, of the fight played cast by cast (<see cref="HealedFight"/>). The mana her start bar does not hold she presses for inside the
/// fight (<see cref="SessionStart.PressSeconds"/>). Allocates nothing.
/// </summary>
/// <param name="Verdict">The verdict.</param>
/// <param name="Seconds">The seconds the kills take, her heals' casts not counted.</param>
/// <param name="HealthLost">The mean health she loses with no heal.</param>
/// <param name="HealthLostVariance">Its variance.</param>
/// <param name="DeathTail">The chance her loss reaches her retreat line with no heal.</param>
/// <param name="DeathTailHealed">Her chance of dying with the heals her mana pays: the least of a burst between two heals reaching the health the emergency keeps her at and of the fight played cast by cast; equal to <see cref="DeathTail"/> when she needs none or can cast none.</param>
/// <param name="HealCasts">The heals the fight's mean loss takes (0 for a clean win).</param>
/// <param name="ManaForKills">The mana her bolts take.</param>
/// <param name="ManaLeft">Her mana after the kills, her regeneration over the fight in it; negative when the kills alone outrun her mana.</param>
/// <param name="RaceLost">True when <see cref="LosingRace"/> reads the fight's first moment as lost; asked only of a fight that is not won clean.</param>
/// <param name="Trivial">The trivial judge's read over the fight's seconds.</param>
/// <param name="Reason">Which rule gave the verdict.</param>
public readonly record struct GroupRating(
    FightVerdict Verdict,
    double Seconds,
    double HealthLost,
    double HealthLostVariance,
    double DeathTail,
    double DeathTailHealed,
    double HealCasts,
    double ManaForKills,
    double ManaLeft,
    bool RaceLost,
    TrivialVerdict Trivial,
    string Reason)
{
    public const string TrivialReason = "trivial over the fight's seconds";

    public const string CleanReason = "won clean: the chance her loss reaches her retreat line is within the bar with no heal";

    public const string HealsReason = "won with heals: her mana pays them, and the chance of a burst between two heals is within the bar";

    public const string UnkillableReason = "lost: one of them she cannot kill (her bolts do nothing to it, or ACE lets nobody attack it)";

    public const string ManaReason = "lost: the kills take more mana than she starts with, regenerates and presses from her stamina, Revitalize Self refilling it (her drinks are not counted: the simulator plays none)";

    public const string HealRateReason = "lost: a heal gives her less than the group takes in the seconds it costs";

    public const string TailReason = "lost: her mana and her presses do not pay the heals, or the chance of a burst between two heals is over the bar";

    public const string StaminaReason = "lost: the chance is over the bar that his stamina runs out with too many of them left, and a kit gives nothing without it";

    public const string RemedyReason = "lost: what he carries does not hold the heals of the fight";

    public const string RaceReason = "lost: the race at the fight's first moment is lost (LosingRace, no trend)";

    public const string EmptyReason = "won clean: nothing to fight";

    public const string StartReason = "lost: she starts at or under her retreat line";

    public bool Won => Verdict != FightVerdict.Lose;

    /// <summary><see cref="Reason"/> in a reader's words: one who swings has a weapon, stamina and what he carries where a mage has bolts, mana and presses.</summary>
    /// <param name="her">The sheet the fight was rated on.</param>
    public string ReasonFor(HerSheet her)
    {
        ArgumentNullException.ThrowIfNull(her);
        return her.Swing is null ? Reason : Reason switch
        {
            HealsReason => "won with heals: what he carries pays them, and the chance that he dies in it is within the bar",
            UnkillableReason => "lost: one of them he cannot kill (his weapon does nothing to it, or the armour or shield it may hold is not known)",
            TailReason => "lost: the chance is over the bar that he dies between two heals of what he carries",
            _ => Reason,
        };
    }

    /// <summary>What the kills leave of his stamina, for one who swings; 0 for one who casts.</summary>
    public double StaminaLeft { get; init; }

    /// <summary>The most kinds a group is ordered on the stack for; a longer group is ordered on the heap.</summary>
    private const int MostKindsOnStack = 32;

    /// <summary>The fight against <paramref name="members"/> from <paramref name="start"/>.</summary>
    /// <param name="her">Her sheet.</param>
    /// <param name="members">The group, kind by kind.</param>
    /// <param name="start">Her vitals at the start and her retreat line.</param>
    /// <param name="deathBar">The chance of reaching the retreat line at or under which a fight is won: the caller's bar (the spot ranking's is <see cref="Grounds.Maps.SpotHer.DeathBar"/>).</param>
    /// <param name="trivialShare">The trivial cutoff (<see cref="RatingOptions.TrivialShare"/>), or null: the caller asks for no trivial verdict.</param>
    /// <param name="never">What forbids the trivial verdict.</param>
    public static GroupRating Of(HerSheet her, ReadOnlySpan<GroupMember> members, FightStart start, double deathBar, double? trivialShare = null, NeverTrivial never = NeverTrivial.None)
    {
        ArgumentNullException.ThrowIfNull(her);
        Span<int> order = members.Length <= MostKindsOnStack ? stackalloc int[members.Length] : new int[members.Length];
        KillOrder(members, order);

        // every one of them she fights, alive at the start: what the spread of a kill's seconds is multiplied by
        var alive = 0.0;
        foreach (var m in members)
        {
            alive += Shut(in m) ? 0 : Math.Max(0, m.Count) * Math.Max(0, m.Incoming.PerSecond);
        }

        // ---- the weighted-completion sum over the kill order: a creature hits her from the start until the second it dies
        var (elapsed, loss, variance, third, manaKills, health, biggest, count, killable) = (0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0, true);
        var (all, allVariance, allThird, allSpawn, allSpawnThird, oneHit) = (0.0, 0.0, 0.0, 0.0, 0.0, 0.0);
        foreach (var at in order)
        {
            var m = members[at];
            var n = Math.Max(0, m.Count);
            if (n == 0)
            {
                continue;
            }

            if (Shut(in m))
            {
                // one ACE wakes by its TargetingTactic fights her and never dies (Creature.AlertMonster, Creature_Combat.cs:1129-1132 @95ef426d); another never fights
                if (m.Kind.Awareness.TargetingTactic is not (null or 0))
                {
                    killable = false;
                    count += n;
                }

                continue;
            }

            var each = m.Rating.Best.SecondsPerKill;
            killable &= m.Rating.Rated;
            var (rate, spread, cube) = (m.Incoming.PerSecond, m.Incoming.VariancePerSecond, m.Incoming.ThirdPerSecond);
            if (killable)
            {
                var deaths = (n * elapsed) + (each * n * (n + 1) / 2.0); // the sum of the seconds each of the n dies at
                loss += (rate * deaths) + (n * Math.Max(0, m.Incoming.OpeningLoss)); // and each one's swing at the first second (Incoming.OpeningLoss)
                variance += spread * deaths;
                third += cube * deaths;

                // two spreads the hits' own does not hold. A kill's seconds spread with her casts that fizzle or are resisted (BoltRating.SecondsVariance), and every creature still alive hits her through
                // them. And a spawn holds what it rolled for the whole fight (Incoming.SpawnVariance): its damage a second times the second it dies at
                for (var k = 1; k <= n; k++)
                {
                    var dies = elapsed + (k * each);
                    variance += (m.Rating.Best.SecondsVariance * alive * alive) + (m.Incoming.SpawnVariance * dies * dies);
                    third += (m.Rating.Best.SecondsThird * alive * alive * alive) + (m.Incoming.SpawnThird * dies * dies * dies);
                    alive = Math.Max(0, alive - Math.Max(0, rate));
                }

                elapsed += n * each;
                manaKills += n * m.Rating.Best.ManaPerKill;
                health += n * (double)m.Rating.Health;
            }

            all += n * rate;
            allVariance += n * spread;
            allThird += n * cube;
            allSpawn += n * m.Incoming.SpawnVariance;
            allSpawnThird += n * m.Incoming.SpawnThird;
            biggest = Math.Max(biggest, m.Incoming.LargestHit);
            oneHit = Math.Max(oneHit, Math.Max(m.Incoming.LargestHit, m.Incoming.LaidLargestHit));
            count += n;
        }

        var trivial = Rating.Trivial.Judge(her, members, killable ? elapsed : double.PositiveInfinity, trivialShare, never);
        if (count == 0)
        {
            return new GroupRating(FightVerdict.WinClean, 0, 0, 0, 0, 0, 0, 0, start.Mana, false, trivial, EmptyReason);
        }

        if (!killable)
        {
            return new GroupRating(FightVerdict.Lose, double.PositiveInfinity, double.PositiveInfinity, 0, 1, 1, 0, double.PositiveInfinity, double.NegativeInfinity, false, trivial, UnkillableReason);
        }

        // one who swings fights on his stamina: the same sums, walked with it (SwingFight)
        var (his, staminaLeft, healthMax) = (her.Swing, 0.0, (uint)Math.Max(0, her.HealthMax));
        var (heal, stamina) = (her.Heal, Math.Clamp(start.StaminaShare, 0, 1) * her.StaminaMax);
        if (his is not null)
        {
            heal = his.HealAgainst(all, allVariance, biggest, healthMax);
            (elapsed, loss, variance, third, staminaLeft) = SwingFight.Walk(her, members, order, stamina);
        }

        // ---- her side: the health above her retreat line with her own regeneration over the fight, and the mana the kills leave
        // her mana from the bar she starts with. What the kills take beyond it she presses for inside the fight (SessionStart.PressSeconds): seconds in which every one of them hits her and no kill comes
        // nearer (the safe side: all of them alive). Her presses are her stamina bar's pool, then the dance with Revitalize Self; a sheet with no press that nets, and no dance, does not pay them
        var manaLeft = start.Mana + (her.ManaNetRegen * elapsed) - manaKills; // her regeneration less her buffs' upkeep (HerSheet.UpkeepManaPerSecond)
        var pressed = SessionStart.PressSeconds(her, -manaLeft, 0, 0, 0, start.StaminaShare);
        var unpaid = double.IsPositiveInfinity(pressed);
        if (pressed > 0 && !unpaid)
        {
            (loss, variance, third, elapsed, manaLeft) = (loss + (all * pressed), variance + (allVariance * pressed), third + (allThird * pressed), elapsed + pressed, 0);
        }

        var above = start.Health - (Math.Clamp(start.RetreatShare, 0, 1) * her.HealthMax) + (her.HealthRegen * elapsed);
        var tail = TailMath.SkewedTail(loss, variance, third, above);
        GroupRating With(FightVerdict verdict, double healed, double casts, bool race, string reason) => new(verdict, elapsed, loss, variance, tail, healed, casts, manaKills, manaLeft, race, trivial, reason) { StaminaLeft = staminaLeft };
        if (start.Health <= Math.Clamp(start.RetreatShare, 0, 1) * her.HealthMax)
        {
            return With(FightVerdict.Lose, 1, 0, false, StartReason);
        }

        if (unpaid)
        {
            return With(FightVerdict.Lose, tail, 0, false, ManaReason);
        }

        if (trivial.IsTrivial)
        {
            return With(FightVerdict.Trivial, tail, 0, false, TrivialReason);
        }

        if (tail <= deathBar)
        {
            return With(FightVerdict.WinClean, tail, 0, false, CleanReason);
        }

        // ---- not clean. The race at the first moment (LosingRace with no trend): every one of them on her, her heal against them, her kills against her health
        var healSeconds = heal.CastSeconds + her.LoopSeconds;
        var paid = heal.Heal > 0 && (manaLeft >= heal.Mana || !double.IsPositiveInfinity(SessionStart.PressSeconds(her, heal.Mana - manaLeft, 0, 0, pressed, start.StaminaShare)));
        var gain = (heal.Heal * heal.CastChance) - (all * healSeconds);
        var safe = healthMax * FightOptions.DefaultEmergencySafePercent / 100.0;
        var kits = default(SwingFight);
        if (his is not null && gain > 0)
        {
            // his kits go beside his swings and take their part of his stamina: the kills' sums are walked with them. While they keep up he holds his line at the least
            above -= her.HealthRegen * elapsed;
            kits = SwingFight.Healed(her, members, order, stamina, in heal, start.Health - safe, LineOf(all, healSeconds, healthMax, biggest));
            (elapsed, loss, variance, third, staminaLeft) = kits;
            above += her.HealthRegen * elapsed;
        }

        var input = new LosingRaceInput((uint)Math.Max(0, start.Health), all, biggest, heal.PerSecond, healSeconds, his?.WayHomeSeconds ?? RecallWayOut.Seconds)
        {
            Attackers = count,
            AttackersHealth = health,
            KillPerSecond = elapsed > 0 ? health / elapsed : null,
            HealPaid = paid,
        };

        // his way home binds his hands, so he leaves only a fight whose heal does not keep up and that the way home still gets him out of (LosingRace.Decide): a fight he stays in is judged by the chance that he dies
        var race = his is null ? LosingRace.Forecast(in input) : LosingRace.Decide(input with { WayOutBinds = true, Stamina = SwingFight.Race(her, members, stamina) });
        if (race.Lost)
        {
            return With(FightVerdict.Lose, tail, 0, true, RaceReason);
        }

        // ---- the heals her mana pays: each gives its mean heal and costs its seconds, in which every one of them still hits her and no kill comes nearer (the safe side)
        if (!paid || gain <= 0)
        {
            return With(FightVerdict.Lose, tail, 0, false, HealRateReason);
        }

        if (kits.RunsOut > deathBar)
        {
            return With(FightVerdict.Lose, kits.RunsOut, kits.Heals, false, StaminaReason);
        }

        // she heals whatever the fight takes beyond her health above the line the emergency heals her back to (FightEmergency's safe line)
        var casts = his is null ? Math.Max(0, loss - Math.Max(0, above - safe)) / gain : kits.Heals;

        // her mana must pay the heals of a fight as bad as the bar allows, not of the mean one: the loss only the bar's share of fights exceed
        var (under, over) = (loss, loss + (LossSpreads * Math.Sqrt(variance)) + 1);
        for (var i = 0; i < QuantileSteps; i++)
        {
            var mid = (under + over) / 2;
            (under, over) = TailMath.SkewedTail(loss, variance, third, mid) > deathBar ? (mid, over) : (under, mid);
        }

        // what those heals take beyond her mana she presses for too, and what the group takes in those seconds is healed in its turn (SessionStart.PressSeconds)
        var healPresses = SessionStart.PressSeconds(her, (Math.Max(0, over - Math.Max(0, above - safe)) / gain * heal.Mana) - manaLeft, all, heal.Mana / gain, pressed, start.StaminaShare);
        if (double.IsPositiveInfinity(healPresses))
        {
            return With(FightVerdict.Lose, tail, manaLeft / heal.Mana, false, TailReason);
        }

        if (his?.Heals is { } carried && casts + (Math.Max(0, over - Math.Max(loss, above - safe)) / gain) > carried.Uses)
        {
            return With(FightVerdict.Lose, tail, carried.Uses, false, RemedyReason);
        }

        casts += all * healPresses / gain;
        pressed += healPresses;

        // ---- the burst between two heals (docs/rating.md, "A group"). She casts a bolt while her health is at or over the emergency's line, and heals under it; so the least she holds as a bolt starts is the line, and what
        // kills her is the hits of that bolt's seconds and of the heal's after it reaching the line. Every bolt of the fight is one such chance, with the creatures alive at it
        var fizzle = 1 - Math.Clamp(heal.CastChance, 0, 1);
        var (rateNow, varianceNow, thirdNow, burst) = (all, allVariance, allThird, 0.0);
        var (spawnNow, spawnThirdNow) = (allSpawn, allSpawnThird);
        var (largest, hitsNow) = (his is null ? 0 : biggest, his is null ? 0 : HitsOf(members)); // the line he heals at stands over the largest hit
        foreach (var at in order)
        {
            var m = members[at];
            var n = Math.Max(0, m.Count);
            if (n == 0 || Shut(in m))
            {
                continue;
            }

            var cast = m.Rating.Best.Bolt.CastSeconds + her.LoopSeconds;
            var bolts = cast > 0 ? m.Rating.Best.SecondsPerKill / cast : 0;
            for (var k = 0; k < n; k++)
            {
                if (his is not null)
                {
                    // his fight reads his health at each frame, and a kit goes beside a swing: a chance is one hit that may take him under the line, and his heal after it
                    cast = hitsNow > 0 ? Math.Min(m.Rating.Best.SecondsPerKill, 1 / hitsNow) : m.Rating.Best.SecondsPerKill;
                    bolts = m.Rating.Best.SecondsPerKill / cast;
                    hitsNow -= m.Incoming.HitsPerSecond;
                }

                burst += bolts * Burst(rateNow, varianceNow, thirdNow, cast, fizzle, healSeconds, healthMax, spawnNow, spawnThirdNow, largest);
                rateNow -= m.Incoming.PerSecond;
                varianceNow -= m.Incoming.VariancePerSecond;
                thirdNow -= m.Incoming.ThirdPerSecond;
                spawnNow -= m.Incoming.SpawnVariance;
                spawnThirdNow -= m.Incoming.SpawnThird;
            }
        }

        // a heal after the first of a row starts under the line: its own seconds, with every one of them on her (the safe side)
        burst += casts * Burst(all, allVariance, allThird, 0, fizzle, healSeconds, healthMax, allSpawn, allSpawnThird, largest);

        // each press is a cast begun at the line like a bolt, with every one of them on her
        var press = SessionStart.PressCastSeconds(her);
        burst += pressed > 0 && press > 0 ? pressed / press * Burst(all, allVariance, allThird, press, fizzle, healSeconds, healthMax, allSpawn, allSpawnThird, largest) : 0;
        var healed = Math.Min(tail, burst);
        var least = his is null ? healthMax * FightOptions.DefaultEmergencyFloorPercent / 100.0 : LineOf(all, healSeconds, healthMax, largest);
        if (healed > deathBar && oneHit < least)
        {
            // every bolt begun at the line is the worst case. A fight it refuses is played cast by cast from her health at the start (HealedFight), unless one hit of theirs, with their debuffs on her, can take
            // all the emergency's least line leaves her: her death is then one hit and not a sum, at that hit's rate over the fight's real seconds, which her fills stretch (HerSheet.DrainHealsTodo)
            healed = Math.Min(healed, HealedFight.DeathChance(her, members, order, start.Health, healSeconds, deathBar, pressed));
        }

        healed = Math.Min(1, healed + kits.RunsOut);
        return healed > deathBar ? With(FightVerdict.Lose, healed, casts, false, TailReason) : With(FightVerdict.WinWithHeals, healed, casts, false, HealsReason);
    }

    /// <summary>The search for the loss at the bar: its halvings, and how many standard deviations over the mean it starts from. Not game numbers.</summary>
    private const int QuantileSteps = 30;

    private const double LossSpreads = 12;

    /// <summary>True for a kind ACE lets nobody attack (the bestiary's Attackable).</summary>
    internal static bool Shut(in GroupMember m) => m.Kind?.Defence.Attackable == false;

    /// <summary>
    /// The chance the hits of a window reach the emergency's line (<see cref="FightEmergency.Line"/> at the fight's own options, <see cref="FightOptions"/>): the health she holds at the least when she starts
    /// a cast that is not a heal. The window is <paramref name="before"/>, the seconds of the cast she is in (her bolt's; 0 for a heal that follows a heal), and her heal after it, with one more heal for
    /// each that is not cast, at the chance <paramref name="fizzle"/>. What each spawn rolled (<see cref="Incoming.SpawnVariance"/>, summed over those alive) lasts the whole window: its variance grows
    /// with the window's square.
    /// </summary>
    private static double Burst(double perSecond, double variancePerSecond, double thirdPerSecond, double before, double fizzle, double healSeconds, uint healthMax, double spawnVariance, double spawnThird, double largest)
    {
        if (!(perSecond > 0))
        {
            return 0;
        }

        var line = LineOf(perSecond, healSeconds, healthMax, largest);
        var (sum, share) = (0.0, 1.0); // share: the chance the heals so far were all not cast
        for (var heals = 1; heals <= MostFizzles && share > FizzleEnd; heals++)
        {
            var window = before + (heals * healSeconds);
            var reached = TailMath.SkewedTail(
                perSecond * window,
                (Math.Max(0, variancePerSecond) * window) + (Math.Max(0, spawnVariance) * window * window),
                (Math.Max(0, thirdPerSecond) * window) + (spawnThird * window * window * window),
                line);
            var last = heals == MostFizzles || fizzle <= 0;
            sum += share * (last ? 1 : 1 - fizzle) * reached;
            share *= fizzle;
            if (fizzle <= 0)
            {
                break;
            }
        }

        return sum;
    }

    /// <summary>The health the emergency heals at with a fight's options; over the <paramref name="largest"/> hit where a hit can be a large share of the health, or 0 to leave it out.</summary>
    internal static double LineOf(double perSecond, double healSeconds, uint healthMax, double largest) =>
        FightEmergency.Line(perSecond, healSeconds, healthMax, FightOptions.DefaultEmergencyFloorPercent, FightOptions.DefaultEmergencyMarginPercent, FightOptions.DefaultEmergencySafePercent, largest);

    /// <summary>The hits a second of all of them.</summary>
    private static double HitsOf(ReadOnlySpan<GroupMember> members)
    {
        var hits = 0.0;
        foreach (var m in members)
        {
            hits += Shut(in m) ? 0 : Math.Max(0, m.Count) * m.Incoming.HitsPerSecond;
        }

        return hits;
    }

    /// <summary>The heals in a row the burst is summed over, and the chance of a longer row under which the sum ends. Bounds of the sum, not game numbers.</summary>
    private const int MostFizzles = 12;

    private const double FizzleEnd = 1e-9;

    /// <summary>
    /// The train test (m6-plan.md D146, ruling 5): the creatures following her as she runs on, fought at the far end from what the run leaves of her health and mana. She runs on while that fight is still won; once it is not,
    /// she fights now. <paramref name="runSeconds"/> is the rest of the run, over which the followers that keep her pace hit her.
    /// </summary>
    /// <param name="her">Her sheet.</param>
    /// <param name="followers">The creatures following her.</param>
    /// <param name="now">Her vitals now and her retreat line.</param>
    /// <param name="runSeconds">The seconds of the run still ahead.</param>
    /// <param name="deathBar">The bar of <see cref="Of"/>.</param>
    /// <param name="atFarEnd">The fight at the far end.</param>
    /// <returns>True when she may run on.</returns>
    public static bool TrainStillWon(HerSheet her, ReadOnlySpan<GroupMember> followers, FightStart now, double runSeconds, double deathBar, out GroupRating atFarEnd)
    {
        ArgumentNullException.ThrowIfNull(her);
        var onTheRun = 0.0;
        foreach (var f in followers)
        {
            // one she outruns stops hitting her once she has opened its wake reach; one that keeps her pace, or whose pace is not known, hits her the whole way
            onTheRun += Math.Max(0, f.Count) * f.Incoming.PerSecond * Rating.Trivial.ExposureSeconds(runSeconds, f.Incoming, her.RunSpeed);
        }

        var seconds = Math.Max(0, runSeconds);
        var arrives = now with
        {
            Health = Math.Min(her.HealthMax, now.Health - onTheRun + (her.HealthRegen * seconds)),
            Mana = Math.Clamp(now.Mana + (her.ManaNetRegen * seconds), 0, her.ManaMax),
        };
        atFarEnd = Of(her, followers, arrives, deathBar);
        return atFarEnd.Won;
    }

    /// <summary>
    /// The fight at a walk's goal (the owner, 2026-11-30; docs/rating.md section 5): the creatures of <paramref name="onHer"/> still on her when she arrives (<see cref="Rating.Trivial.StillOnHerAtArrival"/>) together with
    /// <paramref name="atGoal"/>, from what the walk leaves of her health and mana. With nothing arriving with her there is no fight: what stands at the goal alone is not this call's to rate.
    /// </summary>
    /// <param name="her">Her sheet.</param>
    /// <param name="onHer">The creatures on her now.</param>
    /// <param name="atGoal">What is known to stand at the goal.</param>
    /// <param name="now">Her vitals now and her retreat line.</param>
    /// <param name="walkSeconds">The seconds of the walk still ahead.</param>
    /// <param name="deathBar">The bar of <see cref="Of"/>.</param>
    /// <param name="arriving">How many creatures of <paramref name="onHer"/> arrive with her.</param>
    public static GroupRating AtGoal(HerSheet her, ReadOnlySpan<GroupMember> onHer, ReadOnlySpan<GroupMember> atGoal, FightStart now, double walkSeconds, double deathBar, out int arriving)
    {
        ArgumentNullException.ThrowIfNull(her);
        arriving = 0;
        var fight = ArrayPool<GroupMember>.Shared.Rent(onHer.Length + atGoal.Length);
        try
        {
            var (length, onTheWalk) = (0, 0.0);
            foreach (var m in onHer)
            {
                var n = Math.Max(0, m.Count);
                var rate = n * Math.Max(0, m.Incoming.PerSecond);
                onTheWalk += rate > 0 ? rate * Rating.Trivial.ExposureSeconds(walkSeconds, m.Incoming, her.RunSpeed) : 0;
                if (n > 0 && Rating.Trivial.StillOnHerAtArrival(walkSeconds, m.Incoming, her.RunSpeed))
                {
                    fight[length++] = m;
                    arriving += n;
                }
            }

            if (arriving == 0)
            {
                return Of(her, default, now, deathBar);
            }

            atGoal.CopyTo(fight.AsSpan(length));
            length += atGoal.Length;
            var seconds = Math.Max(0, walkSeconds);
            var arrives = now with
            {
                Health = Math.Min(her.HealthMax, now.Health - onTheWalk + (her.HealthRegen * seconds)),
                Mana = Math.Clamp(now.Mana + (her.ManaNetRegen * seconds), 0, her.ManaMax),
            };
            return Of(her, fight.AsSpan(0, length), arrives, deathBar);
        }
        finally
        {
            ArrayPool<GroupMember>.Shared.Return(fight, clearArray: true);
        }
    }

    /// <summary>
    /// The order she kills the kinds in, into <paramref name="order"/>: <see cref="TargetSwitch.Decide"/>'s rule, which keeps the current target while <c>its threat x the other's kill seconds &gt;= the other's threat x its kill
    /// seconds</c>, so the kinds go by threat a second over kill seconds, the largest first, and one her bolts do nothing to goes last. <c>GroupRatingTests</c> proves the order is <see cref="TargetSwitch.KillOrder"/>'s, pick by pick.
    /// </summary>
    public static void KillOrder(ReadOnlySpan<GroupMember> members, Span<int> order)
    {
        for (var i = 0; i < members.Length; i++)
        {
            var at = i;
            order[i] = i;
            while (at > 0 && Before(members[order[at]], members[order[at - 1]]))
            {
                (order[at], order[at - 1]) = (order[at - 1], order[at]);
                at--;
            }
        }
    }

    /// <summary>True when <paramref name="a"/> is killed before <paramref name="b"/>: TargetSwitch.Decide would switch from b to a.</summary>
    private static bool Before(in GroupMember a, in GroupMember b)
    {
        var (ta, tb) = (KillSeconds(a), KillSeconds(b));
        if (double.IsPositiveInfinity(tb))
        {
            return !double.IsPositiveInfinity(ta);
        }

        return !double.IsPositiveInfinity(ta) && Math.Max(0, b.Incoming.PerSecond) * ta < Math.Max(0, a.Incoming.PerSecond) * tb;
    }

    private static double KillSeconds(in GroupMember m) => m.Rating.Rated ? m.Rating.Best.SecondsPerKill : double.PositiveInfinity;
}
