using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ACE.Database.Models.World;
using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Server.Managers;
using ACE.Server.WorldObjects;

namespace Lifestone.FightSim;

/// <summary>Her against one creature class, in the figures a ranking needs.</summary>
/// <param name="Wcid">The creature's weenie class.</param>
/// <param name="Name">Its name.</param>
/// <param name="Level">Its level.</param>
/// <param name="Health">Its health.</param>
/// <param name="MagicDefense">Its effective Magic Defense.</param>
/// <param name="Xp">The experience a kill pays her (her modifier and the server's applied).</param>
/// <param name="Spell">Her fastest-killing spell on it.</param>
/// <param name="Land">The chance that spell is not resisted.</param>
/// <param name="CastsPerKill">Mean cast attempts a kill.</param>
/// <param name="SecondsPerKill">Mean seconds of casting a kill.</param>
/// <param name="ManaPerKill">Mean mana a kill.</param>
/// <param name="Incoming">Her mean health loss a second over a fight with one of them on her (its debuffs staying on her as they land).</param>
/// <param name="LossPerKill">Her mean health loss over one kill with one fresh one on her.</param>
/// <param name="BiggestHit">The largest single loss sampled.</param>
/// <param name="Caster">Whether it has a spell book.</param>
/// <param name="Death">Her chance of dying with one to six on her at once, from full health with no healing (Commands.DeathChance); index 0 is one on her.</param>
/// <param name="Notes">Gaps, each named.</param>
/// <param name="DiesPackHealed">Her chance of dying against its own pack size with her heals in the fight (InFight.cs; NaN: not played).</param>
/// <param name="OutOfManaPack">Her chance of standing out of mana with some of that pack alive, with her heals in the fight (NaN: not played).</param>
internal sealed record Verdict(
    uint Wcid, string Name, int Level, int Health, uint MagicDefense, double Xp, string Spell, double Land, double CastsPerKill, double SecondsPerKill, double ManaPerKill, double Incoming, double LossPerKill, int BiggestHit, bool Caster,
    double[] Death, IReadOnlyList<string> Notes, double DiesPackHealed = double.NaN, double OutOfManaPack = double.NaN)
{
    /// <summary>Her chance of a fight against its own pack that is not won with her heals: a death or out of mana (NaN: not played).</summary>
    public double NotWonHealed => DiesPackHealed + OutOfManaPack;

    /// <summary>The mean casts of the fight's opener a kill with <see cref="Spell"/>, in <see cref="CastsPerKill"/> too (0: none).</summary>
    public double OpenerCasts { get; init; }

    /// <summary>The opener spells cast before <see cref="Spell"/>, or empty.</summary>
    public string Opener { get; init; } = string.Empty;

    /// <summary>dungeon-fit (kills --healed): the share of fights with her heals not won (dead, out of mana or stalled: <see cref="PackVerdict.NotWon"/>) with one to six on her at once; index 0 is one on her (null: not played).</summary>
    public double[]? HealedNotWon { get; init; }

    /// <summary>dungeon-fit (kills --healed): the share of those fights she died in, one to six on her (null: not played).</summary>
    public double[]? HealedDies { get; init; }

    /// <summary>dungeon-fit (kills --healed): the share of those fights she stood out of mana with some alive, one to six on her (null: not played).</summary>
    public double[]? HealedOutOfMana { get; init; }

    /// <summary>A swordsman's best swing at it (docs/fight-sim.md, "The swing"), in the figures a bolt has none of; null for a caster. <see cref="Spell"/> is then empty and the bolt's figures NaN.</summary>
    public SwingFigures? Swing { get; init; }

    /// <summary>The seconds from one kill's first try to the next one's, with nothing between them: a swordsman waits out his last swing.</summary>
    public double SecondsEach => SecondsPerKill + (Swing?.Recovery ?? 0);

    /// <summary>Her chance of dying with one on her.</summary>
    public double Death1 => Death[0];

    /// <summary>Her chance of dying when <paramref name="company"/> come at once (a mean pack size: between two whole sizes the chance is taken in proportion; past six, six).</summary>
    public double DeathAt(double company)
    {
        var size = Math.Clamp(company, 1, Death.Length);
        var low = (int)Math.Floor(size);
        var high = Math.Min(Death.Length, low + 1);
        return Death[low - 1] + ((Death[high - 1] - Death[low - 1]) * (size - low));
    }

    /// <summary>Experience a second of fighting it.</summary>
    public double XpPerSecond => SecondsEach > 0 && !double.IsInfinity(SecondsEach) ? Xp / SecondsEach : 0;
}

/// <summary>His best swing at a creature.</summary>
/// <param name="Name">Its height, power and animation, or "none" when no swing of his hurts it.</param>
/// <param name="Lands">The chance a strike of it lands; NaN when there is none.</param>
/// <param name="MeleeDefense">The creature's Melee Defense as ACE reads it (Creature_Combat.cs GetEffectiveDefenseSkill).</param>
/// <param name="PerKill">The mean swings a kill.</param>
/// <param name="StaminaPerKill">The mean stamina they cost.</param>
/// <param name="Recovery">The mean seconds from the strike that kills to his next swing's start: the rest of the animation and the power bar; NaN when he does not kill it.</param>
internal sealed record SwingFigures(string Name, double Lands, uint MeleeDefense, double PerKill, double StaminaPerKill, double Recovery);

/// <summary>Every placed creature ranked for her.</summary>
internal static partial class Ranking
{
    /// <summary>The largest pack the healed fights of rank play: a mean pack over it is played at it (Lifestone's own bound on the run's time).</summary>
    public const int MaxHealedPack = 12;

    /// <summary>The fights of each pack size with her heals in rank (<c>--healed-fights</c>).</summary>
    public const int DefaultHealedFights = 300;

    /// <summary>Her bolt against <paramref name="monster"/>: every bolt screened with a few casts, the leading candidates sampled in full, the faster kill kept; null when she has none.</summary>
    public static (Strike Strike, KillStats Kill)? Choose(Player her, Creature monster, IReadOnlyList<ACE.Server.Entity.Spell> bolts, Options options) => Bolts(her, monster, bolts, options, priced: false, opener: false, out _).Best;

    /// <summary>Her bolt against <paramref name="monster"/> twice: the faster kill (<c>Best</c>, as <see cref="Choose"/>) and the client's war pick (<c>Pick</c>, what the fights with her heals cast); null when she has none.</summary>
    public static ((Strike Strike, KillStats Kill)? Best, (Strike Strike, KillStats Kill)? Pick) ChooseBoth(Player her, Creature monster, IReadOnlyList<ACE.Server.Entity.Spell> bolts, Options options) => Bolts(her, monster, bolts, options, priced: true, opener: false, out _);

    /// <summary>
    /// <see cref="ChooseBoth"/> with the fight's decider made on the pick (<see cref="Openers.PlanFor"/>, the opener offered), for the fights with her heals (<see cref="FoeFight.Plan"/>); the kills keep no opener, as
    /// <see cref="ChooseBoth"/>'s.
    /// </summary>
    public static ((Strike Strike, KillStats Kill)? Best, (Strike Strike, KillStats Kill)? Pick, FightPlan? Plan) ChooseWithPlan(Player her, Creature monster, IReadOnlyList<ACE.Server.Entity.Spell> bolts, Options options)
    {
        var (best, pick) = ChooseBoth(her, monster, bolts, options);
        var plan = pick is { } p ? Openers.PlanFor(her, monster, p.Strike, Strikes.LiveWarOn(her, options.With, null, monster, options.InHand, options.Distance).War, Openers.FactsOf(her, monster, options.With, options.Distance), opens: true, options.Casts,
            options.CastOverhead, new PlanCache()) : null;
        return (best, pick, plan);
    }

    /// <summary>
    /// The plain race compares spells. A planned fight starts with the live bolt line and lets the
    /// picker choose its alternatives on each shot. A streak must never become the entire fight's bolt.
    /// </summary>
    private static ((Strike Strike, KillStats Kill)? Best, (Strike Strike, KillStats Kill)? Pick) Bolts(Player her, Creature monster, IReadOnlyList<ACE.Server.Entity.Spell> bolts, Options options, bool priced, bool opener, out FightPlan? pickPlan)
    {
        pickPlan = null;
        var war = opener || priced ? Strikes.LiveWarOn(her, options.With, null, monster, options.InHand, options.Distance).War : null;
        var facts = opener ? Openers.FactsOf(her, monster, options.With, options.Distance) : null;
        var plans = new PlanCache();
        var ends = KillEndsOn.Of(her, monster, options.Ends);
        var health = (int)monster.Health.MaxValue;
        var regen = Commands.RegenPerTick(monster);
        // Keep the damage leaders, but screen for a faster finite-health kill too.
        // A slow one-shot can top the DPS chart even when a lower level finishes sooner.
        var screening = bolts.Where(b => !opener || b.Id == war?.Line?.SpellId)
            .Select(b => Strikes.Of(her, monster, b, opener ? options.Casts : Math.Min(200, options.Casts))).ToList();
        var screened = screening.OrderByDescending(s => s.DamagePerSecond).Take(2).ToList();
        double Attempts(Strike s) => s.MeanLanded <= 0 || s.CastChance <= 0
            ? double.PositiveInfinity : Math.Ceiling(health / s.MeanLanded) / (s.CastChance * s.LandedShare);
        void Include(Strike? line)
        {
            if (line is not null && !screened.Any(s => s.Spell.Id == line.Spell.Id))
            {
                screened.Add(line);
            }
        }

        Include(screening.MinBy(s => Attempts(s) * (s.CastSeconds + options.CastOverhead)));
        if (priced)
        {
            Include(screening.FirstOrDefault(s => s.Spell.Id == war?.Line?.SpellId));
        }

        (Strike Strike, KillStats Kill)? best = null;
        (Strike Strike, KillStats Kill)? pick = null;
        foreach (var candidate in screened)
        {
            var strike = candidate.Damage.Length == options.Casts ? candidate : Strikes.Of(her, monster, candidate.Spell, options.Casts);
            var plan = war is null || facts is null ? null : Openers.PlanFor(her, monster, strike, war, facts, opens: true, options.Casts, options.CastOverhead, plans);
            var kill = Commands.Kills(strike, health, regen, options.CastOverhead, ends, 1500, plan);
            if (best is null || kill.MeanSeconds < best.Value.Kill.MeanSeconds ||
                (kill.MeanSeconds == best.Value.Kill.MeanSeconds && kill.MeanMana < best.Value.Kill.MeanMana))
            {
                best = (strike, kill);
            }

            if (strike.Spell.Id == war?.Line?.SpellId)
            {
                (pick, pickPlan) = ((strike, kill), plan);
            }
        }

        return (best, pick);
    }

    /// <summary>
    /// Her against <paramref name="monster"/>: her bolts screened with a few casts, the leading candidates sampled in full; its attacks over the simulated stretch; with <paramref name="herFight"/>, the fights with her heals at
    /// <paramref name="company"/> on her (the census's mean pack: the two whole sizes around it, taken in proportion, at most <see cref="MaxHealedPack"/>).
    /// </summary>
    /// <param name="healedSizes">dungeon-fit (kills --healed): with <paramref name="herFight"/>, the fights with her heals at one to this many on her too (<see cref="Verdict.HealedNotWon"/>; 0: none).</param>
    public static Verdict Evaluate(Player her, Creature monster, IReadOnlyList<ACE.Server.Entity.Spell> bolts, Options options, double xpModifier, HerFight? herFight = null, double company = 0, int healedSizes = 0)
    {
        var health = (int)monster.Health.MaxValue;
        var regen = Commands.RegenPerTick(monster);
        var (best, pick) = Bolts(her, monster, bolts, options, priced: herFight is not null, opener: true, out var plan);
        var ends = KillEndsOn.Of(her, monster, options.Ends);

        var blows = Blows.Sample(monster, her, options.Fights, options.FightSeconds, applyDebuffs: true);
        var herHealth = (int)her.Health.MaxValue;
        var death = new double[6];
        var loss1 = double.PositiveInfinity;
        for (var pack = 1; pack <= death.Length; pack++)
        {
            var (dies, loss) = best is null ? (1.0, double.PositiveInfinity) : Commands.DeathChance(best.Value.Strike, health, regen, options.CastOverhead, blows, herHealth, pack, 1000, ends.Chain(best.Value.Strike));
            death[pack - 1] = dies;
            if (pack == 1)
            {
                loss1 = loss;
            }
        }

        var (diesHealed, outOfMana) = (double.NaN, double.NaN);
        if (herFight is not null && pick is not null && company >= 1)
        {
            // With her heals (InFight.cs): the client's war pick and the same sampled attacks, at the pack's two whole sizes.
            var size = Math.Min(company, MaxHealedPack);
            var low = (int)Math.Floor(size);
            var high = Math.Min(MaxHealedPack, low + 1);
            var foe = FoeFight.Of(herFight, monster, pick.Value.Strike, blows, plan);
            var fights = options.HealedFights ?? DefaultHealedFights;
            var atLow = InFight.Run(herFight, Enumerable.Repeat(foe, low).ToList(), FightMode.Heals, fights, 20261119 + low);
            var atHigh = size > low ? InFight.Run(herFight, Enumerable.Repeat(foe, high).ToList(), FightMode.Heals, fights, 20261119 + high) : atLow;
            (diesHealed, outOfMana) = PackVerdict.Between(atLow, atHigh, size);
        }

        double[]? healedNotWon = null, healedDies = null, healedDry = null;
        if (herFight is not null && healedSizes > 0)
        {
            // dungeon-fit: one to healedSizes on her with her heals, the client's war pick and the same sampled attacks (one she cannot bolt is a fight never won).
            healedNotWon = new double[healedSizes];
            healedDies = new double[healedSizes];
            healedDry = new double[healedSizes];
            var foe = pick is null ? null : FoeFight.Of(herFight, monster, pick.Value.Strike, blows, plan);
            var fights = options.HealedFights ?? DefaultHealedFights;
            for (var n = 1; n <= healedSizes; n++)
            {
                var verdict = foe is null ? null : InFight.Run(herFight, Enumerable.Repeat(foe, n).ToList(), FightMode.Heals, fights, 20261119 + n);
                (healedNotWon[n - 1], healedDies[n - 1], healedDry[n - 1]) = verdict is null ? (1.0, 1.0, 0.0) : (verdict.NotWon, verdict.Dies, verdict.OutOfMana);
            }
        }

        return new Verdict(
            monster.WeenieClassId, monster.Name, monster.Level ?? 0, health, monster.GetEffectiveMagicDefense(), (monster.XpOverride ?? 0) * xpModifier, best?.Strike.Spell.Name ?? "none",
            best?.Strike.LandChance ?? 0, best?.Kill.MeanCasts ?? double.PositiveInfinity, best?.Kill.MeanSeconds ?? double.PositiveInfinity, best?.Kill.MeanMana ?? double.PositiveInfinity, blows.DamagePerSecond, loss1,
            blows.Blows.Select(b => b.Damage).DefaultIfEmpty(0).Max(), monster.Biota.PropertiesSpellBook is { Count: > 0 }, death, blows.Notes, diesHealed, outOfMana)
        {
            OpenerCasts = best?.Kill.OpenerCasts ?? 0,
            Opener = best?.Kill.Opener ?? string.Empty,
            HealedNotWon = healedNotWon,
            HealedDies = healedDies,
            HealedOutOfMana = healedDry,
        };
    }

    /// <summary>A swordsman against <paramref name="monster"/> (docs/fight-sim.md, "The swing"): his best swing, a kill with it and nothing attacking him, and the race of one to six on him with no heals.</summary>
    /// <param name="him">The player, a melee weapon in his hand.</param>
    /// <param name="monster">The creature.</param>
    /// <param name="options">The command's options.</param>
    /// <param name="xpModifier">His experience modifier times the server's.</param>
    /// <param name="fighter">His side of a fight.</param>
    public static Verdict EvaluateSwing(Player him, Creature monster, Options options, double xpModifier, SwingFighter fighter)
    {
        using var on = new SwingsOn(him, monster, options, options.Casts, fighter);
        var best = on.Best;
        var kill = best?.Kill ?? SwingVerdict.Never;
        var races = Enumerable.Range(1, 6).Select(n => best is null ? SwingVerdict.Never : SwingFights.Race([.. Enumerable.Repeat(new SwingFoe(on, best), n)])).ToList();
        var blows = on.ItsBlows(on.With, false).Race;
        return new Verdict(
            monster.WeenieClassId, monster.Name, monster.Level ?? 0, on.Health, monster.GetEffectiveMagicDefense(), (monster.XpOverride ?? 0) * xpModifier, string.Empty, double.NaN, double.NaN, kill.Seconds, double.NaN,
            blows.DamagePerSecond, races[0].Loss, blows.Blows.Select(b => b.Damage).DefaultIfEmpty(0).Max(), monster.Biota.PropertiesSpellBook is { Count: > 0 }, [.. races.Select(r => r.Dies)], blows.Notes)
        {
            Swing = new SwingFigures(best?.Name ?? "none", best?.Hits(false, false).Lands ?? double.NaN, monster.GetEffectiveDefenseSkill(CombatType.Melee), kill.Swings, kill.Stamina, kill.Recovery),
        };
    }

    /// <summary>The rank command.</summary>
    public static int Run(Options options)
    {
        var her = World.RestoreHer(options);
        var fighter = Swings.Wields(her) ? SwingFighter.Of(her) : null;
        if (fighter is null && Strikes.LineTops(her).Count == 0)
        {
            throw new ArgumentException($"{her.Name} knows no level of a bolt line the client casts on her War Magic (the client's cap, WarCap): nothing to rank");
        }

        var notes = new List<string>();
        Console.Error.WriteLine("census: reading every placement and rolling every generator...");
        var slots = Census.Build(notes);
        var names = GroundNames();
        var xpModifier = her.GetXPAndLuminanceModifier(XpType.Kill) * PropertyManager.GetDouble("xp_modifier").Item;
        var verdicts = new Dictionary<uint, Verdict>();
        var failed = 0;
        var wcids = slots.Select(s => s.Wcid).Distinct().ToList();
        var bySlots = slots.GroupBy(s => s.Wcid).ToDictionary(g => g.Key, g => (Count: g.Sum(s => s.Count), Blocks: g.Select(s => s.Landblock).Distinct().Count(), Company: g.Sum(s => s.Count * s.Company) / g.Sum(s => s.Count)));
        var herFight = fighter is null ? HerFight.Of(her, options.CastOverhead, World.TriedIds(options.With)).Playing(options.Ends, options.StartHealth, options.StartStamina, options.StartMana, options.Starts) : null; // with her heals (InFight.cs): her spells and figures, read once
        Console.Error.WriteLine(Line($"census: {slots.Count} creature slots groups, {wcids.Count} creature classes placed, {slots.Select(s => s.Landblock).Distinct().Count()} landblocks"));
        var done = 0;
        var herState = HerState(her);
        foreach (var wcid in wcids)
        {
            if (++done % 200 == 0)
            {
                Console.Error.WriteLine(Line($"  {done} of {wcids.Count} creature classes..."));
            }

            try
            {
                var monster = World.BuildCreature(wcid);
                var level = monster.Level ?? 0;
                if (level < options.MinLevel || level > options.MaxLevel || (monster.XpOverride ?? 0) <= 0 || monster.Health.MaxValue == 0 || !(monster.GetProperty(PropertyBool.Attackable) ?? true))
                {
                    monster.Destroy(false);
                    continue;
                }

                verdicts[wcid] = fighter is null
                    ? Evaluate(her, monster, Strikes.ClientBolts(her, options.With, null, monster, options.InHand, options.Distance), options, xpModifier, herFight, bySlots.GetValueOrDefault(wcid).Company)
                    : EvaluateSwing(her, monster, options, xpModifier, fighter);
                monster.Destroy(false);

                // Every creature is fought by the one restored her: a change to her that outlives a creature's fights is said, loudly, with the creature that made it (the creatures after it met the changed her).
                var now = HerState(her);
                if (now != herState)
                {
                    notes.Insert(0, Line($"TODO(fight-sim-rank-her-drift): her own state changed while weenie {wcid} ({monster.Name}) was fought offline: {Changed(herState, now)}; every creature after it in this run met the changed her"));
                    herState = now;
                }
            }
            catch (Exception e) when (e is NullReferenceException or InvalidOperationException or ArgumentException or KeyNotFoundException or InvalidCastException)
            {
                failed++;
                notes.Add(Line($"TODO(fight-sim-creature-{wcid}): ACE could not fight weenie {wcid} offline ({e.GetType().Name}: {e.Message.Split('\n')[0]}); it is left out of the ranking"));
            }
        }

        var text = new StringBuilder();
        text.AppendLine(Line($"{her.Name.ToUpperInvariant()} (level {her.Level}), every placed creature of level {options.MinLevel} to {(options.MaxLevel == int.MaxValue ? "any" : options.MaxLevel.ToString(CultureInfo.InvariantCulture))}: {verdicts.Count} classes fought offline through ACE's own code"));
        var fighting = fighter is null ? "casting" : "swinging";
        text.AppendLine(Line($"xp/s is experience for a second of {fighting} at it{(fighter is null ? string.Empty : ", the wait after a kill for the next swing counted")}; 'loss a kill' is her health lost over one kill with ONE of them on her (its debuffs staying on her). Walking, looting, recovery and waits are not in these numbers."));
        text.AppendLine(Line($"'dies 1' is her chance of dying with one on her from full health ({her.Health.MaxValue}) if she never heals: how hard it hits against how fast she kills it. 'pack' is how many come when one is woken, by the server's alert rule"));
        text.AppendLine("and the placements (Census.cs), the mean over where it stands; 'dies pack' is her chance of dying against that many at once.");
        if (options.InHand is { } inHand)
        {
            text.AppendLine(Line($"'best spell' is of the lines the client's fight casts at each, a tie between lines going to the {inHand} line in hand (--in-hand)."));
        }
        if (fighter is null)
        {
            text.AppendLine(Line($"'dies pack healed' and 'oom pack' are the same pack with her heals in the fight (InFight.cs: the client's own rules choose each cast, {options.HealedFights ?? DefaultHealedFights} fights at each of the two whole sizes around the pack,"));
            text.AppendLine(Line($"taken in proportion, at most {MaxHealedPack} at once, not capped at six): her chance of dying, and of standing out of mana with some of them alive. {InFight.Gaps}."));
        }
        else
        {
            text.AppendLine(Line($"MD is its Melee Defense; swings and stam are the swings and the stamina of a kill, his stamina of {fighter.Stamina} counted in every fight (docs/fight-sim.md, \"The swing\")."));
            SwingReport.AppendGaps(text, her, options);
            if (verdicts.Values.Any(v => v.Notes.Contains(SwingReport.Debuffed)))
            {
                text.AppendLine("  " + SwingReport.Debuffed);
            }
        }

        text.AppendLine();
        text.AppendLine(Line($"CREATURES, by experience for her {fighting} time"));
        var (how, tries, cost) = fighter is null ? ("best spell", "casts", "mana") : ("best swing", "swings", "stam");
        text.AppendLine(Line($"  {"creature",-34} {"wcid",6} {"lvl",4} {"health",6} {"MD",4} {"xp a kill",10} {how,-20} {"lands",6} {tries,6} {"s",6} {cost,6} {"xp/s",7} {"hp/s in",8} {"loss a kill",11} {"biggest",7} {"dies 1",7} {"pack",5} {"dies pack",9} {"slots",6} {"blocks",6} {"dies pack healed",16} {"oom pack",8}"));
        foreach (var v in verdicts.Values.OrderByDescending(v => v.XpPerSecond).Take(options.Top))
        {
            var where = bySlots.GetValueOrDefault(v.Wcid);
            var (best, defence, lands, count, spent) = v.Swing is { } swing ? (swing.Name, swing.MeleeDefense, swing.Lands, swing.PerKill, swing.StaminaPerKill) : (v.Spell, v.MagicDefense, v.Land, v.CastsPerKill, v.ManaPerKill);
            text.AppendLine(Line($"  {Clip(v.Name + (v.Caster ? " (casts)" : string.Empty), 34),-34} {v.Wcid,6} {v.Level,4} {v.Health,6} {defence,4} {v.Xp,10:N0} {Clip(best, 20),-20} {(double.IsNaN(lands) ? "-" : Line($"{lands:P0}")),6} {count,6:0.0} {v.SecondsPerKill,6:0.0} {spent,6:0} {v.XpPerSecond,7:N0} {v.Incoming,8:0.00} {v.LossPerKill,11:0.0} {v.BiggestHit,7} {v.Death1,7:P1} {where.Company,5:0.0} {v.DeathAt(where.Company),9:P1} {where.Count,6:0.#} {where.Blocks,6} {Share(v.DiesPackHealed),16} {Share(v.OutOfManaPack),8}"));
        }

        // Grounds: a landblock's whole population, cleared in turn and waited for.
        text.AppendLine();
        text.AppendLine(Line($"GROUNDS, by experience an hour of {fighting} when she clears the whole landblock over and over (the cycle is the longer of her {fighting} time for all of it and its respawn; walking, looting and recovery not counted)"));
        text.AppendLine("'pack' is the mean number that come at once there; 'dies 1' and 'dies pack' are the slot-weighted chances over the landblock's creatures; 'way in' is the portal the world database places that leads there, with its level limits (outdoor land is walked to).");
        text.AppendLine(GroundsHeader());
        var reach = Reach(her.Level ?? 0);
        var grounds = new List<(double Rate, string Row, bool Open, double WorstDeath, string Tsv, double WorstHealed)>();
        foreach (var block in slots.GroupBy(s => s.Landblock))
        {
            var fought = block.Where(s => verdicts.ContainsKey(s.Wcid) && !double.IsInfinity(verdicts[s.Wcid].SecondsPerKill)).ToList();
            if (fought.Count == 0)
            {
                continue;
            }

            var count = fought.Sum(s => s.Count);
            var xp = fought.Sum(s => s.Count * verdicts[s.Wcid].Xp);
            var castTime = fought.Sum(s => s.Count * verdicts[s.Wcid].SecondsEach);
            var respawns = fought.Where(s => !double.IsNaN(s.Delay)).Select(s => s.Delay + (s.Tick / 2)).ToList();
            var respawn = respawns.Count == 0 ? double.NaN : respawns.Max();
            var cycle = double.IsNaN(respawn) ? castTime : Math.Max(castTime, respawn);
            var rate = xp / cycle * 3600 / 1e6;
            var incoming = fought.Sum(s => s.Count * verdicts[s.Wcid].Incoming) / count;
            var dies1 = fought.Sum(s => s.Count * verdicts[s.Wcid].Death1) / count;
            var pack = fought.Sum(s => s.Count * s.Company) / count;
            var diesPack = fought.Sum(s => s.Count * verdicts[s.Wcid].DeathAt(s.Company)) / count;
            var wayIn = block.Any(s => !s.Indoor) && !reach.ContainsKey(block.Key) ? "outdoor land" : reach.GetValueOrDefault(block.Key, "NO PLACED PORTAL");
            var open = !wayIn.StartsWith("SHUT", StringComparison.Ordinal) && !wayIn.StartsWith("UNPLACED", StringComparison.Ordinal) && !wayIn.StartsWith("NO PLACED", StringComparison.Ordinal)
                && !wayIn.StartsWith("QUEST FLAG", StringComparison.Ordinal);

            // The worst death chance at its own pack size among the creatures that make up at least a twentieth of the landblock.
            var worst = fought.GroupBy(s => s.Wcid).Where(g => g.Sum(s => s.Count) >= count / 20)
                .Select(g => verdicts[g.Key].DeathAt(g.Sum(s => s.Count * s.Company) / g.Sum(s => s.Count))).DefaultIfEmpty(0).Max();
            var mostly = string.Join(", ", fought.GroupBy(s => verdicts[s.Wcid].Name).OrderByDescending(g => g.Sum(s => s.Count)).Take(3).Select(g => Line($"{g.Sum(s => s.Count):0.#} {g.Key}")));
            // With her heals: slot-weighted as dies pack is, and the worst share of fights not won (dead or out of mana) among the creatures that make up a twentieth of it.
            var diesHealed = fought.Sum(s => s.Count * verdicts[s.Wcid].DiesPackHealed) / count;
            var outOfMana = fought.Sum(s => s.Count * verdicts[s.Wcid].OutOfManaPack) / count;
            var worstHealed = fought.GroupBy(s => s.Wcid).Where(g => g.Sum(s => s.Count) >= count / 20).Select(g => verdicts[g.Key].NotWonHealed).DefaultIfEmpty(0).Max();
            grounds.Add((rate, Line($"  0x{block.Key:X4}    {Clip(names.GetValueOrDefault(block.Key, string.Empty), 30),-30} {count,6:0.#} {xp,12:N0} {castTime,8:0} s {(double.IsNaN(respawn) ? "none" : Line($"{respawn:0} s")),8} {rate,7:0.00} {incoming,8:0.00} {pack,5:0.0} {dies1,7:P1} {diesPack,9:P1} {Clip(wayIn, 34),-34} {Clip(mostly, 70),-40} {Share(diesHealed),16} {Share(outOfMana),8}"), open, worst,
                Line($"0x{block.Key:X4}\t{names.GetValueOrDefault(block.Key, string.Empty)}\t{count:0.#}\t{xp:0}\t{castTime:0}\t{(double.IsNaN(respawn) ? string.Empty : Line($"{respawn:0}"))}\t{rate:0.00}\t{incoming:0.00}\t{pack:0.0}\t{dies1:0.000}\t{diesPack:0.000}\t{worst:0.000}\t{wayIn}\t{mostly}\t{diesHealed:0.000}\t{outOfMana:0.000}\t{worstHealed:0.000}"), worstHealed));
        }

        foreach (var ground in grounds.OrderByDescending(g => g.Rate).Take(options.Top))
        {
            text.AppendLine(ground.Row);
        }

        text.AppendLine();
        text.AppendLine(Line($"GROUNDS OPEN TO HER NOW (level {her.Level}) WHERE ITS PACKS DO NOT KILL HER: a placed portal lets her in at her level and asks no quest flag (or it is outdoor land), and no creature that makes up a twentieth of it killed her in more than 1 of 200 fights against its own pack size, from full health with no healing"));
        text.AppendLine(GroundsHeader());
        foreach (var ground in grounds.Where(g => g.Open && g.WorstDeath <= 0.005).OrderByDescending(g => g.Rate).Take(options.Top))
        {
            text.AppendLine(ground.Row);
        }

        text.AppendLine();
        if (fighter is null)
        {
            text.AppendLine(Line($"GROUNDS OPEN TO HER NOW (level {her.Level}) WHERE ITS PACKS DO NOT KILL HER WITH HER HEALS: as above, with the fight played by her own rules (InFight.cs): no creature that makes up a twentieth of it ended more than 1 fight in 100 against its own pack with her dead or out of mana"));
            text.AppendLine(GroundsHeader());
            foreach (var ground in grounds.Where(g => g.Open && g.WorstHealed <= 0.01).OrderByDescending(g => g.Rate).Take(options.Top))
            {
                text.AppendLine(ground.Row);
            }
        }
        else
        {
            text.AppendLine("GROUNDS WHERE ITS PACKS DO NOT KILL HER WITH HER HEALS: " + SwingReport.NoHeals);
        }

        if (failed > 0 || notes.Count > 0)
        {
            text.AppendLine();
            text.AppendLine(Line($"NOT SIMULATED ({notes.Count} notes; the first 12):"));
            foreach (var note in notes.Take(12))
            {
                text.AppendLine("  " + note);
            }
        }

        var report = text.ToString();
        Console.Write(report);
        var outFile = options.Out ?? Path.Combine(Checkout.Innermost(), "cache", "fight-sim", Line($"rank-{her.Name}-{options.MinLevel}-{(options.MaxLevel == int.MaxValue ? "any" : options.MaxLevel.ToString(CultureInfo.InvariantCulture))}.txt"));
        Directory.CreateDirectory(Path.GetDirectoryName(outFile)!);
        File.WriteAllText(outFile, report);
        var table = new StringBuilder("wcid\tname\tlevel\thealth\tmagic_defense\txp\tspell\tland\tcasts\tseconds\tmana\txp_per_s\thp_per_s_in\tloss_a_kill\tbiggest\tdies_1\tdies_2\tdies_3\tdies_4\tdies_5\tdies_6\tpack\tdies_pack\tcaster\tslots\tlandblocks\tdies_pack_healed\tout_of_mana_pack");
        table.Append(fighter is null ? "\n" : "\tswing\tmelee_defense\tswing_lands\tswings\tstamina\tswing_recovery_s\n");
        foreach (var v in verdicts.Values.OrderByDescending(v => v.XpPerSecond))
        {
            var where = bySlots.GetValueOrDefault(v.Wcid);
            table.AppendLine(Line($"{v.Wcid}\t{v.Name}\t{v.Level}\t{v.Health}\t{v.MagicDefense}\t{v.Xp:0}\t{v.Spell}\t{v.Land:0.000}\t{v.CastsPerKill:0.00}\t{v.SecondsPerKill:0.0}\t{v.ManaPerKill:0.0}\t{v.XpPerSecond:0}\t{v.Incoming:0.00}\t{v.LossPerKill:0.0}\t{v.BiggestHit}\t{string.Join("\t", v.Death.Select(d => d.ToString("0.000", CultureInfo.InvariantCulture)))}\t{where.Company:0.0}\t{v.DeathAt(where.Company):0.000}\t{v.Caster}\t{where.Count:0.#}\t{where.Blocks}\t{v.DiesPackHealed:0.000}\t{v.OutOfManaPack:0.000}{(v.Swing is { } s ? Line($"\t{s.Name}\t{s.MeleeDefense}\t{s.Lands:0.000}\t{s.PerKill:0.00}\t{s.StaminaPerKill:0.0}\t{s.Recovery:0.00}") : string.Empty)}"));
        }

        File.WriteAllText(Path.ChangeExtension(outFile, ".tsv"), table.ToString());
        File.WriteAllText(Path.ChangeExtension(outFile, ".grounds.tsv"),
            "landblock\tname\tslots\txp_a_clear\tcast_seconds\trespawn_seconds\tm_xp_per_h\thp_per_s_in\tpack\tdies_1\tdies_pack\tworst_dies_pack\tway_in\tmostly\tdies_pack_healed\tout_of_mana_pack\tworst_not_won_healed\n" + string.Join("\n", grounds.OrderByDescending(g => g.Rate).Select(g => g.Tsv)) + "\n");
        Console.Error.WriteLine($"written: {outFile}, its .tsv (every creature class) and its .grounds.tsv (every landblock)");
        return 0;
    }

    /// <summary>A name for each landblock a portal leads into (the portal's name without "Portal"), and the repository's ground profiles' names over them.</summary>
    private static Dictionary<ushort, string> GroundNames()
    {
        var names = new Dictionary<ushort, string>();
        using var world = new WorldDbContext();
        var destinations = from p in world.WeeniePropertiesPosition
                           where p.PositionType == (ushort)PositionType.Destination
                           join n in world.WeeniePropertiesString on p.ObjectId equals n.ObjectId
                           where n.Type == (ushort)PropertyString.Name
                           select new { p.ObjCellId, n.Value };
        foreach (var group in destinations.AsEnumerable().GroupBy(d => (ushort)(d.ObjCellId >> 16)))
        {
            var name = group.GroupBy(d => d.Value).OrderByDescending(g => g.Count()).First().Key;
            names[group.Key] = name.Replace(" Portal", string.Empty, StringComparison.Ordinal).Replace("Portal to ", string.Empty, StringComparison.Ordinal);
        }

        var profiles = Path.Combine(Checkout.Innermost(), "src", "Lifestone.Client", "Session", "Grounds", "profiles");
        if (Directory.Exists(profiles))
        {
            foreach (var file in Directory.EnumerateFiles(profiles, "*.json"))
            {
                var json = File.ReadAllText(file);
                var name = NameField().Match(json);
                var block = LandblockField().Match(json);
                if (name.Success && block.Success)
                {
                    names[ushort.Parse(block.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)] = name.Groups[1].Value + " (profile)";
                }
            }
        }

        return names;
    }

    /// <summary>
    /// For each landblock a portal leads into: the portal the world database places most often that she may use at <paramref name="level"/> (its MinLevel and MaxLevel, PropertyInt 86 and 87) and that asks no quest
    /// flag (QuestRestriction), else a placed portal that asks one (named: whether she holds it is not read), else the portal she may not use yet with its limits, else a portal that exists but is placed nowhere
    /// (reached by a gem, a summon or a quest, or not at all).
    /// </summary>
    private static Dictionary<ushort, string> Reach(int level)
    {
        using var world = new WorldDbContext();
        var destinations = world.WeeniePropertiesPosition.Where(p => p.PositionType == (ushort)PositionType.Destination).Select(p => new { p.ObjectId, p.ObjCellId }).ToList();
        var portalNames = world.WeeniePropertiesString.Where(n => n.Type == (ushort)PropertyString.Name).Select(n => new { n.ObjectId, n.Value }).ToList().GroupBy(n => n.ObjectId).ToDictionary(g => g.Key, g => g.First().Value);
        var limits = world.WeeniePropertiesInt.Where(i => i.Type == (ushort)PropertyInt.MinLevel || i.Type == (ushort)PropertyInt.MaxLevel).Select(i => new { i.ObjectId, i.Type, i.Value }).ToList();
        var min = limits.Where(l => l.Type == (ushort)PropertyInt.MinLevel).GroupBy(l => l.ObjectId).ToDictionary(g => g.Key, g => g.First().Value);
        var max = limits.Where(l => l.Type == (ushort)PropertyInt.MaxLevel).GroupBy(l => l.ObjectId).ToDictionary(g => g.Key, g => g.First().Value);
        var placed = world.LandblockInstance.GroupBy(i => i.WeenieClassId).Select(g => new { g.Key, Count = g.Count() }).ToDictionary(g => g.Key, g => g.Count);
        var quest = world.WeeniePropertiesString.Where(n => n.Type == (ushort)PropertyString.QuestRestriction).Select(n => new { n.ObjectId, n.Value }).ToList().GroupBy(n => n.ObjectId)
            .ToDictionary(g => g.Key, g => g.First().Value);
        var reach = new Dictionary<ushort, string>();
        foreach (var group in destinations.GroupBy(d => (ushort)(d.ObjCellId >> 16)))
        {
            var portals = group.Select(d => d.ObjectId).Distinct().Select(id => new
            {
                Name = portalNames.GetValueOrDefault(id, "portal " + id),
                Min = min.GetValueOrDefault(id),
                Max = max.GetValueOrDefault(id),
                Placed = placed.GetValueOrDefault(id),
                Quest = quest.GetValueOrDefault(id, string.Empty),
            }).ToList();
            string Limits(int lo, int hi) => (lo > 0, hi > 0) switch
            {
                (true, true) => Line($"level {lo}-{hi}"),
                (true, false) => Line($"level {lo}+"),
                (false, true) => Line($"to level {hi}"),
                _ => "any level",
            };
            var usable = portals.Where(p => p.Placed > 0 && level >= p.Min && (p.Max <= 0 || level <= p.Max)).OrderByDescending(p => p.Placed).ToList();
            var open = usable.FirstOrDefault(p => p.Quest.Length == 0);
            var flagged = usable.FirstOrDefault();
            var shut = portals.Where(p => p.Placed > 0).OrderBy(p => p.Min).FirstOrDefault();
            reach[group.Key] = open != null ? Line($"{open.Name} ({Limits(open.Min, open.Max)})")
                : flagged != null ? Line($"QUEST FLAG {flagged.Quest}: {flagged.Name} ({Limits(flagged.Min, flagged.Max)})")
                : shut != null ? Line($"SHUT TO HER: {shut.Name} ({Limits(shut.Min, shut.Max)})")
                : Line($"UNPLACED: {portals[0].Name} ({Limits(portals[0].Min, portals[0].Max)})");
        }

        return reach;
    }

    [GeneratedRegex("\"name\":\\s*\"([^\"]+)\"")]
    private static partial Regex NameField();

    [GeneratedRegex("landblock 0x([0-9A-Fa-f]{4})")]
    private static partial Regex LandblockField();

    private static string Clip(string text, int width) => text.Length <= width ? text : text[..(width - 1)] + "~";

    /// <summary>What a creature's fights must leave of her as they found it: her three maximums and how many enchantments she holds.</summary>
    internal static (uint Health, uint Stamina, uint Mana, int Enchantments) HerState(Player her) =>
        (her.Health.MaxValue, her.Stamina.MaxValue, her.Mana.MaxValue, her.Biota.PropertiesEnchantmentRegistry?.Count ?? 0);

    /// <summary>What <see cref="HerState"/> reads otherwise, in words.</summary>
    internal static string Changed((uint Health, uint Stamina, uint Mana, int Enchantments) was, (uint Health, uint Stamina, uint Mana, int Enchantments) now) =>
        Line($"maximum health {was.Health} -> {now.Health}, stamina {was.Stamina} -> {now.Stamina}, mana {was.Mana} -> {now.Mana}, enchantments {was.Enchantments} -> {now.Enchantments}");

    /// <summary>A share in percent, or "-" when it was not played.</summary>
    private static string Share(double share) => double.IsNaN(share) ? "-" : share.ToString("P1", CultureInfo.InvariantCulture);

    /// <summary>The grounds tables' header.</summary>
    private static string GroundsHeader() =>
        Line($"  {"landblock",-9} {"name",-30} {"slots",6} {"xp a clear",12} {"cast time",10} {"respawn",8} {"M xp/h",7} {"hp/s in",8} {"pack",5} {"dies 1",7} {"dies pack",9} {"way in",-34} {"mostly",-40} {"dies pack healed",16} {"oom pack",8}");

    private static string Line(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}

/// <summary>The checkout the tool runs in.</summary>
internal static class Checkout
{
    /// <summary>The nearest enclosing folder that holds Lifestone.slnx (the worktree when run from one).</summary>
    public static string Innermost()
    {
        for (var dir = new DirectoryInfo(Environment.CurrentDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Lifestone.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new ArgumentException("run it from inside a Lifestone checkout, or pass --out");
    }
}
