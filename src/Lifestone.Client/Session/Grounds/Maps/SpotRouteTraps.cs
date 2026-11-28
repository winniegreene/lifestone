using System.Globalization;

namespace Lifestone.Client.Session.Grounds.Maps;

/// <summary>
/// The spell a trap casts at her: ACE's spell row (<c>spell</c>) and the dats' SpellTable flags. A projectile spell's damage is <c>BaseIntensity</c> to <c>BaseIntensity + Variance</c> a projectile (ACE SpellProperties MinDamage,
/// MaxDamage); a boost moves one vital by <see cref="Boost"/>; a dispel removes her enchantments (ACE EnchantmentManager.SelectDispel).
/// </summary>
/// <param name="Id">The spell id (the trap's PropertyDataId SpellDID 28).</param>
/// <param name="Name">Its name.</param>
/// <param name="Beneficial">The SpellTable's Beneficial flag (0x4).</param>
/// <param name="Resistable">The SpellTable's Resistable flag (0x1): false, and ACE's TryResistSpell never resists it.</param>
/// <param name="Projectiles">The row's num_Projectiles, 0 for none.</param>
/// <param name="MaxDamage">BaseIntensity + Variance a projectile.</param>
/// <param name="Boost">The row's boost (a vital's change), or null.</param>
/// <param name="BoostVital">The row's damage_Type for a boost: 0x80 health, 0x100 stamina, 0x200 mana (ACE DamageType).</param>
/// <param name="DispelNumber">For a dispel, the row's number (how many it removes, -1 for all), else null.</param>
/// <param name="DispelAlign">For a dispel, the row's align: 0 all, 1 positive, 2 negative (ACE DispelType).</param>
/// <param name="DispelMaxPower">For a dispel, the row's max_Power.</param>
public sealed record TrapSpell(uint Id, string Name, bool Beneficial, bool Resistable, int Projectiles, int MaxDamage, int? Boost, int BoostVital, int? DispelNumber, int DispelAlign, int DispelMaxPower);

/// <summary>What a trap plate fires when she steps on it (ACE PressurePlate.OnActivate: its own ActivationResponse, then its ActivationTarget's OnActivate).</summary>
/// <param name="Guid">The fired object's guid: the trap linked to the plate, or the plate itself for its own generator.</param>
/// <param name="Wcid">Its weenie class.</param>
/// <param name="Name">Its name.</param>
/// <param name="Spell">The spell it casts at her (ActivationResponse CastSpell 0x1000 and a SpellDID), or null.</param>
/// <param name="Spellcraft">Its PropertyInt ItemSpellcraft 106: the caster's skill ACE's TryResistSpell sets against her Magic Defense; 0 when absent.</param>
/// <param name="Spawns">The creatures it makes (ActivationResponse Generate 0x10000: Generator_Generate over its profiles, at most its MaxGeneratedObjects 81), or null; empty for a profile of no creature.</param>
public sealed record TrapFire(uint Guid, uint Wcid, string Name, TrapSpell? Spell, int Spellcraft, IReadOnlyList<uint>? Spawns);

/// <summary>A trap plate and what it fires.</summary>
/// <param name="Plate">The plate.</param>
/// <param name="Fires">What it fires, empty for nothing.</param>
public sealed record RouteTrap(MapObject Plate, IReadOnlyList<TrapFire> Fires);

/// <summary>Her figures a trap's cost reads, from her sheet (the simulator's <c>her</c>): buffed and unbuffed.</summary>
/// <param name="MagicDefense">Her Magic Defense with her enchantments in.</param>
/// <param name="BaseMagicDefense">Her Magic Defense without them.</param>
/// <param name="MaxHealth">Her maximum health with them.</param>
/// <param name="BaseHealth">Her maximum health without them.</param>
/// <param name="MaxMana">Her maximum mana with them.</param>
/// <param name="SelfBuffs">The distinct spells of her enchantments that are in her own book: the ones she casts again at a rebuff.</param>
/// <param name="OtherBuffs">The distinct spells of her other enchantments (items' cantrips, which ACE keeps, or another caster's buffs).</param>
/// <param name="ManaPerSecond">Her mana back a second at rest (the simulator's <c>mana_per_s</c>, the lowest of her kinds), or null.</param>
public sealed record TrapHer(int MagicDefense, int BaseMagicDefense, double MaxHealth, double BaseHealth, double MaxMana, int SelfBuffs, int OtherBuffs, double? ManaPerSecond);

/// <summary>A trap plate's cost to her.</summary>
/// <param name="Takes">True when she may step on it: nothing it fires kills her past the bar or brings a pack she does not survive.</param>
/// <param name="Known">False when what it fires is not judged (no trap facts, a spell kind the route does not read): it stays a wall.</param>
/// <param name="Stops">What she does after it before the next fight: regain mana, rebuff, heal, fight its spawns.</param>
/// <param name="Note">What it fires and what that costs her, or why she cannot take it.</param>
public sealed record TrapCost(bool Takes, bool Known, IReadOnlyList<string> Stops, string Note);

/// <summary>A trap plate's cost to her (docs/dungeon-fit.md, "Routes", trap plates).</summary>
public static class RouteTraps
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>ACE's crit on a war projectile in PvE adds half its MaxDamage times the crit multiplier (SpellProjectile.CalculateDamage; defaultCritDamageMultiplier 1.0 for a source with no weapon): a hit is at most 1.5 MaxDamage.</summary>
    public const double CritBound = 1.5;

    /// <summary>
    /// The chance a trap's spell lands on her: ACE <c>MagicDefenseCheck</c> (WorldObject_Magic.cs), <c>SkillCheck.GetSkillChance(spellcraft, her Magic Defense)</c> with the 0.03 factor; 1 for a spell the SpellTable marks not resistable
    /// (TryResistSpell returns false).
    /// </summary>
    /// <param name="spellcraft">The trap's ItemSpellcraft.</param>
    /// <param name="magicDefense">Her Magic Defense.</param>
    /// <param name="resistable">The spell's Resistable flag.</param>
    public static double Lands(int spellcraft, int magicDefense, bool resistable) => resistable ? RouteLockpick.Chance(spellcraft, magicDefense) : 1.0;

    /// <summary>The chance at least <paramref name="k"/> of <paramref name="n"/> tries succeed, each with chance <paramref name="p"/>.</summary>
    public static double AtLeast(int k, int n, double p)
    {
        if (k <= 0)
        {
            return 1;
        }

        double sum = 0;
        for (var i = k; i <= n; i++)
        {
            sum += Choose(n, i) * Math.Pow(p, i) * Math.Pow(1 - p, n - i);
        }

        return Math.Min(1, sum);
    }

    private static double Choose(int n, int k)
    {
        double c = 1;
        for (var i = 1; i <= k; i++)
        {
            c = c * (n - k + i) / i;
        }

        return c;
    }

    /// <summary>
    /// The cost of <paramref name="trap"/> to her. A projectile trap is judged on a bound: every projectile counted as reaching her at its most with a crit (<see cref="CritBound"/>) and her resistances taken as ACE's base 1, so her death
    /// chance is at most the chance enough of them land (<see cref="Lands"/>, each on its own roll) to take her health; past <paramref name="bar"/> it is a wall. A dispel takes the enchantments ACE does not hold for an item; a mana
    /// boost takes her mana; a creature spawn is judged as a pack (<see cref="SpotRanking.Judge"/>).
    /// </summary>
    /// <param name="trap">The plate and what it fires.</param>
    /// <param name="me">Her figures.</param>
    /// <param name="her">Her numbers by creature kind (for a spawn).</param>
    /// <param name="bar">The death chance at or under which she takes it (the packs' bar).</param>
    /// <param name="unbuffed">True when she meets it with her enchantments dispelled (a dispel trap in the same room): her base Magic Defense and health.</param>
    /// <param name="asked">Where a spawn's mixed pack is added for the simulator, or null.</param>
    public static TrapCost Judge(RouteTrap trap, TrapHer? me, SpotHer her, double bar, bool unbuffed = false, ICollection<string>? asked = null)
    {
        ArgumentNullException.ThrowIfNull(trap);
        ArgumentNullException.ThrowIfNull(her);
        var plate = trap.Plate;
        var where = string.Create(Inv, $"{plate.Name} (0x{plate.Guid:X8} in 0x{plate.Cell:X8}, at ({plate.Point.X:0.#}, {plate.Point.Y:0.#}, {plate.Point.Z:0.#}))");
        if (trap.Fires.Count == 0)
        {
            return new TrapCost(true, true, [], $"{where} fires nothing (no trap linked, no generator of its own): no cost");
        }

        var parts = new List<string>();
        var stops = new List<string>();
        var takes = true;
        var known = true;
        foreach (var fire in trap.Fires)
        {
            var what = $"{fire.Name} (weenie {fire.Wcid}, 0x{fire.Guid:X8})";
            if (fire.Spawns is { } spawns)
            {
                if (spawns.Count == 0)
                {
                    parts.Add($"{what} makes no creature (its generator's profiles hold none)");
                    continue;
                }

                var pack = SpotRanking.PackKey(spawns);
                if (SpotRanking.Judge(spawns, her, asked) is { } why)
                {
                    var unknown = why.Contains("no numbers", StringComparison.Ordinal) || (asked?.Contains(pack) ?? false);
                    takes = false;
                    known &= !unknown;
                    parts.Add($"{what} makes the pack {pack} (ACE Generator_Generate): {why}");
                }
                else
                {
                    parts.Add($"{what} makes the pack {pack} (ACE Generator_Generate), which she survives (the packs' rule)");
                    stops.Add($"fight the pack {pack} it makes");
                }

                continue;
            }

            if (fire.Spell is not { } spell)
            {
                takes = false;
                known = false;
                parts.Add($"{what}: TODO(route-trap-kind): it fires no spell and no generator the route reads");
                continue;
            }

            if (me is null)
            {
                takes = false;
                known = false;
                parts.Add($"{what} casts {spell.Name} ({spell.Id}): TODO(route-trap-sheet): no sheet of hers is read (--sheet), so its cost to her is not known yet");
                continue;
            }

            var md = unbuffed ? me.BaseMagicDefense : me.MagicDefense;
            var health = unbuffed ? me.BaseHealth : me.MaxHealth;
            var lands = Lands(fire.Spellcraft, md, spell.Resistable);
            var landText = string.Create(Inv, $"it lands {lands:P1} of the time (ItemSpellcraft {fire.Spellcraft} against her{(unbuffed ? " unbuffed" : string.Empty)} Magic Defense {md}, ACE MagicDefenseCheck{(spell.Resistable ? string.Empty : "; not resistable")})");
            var cast = $"{what} casts {spell.Name} ({spell.Id})";
            if (spell.Beneficial)
            {
                parts.Add($"{cast}, a beneficial spell (the SpellTable's flag): no cost");
            }
            else if (spell.Projectiles > 0 && spell.MaxDamage > 0)
            {
                var hit = spell.MaxDamage * CritBound;
                var kill = (int)Math.Ceiling(health / hit);
                var death = AtLeast(kill, spell.Projectiles, lands);
                var worst = Math.Min(Math.Min(spell.Projectiles, kill - 1) * hit, health); // the most it takes while she lives
                var bound = string.Create(Inv, $"{spell.Projectiles} projectile{(spell.Projectiles > 1 ? "s" : string.Empty)} of at most {hit:0} each (MaxDamage {spell.MaxDamage} with a crit, her resistances taken as 1); {landText}; {kill} landing take her {health:0} health, at most {death:P2} of the time");
                if (death > bar + 1e-12)
                {
                    takes = false;
                    parts.Add(string.Create(Inv, $"{cast}: {bound}, more than the bar of {bar:P0}: a trap she cannot take"));
                }
                else
                {
                    parts.Add(string.Create(Inv, $"{cast}: {bound}, within the bar of {bar:P0}"));
                    stops.Add(string.Create(Inv, $"heal what {spell.Name} took (at most {worst:0} of her {health:0} health when it does not kill her)"));
                }
            }
            else if (spell.DispelNumber is { } number)
            {
                if (spell.DispelAlign == 2)
                {
                    parts.Add($"{cast}, a dispel of harmful spells only (align 2): no cost");
                }
                else
                {
                    var count = number < 0 ? "all" : number.ToString(Inv);
                    parts.Add(string.Create(Inv, $"{cast}: a dispel of {count} enchantments up to power {spell.DispelMaxPower} (ACE EnchantmentManager.SelectDispel keeps only an item's, Duration -1); {landText}: she loses her {me.SelfBuffs} self-buffs{(me.OtherBuffs > 0 ? $", and of her {me.OtherBuffs} other enchantments the ones not on her items (TODO(route-dispel-items): her sheet does not say which are an item's)" : string.Empty)}"));
                    stops.Add(string.Create(Inv, $"rebuff: her {me.SelfBuffs} self-buffs again before the next fight"));
                }
            }
            else if (spell.Boost is { } boost && boost < 0)
            {
                var vital = spell.BoostVital switch { 0x80 => "health", 0x100 => "stamina", 0x200 => "mana", _ => "unknown" };
                var lost = Math.Min(vital == "mana" ? me.MaxMana : health, -boost);
                if (vital == "stamina")
                {
                    parts.Add(string.Create(Inv, $"{cast}: {boost} stamina; {landText}"));
                    stops.Add("regain her stamina");
                }
                else if (vital == "health" && lost >= health)
                {
                    takes = lands <= bar + 1e-12;
                    parts.Add(string.Create(Inv, $"{cast}: {boost} health, her whole {health:0}; {landText}{(takes ? string.Empty : ": a trap she cannot take")}"));
                }
                else if (vital == "mana")
                {
                    var seconds = me.ManaPerSecond is { } rate and > 0 ? lost / rate : (double?)null;
                    parts.Add(string.Create(Inv, $"{cast}: {boost} mana, all of her {me.MaxMana:0} (ACE's boost); {landText}"));
                    stops.Add(seconds is { } s
                        ? string.Create(Inv, $"regain {lost:0} mana before she casts again: {s:0} s at her rest's {me.ManaPerSecond:0.0} mana a second (the simulator's mana_per_s)")
                        : string.Create(Inv, $"regain {lost:0} mana before she casts again (her rest's rate is not in her numbers)"));
                }
                else if (vital == "health")
                {
                    parts.Add(string.Create(Inv, $"{cast}: {boost} health of her {health:0}; {landText}"));
                    stops.Add(string.Create(Inv, $"heal {lost:0} health"));
                }
                else
                {
                    takes = false;
                    known = false;
                    parts.Add(string.Create(Inv, $"{cast}: a boost of {boost} to damage type 0x{spell.BoostVital:X}: TODO(route-trap-kind): the route does not judge it"));
                }
            }
            else
            {
                takes = false;
                known = false;
                parts.Add($"{cast}: TODO(route-trap-kind): a harmful spell of a kind the route does not judge (no projectile, dispel or boost)");
            }
        }

        return new TrapCost(takes, known, stops, $"{where} fires {string.Join("; ", parts)}");
    }
}
