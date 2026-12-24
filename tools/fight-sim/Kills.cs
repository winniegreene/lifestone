using System.Globalization;
using System.Text.Json;
using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Entity.Models;
using ACE.Database;
using ACE.Server.Managers;
using ACE.Server.Physics.Animation;
using ACE.Server.WorldObjects;

namespace Lifestone.FightSim;

/// <summary>
/// M7 maps (docs/dungeon-maps.md): her numbers against every creature kind the dungeon maps place, for the maps' spot ranking (the world walk's <c>spots</c> verb). For each weenie class of the list (the maps run's
/// <c>wcids.txt</c>): the rank's own evaluation (<see cref="Ranking.Evaluate"/>: her fastest bolt, seconds a kill, her chance of dying with one to six on her at once), the experience a kill gives her, her cast range with that
/// bolt (ACE's <c>Player.VerifySpellRange</c>, Player_Magic.cs:481-506 @95ef426d: <c>min(BaseRangeConstant + (init + ranks) x BaseRangeMod, MaxRadarRange_Outdoors)</c>) and the bolt's speed (its projectile weenie's
/// MaximumVelocity, PropertyFloat 26). The ranking's open-ground bar (a death chance of 0.005, as <c>rank</c> keeps a ground open) goes with them. Writes one JSON file; reads no database it could write.
/// </summary>
internal static class Kills
{
    /// <summary>The death chance at or under which a pack is one she survives: <c>rank</c>'s open-ground bar (Rank.cs).</summary>
    private const double DeathBar = 0.005;

    /// <summary>With <c>--healed</c>: the share of fights not won at or under which a pack is one she can run, <c>rank</c>'s healed bar ("no creature ... ended more than 1 fight in 100 ... dead or out of mana", Rank.cs).</summary>
    public const double HealedBar = 0.01;

    /// <summary>With <c>--healed</c>: the fights with her heals at each of one to six on her (<c>--healed-fights</c>); 200 resolve the 1-in-100 bar to two fights.</summary>
    public const int DefaultHealedFights = 200;

    private static readonly string NeverKilled = Line($"null for a creature he does not kill: no swing of his hurts it, or it still stands after {SwingFights.MostSwings:N0} swings");

    /// <summary>Why a field of a swordsman's row holds null.</summary>
    private static readonly Dictionary<string, string> SwingNulls = new(StringComparer.Ordinal)
    {
        ["spell"] = "he swings, he casts no bolt: swing names the height, the power and the animation",
        ["land"] = "the chance a bolt is not resisted: swing_lands is the chance a strike lands, against melee_defense",
        ["opener"] = "no spell opens his fight",
        ["opener_casts_per_kill"] = "no spell opens his fight",
        ["bolt_m_per_s"] = "a swing has no flight",
        ["death_bolts_only"] = "he has no bolt: death is his race with no heals",
        ["dies_healed"] = "TODO(fight-sim-swing-heals)",
        ["out_of_mana_healed"] = "TODO(fight-sim-swing-heals)",
        ["mana_per_kill"] = "a swing costs no mana: stamina_per_kill",
        ["health_per_s"] = "TODO(fight-sim-swing-heals): how he heals between kills is not known, so a reader counts no rest for him",
        ["mana_per_health"] = "TODO(fight-sim-swing-heals)",
        ["mana_per_s"] = "a swing costs no mana",
        ["seconds_per_kill"] = NeverKilled,
        ["loss_per_kill"] = NeverKilled,
        ["swings_per_kill"] = NeverKilled,
        ["stamina_per_kill"] = NeverKilled,
        ["swing_recovery_s"] = NeverKilled,
        ["swing_lands"] = "null when swing is none: no swing of his hurts it, and none is picked",
    };

    public static int Run(Options options)
    {
        var list = options.WcidList ?? throw new ArgumentException("kills needs --wcid-list FILE (the maps run's wcids.txt) and --kills-file FILE");
        var path = options.KillsFile ?? throw new ArgumentException("kills needs --kills-file FILE");
        var wcids = File.ReadLines(list).Select(l => l.Trim()).Where(l => l.Length > 0).Select(l => uint.Parse(l, CultureInfo.InvariantCulture)).Distinct().Order().ToArray();
        if (options.Healed && options.HealedFights is null)
        {
            options = options with { HealedFights = DefaultHealedFights };
        }

        var her = World.RestoreHer(options);
        var fighter = Swings.Wields(her) ? SwingFighter.Of(her) : null;
        var herFight = options.Healed && fighter is null ? HerFight.Of(her, options.CastOverhead, World.TriedIds(options.With)).Playing(options.Ends, options.StartHealth, options.StartStamina, options.StartMana, options.Starts) : null;
        var xpModifier = her.GetXPAndLuminanceModifier(XpType.Kill) * PropertyManager.GetDouble("xp_modifier").Item;
        var war = her.GetCreatureSkill(Skill.WarMagic);
        var initPlusRanks = war.InitLevel + war.Ranks;
        var (level, runSkill, jumpSkill, maxHealth) = (her.Level ?? 0, her.GetCreatureSkill(Skill.Run).Current, her.GetCreatureSkill(Skill.Jump).Current, her.Health.MaxValue);
        var quests = World.PortalQuests(her, options.Quests);
        var herState = Ranking.HerState(her);
        var drift = new List<string>();
        var rows = new List<object>();
        var done = 0;
        foreach (var wcid in wcids)
        {
            if (++done % 200 == 0)
            {
                Console.Error.WriteLine(Line($"  {done} of {wcids.Length} creature classes..."));
            }

            // Every creature meets the same her: one that leaves her changed (a debuff that outlived its sampled fights, a dispel) is named, and she is restored afresh for the next (rank's TODO(fight-sim-rank-her-drift)).
            var now = Ranking.HerState(her);
            if (now != herState)
            {
                drift.Add(Line($"her state changed after the creature before weenie {wcid}: {Ranking.Changed(herState, now)}; restored afresh"));
                her = World.RestoreHer(options);
                fighter = fighter is null ? null : SwingFighter.Of(her);
                herFight = options.Healed && fighter is null ? HerFight.Of(her, options.CastOverhead, World.TriedIds(options.With)).Playing(options.Ends, options.StartHealth, options.StartStamina, options.StartMana, options.Starts) : null;
                var fresh = Ranking.HerState(her);
                if (fresh != herState)
                {
                    drift.Add(Line($"TODO(fight-sim-restore-differs): restored afresh she reads maximum health {fresh.Health}, stamina {fresh.Stamina}, mana {fresh.Mana}, enchantments {fresh.Enchantments}, not the run's start; the creatures after meet this her"));
                }

                herState = fresh;
            }

            try
            {
                var monster = World.BuildCreature(wcid);
                if (!(monster.GetProperty(PropertyBool.Attackable) ?? true))
                {
                    // ACE still wakes one with a TargetingTactic, and it fights (Creature.AlertMonster, Creature_Combat.cs:1129-1132): written, so a pack with it is not judged safe.
                    rows.Add(new { wcid, name = monster.Name, attackable = false, targeting_tactic = (int)monster.TargetingTactic });
                    monster.Destroy(false);
                    continue;
                }

                if (monster.Health.MaxValue == 0)
                {
                    rows.Add(new { wcid, name = monster.Name, error = Line($"TODO(fight-sim-no-health): weenie {wcid} has no health; not fought") });
                    monster.Destroy(false);
                    continue;
                }

                // Its death animation (Creature_Death.cs:94-136: from Ready to Dead in the NonCombat stance, the motion table's own length), after which the slot's delay starts.
                var deathSeconds = monster.MotionTableId != 0 ? MotionTable.GetAnimationLength(monster.MotionTableId, MotionStance.NonCombat, MotionCommand.Ready, MotionCommand.Dead) : (float?)null;
                if (fighter is not null)
                {
                    rows.Add(SwingRow(Ranking.EvaluateSwing(her, monster, options, xpModifier, fighter), deathSeconds));
                    monster.Destroy(false);
                    continue;
                }

                var bolts = Strikes.ClientBolts(her, options.With, null, monster, options.InHand, options.Distance); // the client's war pick at this creature (WarCap.LiveSpells)
                var v = Ranking.Evaluate(her, monster, bolts, options, xpModifier, herFight, healedSizes: herFight is null ? 0 : 6);

                // Her recovery between kills (matchup's all-in): her heals on it and their mana, her own regeneration and the stamina-to-mana dance.
                var (_, healthPerSecond, manaPerHealth, manaPerSecond) = Economy.Report(her, monster);
                monster.Destroy(false);
                var spell = bolts.FirstOrDefault(b => b.Name == v.Spell);
                var reach = spell is null ? (double?)null : Math.Min(spell.BaseRangeConstant + (initPlusRanks * spell.BaseRangeMod), Player.MaxRadarRange_Outdoors);
                var speed = spell is null ? null : DatabaseManager.World.GetCachedWeenie(spell.Wcid)?.GetProperty(PropertyFloat.MaximumVelocity);
                rows.Add(new
                {
                    wcid,
                    name = v.Name,
                    level = v.Level,
                    xp = v.Xp,
                    spell = v.Spell,
                    // dungeon-fit's "bolts land" column: its Magic Defense as ACE reads it (Creature.GetEffectiveMagicDefense, its buffs in) and the chance that bolt is not resisted (TryResistSpell's MagicDefenseCheck on her
                    // War Magic, WorldObject_Magic.cs:104-168 @95ef426d); the fizzles are apart, and both are already in seconds_per_kill.
                    magic_defense = v.MagicDefense,
                    land = spell is null ? (double?)null : v.Land,
                    seconds_per_kill = double.IsFinite(v.SecondsPerKill) ? v.SecondsPerKill : (double?)null, // the fight's opener in it (docs/fight-sim.md, "The opener")
                    opener = v.Opener.Length > 0 ? v.Opener : null,
                    opener_casts_per_kill = v.OpenerCasts,
                    reach_m = reach,
                    bolt_m_per_s = speed,
                    death = v.HealedNotWon ?? v.Death, // what the spot ranking reads: with --healed the share not won with her heals, else the bolts-only race
                    death_bolts_only = v.Death,
                    dies_healed = v.HealedDies,
                    out_of_mana_healed = v.HealedOutOfMana,
                    mana_per_kill = double.IsFinite(v.ManaPerKill) ? v.ManaPerKill : (double?)null,
                    loss_per_kill = double.IsFinite(v.LossPerKill) ? v.LossPerKill : (double?)null,
                    health_per_s = healthPerSecond,
                    mana_per_health = manaPerHealth,
                    mana_per_s = manaPerSecond,
                    death_anim_s = deathSeconds,
                    notes = v.Notes,
                });
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                rows.Add(new { wcid, error = Line($"TODO(fight-sim-creature-{wcid}): ACE could not fight weenie {wcid} offline ({e.GetType().Name}: {e.Message.Split('\n')[0]})") });
            }
        }

        var stand = string.Join(string.Empty, new[] { ("--set", options.Set), ("--bars", options.Bars), ("--wield", options.Wield), ("--wear", options.Wear), ("--enchant", options.Enchant), ("--with", options.With), ("--quests", options.Quests), ("--in-hand", options.InHand) }.Where(o => o.Item2 is not null).Select(o => Line($" {o.Item1} \"{o.Item2}\"")))
            + string.Join(string.Empty, new[] { ("--distance", options.Distance), ("--hands-wait", options.HandsWait), ("--send-wait", options.SendWait), ("--turn-degrees", options.TurnDegrees) }.Where(o => o.Item2 > 0).Select(o => Line($" {o.Item1} {o.Item2}")));
        var healed = !options.Healed ? string.Empty : fighter is null ? Line($" --healed ({options.HealedFights} fights with her heals at one to six on her, InFight.cs)") : " --healed (no heal is played: TODO(fight-sim-swing-heals))";
        var evaluated = fighter is null ? Line($"Ranking.Evaluate; War Magic init+ranks {initPlusRanks}") : Line($"Ranking.EvaluateSwing; {SwingReport.Held(her)} in his hands, {SwingReport.Tried(options)}");
        var file = JsonSerializer.SerializeToNode(new
        {
            character = her.Name,
            level, // as --set leaves it: the spot ranking opens a portal's level limits by it
            run_skill = runSkill, // her Run and Jump as ACE holds them now, buffs in (CreatureSkill.Current): the maps' spot ranking turns them into her jump's flight
            jump_skill = jumpSkill,
            max_health = maxHealth, // her health as ACE holds it, buffs in: the maps' ranking judges a drop's falling damage against it
            source = Line($"fight-sim kills --her {her.Name}{stand}{healed} (ACE's combat code offline, {evaluated}; each creature's attacks over {options.Fights} fights of {options.FightSeconds:0} s on {Blows.Spawns} spawns, ACE's rolls seeded, seed {options.Seed})"),
            kill_ends = options.Ends.Describe(), // seconds_per_kill runs from the client's first try to the killing strike (docs/fight-sim.md, "The kill")
            death_model = fighter is not null ? "no heals: the race with his stamina and his own regeneration counted; " + SwingReport.NoHeals
                : options.Healed ? "healed: the share of fights not won with her heals (dead, out of mana or stalled)" : "bolts only: the race with no heal and no mana count",
            death_bar = options.Healed && fighter is null ? HealedBar : DeathBar,
            quests, // the spot ranking opens a quest-held portal by these (World.PortalQuests)
            her_restored = drift,
            creatures = rows,
        })!;
        if (fighter is not null)
        {
            file["swings"] = JsonSerializer.SerializeToNode(new
            {
                reach_m = Line($"within {Player.StickyDistance:0.0} m of the creature, body to body (GetCylinderDistance), and with nothing between them ACE starts his swing with no walk (Player_Melee.cs StickyDistance; under {Player.MeleeDistance:0.0} m, MeleeDistance, whatever stands between); farther, the server walks him to it first"),
                null_fields = SwingNulls,
                not_played = SwingReport.Gaps(her, options),
            });
            Console.WriteLine(SwingReport.NoHeals);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, file.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        foreach (var line in drift)
        {
            Console.WriteLine("TODO(fight-sim-her-drift): " + line);
        }

        Console.WriteLine(Line($"kills: {her.Name} level {level}: {rows.Count} creature classes written to {path}; her restored afresh {drift.Count} times"));
        return 0;
    }

    /// <summary>A swordsman's row: a bolt row's fields, null where only a bolt or a heal fills one (<see cref="SwingNulls"/>), and his swing's own after them.</summary>
    private static object SwingRow(Verdict v, float? deathSeconds)
    {
        static double? Finite(double value) => double.IsFinite(value) ? value : null;
        var swing = v.Swing!;
        return new
        {
            wcid = v.Wcid,
            name = v.Name,
            level = v.Level,
            xp = v.Xp,
            spell = (string?)null,
            magic_defense = v.MagicDefense,
            land = (double?)null,
            seconds_per_kill = Finite(v.SecondsPerKill), // to the strike that kills it, as a bolt's: swing_recovery_s is apart
            opener = (string?)null,
            opener_casts_per_kill = (double?)null,
            reach_m = Player.StickyDistance,
            bolt_m_per_s = (double?)null,
            death = v.Death,
            death_bolts_only = (double[]?)null,
            dies_healed = (double[]?)null,
            out_of_mana_healed = (double[]?)null,
            mana_per_kill = (double?)null,
            loss_per_kill = Finite(v.LossPerKill),
            health_per_s = (double?)null,
            mana_per_health = (double?)null,
            mana_per_s = (double?)null,
            death_anim_s = deathSeconds,
            notes = v.Notes,
            swing = swing.Name,
            swing_lands = Finite(swing.Lands),
            melee_defense = swing.MeleeDefense,
            swings_per_kill = Finite(swing.PerKill),
            stamina_per_kill = Finite(swing.StaminaPerKill),
            swing_recovery_s = Finite(swing.Recovery),
        };
    }

    private static string Line(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
