// Follows ACEmulator/ACE@95ef426d Source/ACE.Server/WorldObjects/SpellProjectile.cs (OnCollideObject, DamageTarget's ratings step) and Player_Magic.cs (GetCastingPreCheckStatus, DoWindupGestures, DoCastGesture, HandleActionCastTargetedSpell,
// FinishCast) (AGPL-3.0): a projectile's strike and a cast's parts, re-expressed around calls into ACE's own functions. No ACE source is copied (docs/third-party/fight-sim.md).

using ACE.Database;
using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Entity.Models;
using ACE.Server.Entity;
using ACE.Server.Factories;
using ACE.Server.Physics.Animation;
using ACE.Server.WorldObjects;
using Lifestone.Client.Session.Mage;

namespace Lifestone.FightSim;

/// <summary>One of her spells thrown at one creature many times through ACE's own code.</summary>
/// <param name="Spell">The spell.</param>
/// <param name="CastChance">Her chance the cast does not fizzle (Player_Magic.cs GetCastingPreCheckStatus: SkillCheck.GetMagicSkillChance, the 0.07 curve, her skill in the spell's school against the spell's power).</param>
/// <param name="LandChance">The chance a cast that leaves her hand is not resisted (WorldObject_Magic.cs MagicDefenseCheck: SkillCheck.GetSkillChance, the 0.03 curve, her skill in the spell's school against the creature's effective Magic Defense).</param>
/// <param name="Damage">The damage of each sampled cast that did not fizzle, as the creature's health would lose it (rounded as SpellProjectile.DamageTarget rounds); 0 where the creature resisted.</param>
/// <param name="CastSeconds">The server's time for one cast (<see cref="Strikes.CastSeconds"/>): the windup gestures and the cast gesture at the player's cast speed, then FinishCast's wait.</param>
/// <param name="ManaPerCast">The mean mana one successful cast costs her (Creature_Magic.cs CalculateManaUsage, sampled: Mana Conversion rolls).</param>
internal sealed record Strike(Spell Spell, double CastChance, double LandChance, int[] Damage, double CastSeconds, double ManaPerCast)
{
    // A sample is immutable once drawn. Thousands of simulated casts can share it.
    private readonly (long Sum, int Landed, int Min, int Max) _hits = Summarize(Damage);

    private static (long, int, int, int) Summarize(int[] sample)
    {
        long sum = 0;
        int landed = 0, min = int.MaxValue, max = 0;
        foreach (var hit in sample)
        {
            if (hit <= 0)
            {
                continue;
            }

            sum += hit;
            landed++;
            min = Math.Min(min, hit);
            max = Math.Max(max, hit);
        }

        return (sum, landed, landed == 0 ? 0 : min, max);
    }

    /// <summary>The part of <see cref="CastSeconds"/> after the spell takes effect (<see cref="Strikes.RecoilSeconds"/>).</summary>
    public double RecoilSeconds { get; init; }

    /// <summary>Whether each sampled cast was a critical hit.</summary>
    public bool[] Critical { get; init; } = [];

    /// <summary>The share of landed casts that were critical.</summary>
    public double CriticalShare => _hits.Landed == 0 ? 0 : Critical.Count(c => c) / (double)_hits.Landed;

    /// <summary>The landed casts that were not critical.</summary>
    public IEnumerable<int> Plain => Damage.Where((d, i) => d > 0 && !Critical[i]);

    /// <summary>The landed casts that were critical.</summary>
    public IEnumerable<int> Criticals => Damage.Where((d, i) => d > 0 && Critical[i]);

    /// <summary>The mean damage of a cast that left her hand (resists count as 0).</summary>
    public double MeanPerCast => Damage.Length == 0 ? 0 : (double)_hits.Sum / Damage.Length;

    /// <summary>The mean damage of a cast that landed.</summary>
    public double MeanLanded => _hits.Landed == 0 ? 0 : (double)_hits.Sum / _hits.Landed;

    /// <summary>The largest sampled hit.</summary>
    public int MaxLanded => _hits.Max;

    /// <summary>The smallest sampled hit that landed.</summary>
    public int MinLanded => _hits.Min;

    /// <summary>The share of sampled casts that landed (to set beside <see cref="LandChance"/>).</summary>
    public double LandedShare => Damage.Length == 0 ? 0 : _hits.Landed / (double)Damage.Length;

    /// <summary>The mean damage a second of casting, fizzles included.</summary>
    public double DamagePerSecond => CastSeconds <= 0 ? 0 : MeanPerCast * CastChance / CastSeconds;

    /// <summary>The mean mana an attempt costs: a fizzle costs 5 (Player_Magic.cs CalculateManaUsage).</summary>
    public double ManaPerAttempt => (ManaPerCast * CastChance) + (5 * (1 - CastChance));
}

/// <summary>Her spells on a creature.</summary>
internal static class Strikes
{
    /// <summary>The server's seconds for one cast of <paramref name="spell"/> by <paramref name="her"/>: <see cref="ReleaseSeconds"/>, then <see cref="RecoilSeconds"/> before she is free again.</summary>
    public static double CastSeconds(Player her, Spell spell) => ReleaseSeconds(her, spell) + RecoilSeconds(her, spell);

    /// <summary>The seconds from the server's start of a cast to its effect: the windup gestures and the cast gesture at <c>Player.CastSpeed</c>.</summary>
    /// <remarks>
    /// Player_Magic.cs: DoWindupGestures and DoCastGesture play the formula's windup gestures and its cast gesture (SpellFormula.GetCastTime sums them; a fast-cast spell has no windup), and the spell takes effect at the end of
    /// the cast gesture. The formula is her own (GetPlayerFormula: it depends on her account and on a held focus).
    /// </remarks>
    public static double ReleaseSeconds(Player her, Spell spell)
    {
        spell.Formula.GetPlayerFormula(her);
        return spell.Formula.GetCastTime(her.MotionTableId, Player.CastSpeed);
    }

    /// <summary>
    /// The seconds from a cast's effect until the server frees her for the next (<c>IsBusy</c> cleared and the UseDone sent): FinishCast (Player_Magic.cs:935-990 @95ef426d) waits a fixed 1.0 s for a player who is not
    /// <c>FastTick</c> ("TODO: get actual recoil timing" there; <c>FastTick</c> is <c>IsPKType</c>, Player_Tick.cs:154), and plays the return to the ready stance from the cast gesture for one who is.
    /// </summary>
    public static double RecoilSeconds(Player her, Spell spell)
    {
        if (!her.FastTick)
        {
            return FinishCastSeconds;
        }

        spell.Formula.GetPlayerFormula(her);
        return MotionTable.GetAnimationLength(her.MotionTableId, MotionStance.Magic, spell.Formula.CastGesture, MotionCommand.Ready);
    }

    /// <summary>FinishCast's fixed wait for a player who is not FastTick, seconds (Player_Magic.cs:982 @95ef426d).</summary>
    public const double FinishCastSeconds = 1.0;

    /// <summary>
    /// The seconds the server waits for her to turn through <paramref name="degrees"/> before it starts a targeted cast: HandleActionCastTargetedSpell (Player_Magic.cs:158-185 @95ef426d) turns her (<c>Rotate</c>) and starts
    /// the cast after <c>Player.GetRotateDelay</c> (Player_Location.cs:801-804: Creature_Navigation.cs:186-193's delay at her motion table's turn speed, over <c>RunFactor</c> 1.5), called here on her. A FastTick player turns
    /// as she casts instead (<c>TurnTo_Magic</c>); that path is not timed here.
    /// </summary>
    public static double TurnSeconds(Player her, double degrees) => degrees <= 0 ? 0 : her.GetRotateDelay((float)degrees);

    /// <summary>
    /// Where <paramref name="spell"/>'s projectile starts from her and what it must cross to strike <paramref name="target"/>, from ACE's objects and the dats (<see cref="KillTiming.FlightMetres"/>): her physics object (the
    /// one entering the world makes), the creature's made the same way apart from it (PhysicsObj.makeAnimObject on its setup at its scale, as WorldObject.InitPhysicsObj does), the projectile's radius by ACE's own
    /// GetProjectileRadius and its speed its weenie's MaximumVelocity (GetProjectileSpeed with no distance, as CalculateProjectileVelocity calls it). Null for a spell with no projectile weenie.
    /// </summary>
    public static ProjectileGeometry? GeometryOf(Player her, Creature target, Spell spell)
    {
        if (DatabaseManager.World.GetCachedWeenie(spell.Wcid) is not { } weenie || weenie.GetProperty(PropertyFloat.MaximumVelocity) is not { } speed)
        {
            return null;
        }

        var radius = typeof(WorldObject).GetMethod("GetProjectileRadius", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("WorldObject.GetProjectileRadius is not in this ACE build");
        var body = new ACE.Server.Physics.PhysicsObj();
        body.makeAnimObject(target.SetupTableId, true);
        body.SetScaleStatic(target.ObjScale ?? 1.0f);
        return new ProjectileGeometry(
            spell.CreateOffset.Y,
            her.PhysicsObj.GetPhysicsRadius(),
            her.PhysicsObj.GetRadius(),
            (float)radius.Invoke(her, [spell])!,
            body.GetPhysicsRadius(),
            body.GetRadius(),
            speed);
    }

    /// <summary>The seconds <paramref name="spell"/>'s projectile flies to <paramref name="target"/> at <paramref name="distance"/> metres (<see cref="KillTiming.FlightSeconds"/> on <see cref="GeometryOf"/>); 0 with no projectile.</summary>
    public static double FlightSeconds(Player her, Creature target, Spell spell, double distance) => GeometryOf(her, target, spell) is { } g ? KillTiming.FlightSeconds(distance, g) : 0;

    /// <summary>The parts of one cast's time, as lines.</summary>
    public static string CastWorking(Player her, Spell spell)
    {
        spell.Formula.GetPlayerFormula(her);
        var text = new System.Text.StringBuilder();
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        text.AppendLine(string.Create(culture, $"  formula: scarabs {string.Join(", ", spell.Formula.Scarabs)}; fast cast {spell.Flags.HasFlag(SpellFlags.FastCast)}"));
        foreach (var gesture in spell.Formula.WindupGestures)
        {
            text.AppendLine(string.Create(culture, $"    windup {gesture}: {MotionTable.GetAnimationLength(her.MotionTableId, MotionStance.Magic, gesture, Player.CastSpeed):0.000} s at speed {Player.CastSpeed}{(spell.Flags.HasFlag(SpellFlags.FastCast) ? " (not played: fast cast)" : string.Empty)}"));
        }

        text.AppendLine(string.Create(culture, $"    cast gesture {spell.Formula.CastGesture}: {MotionTable.GetAnimationLength(her.MotionTableId, MotionStance.Magic, spell.Formula.CastGesture, Player.CastSpeed):0.000} s at speed {Player.CastSpeed}"));
        text.AppendLine(string.Create(culture, $"  the spell takes effect {ReleaseSeconds(her, spell):0.000} s after the server starts the cast"));
        text.AppendLine(her.FastTick
            ? string.Create(culture, $"    return to ready: {RecoilSeconds(her, spell):0.000} s (she is FastTick: FinishCast plays the motion)")
            : string.Create(culture, $"    then FinishCast frees her after a fixed {FinishCastSeconds:0.0} s (Player_Magic.cs FinishCast; the motion table's return to ready, {MotionTable.GetAnimationLength(her.MotionTableId, MotionStance.Magic, spell.Formula.CastGesture, MotionCommand.Ready):0.000} s, is played only for a FastTick player)"));
        text.AppendLine(string.Create(culture, $"  one cast: {CastSeconds(her, spell):0.00} s"));
        return text.ToString();
    }

    /// <summary>Her chance a cast of <paramref name="spell"/> does not fizzle (Player_Magic.cs GetCastingPreCheckStatus).</summary>
    public static double CastChance(Player her, Spell spell)
    {
        var skill = (int)her.GetCreatureSkill(spell.School).Current;
        var difficulty = (int)spell.Power;
        return skill > 0 && skill >= difficulty - 50 ? SkillCheck.GetMagicSkillChance(skill, difficulty) : 0.0;
    }

    /// <summary>The chance <paramref name="target"/> does not resist <paramref name="spell"/> cast by <paramref name="caster"/> (WorldObject_Magic.cs TryResistSpell and MagicDefenseCheck).</summary>
    public static double LandChance(Creature caster, Creature target, Spell spell)
    {
        if (!spell.IsResistable || spell.IsSelfTargeted)
        {
            return 1.0;
        }

        WorldObject.MagicDefenseCheck(caster.GetCreatureSkill(spell.School).Current, target.GetEffectiveMagicDefense(), out var resistChance);
        return 1.0 - resistChance;
    }

    /// <summary>
    /// Throws <paramref name="spell"/> (one projectile: a bolt, a streak or an arc) from <paramref name="caster"/> at <paramref name="target"/> <paramref name="casts"/> times through SpellProjectile.CalculateDamage, the function a
    /// projectile's strike calls (the resist roll, the critical roll, the skill bonus, the elemental and slayer modifiers of the caster's wand, the target's resistance), then the ratings step of
    /// SpellProjectile.DamageTarget, which applies the damage: the caster's damage rating, a player's heritage and sneak-attack modifiers, the target's damage-resistance rating, and on a critical both critical ratings.
    /// The result is the health the target would lose, rounded as DamageTarget rounds it. Nothing is applied to either object.
    /// </summary>
    /// <returns>The damage of each cast (0 where resisted) and whether it was critical.</returns>
    public static (int[] Damage, bool[] Critical) SampleProjectile(Creature caster, Creature target, Spell spell, int casts)
    {
        if (WorldObjectFactory.CreateNewWorldObject(spell.Wcid) is not SpellProjectile projectile)
        {
            throw new InvalidOperationException($"spell {spell.Id} '{spell.Name}' names weenie {spell.Wcid}, which is not a spell projectile");
        }

        projectile.Setup(spell, SpellProjectile.GetProjectileSpellType(spell.Id));
        projectile.ProjectileSource = caster;
        projectile.ProjectileTarget = target;
        projectile.ProjectileLauncher = caster.GetEquippedWand();
        var damage = new int[casts];
        var criticals = new bool[casts];
        for (var i = 0; i < casts; i++)
        {
            (damage[i], criticals[i]) = Strike(projectile, caster, target);
        }

        projectile.Destroy(false);
        return (damage, criticals);
    }

    /// <summary>
    /// Gives a target and its projectile a position when the weenie has none, as the server's spawn does. SpellProjectile.GetShieldMod (a creature in melee stance with a magic-absorbing shield) reads both through
    /// Creature.GetAngle (Creature_Navigation.cs:31-45). The projectile is put one metre ahead of the target, which faces +Y, so the shield's front arc applies as it does to a bolt flying at it.
    /// </summary>
    public static void Place(WorldObject projectile, Creature target)
    {
        const uint OutdoorCell = 0x7F7F0001;
        target.Location ??= new ACE.Entity.Position(OutdoorCell, 50f, 50f, 0f, 0f, 0f, 0f, 1f);
        projectile.Location ??= new ACE.Entity.Position(OutdoorCell, 50f, 51f, 0f, 0f, 0f, 0f, 1f);
    }

    /// <summary>One strike of <paramref name="projectile"/>: SpellProjectile.CalculateDamage, then DamageTarget's ratings step (SpellProjectile.cs DamageTarget, the health branch).</summary>
    public static (int Damage, bool Critical) Strike(SpellProjectile projectile, Creature caster, Creature target)
    {
        Place(projectile, target);
        bool critical = false, criticalDefended = false, overpower = false;
        var hit = projectile.CalculateDamage(caster, target, ref critical, ref criticalDefended, ref overpower);
        if (hit is null)
        {
            return (0, false);
        }

        float heritage = 1.0f, sneak = 1.0f;
        if (caster is Player player)
        {
            sneak = player.GetSneakAttackMod(target);
            heritage = player.GetHeritageBonus(player.GetEquippedWand()) ? 1.05f : 1.0f;
        }

        var rating = Creature.AdditiveCombine(Creature.GetPositiveRatingMod(caster.GetDamageRating()), heritage, sneak);
        var resistRating = target.GetDamageResistRatingMod(CombatType.Magic);
        if (critical)
        {
            rating = Creature.AdditiveCombine(rating, Creature.GetPositiveRatingMod(caster.GetCritDamageRating()));
            resistRating = Creature.AdditiveCombine(resistRating, Creature.GetNegativeRatingMod(target.GetCritDamageResistRating()));
        }

        return ((int)Math.Round(hit.Value * rating * resistRating), critical);
    }

    /// <summary>One of her single-projectile spells against <paramref name="monster"/>.</summary>
    public static Strike Of(Player her, Creature monster, Spell spell, int casts)
    {
        var (damage, criticals) = SampleProjectile(her, monster, spell, casts);
        double mana = 0;
        const int ManaRolls = 2000;
        for (var i = 0; i < ManaRolls; i++)
        {
            mana += her.CalculateManaUsage(her, spell, monster);
        }

        return new Strike(spell, CastChance(her, spell), LandChance(her, monster, spell), damage, CastSeconds(her, spell), mana / ManaRolls) { Critical = criticals, RecoilSeconds = RecoilSeconds(her, spell) };
    }

    /// <summary>Her attack spells with one projectile, from her spell book: the highest level she knows of each name family (Flame Bolt, Frost Streak, ...).</summary>
    public static IReadOnlyList<Spell> BoltsOf(Player her)
    {
        var best = new Dictionary<string, Spell>(StringComparer.Ordinal);
        foreach (var id in her.Biota.PropertiesSpellBook?.Keys ?? [])
        {
            var spell = new Spell((uint)id);
            if (spell.NotFound || spell.School != MagicSchool.WarMagic || spell.NumProjectiles != 1 || spell.IsSelfTargeted)
            {
                continue;
            }

            var family = Family(spell.Name);
            if (!best.TryGetValue(family, out var had) || spell.Power > had.Power)
            {
                best[family] = spell;
            }
        }

        return [.. best.Values.OrderBy(s => s.Name, StringComparer.Ordinal)];
    }

    /// <summary>Her bolts (<see cref="BoltsOf(Player)"/>) and the one-projectile spells <paramref name="with"/> names as if she knew them (<c>--with</c>, as matchup takes them), each once.</summary>
    public static IReadOnlyList<Spell> BoltsOf(Player her, string? with)
    {
        var known = BoltsOf(her);
        return with is null ? known : [.. known, .. World.SpellsNamed(with).Where(s => s.School == MagicSchool.WarMagic && s.NumProjectiles == 1 && !s.IsSelfTargeted && known.All(k => k.Id != s.Id))];
    }

    /// <summary>
    /// The spells the client's ladder fight casts at <paramref name="monster"/> (<see cref="WarCap.LiveSpells"/>, docs/fight-sim.md, "The war pick"): the bolt line that hits it hardest from her book under the client's cap on her
    /// current War Magic, and while that line is fire the fire line's other shapes, of her spells and those <paramref name="with"/> names as if she knew them; with <paramref name="element"/>, that line. The simulator throws one
    /// projectile a cast, so a shape of several (a volley, a blast, the ring) is left out and named in <see cref="LiveWarOn"/>'s notes. A tie between lines goes to <paramref name="inHand"/> (<c>--in-hand</c>) as the
    /// client's does to the line in hand. Empty when she holds no spell the client would cast.
    /// </summary>
    public static IReadOnlyList<Spell> ClientBolts(Player her, string? with, string? element, Creature monster, string? inHand, double distance = 0) => LiveWarOn(her, with, element, monster, inHand, distance).Spells;

    /// <summary><see cref="ClientBolts"/> with the client's own answer and what was left out.</summary>
    public static (LiveWar War, IReadOnlyList<Spell> Spells, IReadOnlyList<string> Notes) LiveWarOn(Player her, string? with, string? element, Creature monster, string? inHand, double distance = 0)
    {
        var book = (her.Biota.PropertiesSpellBook?.Keys ?? []).Select(id => (uint)id).ToHashSet();
        if (with is not null)
        {
            book.UnionWith(World.SpellsNamed(with).Select(s => s.Id));
        }

        var table = Build.ClientSpells;
        var facts = element is null ? Openers.FactsOf(her, monster, with, distance) : null;
        var war = WarCap.LiveSpells(monster.WeenieClassId, id => table.TryGetValue(id, out var info) ? info : null, book.Contains,
            (uint)her.GetCreatureSkill(MagicSchool.WarMagic).Current, element, facts?.Caster ?? CasterOf(her, monster), inHand, facts);
        var notes = new List<string>(war.LeftOut);
        var spells = new List<Spell>();
        foreach (var id in war.Spells)
        {
            var spell = new Spell(id);
            if (spell.NotFound || spell.NumProjectiles != 1)
            {
                notes.Add(spell.NotFound ? $"spell {id}: not in ACE's spell table" : $"{spell.Name}: {spell.NumProjectiles} projectiles a cast, which the simulator does not throw (one projectile a cast: TODO(fight-sim-multi-projectile))");
                continue;
            }

            spells.Add(spell);
        }

        return (war, spells, notes);
    }

    /// <summary>Each bolt line's highest level she casts under the client's cap (<see cref="BoltElement.Lines"/> on no creature, so every element whole), the fire line first.</summary>
    public static IReadOnlyList<BoltPick> LineTops(Player her)
    {
        var book = (her.Biota.PropertiesSpellBook?.Keys ?? []).Select(id => (uint)id).ToHashSet();
        var table = Build.ClientSpells;
        var war = (uint)her.GetCreatureSkill(MagicSchool.WarMagic).Current;
        var cap = WarCap.LiveCap(war);
        return cap < 1 ? [] : BoltElement.Lines(0, id => table.TryGetValue(id, out var info) ? info : null, book.Contains, war, WarCap.PlanChance, cap);
    }

    /// <summary>
    /// The caster in her hands as the fight's line reads it (<see cref="CasterWar"/>), its whole factor on each element read from ACE's own functions on these objects: the caster's elemental bonus
    /// (WorldObject.GetCasterElementalDamageModifier), its resistance cleaving or rending (WorldObject.GetWeaponResistanceModifier, on her War Magic) and the mastery bonus (Player.GetHeritageBonus, x1.05 in
    /// SpellProjectile.DamageTarget's ratings step).
    /// </summary>
    public static CasterWar CasterOf(Player her, Creature monster)
    {
        if (her.GetEquippedWand() is not { } wand)
        {
            return CasterWar.None;
        }

        var mastered = her.GetHeritageBonus(wand);
        var war = her.GetCreatureSkill(MagicSchool.WarMagic);
        double Whole(string element)
        {
            var type = Enum.Parse<DamageType>(element, ignoreCase: true);
            return WorldObject.GetCasterElementalDamageModifier(wand, her, monster, type) * WorldObject.GetWeaponResistanceModifier(wand, her, war, type) * (mastered ? GearScore.MasteryBonus : 1.0);
        }

        return CasterWar.OfWhole(wand.Guid.Full, wand.Name, Whole, mastered, $"'{wand.Name}': ACE's caster factors on these objects",
            element => WorldObject.GetWeaponResistanceModifier(wand, her, war, Enum.Parse<DamageType>(element, ignoreCase: true)));
    }

    /// <summary>A spell's name without its level numeral ("Flame Bolt VI" gives "Flame Bolt").</summary>
    public static string Family(string name)
    {
        var cut = name.LastIndexOf(' ');
        return cut > 0 && name[(cut + 1)..].All(c => c is 'I' or 'V' or 'X') ? name[..cut] : name;
    }
}
