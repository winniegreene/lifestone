using Lifestone.ServerTools;

namespace Lifestone.ServerMod;

/// <summary>One slot of a cast's formula as the bot's pack holds it: the ware's weenie, its name for the lines, and ACE's component destruction modifier.</summary>
/// <param name="Wcid">The ware's weenie class id.</param>
/// <param name="Name">Its plural name (<c>Prismatic Tapers</c>).</param>
/// <param name="Cdm">The dat's CDM (SpellComponentTable).</param>
internal readonly record struct BuffBotSlot(uint Wcid, string Name, float Cdm);

/// <summary>How one cast went.</summary>
internal enum BuffBotCastKind
{
    /// <summary>The spell lands.</summary>
    Landed,

    /// <summary>The cast fizzles (its mana and its burns are spent).</summary>
    Fizzled,

    /// <summary>The mana does not pay it: rest, then try again.</summary>
    NoMana,

    /// <summary>A component is missing from the pack: the round stops.</summary>
    NoComponent,
}

/// <summary>One cast's outcome.</summary>
/// <param name="Kind">How it went.</param>
/// <param name="Mana">The mana it costs (spent after the wind-up).</param>
/// <param name="RestSeconds">The seconds to rest (<see cref="BuffBotCastKind.NoMana"/>).</param>
/// <param name="Missing">The missing ware's name (<see cref="BuffBotCastKind.NoComponent"/>).</param>
/// <param name="Burned">The slots burned.</param>
/// <param name="Chance">The chance it had to land.</param>
internal sealed record BuffBotCastResult(BuffBotCastKind Kind, uint Mana, int RestSeconds, string? Missing, IReadOnlyList<BuffBotSlot> Burned, double Chance);

/// <summary>
/// D138: one cast of the bot by a player's rules, mirrored from ACE @95ef426d with the bot's own numbers (the ACE side reads them from the bot and the spell):
/// <list type="number">
/// <item>the formula's components must all be in the pack (<c>Player.HasComponentsForSpell</c>, Player_Magic.cs 1227-1250), else the round stops;</item>
/// <item>the fizzle roll: the chance is <c>SkillCheck.GetMagicSkillChance(skill, power)</c> (SkillCheck.cs 19-22: the 0.07 factor), and none under <c>power - 50</c> (<c>GetCastingPreCheckStatus</c>,
/// Player_Magic.cs 529-546);</item>
/// <item>the mana: a cast that lands costs ACE's <c>CalculateManaUsage</c> (Creature_Magic.cs 14-53, Mana Conversion's saving), one that fizzles 5 (Player_Magic.cs 566-572); more than the bot holds and it rests
/// for the seconds its regeneration takes (ACE regenerates a creature's mana each heartbeat by its ManaRate, Creature_Vitals.cs 81-160);</item>
/// <item>the burn, whether it lands or fizzles (Player_Magic.cs 866-868): each slot of the foci formula burns with the chance <c>ComponentLoss x CDM x min(1, Power / skill)</c> (<c>Spell.TryBurnComponents</c>,
/// Entity/Spell.cs 157-189).</item>
/// </list>
/// </summary>
internal static class BuffBotCasting
{
    /// <summary>The mana a fizzle costs (Player_Magic.cs 571-572).</summary>
    public const uint FizzleMana = 5;

    /// <summary>The fizzles one line is tried through before the bot goes on to the next (a player tries again; Lifestone's cap, as the client's own <c>MaxFizzles</c>).</summary>
    public const int MaxFizzlesPerLine = 3;

    /// <summary>ACE's chance of a cast landing: none under <c>power - 50</c>, else <c>1 - 1 / (1 + e^(0.07 (skill - power)))</c>.</summary>
    /// <param name="skill">The caster's skill in the spell's school.</param>
    /// <param name="power">The spell's power (its difficulty).</param>
    public static double Chance(uint skill, uint power) => BuffBotSelf.Chance(skill, power);

    /// <summary>ACE's burn chance of one slot: <c>ComponentLoss x CDM x min(1, Power / skill)</c>, in ACE's float arithmetic.</summary>
    /// <param name="componentLoss">The spell's ComponentLoss.</param>
    /// <param name="cdm">The component's CDM.</param>
    /// <param name="power">The spell's power.</param>
    /// <param name="skill">The caster's skill.</param>
    public static float BurnRate(float componentLoss, float cdm, uint power, uint skill) =>
        componentLoss * cdm * Math.Min(1.0f, skill == 0 ? 1.0f : (float)power / skill);

    /// <summary>The seconds to rest for <paramref name="deficit"/> mana at <paramref name="manaPerSecond"/>, and one heartbeat more (ACE adds regeneration once a heartbeat).</summary>
    /// <param name="deficit">The mana short.</param>
    /// <param name="manaPerSecond">The regeneration.</param>
    /// <param name="heartbeatSeconds">The heartbeat.</param>
    public static int RestSeconds(uint deficit, double manaPerSecond, double heartbeatSeconds) => BuffBotSelf.RestSeconds(deficit, manaPerSecond, heartbeatSeconds);

    /// <summary>The first ware the pack lacks for <paramref name="slots"/> (a slot counted once a slot: four tapers need four), or null.</summary>
    /// <param name="pack">The pack.</param>
    /// <param name="slots">The formula.</param>
    public static string? Missing(BuffBotLedger pack, IReadOnlyList<BuffBotSlot> slots)
    {
        foreach (var group in slots.GroupBy(s => s.Wcid))
        {
            var held = group.Key switch
            {
                BuffBotRules.TaperWcid => pack.Tapers,
                BuffBotWire.FeeWcid => pack.Scarabs,
                _ => 0,
            };
            if (held < group.Count())
            {
                return group.First().Name;
            }
        }

        return null;
    }

    /// <summary>One cast (see the class). Applies nothing: <see cref="Apply"/> takes the burns from the pack after the wind-up.</summary>
    /// <param name="pack">The pack.</param>
    /// <param name="slots">The formula the bot casts on (its foci formula).</param>
    /// <param name="skill">The bot's skill in the spell's school.</param>
    /// <param name="power">The spell's power.</param>
    /// <param name="componentLoss">The spell's ComponentLoss.</param>
    /// <param name="manaNow">The bot's mana.</param>
    /// <param name="manaCost">ACE's cost of the cast landing (<c>CalculateManaUsage</c>).</param>
    /// <param name="manaPerSecond">The bot's regeneration.</param>
    /// <param name="heartbeatSeconds">The bot's heartbeat.</param>
    /// <param name="roll">A uniform roll in [0, 1) (ACE's <c>ThreadSafeRandom.Next(0f, 1f)</c>).</param>
    public static BuffBotCastResult Attempt(BuffBotLedger pack, IReadOnlyList<BuffBotSlot> slots, uint skill, uint power, float componentLoss, uint manaNow, uint manaCost, double manaPerSecond, double heartbeatSeconds, Func<double> roll)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(slots);
        ArgumentNullException.ThrowIfNull(roll);
        var chance = Chance(skill, power);
        if (Missing(pack, slots) is { } missing)
        {
            return new(BuffBotCastKind.NoComponent, 0, 0, missing, [], chance);
        }

        var lands = chance > roll();
        var mana = lands ? manaCost : FizzleMana;
        if (mana > manaNow)
        {
            return new(BuffBotCastKind.NoMana, mana, RestSeconds(mana - manaNow, manaPerSecond, heartbeatSeconds), null, [], chance);
        }

        var burned = new List<BuffBotSlot>();
        foreach (var slot in slots)
        {
            if (roll() < BurnRate(componentLoss, slot.Cdm, power, skill))
            {
                burned.Add(slot);
            }
        }

        return new(lands ? BuffBotCastKind.Landed : BuffBotCastKind.Fizzled, mana, 0, null, burned, chance);
    }

    /// <summary>Takes a cast's burns from the pack.</summary>
    /// <param name="pack">The pack.</param>
    /// <param name="result">The cast.</param>
    public static void Apply(BuffBotLedger pack, BuffBotCastResult result)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(result);
        foreach (var slot in result.Burned)
        {
            if (slot.Wcid == BuffBotRules.TaperWcid)
            {
                pack.Tapers = Math.Max(0, pack.Tapers - 1);
            }
            else if (slot.Wcid == BuffBotWire.FeeWcid)
            {
                pack.Scarabs = Math.Max(0, pack.Scarabs - 1);
            }
        }
    }
}

/// <summary>The trade at the shop: the scarabs sold and what they paid, the tapers bought and what they cost.</summary>
/// <param name="ScarabsSold">The Platinum Scarabs sold (those over <see cref="BuffBotRules.ScarabKeep"/>).</param>
/// <param name="SaleTotal">What the vendor paid for them.</param>
/// <param name="TapersBought">The Prismatic Tapers bought.</param>
/// <param name="BuyTotal">What they cost.</param>
/// <param name="Short">True when the purse did not pay the tapers up to <see cref="BuffBotRules.RestockTo"/>.</param>
internal sealed record BuffBotTrade(int ScarabsSold, long SaleTotal, int TapersBought, long BuyTotal, bool Short);

/// <summary>
/// D138: the bot's trade at Archmage Cindrue by her prices, mirrored from ACE's vendor @95ef426d (Vendor.cs 577-597): she sells at <c>max(1, ceil(SellPrice x Value - 0.1))</c> and buys at
/// <c>max(1, floor(BuyPrice x Value + 0.1))</c>, on a stack's whole value, in float arithmetic. The bot sells the scarabs it holds over its keep, then buys tapers up to <see cref="BuffBotRules.RestockTo"/> with what
/// the purse holds.
/// </summary>
internal static class BuffBotShop
{
    /// <summary>ACE's sell cost of a stack (what the vendor charges).</summary>
    /// <param name="sellRate">The vendor's SellPrice.</param>
    /// <param name="unitValue">The ware's Value.</param>
    /// <param name="count">The stack.</param>
    public static long SellCost(double sellRate, int unitValue, int count) =>
        count <= 0 ? 0 : Math.Max(1, (long)Math.Ceiling(((float)sellRate * ((long)unitValue * count)) - 0.1));

    /// <summary>ACE's buy cost of a stack (what the vendor pays).</summary>
    /// <param name="buyRate">The vendor's BuyPrice.</param>
    /// <param name="unitValue">The ware's Value.</param>
    /// <param name="count">The stack.</param>
    public static long BuyCost(double buyRate, int unitValue, int count) =>
        count <= 0 ? 0 : Math.Max(1, (long)Math.Floor(((float)buyRate * ((long)unitValue * count)) + 0.1));

    /// <summary>The trade (see the class), not yet applied.</summary>
    /// <param name="pack">The pack and purse.</param>
    /// <param name="sellRate">The vendor's SellPrice.</param>
    /// <param name="taperValue">The taper's Value.</param>
    /// <param name="buyRate">The vendor's BuyPrice.</param>
    /// <param name="scarabValue">The scarab's Value.</param>
    /// <param name="buysScarabs">True when the vendor buys the scarab's item type.</param>
    public static BuffBotTrade Plan(BuffBotLedger pack, double sellRate, int taperValue, double buyRate, int scarabValue, bool buysScarabs)
    {
        ArgumentNullException.ThrowIfNull(pack);
        var sold = buysScarabs ? Math.Max(0, pack.Scarabs - BuffBotRules.ScarabKeep) : 0;
        var paid = BuyCost(buyRate, scarabValue, sold);
        var purse = pack.Pyreals + paid;
        var want = Math.Max(0, BuffBotRules.RestockTo - pack.Tapers);
        var n = want;
        while (n > 0 && SellCost(sellRate, taperValue, n) > purse)
        {
            n = (int)Math.Min(n - 1, Math.Max(0, (long)Math.Floor(purse / Math.Max(1e-9, sellRate * taperValue))));
        }

        return new BuffBotTrade(sold, paid, n, SellCost(sellRate, taperValue, n), n < want);
    }

    /// <summary>Applies the trade to the pack and purse.</summary>
    /// <param name="pack">The pack and purse.</param>
    /// <param name="trade">The trade.</param>
    public static void Apply(BuffBotLedger pack, BuffBotTrade trade)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(trade);
        pack.Scarabs -= trade.ScarabsSold;
        pack.Pyreals += trade.SaleTotal - trade.BuyTotal;
        pack.Tapers += trade.TapersBought;
    }
}
