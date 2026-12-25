// Follows ACEmulator/ACE@95ef426d Source/ACE.Server/WorldObjects/Player_Melee.cs (HandleActionTargetedMeleeAttack, Attack, DoSwingMotion), Player_Combat.cs (DamageTarget, OnEvade, TakeDamage), Creature_Vitals.cs
// (VitalHeartBeat) and Managers/WorldManager.cs (UpdateWorld) (AGPL-3.0): the order and timing of a player's melee swings and what they and the blows on him cost in stamina, re-expressed around calls into ACE's own
// functions. No ACE source is copied (docs/third-party/fight-sim.md).

using System.Globalization;
using System.Text;
using ACE.Entity.Enum;
using ACE.Server.Entity;
using ACE.Server.Managers;
using ACE.Server.Physics.Animation;
using ACE.Server.WorldObjects;

namespace Lifestone.FightSim;

/// <summary>A swing as the server starts it (docs/fight-sim.md, "The swing").</summary>
/// <param name="Motion">The animation ACE picks for the height and the power (Player_Melee.cs GetSwingAnimation).</param>
/// <param name="Attack">The weapon's attack type at that power (WorldObject_Weapon.cs GetAttackType).</param>
/// <param name="Speed">The animation's speed (Creature_Combat.cs GetAnimSpeed, and DoSwingMotion's fifth more with two weapons).</param>
/// <param name="Length">The animation's seconds at that speed (MotionTable.GetAnimationLength); 0 when the stance has no such swing.</param>
/// <param name="Frames">Where in the animation each strike falls, 0 to 1 (MotionTable.GetAttackFrames).</param>
/// <param name="Stamina">What the swing costs (Player_Combat.cs GetAttackStamina).</param>
internal sealed record SwingMotion(MotionCommand Motion, AttackType Attack, double Speed, double Length, IReadOnlyList<double> Frames, int Stamina)
{
    /// <summary>When each strike falls, seconds from the swing's start: Attack waits for each in turn, and each wait ends on a world pass (<see cref="Swings.OnPass"/>).</summary>
    public IReadOnlyList<double> Strikes { get; } = [.. Frames.Select((_, i) => Enumerable.Range(0, i + 1).Sum(n => Swings.OnPass((Frames[n] - (n == 0 ? 0 : Frames[n - 1])) * Length)))];

    /// <summary>When the animation is over, on the passes.</summary>
    public double End => (Strikes.Count == 0 ? 0 : Strikes[^1]) + Swings.OnPass((1 - (Frames.Count == 0 ? 0 : Frames[^1])) * Length);
}

/// <summary>What one strike of a swing does to the creature, each rolled by ACE (DamageEvent.CalculateDamage).</summary>
/// <param name="Element">The damage type (Player_Combat.cs GetDamageType).</param>
/// <param name="Spawns">By spawn of the creature: the chance a strike lands, and the health loss of each sampled strike that did, rounded as Creature.TakeDamage rounds it.</param>
/// <param name="Passes">The mean share of a landed strike that the creature's armour, shield, resistances and ratings let through.</param>
/// <param name="Landed">The strikes that landed: how many of each size, critical hits apart, the smallest first.</param>
/// <param name="Working">ACE's own working for the first strikes (DamageEvent's fields), when the explain view asked for it.</param>
internal sealed record SwingHits(DamageType Element, IReadOnlyList<(double Lands, int[] Hits)> Spawns, double Passes, IReadOnlyDictionary<(bool Critical, int Size), int> Landed, IReadOnlyList<string> Working)
{
    /// <summary>The chance a strike lands.</summary>
    public double Lands { get; } = Spawns.Average(s => s.Lands);

    /// <summary>The mean health loss a strike, evades counted.</summary>
    public double Mean { get; } = Spawns.Average(s => s.Hits.Length == 0 ? 0 : s.Lands * s.Hits.Average());

    /// <summary>The landed strikes that were critical or were not: how many, the least, the mean and the most.</summary>
    public (int Count, int Least, double Mean, int Most) Hits(bool critical)
    {
        var of = Landed.Where(h => h.Key.Critical == critical).ToList();
        var count = of.Sum(h => h.Value);
        return count == 0 ? (0, 0, 0, 0) : (count, of[0].Key.Size, of.Sum(h => (double)h.Key.Size * h.Value) / count, of[^1].Key.Size);
    }

    /// <summary>A strike at spawn <paramref name="spawn"/>: it lands by ACE's chance, for one of the sampled hits.</summary>
    public int Draw(int spawn, Random random) => Spawns[spawn] is var (lands, hits) && random.NextDouble() < lands && hits.Length > 0 ? hits[random.Next(hits.Length)] : 0;
}

/// <summary>What ACE reads of him for an attack on him, beyond his sheet.</summary>
internal enum Guard
{
    /// <summary>He has stamina, and Recklessness adds nothing to a hit on him.</summary>
    Plain,

    /// <summary>Recklessness adds to a hit on him as it does to his own: he has it trained, and the power on his bar is one it counts at (Player_Combat.cs GetRecklessnessMod).</summary>
    Reckless,

    /// <summary>He is out of stamina: his power and his Melee and Missile Defense read as 0 (Player_Melee.cs PowerLevel, Creature_Combat.cs GetEffectiveDefenseSkill).</summary>
    Spent,
}

/// <summary>One swing he can choose against a creature: a height and a power.</summary>
internal sealed class Swing(SwingsOn on, AttackHeight height, float power)
{
    private readonly SwingMotion?[] _motions = new SwingMotion?[2];
    private readonly SwingHits?[] _hits = new SwingHits?[4];
    private Guard? _guard;
    private SwingVerdict? _kill;

    public AttackHeight Height { get; } = height;

    public float Power { get; } = power;

    public string Name => string.Create(CultureInfo.InvariantCulture, $"{Height} {Power:0.00} {Motion(false).Motion}");

    /// <summary>The swing ACE starts. <paramref name="spent"/>: he is out of stamina, and ACE reads his power as 0 (Player_Melee.cs PowerLevel).</summary>
    public SwingMotion Motion(bool spent) => _motions[spent ? 1 : 0] ??= on.Start(this, spent);

    /// <summary>What a strike of it does, by his stamina at the swing's start (its motion and attack type) and at the strike (its power modifier).</summary>
    public SwingHits Hits(bool spentAtStart, bool spentAtStrike) => _hits[(spentAtStart ? 2 : 0) + (spentAtStrike ? 1 : 0)] ??= on.Strike(this, spentAtStart, spentAtStrike);

    /// <summary>What the attacks on him meet while he fights with it: its power stays on his bar from one swing to the next.</summary>
    public Guard GuardAt(bool spent) => spent ? Guard.Spent : _guard ??= on.GuardWith(this);

    /// <summary>The power bar's refill after the animation, on the passes: the power in seconds, a fifth less with two weapons (Player_Melee.cs Attack). None when he is out of stamina at the animation's end.</summary>
    public double Refill => Swings.OnPass(Power * Swings.RefillShare(on.Him));

    /// <summary>From one swing's start to the next, with stamina to spare.</summary>
    public double Seconds => Motion(false).End + Refill;

    /// <summary>The mean health a swing takes, every strike of it and its evades counted.</summary>
    public double Damage => Hits(false, false).Mean * Motion(false).Strikes.Count;

    public double DamagePerSecond => Damage / Seconds;

    /// <summary>His kills with it and nothing attacking him.</summary>
    public SwingVerdict Kill => _kill ??= SwingFights.Play(on.Fighter, [new SwingFoe(on, this)], attacked: false, 4000, 20261115);
}

/// <summary>His swings at one creature, and its attacks on him: every read is made with his stamina full or at 0, and his stamina is put back after it.</summary>
internal sealed class SwingsOn : IDisposable
{
    private readonly Options _options;
    private readonly int _strikes;
    private readonly IReadOnlyList<Creature> _spawns;
    private readonly (BlowReport Plain, BlowReport Race, BlowLog Log)?[] _blows = new (BlowReport, BlowReport, BlowLog)?[3];

    /// <param name="him">The player, a melee weapon in his hand (<see cref="Swings.Wields"/>).</param>
    /// <param name="monster">The creature.</param>
    /// <param name="options">The command's options.</param>
    /// <param name="strikes">How many strikes each swing is sampled with, over the creature's spawns.</param>
    /// <param name="fighter">His side of a fight, when it is read already.</param>
    public SwingsOn(Player him, Creature monster, Options options, int strikes, SwingFighter? fighter = null)
    {
        (Him, Monster, _options, _strikes) = (him, monster, options, strikes);
        Fighter = fighter ?? SwingFighter.Of(him);
        _spawns = [monster, .. Enumerable.Range(1, Blows.Spawns - 1).Select(s => World.BuildCreature(monster.WeenieClassId, s))];
        foreach (var spawn in _spawns)
        {
            Blows.Ready(spawn); // a creature's own shield and its weapon's defence count only in its fight mode (Creature_Combat.cs GetShieldMod, WorldObject_Weapon.cs GetWeaponMeleeDefenseModifier)
        }

        Ends = KillEndsOn.Of(him, monster, options.Ends);
        Regen = Commands.RegenPerTick(monster);
        All = [.. Swings.Heights.SelectMany(h => Swings.PowersWith(options.Power).Select(p => new Swing(this, h, p))).Where(s => s.Motion(false).Strikes.Count > 0)];
        Best = All.Where(s => s.Damage > 0).MaxBy(s => s.DamagePerSecond);
        Cheaper = Best is null ? null : All.Where(s => s.Motion(false).Stamina < Best.Motion(false).Stamina && Best.DamagePerSecond < Swings.CheaperWithin * s.DamagePerSecond)
            .OrderBy(s => s.Motion(false).Stamina).ThenByDescending(s => s.DamagePerSecond).FirstOrDefault();
        With = Best ?? All.FirstOrDefault() ?? new Swing(this, AttackHeight.Medium, 1.0f);
    }

    public Player Him { get; }

    public Creature Monster { get; }

    public SwingFighter Fighter { get; }

    /// <summary>The waits and turns before his first swing at it.</summary>
    public KillEndsOn Ends { get; }

    public int Health => (int)Monster.Health.MaxValue;

    /// <summary>The health it regains at each of its heartbeats.</summary>
    public double Regen { get; }

    /// <summary>Every height and power his stance has a swing for.</summary>
    public IReadOnlyList<Swing> All { get; }

    /// <summary>The swing with the most damage a second, or null when none hurts it.</summary>
    public Swing? Best { get; }

    /// <summary>The swing he fights it with: the best one, or another when none hurts it.</summary>
    public Swing With { get; }

    /// <summary>The swing that costs the least stamina of those the best one beats by less than <see cref="Swings.CheaperWithin"/>; null when none costs less than the best.</summary>
    public Swing? Cheaper { get; }

    /// <summary>The swing as ACE starts it in his stance (DoSwingMotion's reads).</summary>
    internal SwingMotion Start(Swing swing, bool spent) => Swings.Start(Him, swing.Height, swing.Power, spent);

    /// <summary>
    /// The strikes of <paramref name="swing"/>, as many on each spawn, half of them from its left front and half from its right (<see cref="Swings.Face"/>). The evade chance is read off a strike as ACE makes it; the sampled
    /// ones are made with Overpower, which only passes ACE's evade roll by (DamageEvent.cs DoCalculateDamage), so none is spent on an evade. Every swing is struck with the same rolls: two differ by what they do and not by
    /// their draws.
    /// </summary>
    internal SwingHits Strike(Swing swing, bool spentAtStart, bool spentAtStrike)
    {
        Swings.Start(Him, swing.Height, swing.Power, spentAtStart); // leaves the attack type and the power the strike reads
        var (stamina, overpower) = (Him.Stamina.Current, Him.Overpower);
        Him.UpdateVital(Him.Stamina, spentAtStrike ? 0 : Him.Stamina.MaxValue);
        var weapon = Him.GetEquippedMeleeWeapon();
        var each = Math.Max(2, _strikes / _spawns.Count);
        var strikes = new List<(double Lands, int[] Hits)>();
        var working = new List<string>();
        var element = DamageType.Undef;
        var landed = new SortedDictionary<(bool, int), int>();
        var passes = 0.0;
        for (var s = 0; s < _spawns.Count; s++)
        {
            var (spawn, resist) = (_spawns[s], _spawns[s].OverpowerResist);
            Swings.Face(Him, spawn, Swings.Aside);
            var asMade = DamageEvent.CalculateDamage(Him, spawn, weapon);
            if (_options.Explain && s == 0)
            {
                working.Add(Swings.Evade(asMade));
            }

            (Him.Overpower, spawn.OverpowerResist) = (200, null); // a chance in the hundred; ACE's roll can come out at 1 itself, so more than 100
            AceRandom.Seed(((long)Monster.WeenieClassId * Blows.Spawns) + s);
            var hits = new List<int>();
            for (var i = 0; i < each; i++)
            {
                if (i == each / 2)
                {
                    Swings.Face(Him, spawn, -Swings.Aside);
                }

                var e = DamageEvent.CalculateDamage(Him, spawn, weapon);
                if (_options.Explain && working.Count <= Blows.ExplainedBlows)
                {
                    working.Add(Swings.Struck(e));
                }

                if (e.Evaded)
                {
                    continue; // it has no body part at this height and side, and ACE calls the strike evaded (DamageEvent.cs GetBodyPart)
                }

                element = e.DamageType;
                hits.Add((int)Math.Round(e.Damage));
                passes += e.DamageBeforeMitigation > 0 ? e.Damage / e.DamageBeforeMitigation : 0;
                landed[(e.IsCritical, hits[^1])] = landed.GetValueOrDefault((e.IsCritical, hits[^1])) + 1;
            }

            (Him.Overpower, spawn.OverpowerResist) = (overpower, resist);
            strikes.Add(((1 - asMade.EvasionChance) * hits.Count / each, [.. hits]));
        }

        Him.UpdateVital(Him.Stamina, stamina);
        return new SwingHits(element, strikes, passes / Math.Max(1, landed.Values.Sum()), landed, working);
    }

    /// <summary>What an attack on him meets with the power of <paramref name="swing"/> on his bar and stamina to spare.</summary>
    internal Guard GuardWith(Swing swing)
    {
        _ = Start(swing, spent: false);
        return Him.GetRecklessnessMod() == 1.0f ? Guard.Plain : Guard.Reckless;
    }

    /// <summary>
    /// Its attacks on him (<see cref="Blows.Sample"/>) while he fights with <paramref name="with"/>, a swing at it or at another creature, with his stamina full or, <paramref name="spent"/>, at 0: each attack against him as
    /// he is, and as a fight goes, with its debuffs staying on him when it casts any. A swing matters to them by its <see cref="Guard"/> alone.
    /// </summary>
    public (BlowReport Plain, BlowReport Race, BlowLog Log) ItsBlows(Swing with, bool spent)
    {
        ref var blows = ref _blows[(int)with.GuardAt(spent)];
        if (blows is { } known)
        {
            return known;
        }

        _ = Start(with, spent); // leaves its power on his bar
        var stamina = Him.Stamina.Current;
        Him.UpdateVital(Him.Stamina, spent ? 0 : Him.Stamina.MaxValue);
        AceRandom.Seed(spent ? ~(long)Monster.WeenieClassId : Monster.WeenieClassId);
        var plain = Blows.Sample(Monster, Him, _options.Fights, _options.FightSeconds, applyDebuffs: false);
        var race = plain;
        if (plain.Blows.Any(b => b.Kind == BlowKind.SpellDebuff))
        {
            race = Blows.Sample(Monster, Him, _options.Fights, _options.FightSeconds, applyDebuffs: true);
            race = race with { Notes = [.. race.Notes, SwingReport.Debuffed] };
            plain = plain with { Notes = [.. plain.Notes, SwingReport.Debuffed] };
        }

        Him.UpdateVital(Him.Stamina, stamina);
        var read = (plain, race, BlowLog.Of(race));
        blows = read;
        return read;
    }

    /// <summary>It with the swing he fights it with, all that a fight asks of ACE read now, beside any other creature: neither the spawns nor a later change in him matters to it any more.</summary>
    public SwingFoe Read()
    {
        foreach (var spent in new[] { false, true })
        {
            _ = With.Motion(spent);
            _ = With.Hits(spent, false);
            _ = With.Hits(spent, true);
            foreach (var swing in All)
            {
                _ = ItsBlows(swing, spent);
            }
        }

        return new SwingFoe(this, With);
    }

    public void Dispose()
    {
        foreach (var spawn in _spawns.Skip(1))
        {
            spawn.Destroy(false);
        }
    }
}

/// <summary>What his swings read from ACE, and where he and the creature stand.</summary>
internal static class Swings
{
    /// <summary>The top of each of ACE's three ranges of power (Player_Melee.cs GetPowerRange: low under 0.33, medium under 0.66). A sword that slashes and pierces thrusts in the low one (WorldObject_Weapon.cs GetAttackType).</summary>
    public static IReadOnlyList<float> Powers { get; } = [0.32f, 0.65f, 1.0f];

    /// <summary>The three powers and <paramref name="more"/>, when it is another, in rising order.</summary>
    public static IEnumerable<float> PowersWith(float? more) => Powers.Concat(more is { } power ? [power] : []).Distinct().Order();

    public static IReadOnlyList<AttackHeight> Heights { get; } = [AttackHeight.High, AttackHeight.Medium, AttackHeight.Low];

    /// <summary>The cheaper swing is marked when the best one's damage a second is under this many times its own. Lifestone's own mark, not a rule of ACE's.</summary>
    public const double CheaperWithin = 1.12;

    /// <summary>How far off the line of the creature's heading he stands, metres: ACE calls a place exactly on it the left front (WorldObject.cs GetRelativeDir), and a fight's places fall on either side of it.</summary>
    public const float Aside = 0.01f;

    /// <summary>The server's world pass, seconds: it makes at most 60 a second (WorldManager.cs UpdateWorld's rate limiter).</summary>
    private const double Pass = 1.0 / 60;

    /// <summary>Whether he fights with a swing: a melee weapon in his main hand and no caster.</summary>
    public static bool Wields(Player him) => him.GetEquippedWand() is null && him.GetEquippedMeleeWeapon(true) is not null;

    /// <summary>The share of the power he waits for the power bar, in seconds (Player_Melee.cs Attack).</summary>
    public static double RefillShare(Player him) => him.IsDualWieldAttack ? 0.8 : 1.0;

    /// <summary>A wait of an ActionChain as it goes: it ends on the first world pass at or past it. A thousandth of a pass is a float's error, not another pass.</summary>
    public static double OnPass(double seconds) => Pass * Math.Ceiling((seconds / Pass) - 1e-3);

    /// <summary>
    /// He and the creature as a fight at contact has them: it a metre ahead of him and turned to him. ACE reads two directions from it and never the distance: the quadrant of the body part a strike rolls
    /// (WorldObject.cs GetRelativeDir) and whether an attacker is in front of a shield (Creature_Navigation.cs GetAngle, Creature_Combat.cs GetShieldMod).
    /// </summary>
    /// <param name="him">The player.</param>
    /// <param name="monster">The creature.</param>
    /// <param name="aside">How far he stands off the line of its heading, metres.</param>
    public static void Face(Player him, Creature monster, float aside, bool behind = false)
    {
        const uint OutdoorCell = 0x7F7F0001;
        him.Location = new ACE.Entity.Position(OutdoorCell, 50f + aside, 50f, 0f, 0f, 0f, behind ? 1f : 0f, behind ? 0f : 1f);
        monster.Location = new ACE.Entity.Position(OutdoorCell, 50f, 51f, 0f, 0f, 0f, 1f, 0f);
    }

    /// <summary>The swing ACE starts at a height and a power (DoSwingMotion's reads and GetAttackStamina), with his stamina full or at 0. His first weapon swings: with two, the other's turn is not read.</summary>
    /// <param name="him">The player.</param>
    /// <param name="height">The height.</param>
    /// <param name="power">The power he sends.</param>
    /// <param name="spent">Whether he is out of stamina.</param>
    public static SwingMotion Start(Player him, AttackHeight height, float power, bool spent)
    {
        var stamina = him.Stamina.Current;
        him.UpdateVital(him.Stamina, spent ? 0 : him.Stamina.MaxValue);
        him.AttackHeight = height;
        him.PowerLevel = power;
        him.PrevMotionCommand = MotionCommand.Invalid;
        him.DualWieldAlternate = false;
        var motion = him.GetSwingAnimation();
        var stance = him.CurrentMotionState.Stance;
        var speed = him.GetAnimSpeed() * (him.IsDualWieldAttack ? 1.2f : 1.0f);
        var length = MotionTable.GetAnimationLength(him.MotionTableId, stance, motion, speed);
        var frames = length > 0 ? MotionTable.GetAttackFrames(him.MotionTableId, stance, motion) : [];
        var started = new SwingMotion(motion, him.AttackType, speed, length, [.. frames.Select(f => (double)f.time)], him.GetAttackStamina(him.GetPowerRange()));
        him.UpdateVital(him.Stamina, stamina);
        return started;
    }

    /// <summary>The evade roll of a strike in ACE's own figures.</summary>
    public static string Evade(DamageEvent e) => string.Create(CultureInfo.InvariantCulture, $"attack skill {e.EffectiveAttackSkill} vs its defence {e.EffectiveDefenseSkill}: evade chance {e.EvasionChance:0.000}; the strikes that land:");

    /// <summary>A strike past its evade roll in ACE's own figures.</summary>
    public static string Struck(DamageEvent e) => string.Create(
        CultureInfo.InvariantCulture,
        $"base {e.BaseDamageMod?.MinDamage:0.#}-{e.BaseDamageMod?.MaxDamage:0.#} (rolled {e.BaseDamage:0.#}) x attribute {e.AttributeMod:0.###} x power {e.PowerMod:0.###} x slayer {e.SlayerMod:0.###} x rating {e.DamageRatingMod:0.###}{(e.IsCritical ? string.Create(CultureInfo.InvariantCulture, $" CRITICAL x{e.CriticalDamageMod:0.###} on the maximum") : string.Empty)} = {e.DamageBeforeMitigation:0.##} {e.DamageType}; x armour {e.ArmorMod:0.####} ({e.PropertiesBodyPart.Key}, {e.Quadrant}) x shield {e.ShieldMod:0.###} x resistance {e.ResistanceMod:0.###} x resist rating {e.DamageResistanceRatingMod:0.###} = {e.Damage:0.###}");
}

/// <summary>His side of a fight.</summary>
/// <param name="Health">His maximum health: what he starts with.</param>
/// <param name="Stamina">His maximum stamina: what he starts with.</param>
/// <param name="HealthPerTick">The health a heartbeat gives him in a combat mode (<see cref="Economy.RegenPerTick"/>).</param>
/// <param name="StaminaPerTick">The stamina it gives him.</param>
/// <param name="Spared">The chance an evade costs him no stamina, melee and missile (Player_Combat.cs OnEvade).</param>
internal sealed record SwingFighter(int Health, int Stamina, double HealthPerTick, double StaminaPerTick, (double Melee, double Missile) Spared)
{
    public static SwingFighter Of(Player him)
    {
        var read = HerFight.Of(him, 0);
        return new SwingFighter((int)him.Health.MaxValue, (int)him.Stamina.MaxValue, read.Regen.Health * Commands.DefaultHeartbeat, read.Regen.Stamina * Commands.DefaultHeartbeat, read.SparedOnEvade);
    }
}

/// <summary>One creature of a fight and the swing he kills it with.</summary>
/// <param name="On">His swings at it, and its attacks on him.</param>
/// <param name="Swing">The swing he uses.</param>
internal sealed record SwingFoe(SwingsOn On, Swing Swing);

/// <summary>What many fights gave.</summary>
/// <param name="Dies">The share in which his health runs out before the last creature falls.</param>
/// <param name="Loss">The mean health their attacks took, not cut at his death and with nothing taken off for what his heartbeats gave back.</param>
/// <param name="Seconds">The mean seconds from his first try to the strike that kills the last one.</param>
/// <param name="Swings">The mean swings.</param>
/// <param name="P90Swings">Nine fights in ten take no more swings than this.</param>
/// <param name="Stamina">The mean stamina his swings cost.</param>
/// <param name="Spent">The share of fights in which he ran out of stamina.</param>
/// <param name="Recovery">The mean seconds from the last killing strike to his next swing's start: the rest of the animation and the refill.</param>
internal sealed record SwingVerdict(double Dies, double Loss, double Seconds, double Swings, int P90Swings, double Stamina, double Spent, double Recovery)
{
    /// <summary>He cannot kill one of them: counted as his death, and no other figure means anything.</summary>
    public static SwingVerdict Never { get; } = new(1, double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity, int.MaxValue, double.PositiveInfinity, double.NaN, double.NaN);

    /// <summary>Whether he kills them all.</summary>
    public bool Kills => double.IsFinite(Seconds);
}

/// <summary>
/// The fights of a swordsman (docs/fight-sim.md, "The swing"): he kills the creatures one after another with one swing each, every one of them attacks him from the first second until it falls, and no heal of his is played
/// (TODO(fight-sim-swing-heals)). His stamina pays for each swing at its start and for the attacks on him; at 0 ACE reads his power and his defences as 0, and the fight reads the samples taken so. His heartbeat gives both
/// vitals back.
/// </summary>
internal static class SwingFights
{
    /// <summary>The fights of a race.</summary>
    public const int Fights = 2000;

    /// <summary>The swings after which a fight counts as one he never ends (Lifestone's own bound).</summary>
    public const int MostSwings = 10000;

    /// <summary>Plays <paramref name="fights"/> fights against <paramref name="foes"/> in that order.</summary>
    /// <param name="him">His side.</param>
    /// <param name="foes">The creatures, in the order he kills them.</param>
    /// <param name="attacked">Whether they attack him; false times the kill alone.</param>
    /// <param name="fights">How many fights.</param>
    /// <param name="seed">The seed of the fights' own draws.</param>
    public static SwingVerdict Play(SwingFighter him, IReadOnlyList<SwingFoe> foes, bool attacked, int fights, int seed)
    {
        if (foes.Any(f => f.Swing.Damage <= 0))
        {
            return SwingVerdict.Never;
        }

        var random = new Random(AceRandom.Mixed(seed));
        var (dies, spent) = (0, 0);
        double loss = 0, seconds = 0, stamina = 0, recovery = 0;
        var swings = new int[fights];
        for (var f = 0; f < fights; f++)
        {
            var fight = new Fight(him, foes, attacked, random);
            if (!fight.Play())
            {
                return SwingVerdict.Never;
            }

            dies += fight.Died ? 1 : 0;
            spent += fight.RanOut ? 1 : 0;
            loss += fight.Taken;
            seconds += fight.Cleared;
            stamina += fight.Paid;
            recovery += fight.Recovery;
            swings[f] = fight.Swings;
        }

        var mean = swings.Average();
        Array.Sort(swings);
        return new SwingVerdict(dies / (double)fights, loss / fights, seconds / fights, mean, swings[(int)(fights * 0.9)], stamina / fights, spent / (double)fights, recovery / fights);
    }

    /// <summary>The fights against <paramref name="pack"/> on him at once, from full health and stamina, with his own regeneration and no heals.</summary>
    public static SwingVerdict Race(IReadOnlyList<SwingFoe> pack) => Play(pack[0].On.Fighter, pack, attacked: true, Fights, 20261115 + pack.Count);

    /// <summary>The order he kills a mixed pack in: first the creature whose attacks cost him most for each second its kill takes, the caster's own order (<see cref="Commands.MixedDeathChance"/>).</summary>
    public static IReadOnlyList<SwingFoe> Order(IEnumerable<SwingFoe> pack) => [.. pack.OrderByDescending(f => f.On.ItsBlows(f.Swing, false).Race.DamagePerSecond / Math.Max(f.Swing.Kill.Seconds, 1e-6))];

    /// <summary>A vital of his through a fight. A heartbeat gives whole points and keeps the fraction for the next, and at the maximum it does neither (Creature_Vitals.cs VitalHeartBeat).</summary>
    private sealed class Pool(int most, double perTick)
    {
        private readonly int _most = most;
        private double _partial;

        public int Now { get; private set; } = most;

        public void Beat()
        {
            if (Now < _most)
            {
                _partial += perTick;
                var whole = (int)_partial;
                _partial -= whole;
                Now = Math.Min(_most, Now + whole);
            }
        }

        public void Lose(int points) => Now = Math.Max(0, Now - points);
    }

    /// <summary>One fight on his clock.</summary>
    private sealed class Fight(SwingFighter him, IReadOnlyList<SwingFoe> foes, bool attacked, Random random)
    {
        private readonly BlowCursor?[] _attacks = new BlowCursor?[foes.Count * 3];
        private readonly bool[] _standing = [.. foes.Select(_ => attacked)];
        private double _now;
        private double _heartbeat = random.NextDouble() * Commands.DefaultHeartbeat;
        private readonly Pool _health = new(him.Health, him.HealthPerTick);
        private readonly Pool _stamina = new(him.Stamina, him.StaminaPerTick);
        private Swing _with = foes[0].Swing;

        /// <summary>The health their attacks took before the last creature fell.</summary>
        public double Taken { get; private set; }

        public bool Died { get; private set; }

        public int Swings { get; private set; }

        /// <summary>The stamina his swings took.</summary>
        public double Paid { get; private set; }

        public bool RanOut { get; private set; }

        /// <summary>When the last creature fell.</summary>
        public double Cleared { get; private set; }

        /// <summary>From there to his next swing's start.</summary>
        public double Recovery { get; private set; }

        /// <summary>False: past <see cref="MostSwings"/> a creature still stands.</summary>
        public bool Play()
        {
            for (var i = 0; i < foes.Count; i++)
            {
                var (on, swing) = foes[i];
                _with = swing;
                To(_now + (i == 0 ? on.Ends.FirstSeconds : on.Ends.SwitchSeconds));
                var spawn = random.Next(Blows.Spawns);
                var beats = Commands.HeartbeatOf(on.Monster);
                double left = on.Health, beat = beats > 0 ? _now + (random.NextDouble() * beats) : double.PositiveInfinity;
                while (left > 0)
                {
                    if (Swings++ >= MostSwings)
                    {
                        return false;
                    }

                    // Attack: the motion is chosen by the power before the swing's stamina is taken.
                    var (began, spent) = (_now, _stamina.Now == 0);
                    var motion = swing.Motion(spent);
                    Paid += Math.Min(_stamina.Now, motion.Stamina);
                    Tire(motion.Stamina);
                    foreach (var strike in motion.Strikes)
                    {
                        To(began + strike);
                        for (; beat <= _now; beat += beats)
                        {
                            left = Math.Min(on.Health, left + on.Regen);
                        }

                        left -= swing.Hits(spent, _stamina.Now == 0).Draw(spawn, random);
                        if (left <= 0)
                        {
                            _standing[i] = false;
                            Cleared = _now;
                            break;
                        }
                    }

                    // The next swing, at this creature or another, waits for the animation's end and the power bar (Attack, HandleActionTargetedMeleeAttack).
                    To(began + motion.End);
                    To(_now + (_stamina.Now == 0 ? 0 : swing.Refill));
                }
            }

            Recovery = _now - Cleared;
            return true;
        }

        /// <summary>His clock to <paramref name="until"/>: his heartbeats and the attacks of the creatures still standing, in the order they fall.</summary>
        private void To(double until)
        {
            while (true)
            {
                var (at, who) = (_heartbeat <= until ? _heartbeat : double.PositiveInfinity, -1);
                for (var i = 0; i < foes.Count; i++)
                {
                    if (_standing[i] && NextAttack(i, until) is var next && next < at)
                    {
                        (at, who) = (next, i);
                    }
                }

                if (double.IsPositiveInfinity(at))
                {
                    _now = Math.Max(_now, until);
                    return;
                }

                _now = at;
                if (who >= 0)
                {
                    Struck(Attacks(who).Take());
                    continue;
                }

                _heartbeat += Commands.DefaultHeartbeat;
                _health.Beat();
                _stamina.Beat();
            }
        }

        /// <summary>The creature's attacks on him as he stands now: a sample for each <see cref="Guard"/> runs beside the others, and those he does not stand in are passed over.</summary>
        private BlowCursor Attacks(int foe)
        {
            var spent = _stamina.Now == 0;
            return _attacks[(foe * 3) + (int)_with.GuardAt(spent)] ??= new BlowCursor(foes[foe].On.ItsBlows(_with, spent).Log, random);
        }

        private double NextAttack(int foe, double until)
        {
            var attacks = Attacks(foe);
            var next = attacks.Next(until);
            while (next < _now)
            {
                attacks.Take();
                next = attacks.Next(until);
            }

            return next;
        }

        /// <summary>An attack on him: in a combat mode it costs a point of stamina, a hit always (Player_Combat.cs TakeDamage) and an evade unless his Endurance spares it (OnEvade).</summary>
        private void Struck((int Damage, byte Kind) blow)
        {
            Taken += blow.Damage;
            _health.Lose(blow.Damage);
            Died |= _health.Now == 0;
            if (blow.Kind != BlowLog.SpellBlow && (blow.Damage > 0 || random.NextDouble() >= (blow.Kind == BlowLog.Missile ? him.Spared.Missile : him.Spared.Melee)))
            {
                Tire(1);
            }
        }

        private void Tire(int points)
        {
            _stamina.Lose(points);
            RanOut |= _stamina.Now == 0;
        }
    }
}

/// <summary>What the commands print for a player who swings (docs/fight-sim.md, "The swing").</summary>
internal static class SwingReport
{
    private static readonly Skill[] Skills =
    [
        Skill.HeavyWeapons, Skill.LightWeapons, Skill.FinesseWeapons, Skill.TwoHandedCombat, Skill.Shield, Skill.DualWield, Skill.Recklessness, Skill.SneakAttack, Skill.DirtyFighting, Skill.Healing,
    ];

    /// <summary>A race he never ends.</summary>
    private static readonly string StillStands = Line($"none: one of them still stands after {SwingFights.MostSwings:N0} swings, which counts as his death");

    /// <summary>His weapon, his shield and every swing his stance has, for <c>her</c>: nothing here is against a creature.</summary>
    /// <param name="him">The player.</param>
    /// <param name="more">A power to show beside the three (<c>--power</c>).</param>
    public static string Facts(Player him, float? more)
    {
        var text = new StringBuilder();
        text.AppendLine("  melee skills (base / with enchantments):");
        foreach (var skill in Skills)
        {
            var s = him.GetCreatureSkill(skill);
            text.AppendLine(Line($"    {skill,-20} {s.Base,4} / {s.Current,4}  {s.AdvancementClass}"));
        }

        var weapon = him.GetEquippedMeleeWeapon(true);
        var damage = him.GetBaseDamageMod(weapon);
        text.AppendLine(Line($"  weapon: {weapon.Name} (weenie {weapon.WeenieClassId}), {weapon.Damage} damage (variance {weapon.DamageVariance:0.##}) {weapon.W_DamageType}, attack type {weapon.W_AttackType}, {weapon.WeaponSkill}, time {weapon.WeaponTime}, burden {weapon.EncumbranceVal}, attack x{weapon.WeaponOffense ?? 1.0:0.###}, melee defence x{weapon.WeaponDefense ?? 1.0:0.###}"));
        text.AppendLine(Line($"    masterable: {(weapon.IsMasterable ? "yes" : "no (its description says it is tough to master)")}; his strikes' rating with it x{(him.GetHeritageBonus(weapon) ? 1.05 : 1.0):0.##} (DamageEvent.cs with Player_Skills.cs GetHeritageBonus: the server's universal_masteries is {PropertyManager.GetBool("universal_masteries").Item})"));
        text.AppendLine(Line($"    with his enchantments as ACE reads them in a fight: {damage.MinDamage:0.##} to {damage.MaxDamage:0.##} damage before his attribute (x{him.GetAttributeMod(weapon):0.###}), the power and a critical; attack x{WorldObject.GetWeaponOffenseModifier(him):0.###}, melee defence x{WorldObject.GetWeaponMeleeDefenseModifier(him):0.###}, time {WorldObject.GetWeaponSpeed(him)}"));
        if (him.GetEquippedShield() is { } shield)
        {
            text.AppendLine("  shield: " + ShieldText(him, shield));
        }

        var fighter = SwingFighter.Of(him);
        text.AppendLine(Line($"  in a fight: stance {him.CurrentMotionState.Stance}, attack skill {him.GetEffectiveAttackSkill()} ({him.GetCurrentWeaponSkill()}), Melee Defense {him.GetEffectiveDefenseSkill(CombatType.Melee)}, Missile Defense {him.GetEffectiveDefenseSkill(CombatType.Missile)}; at 0 stamina both defences are 0 and so is his power (Creature_Combat.cs GetEffectiveDefenseSkill, Player_Melee.cs PowerLevel)"));
        text.AppendLine(Line($"  back every {Commands.DefaultHeartbeat:0} s in a fight: {fighter.HealthPerTick:0.##} health, {fighter.StaminaPerTick:0.##} stamina; {him.GetHeldItemBurden()} burden in his hands sets a swing's cost (Player_Combat.cs GetAttackStamina); a hit on him costs 1 stamina, an evade 1 unless spared ({fighter.Spared.Melee:P0} of melee ones, {fighter.Spared.Missile:P0} of missiles)"));
        text.AppendLine(Line($"  his swings (animation speed x{Swings.Start(him, AttackHeight.Medium, 1.0f, false).Speed:0.####} from Quickness {him.Quickness.Current} and the weapon's time; s a swing is from one's start to the next's, each wait ended on a world pass; untimed is the same with no pass):"));
        text.AppendLine(Line($"    {"height",-7} {"power",5} {"animation",-16} {"attack type",-13} {"strikes at s",12} {"animation s",11} {"refill s",8} {"s a swing",9} {"untimed",7} {"stamina",7}"));
        foreach (var height in Swings.Heights)
        {
            foreach (var power in Swings.PowersWith(more))
            {
                var m = Swings.Start(him, height, power, false);
                var refill = power * Swings.RefillShare(him);
                text.AppendLine(m.Strikes.Count == 0
                    ? Line($"    {height,-7} {power,5:0.00} his stance has no {m.Attack} swing at this height (CombatTable.GetMotion)")
                    : Line($"    {height,-7} {power,5:0.00} {m.Motion,-16} {m.Attack,-13} {string.Join(" ", m.Strikes.Select(s => Line($"{s:0.000}"))),12} {m.End,11:0.000} {Swings.OnPass(refill),8:0.000} {m.End + Swings.OnPass(refill),9:0.000} {m.Length + refill,7:0.000} {m.Stamina,7}"));
            }
        }

        return text.ToString();
    }

    private static string ShieldText(Player him, WorldObject shield)
    {
        var skill = him.GetCreatureSkill(Skill.Shield);
        var most = skill.AdvancementClass == SkillAdvancementClass.Specialized ? skill.Current : Math.Round(skill.Current / 2.0);
        return Line($"{shield.Name} (weenie {shield.WeenieClassId}), ArmorLevel {shield.ArmorLevel ?? 0}{(shield.EnchantmentManager.GetArmorMod() is var mod and not 0 ? Line($" {mod:+0;-0}") : string.Empty)}, burden {shield.EncumbranceVal}; his Shield {skill.Current} ({skill.AdvancementClass}) lets it count to {most:0} (Creature_Combat.cs GetShieldMod)");
    }

    /// <summary>Him against one creature.</summary>
    public static string Matchup(Player him, Creature monster, Options options)
    {
        using var on = new SwingsOn(him, monster, options, options.Casts);
        var text = new StringBuilder();
        text.AppendLine(Line($"{him.Name.ToUpperInvariant()} (level {him.Level}) AGAINST {monster.Name.ToUpperInvariant()} (weenie {monster.WeenieClassId}, level {monster.Level})"));
        text.AppendLine("Every number is ACE's own code run offline on these two objects: nothing here is an estimate.");
        text.AppendLine();
        text.AppendLine(Line($"HIS SWINGS ON IT   its health {on.Health}, Melee Defense {monster.GetEffectiveDefenseSkill(CombatType.Melee)}, {Commands.RegenText(monster)}"));
        text.AppendLine(Line($"  with {Held(him)}: attack skill {him.GetEffectiveAttackSkill()}, animation speed x{on.All.Select(s => s.Motion(false).Speed).FirstOrDefault():0.####}; it stands ahead of him and faces him"));
        text.AppendLine();
        text.AppendLine(Line($"    {"height",-6} {"power",5} {"animation",-16} {"element",-9} {"lands",6} {"hit: least mean most",20} {"critical: share mean",20} {"passes",6} {"a swing",7} {"s a swing",9} {"damage/s",8} {"swings a kill",22} {"s a kill",8} {"stamina a swing, a kill",23}"));
        foreach (var s in on.All)
        {
            var (motion, hits, kill) = (s.Motion(false), s.Hits(false, false), s.Kill);
            var (plain, critical) = (hits.Hits(false), hits.Hits(true));
            var mark = (s == on.Best ? "*" : string.Empty) + (s == on.Cheaper ? "+" : string.Empty);
            text.AppendLine(Line($"  {mark,-1} {s.Height,-6} {s.Power,5:0.00} {motion.Motion + (motion.Strikes.Count > 1 ? Line($" x{motion.Strikes.Count}") : string.Empty),-16} {hits.Element,-9} {hits.Lands,6:P1} {plain.Least,6} {plain.Mean,6:0.0} {plain.Most,6} {critical.Count / (double)Math.Max(1, plain.Count + critical.Count),12:P1} {critical.Mean,7:0.0} {hits.Passes,6:0.000} {s.Damage,7:0.0} {s.Seconds,9:0.000} {s.DamagePerSecond,8:0.00} {Num(kill.Swings),9} (90% <={Count(kill.P90Swings),3}) {Num(kill.Seconds),8} {motion.Stamina,14} {Num(kill.Stamina),8}"));
        }

        text.AppendLine(on.Best is null
            ? "  no swing of his hurts it"
            : Line($"  * the most damage a second{(on.Cheaper is null ? "; no swing within 12% of it costs less stamina" : "   + the least stamina a swing of those the best beats by under 12%")}"));
        text.AppendLine("  passes: the share of a landed strike its armour, shield and resistances let through; a swing: the mean health it takes, evades counted; hits are one strike's");
        if (on.Best is { } b)
        {
            if (b.Kill.Kills)
            {
                text.AppendLine(Line($"  s a kill: from his first try to the strike that kills it, {on.Ends.FirstSeconds:0.00} s before his first swing (--hands-wait, --send-wait, and ACE's turn {on.Ends.TurnSeconds:0.00} s for --turn-degrees); then {b.Kill.Recovery:0.00} s on average before he can swing at another, the rest of the animation and the power bar"));
            }

            var (tired, weak) = (b.Motion(true), b.Hits(true, true));
            text.AppendLine(Line($"  at 0 stamina the best one is {tired.Motion} for {weak.Element}: lands {weak.Lands:P1}, {weak.Hits(false).Mean:0.0} a plain hit, {tired.End:0.000} s a swing with no refill, {weak.Mean * tired.Strikes.Count / tired.End:0.00} damage a second (ACE reads his power as 0)"));
            if (b.Kill.Kills && b.Kill.Spent > 0)
            {
                text.AppendLine(Line($"  he runs out of stamina in {b.Kill.Spent:P1} of those kills, from {on.Fighter.Stamina}, with nothing attacking him"));
            }
        }

        if (options.Explain)
        {
            foreach (var s in on.All)
            {
                text.AppendLine(Line($"  ACE's working for the first strikes at {s.Height} {s.Power:0.00} (DamageEvent's own fields):"));
                foreach (var line in s.Hits(false, false).Working)
                {
                    text.AppendLine("    " + line);
                }

                foreach (var kind in s.Hits(false, false).Landed.GroupBy(h => h.Key.Critical))
                {
                    text.AppendLine(Line($"    {(kind.Key ? "critical" : "plain")} hits, each size and how many: ") + string.Join(" ", kind.Select(h => Line($"{h.Key.Size}x{h.Value}"))));
                }
            }
        }

        // Its attacks on him.
        var blows = on.ItsBlows(on.With, false);
        text.AppendLine();
        text.AppendLine(Line($"ITS ATTACKS ON HIM   his health {on.Fighter.Health}, Melee Defense {him.GetEffectiveDefenseSkill(CombatType.Melee)}, Missile Defense {him.GetEffectiveDefenseSkill(CombatType.Missile)}, Magic Defense {him.GetEffectiveMagicDefense()} (his weapon's modifiers in)"));
        if (him.GetEquippedShield() is { } shield)
        {
            Swings.Face(him, monster, 0);
            text.AppendLine("  shield: " + ShieldText(him, shield));
            text.AppendLine("    what it lets through of a hit from in front: " + string.Join("  ", Commands.Elements.Select(d => Line($"{d} {him.GetShieldMod(monster, d, monster.GetEquippedWeapon()):0.###}"))));
        }

        text.Append(Commands.BlowTable(blows.Plain));
        if (options.Explain)
        {
            text.Append(Commands.BlowWorkings(blows.Plain));
        }

        if (blows.Race != blows.Plain)
        {
            text.AppendLine(Line($"  with its debuffs staying on him for the rest of the fight as they land: {blows.Race.DamagePerSecond:0.00} health a second, biggest single loss {blows.Race.Blows.Select(x => x.Damage).DefaultIfEmpty(0).Max()}"));
        }

        text.AppendLine(Line($"  at 0 stamina, his Melee and Missile Defense read as 0: {on.ItsBlows(on.With, true).Race.DamagePerSecond:0.00} health a second"));
        foreach (var note in blows.Plain.Notes)
        {
            text.AppendLine("  NOTE " + note);
        }

        if (on.Best is { } best)
        {
            text.AppendLine();
            var kill = best.Kill;
            if (!kill.Kills)
            {
                text.AppendLine(Line($"THE RACE   none: with {best.Height} at {best.Power:0.00} he does not kill it in {SwingFights.MostSwings:N0} swings"));
                text.AppendLine();
                AppendGaps(text, him, options);
                return text.ToString();
            }

            text.AppendLine(Line($"THE RACE   {best.Height} at {best.Power:0.00}, {Num(kill.Seconds)} s a kill"));
            var opening = blows.Race.MeanDamageWithin(kill.Seconds);
            var sampled = kill.Seconds > blows.Race.FightSeconds ? Line($"first {blows.Race.FightSeconds:0} s of the ") : string.Empty; // its attacks are sampled no longer than that
            text.AppendLine(Line($"  in the {sampled}{Num(kill.Seconds)} s a kill takes, a fresh one takes {opening:0.0} health from him on average ({opening / on.Fighter.Health:P0} of his {on.Fighter.Health})"));
            text.AppendLine(Line($"  several on him at once from full health and stamina ({on.Fighter.Health} and {on.Fighter.Stamina}), killed one after another, with his own regeneration and no heal ({SwingFights.Fights:N0} simulated fights each):"));
            foreach (var n in Enumerable.Range(1, 6).Concat(options.AtOnce > 6 ? [options.AtOnce] : []))
            {
                var v = SwingFights.Race([.. Enumerable.Repeat(new SwingFoe(on, best), n)]);
                text.AppendLine(v.Kills
                    ? Line($"    {n} on him: {Num(v.Seconds),6} s to clear, {Num(v.Loss),7} health lost on average, out of stamina in {v.Spent,6:P1} of fights, he dies in {v.Dies,6:P1}{(v.Dies > 0 ? "  <- he must heal or leave" : string.Empty)}")
                    : Line($"    {n} on him: {StillStands}"));
            }

            var modifier = him.GetXPAndLuminanceModifier(XpType.Kill) * PropertyManager.GetDouble("xp_modifier").Item;
            var xp = (monster.XpOverride ?? 0) * modifier;
            var each = kill.Seconds + kill.Recovery;
            text.AppendLine();
            text.AppendLine(Line($"EXPERIENCE   {monster.XpOverride ?? 0:N0} a kill x {modifier:0.###} (his modifier and the server's) = {xp:N0}"));
            text.AppendLine(Line($"  {xp / each:N0} a second of swinging, the wait after a kill counted; {xp / each * 3600 / 1e6:0.00} M an hour if he did nothing but swing at these (no walking, looting, healing or waiting on stamina: a ceiling)"));
        }

        text.AppendLine();
        AppendGaps(text, him, options);
        return text.ToString();
    }

    /// <summary>Him against a mixed pack on him at once (<c>matchup --pack</c>), with no heals.</summary>
    public static string Pack(Player him, IReadOnlyList<(string Subject, int Count)> entries, Options options)
    {
        var text = new StringBuilder();
        text.AppendLine(Line($"{him.Name.ToUpperInvariant()} (level {him.Level}) AGAINST A PACK OF {entries.Sum(e => e.Count)} AT ONCE"));
        text.AppendLine("Every number is ACE's own code run offline on these objects: nothing here is an estimate.");
        text.AppendLine();
        text.AppendLine(Line($"  {"creature",-28} {"wcid",6} {"lvl",4} {"count",5} {"health",6} {"his swing",-12} {"s a kill",8} {"its hp/s on him",15}"));
        var kinds = new List<SwingsOn>();
        try
        {
            var pack = new List<SwingFoe>();
            foreach (var (subject, count) in entries)
            {
                var on = new SwingsOn(him, World.BuildCreature(subject), options, options.Casts, kinds.FirstOrDefault()?.Fighter);
                kinds.Add(on);
                var best = on.Best ?? throw new ArgumentException($"no swing of {him.Name}'s hurts {on.Monster.Name}: no fight to play");
                pack.AddRange(Enumerable.Repeat(new SwingFoe(on, best), count));
                text.AppendLine(Line($"  {Commands.Clip(on.Monster.Name, 28),-28} {on.Monster.WeenieClassId,6} {on.Monster.Level ?? 0,4} {count,5} {on.Health,6} {Line($"{best.Height} {best.Power:0.00}"),-12} {Num(best.Kill.Seconds),8} {on.ItsBlows(best, false).Race.DamagePerSecond,15:0.00}"));
                foreach (var note in on.ItsBlows(best, false).Plain.Notes)
                {
                    text.AppendLine("    NOTE " + note);
                }
            }

            var order = SwingFights.Order(pack);
            text.AppendLine("  kill order (the most damage a second on him removed for each second of killing it): " + string.Join(", ", order.Select(f => f.On.Monster.Name)));
            var v = SwingFights.Race(order);
            text.AppendLine();
            if (v.Kills)
            {
                text.AppendLine(Line($"THE RACE   from full health and stamina ({order[0].On.Fighter.Health} and {order[0].On.Fighter.Stamina}), killed one after another, with his own regeneration and no heal ({SwingFights.Fights:N0} simulated fights):"));
                text.AppendLine(Line($"  {Num(v.Seconds)} s to clear, {Num(v.Loss)} health lost on average, out of stamina in {v.Spent:P1} of fights, he dies in {v.Dies:P1}"));
            }
            else
            {
                text.AppendLine(Line($"THE RACE   {StillStands}"));
            }

            text.AppendLine();
            AppendGaps(text, him, options);
            return text.ToString();
        }
        finally
        {
            foreach (var on in kinds)
            {
                on.Dispose();
            }
        }
    }

    /// <summary>His weapon and his shield, by name.</summary>
    public static string Held(Player him) => him.GetEquippedMeleeWeapon(true).Name + (him.GetEquippedShield() is { } shield ? " and " + shield.Name : string.Empty);

    /// <summary>What his best swing at a creature is chosen from, for a file's source line.</summary>
    public static string Tried(Options options) => Line($"the most damage a second of high, medium and low at power {string.Join(", ", Swings.PowersWith(options.Power).Select(p => Line($"{p:0.00}")))}, each sampled with {options.Casts} strikes");

    /// <summary>The gap that stands for his heals, wherever a command would play the fight with them.</summary>
    public const string NoHeals = "TODO(fight-sim-swing-heals): no heal of his is played. The fights with heals are the client's casting rules (InFight.cs), and it has none for a swordsman: every death chance of his is with no heals";

    /// <summary>The gap of a creature that lays debuffs on him, in its notes (<see cref="SwingsOn.ItsBlows"/>).</summary>
    public const string Debuffed = "TODO(fight-sim-swing-debuffed): a creature's debuffs on him count in its attacks on him and not in his swings: one on an attribute, his weapon's skill or the weapon itself makes those weaker or slower than his figures say";

    /// <summary>What his fights leave out, each by its name; those of a weapon, a skill or an option only when he has it.</summary>
    public static IReadOnlyList<string> Gaps(Player him, Options options)
    {
        var gaps = new List<string> { NoHeals };
        if (him.GetEquippedShield() is not null)
        {
            gaps.Add("TODO(fight-sim-swing-behind): every creature stands in front of him, so his shield counts against all of them; ACE passes it by for an attacker more than 90 degrees off his front (Creature_Combat.cs GetShieldMod)");
        }

        gaps.Add(Line($"TODO(fight-sim-swing-approach): every creature is in his reach from the first second{(options.Distance > 0 ? Line($", --distance {options.Distance:0.0#} m not counted") : string.Empty)}: his run to one is not timed (Player_Melee.cs CreateMoveToChain)"));
        var weapon = him.GetEquippedMeleeWeapon(true);
        if (him.IsDualWieldAttack)
        {
            gaps.Add("TODO(fight-sim-swing-dual-wield): only the weapon in his main hand is swung; ACE swings the two in turn (Player_Melee.cs GetSwingAnimation)");
        }

        if (weapon.IsCleaving)
        {
            gaps.Add(Line($"TODO(fight-sim-swing-cleave): {weapon.Name} strikes up to {weapon.CleaveTargets} more creatures a swing (Player_Melee.cs GetCleaveTarget); each is counted as struck alone"));
        }

        if (him.EquippedObjects.Values.Where(o => o.HasProc).Select(o => o.Name).ToList() is { Count: > 0 } procs)
        {
            gaps.Add($"TODO(fight-sim-swing-procs): the spells cast on a strike are not cast: {string.Join(", ", procs)} (TryProcEquippedItems)");
        }

        if (him.GetCreatureSkill(Skill.DirtyFighting).AdvancementClass >= SkillAdvancementClass.Trained)
        {
            gaps.Add("TODO(fight-sim-swing-dirty-fighting): his Dirty Fighting lays nothing on the creature (Player_Combat.cs FightDirty)");
        }

        return gaps;
    }

    /// <summary>The options given that a swing does not read, or null.</summary>
    public static string? Unread(Options options)
    {
        var given = new (string Name, bool Given)[]
        {
            ("--with", options.With is not null), ("--element", options.Element is not null), ("--in-hand", options.InHand is not null), ("--cast-overhead", options.CastOverhead > 0), ("--healed", options.Healed),
            ("--healed-fights", options.HealedFights is not null), ("--trace", options.Trace), ("--contact-spans", options.ContactSpans.Count > 0),
            ("--start-health, --start-stamina, --start-mana, --starts", options.StartHealth is not null || options.StartStamina is not null || options.StartMana is not null || options.Starts.Count > 0),
        }.Where(o => o.Given).Select(o => o.Name).ToList();
        return given.Count == 0 ? null : "not read for a swing (they are a caster's): " + string.Join(", ", given);
    }

    /// <summary>What his fights leave out, as the last lines of a report.</summary>
    public static void AppendGaps(StringBuilder text, Player him, Options options)
    {
        text.AppendLine("NOT PLAYED");
        foreach (var gap in Gaps(him, options))
        {
            text.AppendLine("  " + gap);
        }

        if (Unread(options) is { } unread)
        {
            text.AppendLine("  " + unread);
        }
    }

    /// <summary>A figure to one decimal, or "-" where no fight gave one.</summary>
    private static string Num(double value) => double.IsNaN(value) || double.IsInfinity(value) ? "-" : value.ToString("0.0", CultureInfo.InvariantCulture);

    private static string Count(int value) => value == int.MaxValue ? "-" : value.ToString(CultureInfo.InvariantCulture);

    private static string Line(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
