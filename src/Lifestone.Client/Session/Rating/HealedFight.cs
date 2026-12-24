using System.Buffers;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Rating;

/// <summary>
/// A fight with her heals, played cast by cast as a chain over her health (docs/rating.md, "A group", "The fight with her heals"). The fight's own rules decide each cast, in the fight's order: the emergency
/// (<see cref="FightEmergency"/> at the fight's default lines, its pick <see cref="HealPick.ChooseNow"/> between Heal Self and her health drains), the vitals policy's health drains
/// (<see cref="VitalsPolicy.Decide"/>), then the bolt. The hits of each cast's seconds are the summed hits' skewed distribution (<see cref="TailMath.SkewedUpper"/>) of the creatures alive at it. No game
/// number of its own. Allocates nothing.
/// </summary>
public static class HealedFight
{
    /// <summary>The steps her health is counted in, from none to her maximum. Not a game number: the grid of the sum.</summary>
    internal const int Cells = 64;

    /// <summary>The heals in a row the chain plays before it reads what is still under the safe line as not won, and the mass under which a state is left out. Bounds of the sum, not game numbers.</summary>
    private const int MostHeals = 12;

    /// <summary>Her casts in a row before one bolt that the chain plays; what has still not cast the bolt after them is read as not won. A bound of the sum.</summary>
    private const int MostCasts = 32;

    private const double Gone = 1e-13;

    /// <summary>What the easier paces may still add under which they are not played: it is added whole. A bound of the sum.</summary>
    private const double Settled = 1e-6;

    /// <summary>
    /// Her chance of not winning the fight against <paramref name="members"/>, killed in <paramref name="order"/> (<see cref="GroupRating.KillOrder"/>), from <paramref name="startHealth"/>: her health reaching
    /// nothing in some cast, or twelve heals in a row that do not bring her back to the safe line.
    /// </summary>
    /// <param name="her">Her sheet.</param>
    /// <param name="members">The group, every kind one she kills.</param>
    /// <param name="order">The kill order.</param>
    /// <param name="startHealth">Her health as the fight starts.</param>
    /// <param name="healSeconds">One heal's seconds, her client's loop in.</param>
    /// <param name="enough">The caller's bar: once the sum is over it, the easier paces are not played and the sum so far is given.</param>
    /// <param name="pressSeconds">The seconds of presses her mana needs in the fight (<see cref="SessionStart.PressSeconds"/>): played before the first kill, with every one of them on her.</param>
    public static double DeathChance(HerSheet her, ReadOnlySpan<GroupMember> members, ReadOnlySpan<int> order, double startHealth, double healSeconds, double enough = 1, double pressSeconds = 0)
    {
        ArgumentNullException.ThrowIfNull(her);
        var (spawn, spawnThird) = (0.0, 0.0);
        foreach (var m in members)
        {
            var n = Fights(in m) ? Math.Max(0, m.Count) : 0;
            spawn += n * Math.Max(0, m.Incoming.SpawnVariance);
            spawnThird += n * m.Incoming.SpawnThird;
            startHealth -= n * Math.Max(0, m.Incoming.OpeningLoss) * Laid(in m); // each one's swing at the first second, which no cast's seconds hold (Incoming.OpeningLoss)
        }

        // What each spawn rolled lasts the whole fight (Incoming.SpawnVariance), so the fight is played at several paces of the pack's damage a second, each so many standard deviations of the spawns' rolls over
        // its mean. A harder pace never kills her less, so each stretch between two paces is read at its harder end, and past the hardest she is taken as dead: the sum is no less than the fight's own chance.
        if (!(spawn > 0))
        {
            return Play(her, members, order, startHealth, healSeconds, 0, pressSeconds);
        }

        var skew = spawnThird / (spawn * Math.Sqrt(spawn));
        var above = TailMath.SkewedUpper(0, 1, skew, Paces[^1]);
        var chance = above;
        for (var i = Paces.Length - 1; i >= 0; i--)
        {
            var under = i == 0 ? 1.0 : TailMath.SkewedUpper(0, 1, skew, Paces[i - 1]);
            var dies = Play(her, members, order, startHealth, healSeconds, Paces[i], pressSeconds);
            chance += (under - above) * dies;
            above = under;
            if (chance > enough)
            {
                break; // over the caller's bar already
            }

            if ((1 - under) * dies < Settled)
            {
                chance += (1 - under) * dies; // every easier pace kills her no more
                break;
            }
        }

        return Math.Clamp(chance, 0, 1);
    }

    /// <summary>The paces the fight is played at, in standard deviations of what the spawns rolled over the mean. The grid of the sum, not game numbers.</summary>
    private static readonly double[] Paces = [0, 0.5, 1, 1.5, 2, 2.5, 3];

    /// <summary>The chain at one pace: the pack's damage a second is its mean plus <paramref name="spreads"/> standard deviations of what its living spawns rolled.</summary>
    private static double Play(HerSheet her, ReadOnlySpan<GroupMember> members, ReadOnlySpan<int> order, double startHealth, double healSeconds, double spreads, double pressSeconds)
    {
        var healthMax = her.HealthMax;
        if (healthMax == 0 || !(startHealth > 0))
        {
            return 1;
        }

        var cell = healthMax / (double)Cells;
        var safeCell = healthMax * FightOptions.DefaultEmergencySafePercent / 100.0 / cell;
        var heal = her.Heal;
        var drains = her.HealthDrains.IsDefault ? default : her.HealthDrains.AsSpan();
        drains = drains[..Math.Min(drains.Length, FightDrain.MaxLevels)];
        var levels = drains.Length;
        var rules = LadderLoader.WarMage.VitalsPolicy;

        // her health by state: about to choose a cast, and in the emergency (under its line once, not yet back at the safe line); then the same two for the casts before one bolt
        const int Row = Cells + 1;
        var scratch = _scratch ??= new Scratch();
        scratch.Clear();
        var (bolting, healing, active, activeHealing) = (scratch.Bolting, scratch.Healing, scratch.Active, scratch.ActiveHealing);
        var (nextActive, nextHealing, done, afterBolt) = (scratch.NextActive, scratch.NextHealing, scratch.Done, scratch.AfterBolt);

        // her casts: the bolt, Heal Self, then each drain level
        var casts = scratch.Casts;
        casts.Seconds[Casts.Heal] = healSeconds;
        casts.Lands[Casts.Heal] = Math.Clamp(heal.CastChance, 0, 1);
        casts.Gain[Casts.Heal] = Math.Max(0, heal.Heal) / cell;
        var his = her.Swing;
        (casts.HealLands, casts.HealGain) = (his?.Heals?.Lands, his?.Heals?.Gain);
        for (var l = 0; l < levels; l++)
        {
            casts.Seconds[Casts.FirstDrain + l] = drains[l].Seconds + her.LoopSeconds;
        }

        Span<double> taken = stackalloc double[Math.Max(1, levels)];
        var offers = default(Offers);
        Span<HealCandidate> candidates = offers;
        Span<int> levelOf = stackalloc int[Math.Max(1, levels)];
        var (emergencyPick, policyPick) = (scratch.EmergencyPick, scratch.PolicyPick);
        var offered = levels > 0 ? ArrayPool<FillLevel>.Shared.Rent(levels) : [];

        // each kind as a drain's source: the share of a take it lets through and the chance it does not resist her Life Magic, with what it adds to its own Magic Defense standing; how many of it she has not turned to yet
        var kinds = members.Length;
        Span<double> resists = kinds <= 64 ? stackalloc double[kinds] : new double[kinds];
        Span<double> lands = kinds <= 64 ? stackalloc double[kinds] : new double[kinds];
        Span<int> waiting = kinds <= 64 ? stackalloc int[kinds] : new int[kinds];
        var (rate, variance, third, spawnNow, attacks, living) = (0.0, 0.0, 0.0, 0.0, 0.0, 0);
        for (var j = 0; j < kinds; j++)
        {
            ref readonly var m = ref members[j];
            var fights = Fights(in m);
            waiting[j] = fights ? Math.Max(0, m.Count) : 0;
            resists[j] = levels > 0 && fights && m.Kind is { } kind && m.Rating.Health > 0 ? Math.Clamp(DrainResist.Of(kind.Wcid), 0, 1) : 0;
            lands[j] = resists[j] > 0 ? ResistRoll.LandChance(her.LifeMagic, (uint)Math.Max(0, Math.Round((m.Kind!.Defence.MagicDefence ?? 0) + Math.Max(0, m.Magic.MagicDefenceAdd)))) : 0;
            var n = waiting[j] * Laid(in m);
            rate += n * Math.Max(0, m.Incoming.PerSecond);
            variance += n * Math.Max(0, m.Incoming.VariancePerSecond);
            third += n * m.Incoming.ThirdPerSecond;
            spawnNow += n * Math.Max(0, m.Incoming.SpawnVariance);
            attacks += waiting[j] * Math.Max(0, m.Incoming.AttacksPerSecond);
            living += waiting[j];
        }

        // pool: the share of their health the creatures she has not turned to yet still hold after her drains, taken evenly from them as the fullest is each drain's source
        var (dead, clock, dealt, pool) = (0.0, 0.0, 0.0, 1.0);
        var started = false;
        foreach (var at in order)
        {
            var m = members[at];
            if (!Fights(in m))
            {
                continue;
            }

            var best = m.Rating.Best;
            var bolt = best.Bolt.CastSeconds + her.LoopSeconds;
            var bolts = bolt > 0 ? best.SecondsPerKill / bolt : 0;
            casts.Seconds[Casts.Bolt] = bolt;
            for (var k = 0; k < Math.Max(0, m.Count); k++)
            {
                if (his is not null)
                {
                    // his fight reads his health at each frame, also in the middle of a swing, and a kit goes beside it: the steps are as short as the hits come
                    casts.Seconds[Casts.Bolt] = bolt = Math.Min(best.Bolt.CastSeconds, Math.Max(ShortestStep, attacks > 0 ? 0.5 / attacks : best.Bolt.CastSeconds));
                    bolts = best.SecondsPerKill / bolt;
                }

                var largest = his is null ? 0 : Largest(members, waiting); // the line he heals at stands over the largest hit
                waiting[at]--;
                var pace = rate > 0 ? Math.Max(0, rate + (spreads * Math.Sqrt(Math.Max(0, spawnNow)))) / rate : 0;
                var (perSecond, spread, cube) = (Math.Max(0, rate) * pace, Math.Max(0, variance) * pace, third * pace);
                var line = Line(perSecond, clock, healSeconds, healthMax, largest) / cell;
                if (!started)
                {
                    // her health as the fight starts, shared between the two steps it lies between
                    var x = Math.Min(Cells, startHealth / cell);
                    var low = (int)Math.Floor(x);
                    Put(bolting, healing, low, 1 - (x - low), line);
                    Put(bolting, healing, low + 1, x - low, line);
                    dead += low == 0 ? 1 - (x - low) : 0;
                    started = true;
                }

                casts.Forget(); // the hits of each cast's seconds are those of the creatures alive now
                var hits = new HitsOf(perSecond, spread, cube, her.HealthRegen, cell);

                // her presses' seconds are played as casts of the bolt's length before the first kill, with every one of them alive
                var total = bolts + (pressSeconds > 0 && bolt > 0 ? pressSeconds / bolt : 0);
                pressSeconds = 0;
                for (var left = total; left > 1e-9; left -= 1)
                {
                    // ---- what her casts before this bolt read: the fight's measured damage, the drain's source and what each level takes from it
                    var read = perSecond * Math.Min(1.0, clock / RecentHits.AverageSeconds);
                    var source = Source(members, waiting, resists, lands, at, bolts > 0 ? left / bolts : 0, pool, out var sourceResist, out var sourceLand, out var poolHealth);
                    for (var l = 0; l < levels; l++)
                    {
                        var row = drains[l].Row;
                        BuffStatMods.Transfer(in row, (uint)Math.Round(source), uint.MaxValue, out var took, out var given, (float)sourceResist);
                        (taken[l], casts.Gain[Casts.FirstDrain + l], casts.Lands[Casts.FirstDrain + l]) = (took, given / cell, Math.Clamp(drains[l].Chance, 0, 1) * sourceLand);
                        offered[l] = drains[l] with { Index = l, Lands = sourceLand, DrainMod = sourceResist };
                    }

                    var step = new Step(levels > 0 && source > 0, read, cell, healSeconds, heal);
                    var factor = (uint)best.Bolt.Element < (uint)her.Elemental.Length ? her.Elemental[best.Bolt.Element] * best.Resist * her.DamageRating : 0;
                    var facts = new VitalsPolicyFacts
                    {
                        HealthMax = healthMax,
                        Stamina = her.StaminaMax,
                        StaminaMax = her.StaminaMax,
                        Mana = her.ManaMax,
                        ManaMax = her.ManaMax,
                        ManaConversion = her.ManaConversion,
                        HealthRegen = her.HealthRegen,
                        StaminaRegen = her.StaminaRegen,
                        ManaRegen = her.ManaRegen,
                        AttacksPerSecond = clock > 1 ? attacks : 0,
                        DamagePerSecond = clock > 1 ? dealt / clock : 0,
                        BurstPerSecond = read,
                        BoltLevel = best.Bolt.Level,
                        BoltBaseMana = best.Bolt.BaseMana,
                        BoltPower = best.Bolt.Power,
                        BoltSeconds = bolt,
                        BoltMeanDamage = best.MeanHit,
                        BoltSpread = Math.Max(0, best.Bolt.MaxDamage - best.Bolt.MinDamage) * factor,
                        BoltLandChance = best.LandChance * best.CastChance,
                        KillHealth = m.Rating.Health,
                        TargetHealth = bolts > 0 ? m.Rating.Health * Math.Min(1.0, left / bolts) : 0,
                        FullestHealth = source,
                        EmergencyLine = line * cell,
                        Attackers = living,
                        Presses = her.Presses.IsDefault ? default : her.Presses.AsMemory(),
                        HealthDrains = offered.AsMemory(0, levels),
                        Revitalizes = her.Revitalizes.IsDefault ? default : her.Revitalizes.AsMemory(),
                    };
                    Array.Fill(emergencyPick, Unread);
                    Array.Fill(policyPick, Unread);
                    var drained = 0.0;

                    // ---- the emergency first: under the line as it stands now she heals, and goes on until she is back at the safe line
                    for (var i = 1; i <= Cells && i < line; i++)
                    {
                        healing[i] += bolting[i];
                        bolting[i] = 0;
                    }

                    for (var heals = 0; heals < MostHeals && Sum(healing) > Gone; heals++)
                    {
                        Array.Clear(nextHealing);
                        for (var i = 1; i <= Cells; i++)
                        {
                            if (healing[i] > 0)
                            {
                                var pick = emergencyPick[i] != Unread ? emergencyPick[i] : Emergency(i, in step, emergencyPick, casts, candidates[..levels], levelOf);
                                dead += casts.Cast(pick, in hits, i, healing[i], nextHealing, nextHealing, double.PositiveInfinity, bolting, nextHealing, safeCell);
                                drained += pick >= Casts.FirstDrain ? healing[i] * casts.Lands[pick] * taken[pick - Casts.FirstDrain] : 0;
                            }
                        }

                        Array.Copy(nextHealing, healing, Row);
                    }

                    var stuck = Sum(healing);
                    if (stuck > Gone)
                    {
                        dead += stuck;
                        Array.Clear(healing);
                    }

                    // ---- her bolt, or the last part of one (the kill takes its mean casts), and before it the casts her fight's rules send: the policy's health drains over the line, the emergency's heals under it
                    var part = Math.Min(1.0, left);
                    var lineAfter = Line(perSecond, clock + (part * bolt), healSeconds, healthMax, largest) / cell;
                    Array.Clear(activeHealing);
                    Array.Clear(afterBolt);
                    for (var i = 0; i <= Cells; i++)
                    {
                        (active[i], done[i]) = (bolting[i] * part, bolting[i] * (1 - part));
                    }

                    for (var round = 0; round < MostCasts && Sum(active) + Sum(activeHealing) > Gone; round++)
                    {
                        Array.Clear(nextActive);
                        Array.Clear(nextHealing);
                        for (var i = 1; i <= Cells; i++)
                        {
                            if (activeHealing[i] > 0)
                            {
                                var pick = emergencyPick[i] != Unread ? emergencyPick[i] : Emergency(i, in step, emergencyPick, casts, candidates[..levels], levelOf);
                                dead += casts.Cast(pick, in hits, i, activeHealing[i], nextHealing, nextHealing, double.PositiveInfinity, nextActive, nextHealing, safeCell);
                                drained += pick >= Casts.FirstDrain ? activeHealing[i] * casts.Lands[pick] * taken[pick - Casts.FirstDrain] : 0;
                            }

                            if (!(active[i] > 0))
                            {
                                continue;
                            }

                            // the vitals policy's pick at a health that is not the emergency's (FightScenario.VitalsPolicy.cs, as the simulator's InFightRules.Facts fills it): a health drain it sends, else the bolt
                            if (policyPick[i] == Unread)
                            {
                                var choice = step.Sourced ? VitalsPolicy.Decide(facts with { Health = (uint)Math.Round(i * cell) }, rules).Choice : default;
                                policyPick[i] = (sbyte)(choice.Move == VitalsMove.DrainHealth && (uint)choice.Index < (uint)levels ? Casts.FirstDrain + choice.Index : Casts.Bolt);
                            }

                            if (policyPick[i] == Casts.Bolt)
                            {
                                dead += casts.Cast(Casts.Bolt, in hits, i, active[i], done, afterBolt, lineAfter, done, afterBolt, lineAfter);
                            }
                            else
                            {
                                dead += casts.Cast(policyPick[i], in hits, i, active[i], nextActive, nextHealing, line, nextActive, nextHealing, line);
                                drained += active[i] * casts.Lands[policyPick[i]] * taken[policyPick[i] - Casts.FirstDrain];
                            }
                        }

                        Array.Copy(nextActive, active, Row);
                        Array.Copy(nextHealing, activeHealing, Row);
                    }

                    dead += Sum(active) + Sum(activeHealing); // casts in a row past the bound: not won
                    Array.Copy(done, bolting, Row);
                    Array.Copy(afterBolt, healing, Row);
                    clock += part * bolt;
                    dealt += part * bolt * perSecond;
                    pool = poolHealth > 0 ? Math.Max(0, pool - (drained / poolHealth)) : pool;
                }

                var laid = Laid(in m);
                rate -= laid * Math.Max(0, m.Incoming.PerSecond);
                variance -= laid * Math.Max(0, m.Incoming.VariancePerSecond);
                third -= laid * m.Incoming.ThirdPerSecond;
                spawnNow -= laid * Math.Max(0, m.Incoming.SpawnVariance);
                attacks -= Math.Max(0, m.Incoming.AttacksPerSecond);
                living--;
            }
        }

        if (levels > 0)
        {
            ArrayPool<FillLevel>.Shared.Return(offered);
        }

        return Math.Clamp(dead, 0, 1);
    }

    /// <summary>The emergency's drain candidates at one health, one a level at most.</summary>
    [System.Runtime.CompilerServices.InlineArray(FightDrain.MaxLevels)]
    private struct Offers
    {
        private HealCandidate _first;
    }

    /// <summary>A pick not worked out yet for a health step.</summary>
    private const sbyte Unread = sbyte.MinValue;

    /// <summary>What every pick before one bolt reads: whether a drain has a source, the fight's measured damage a second, the size of a health step and her Heal Self.</summary>
    private readonly record struct Step(bool Sourced, double Read, double Cell, double HealSeconds, HealLine Heal);

    /// <summary>
    /// The emergency's pick at health step <paramref name="i"/> (FightScenario.Emergency.cs, as the simulator's InFightRules.Emergency builds it): Heal Self against each drain level at its source, by the health
    /// a landed cast gives her a second now (<see cref="HealPick.ChooseNow"/>); a level after the first only when its cast fits the seconds her health lasts (<see cref="FightScenario.EmergencySecondsMargin"/>).
    /// Her mana is not counted here: the group's rating pays her heals.
    /// </summary>
    private static int Emergency(int i, in Step step, sbyte[] picks, Casts casts, Span<HealCandidate> offer, Span<int> offerLevel)
    {
        if (picks[i] != Unread)
        {
            return picks[i];
        }

        var missing = (Cells - i) * step.Cell;
        var count = 0;
        if (step.Sourced)
        {
            var secondsLeft = i * step.Cell / Math.Max(step.Read, FightEmergency.SeedIncomingPerSecond);
            for (var l = 0; l < offer.Length; l++)
            {
                var seconds = casts.Seconds[Casts.FirstDrain + l];
                if (count > 0 && seconds * FightScenario.EmergencySecondsMargin > secondsLeft)
                {
                    continue;
                }

                offerLevel[count] = l;
                offer[count++] = new HealCandidate(string.Empty, 0, Math.Min(missing, casts.Gain[Casts.FirstDrain + l] * step.Cell), 0, casts.Lands[Casts.FirstDrain + l], 0, seconds);
            }
        }

        var self = new HealCandidate(string.Empty, 0, Math.Min(missing, Math.Max(0, step.Heal.Heal)), 0, step.Heal.CastChance, 0, step.HealSeconds);
        var choice = HealPick.ChooseNow(in self, step.Heal.Heal > 0, offer[..count], out _, out _, out _);
        return picks[i] = (sbyte)(choice >= 0 ? Casts.FirstDrain + offerLevel[choice] : Casts.Heal);
    }

    /// <summary>
    /// The health a drain's source holds, or 0 with none: the fullest creature a drain takes from (<see cref="FightEmergency.Fullest"/>). The creatures she has not turned to yet hold the share
    /// <paramref name="pool"/> of their health; her target holds the share <paramref name="targetLeft"/> of that, the bolts of its kill still to come. So one of the others is the source while any stands, the
    /// one a drain takes the least from (which of them is nearest is not read), and her target alone after them.
    /// </summary>
    private static double Source(ReadOnlySpan<GroupMember> members, ReadOnlySpan<int> waiting, ReadOnlySpan<double> resists, ReadOnlySpan<double> lands, int target, double targetLeft, double pool, out double resist, out double land, out double poolHealth)
    {
        (resist, land, poolHealth) = (0, 0, 0);
        var (health, least) = (0.0, double.PositiveInfinity);
        for (var j = 0; j < members.Length; j++)
        {
            var full = (double)members[j].Rating.Health;
            if (resists[j] <= 0 || (waiting[j] <= 0 && !(j == target && targetLeft >= 1)))
            {
                continue;
            }

            poolHealth += Math.Max(0, waiting[j]) * full;
            if (full * pool * resists[j] < least)
            {
                (health, least, resist, land) = (full * pool, full * pool * resists[j], resists[j], lands[j]);
            }
        }

        if (poolHealth > 0 || resists[target] <= 0)
        {
            if (!(poolHealth > 0))
            {
                (resist, land) = (0, 0);
            }

            return poolHealth > 0 ? health : 0;
        }

        (resist, land) = (resists[target], lands[target]);
        return members[target].Rating.Health * pool * Math.Clamp(targetLeft, 0, 1);
    }

    /// <summary>The chain's arrays, one set a thread: the outfit search plays fights on several threads at once. Arrays, not spans: the hot loops index them without a call in a Debug build.</summary>
    [ThreadStatic]
    private static Scratch? _scratch;

    /// <summary>Her health by state (see <see cref="Play"/>), the picks by health step and her casts.</summary>
    private sealed class Scratch
    {
        public readonly double[] Bolting = new double[Cells + 1], Healing = new double[Cells + 1], Active = new double[Cells + 1], ActiveHealing = new double[Cells + 1];
        public readonly double[] NextActive = new double[Cells + 1], NextHealing = new double[Cells + 1], Done = new double[Cells + 1], AfterBolt = new double[Cells + 1];
        public readonly sbyte[] EmergencyPick = new sbyte[Cells + 1], PolicyPick = new sbyte[Cells + 1];
        public readonly Casts Casts = new();

        /// <summary>Every array zeroed, as a new chain finds them.</summary>
        public void Clear()
        {
            Array.Clear(Bolting);
            Array.Clear(Healing);
            Array.Clear(Active);
            Array.Clear(ActiveHealing);
            Array.Clear(NextActive);
            Array.Clear(NextHealing);
            Array.Clear(Done);
            Array.Clear(AfterBolt);

            Array.Clear(EmergencyPick);
            Array.Clear(PolicyPick);
            Casts.Clear();
        }
    }

    /// <summary>The hits a cast's seconds are read from: the damage a second of the creatures alive, its spread and skew, her regeneration and the size of a health step.</summary>
    private readonly record struct HitsOf(double PerSecond, double Variance, double Third, double Regen, double Cell);

    /// <summary>Her casts in the chain: the bolt, Heal Self, then each drain level. Each holds its seconds, the chance it lands, the steps of health a landing gives and the chance of each loss over its seconds.</summary>
    private sealed class Casts
    {
        public const int Bolt = 0, Heal = 1, FirstDrain = 2;

        private const int Count = FirstDrain + FightDrain.MaxLevels;

        private readonly double[] _hits = new double[Count * (Cells + 1)];
        private readonly int[] _most = new int[Count];

        public readonly double[] Seconds = new double[Count], Lands = new double[Count], Gain = new double[Count];

        public void Clear()
        {
            Array.Clear(_hits);
            Array.Clear(_most);
            Array.Clear(Seconds);
            Array.Clear(Lands);
            Array.Clear(Gain);
        }

        /// <summary>The hits of every cast are read again when next asked.</summary>
        /// <summary>The heal's chance and its cells at each cell of health, for one who heals with a kit; null for a spell, which gives the same at any health.</summary>
        public double[]? HealLands { get; set; }

        public double[]? HealGain { get; set; }

        public void Forget() => Array.Fill(_most, -1);

        /// <summary>
        /// One cast of <paramref name="which"/> by the share <paramref name="mass"/> at health step <paramref name="i"/>: the hits of its seconds, then its gain when it lands. Health after a cast that did not
        /// land goes to <paramref name="missOver"/> at or over <paramref name="missLine"/> and to <paramref name="missUnder"/> under it; after one that landed, the same by the three land arguments. Returns the
        /// share that died.
        /// </summary>
        public double Cast(int which, in HitsOf by, int i, double mass, double[] missOver, double[] missUnder, double missLine, double[] landOver, double[] landUnder, double landLine)
        {
            var at = which * (Cells + 1);
            if (_most[which] < 0)
            {
                _most[which] = Hits(_hits.AsSpan(at, Cells + 1), by.PerSecond, by.Variance, by.Third, Seconds[which], by.Regen, by.Cell);
            }

            // the chain's innermost loop, Put, Math.Min and Math.Floor written out (no call in a Debug build): every sum is the same, in the same order, as Put's (after and low lie in 1 to Cells, as d < i <= Cells and
            // gain >= 0, so the cast to int is the floor)
            var hits = _hits;
            var landed = which == Bolt ? 0 : which == Heal && HealLands is { } chances ? chances[i] : Lands[which];
            var gain = which == Heal && HealGain is { } gains ? gains[i] : Gain[which];
            var rest = 1.0;
            var missed = 1 - landed;
            var last = _most[which] < i - 1 ? _most[which] : i - 1;
            for (var d = 0; d <= last; d++)
            {
                var chance = hits[at + d];
                var share = mass * chance;
                rest -= chance;
                var after = i - d;
                var miss = share * missed;
                if (miss > 0)
                {
                    if (after < missLine)
                    {
                        missUnder[after] += miss;
                    }
                    else
                    {
                        missOver[after] += miss;
                    }
                }

                if (landed > 0)
                {
                    double up = after + gain;
                    if (up > Cells)
                    {
                        up = Cells;
                    }

                    var low = (int)up;
                    var lower = share * landed * (1 - (up - low));
                    var upper = share * landed * (up - low);
                    if (lower > 0)
                    {
                        if (low < landLine)
                        {
                            landUnder[low] += lower;
                        }
                        else
                        {
                            landOver[low] += lower;
                        }
                    }

                    var high = low + 1 > Cells ? Cells : low + 1;
                    if (upper > 0)
                    {
                        if (high < landLine)
                        {
                            landUnder[high] += upper;
                        }
                        else
                        {
                            landOver[high] += upper;
                        }
                    }
                }
            }

            return mass * Math.Max(0, rest);
        }
    }

    /// <summary>
    /// The emergency's line <paramref name="clock"/> seconds of her bolts into the fight. The fight works its line out from the damage it has measured, a plain mean over its last ten seconds
    /// (<see cref="RecentHits.AverageSeconds"/>), so in the fight's first ten seconds it reads that share of what they do. Her heals' seconds are not on this clock: the line is read no higher than the fight's.
    /// Its own cast seconds are read as her Heal Self's; the fight's are its seed until an emergency cast lands and then the mean of those that landed (<see cref="FightEmergency.CastSeconds"/>):
    /// <c>TODO(rating-emergency-cast-seconds)</c>, named in docs/rating.md section 8.
    /// </summary>
    private static double Line(double perSecond, double clock, double castSeconds, uint healthMax, double largest) =>
        FightEmergency.Line(perSecond * Math.Min(1.0, clock / RecentHits.AverageSeconds), castSeconds, healthMax, FightOptions.DefaultEmergencyFloorPercent, FightOptions.DefaultEmergencyMarginPercent, FightOptions.DefaultEmergencySafePercent, largest);

    /// <summary>The shortest step of a fight with a sword. A bound of the sum, not a game number.</summary>
    private const double ShortestStep = 0.5;

    /// <summary>The largest hit of those that still stand.</summary>
    private static double Largest(ReadOnlySpan<GroupMember> members, ReadOnlySpan<int> waiting)
    {
        var largest = 0.0;
        for (var j = 0; j < members.Length; j++)
        {
            largest = waiting[j] > 0 ? Math.Max(largest, members[j].Incoming.LargestHit) : largest;
        }

        return largest;
    }

    /// <summary>False for a kind ACE lets nobody attack: the caller's group holds only such ones as never fight.</summary>
    private static bool Fights(in GroupMember m) => m.Kind?.Defence.Attackable != false;

    /// <summary>
    /// What a kind's hits are multiplied by in the chain: its damage a second with every debuff it lays standing from the first second (<see cref="Incoming.LaidPerSecond"/>) over the fight's mean. The mean
    /// spreads a debuff evenly over the fight; her last casts at a kind meet it standing.
    /// </summary>
    private static double Laid(in GroupMember m) => m.Incoming.PerSecond > 0 && m.Incoming.LaidPerSecond > m.Incoming.PerSecond ? m.Incoming.LaidPerSecond / m.Incoming.PerSecond : 1;

    /// <summary>The share <paramref name="mass"/> at health step <paramref name="at"/>: to <paramref name="over"/> at or over <paramref name="line"/>, to <paramref name="under"/> under it.</summary>
    private static void Put(Span<double> over, Span<double> under, int at, double mass, double line)
    {
        if (mass > 0 && at >= 1 && at <= Cells)
        {
            (at < line ? under : over)[at] += mass;
        }
    }

    private static double Sum(double[] masses)
    {
        var sum = 0.0;
        for (var i = 0; i < masses.Length; i++)
        {
            sum += masses[i];
        }

        return sum;
    }

    /// <summary>
    /// The chance of each whole number of steps her health falls by over <paramref name="seconds"/>, her own regeneration counted, into <paramref name="into"/>: the hits' sum rounded to the nearest step. Returns the
    /// last step written; the chance of more is what the written ones leave of 1.
    /// </summary>
    private static int Hits(Span<double> into, double perSecond, double variancePerSecond, double thirdPerSecond, double seconds, double regen, double cell)
    {
        into.Clear();
        var (mean, variance, third) = (perSecond * seconds, variancePerSecond * seconds, thirdPerSecond * seconds);
        var back = Math.Max(0, regen) * seconds;
        var over = 1.0;
        for (var d = 0; d < into.Length; d++)
        {
            var above = TailMath.SkewedUpper(mean, variance, third, ((d + 0.5) * cell) + back);
            into[d] = Math.Max(0, over - above);
            over = above;
            if (above < Gone)
            {
                return d;
            }
        }

        return into.Length - 1;
    }
}
