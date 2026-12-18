using System.Globalization;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// The coin the next rung's way in costs (the quest hold's cash condition, docs/session.md section 80): the focus the plan names first (<see cref="FociPlan.Next"/>) and every scroll of the rung's gate her book lacks that a scrivener sells,
/// against her purse and the payout expected for the loot she carries. The sums are the counters' own (<see cref="LogisticsCounters.PickGate"/>'s gate floor: the gate's own levels, the focus first).
/// </summary>
/// <param name="Rung">The rung's key.</param>
/// <param name="RungName">The rung's name as the ladder writes it.</param>
/// <param name="Focus">The focus' name, or null when the plan names none.</param>
/// <param name="FocusPrice">The focus' price (0 with none).</param>
/// <param name="Scrolls">The price of the gate's scrolls she lacks.</param>
/// <param name="Purse">Her coin and note faces.</param>
/// <param name="Payout">The sale payout expected for the loot she carries (<see cref="LogisticsCounters.CarriedSalePayout"/>).</param>
/// <param name="Lines">The scrolls, each with its price.</param>
public readonly record struct GateCashRead(string Rung, string RungName, string? Focus, long FocusPrice, long Scrolls, long Purse, long Payout, IReadOnlyList<string> Lines)
{
    /// <summary>A fixed sum of pyreals the settings file names, or null for the gate's own coin (<see cref="Focus"/> and <see cref="Scrolls"/>).</summary>
    public long? Pyreals { get; init; }

    /// <summary>The coin the way in asks: the focus and the scrolls.</summary>
    public long Wanted => Pyreals ?? FocusPrice + Scrolls + Supplies;

    /// <summary>Coin for the destination's stock deficits after counting the pack.</summary>
    public long Supplies { get; init; }

    /// <summary>The coin still to earn after the purse and the payout; 0 when they pay it.</summary>
    public long Short => Math.Max(0, Wanted - Purse - Payout);

    /// <summary>True while the purse and the payout fall short.</summary>
    public bool Holds => Short > 0;

    /// <summary>What the coin is for, in a player's words: the focus and the rung's spells ("the Foci of Artifice and the Tusker Retreat's spells").</summary>
    public string For => Pyreals is { } saved ? $"the {saved:N0} she saves before leaving" : (Focus, Scrolls > 0) switch
    {
        (null, true) => $"the {RungName}'s spells",
        (not null, true) => $"the {Focus} and the {RungName}'s spells",
        (not null, false) => $"the {Focus}",
        _ => $"the {RungName}",
    };

    /// <summary>The read as one log fragment.</summary>
    public override string ToString() => Pyreals is { } saved
        ? string.Create(CultureInfo.InvariantCulture, $"the settings file's {saved:N0} pyreals; purse {Purse:N0} + the loot's payout {Payout:N0}; short {Short:N0}")
        : string.Create(
        CultureInfo.InvariantCulture,
        $"the {RungName} way in wants {Wanted:N0} pyreals ({(Focus is null ? "no focus" : $"{Focus} {FocusPrice:N0}")}; {(Lines.Count == 0 ? "no scroll" : string.Join(", ", Lines))}{(Supplies > 0 ? $"; supplies {Supplies:N0}" : string.Empty)}); purse {Purse:N0} + the loot's payout {Payout:N0}; short {Short:N0}");

    /// <summary>The read for a sum of pyreals the settings file names: her coin and the loot's payout against it.</summary>
    /// <param name="pyreals">The sum.</param>
    /// <param name="purse">Her coin and note faces.</param>
    /// <param name="payout">The expected sale payout of the loot she carries.</param>
    public static GateCashRead Fixed(long pyreals, long purse, long payout) => new(string.Empty, string.Empty, null, 0, 0, purse, payout, []) { Pyreals = pyreals };

    /// <summary>
    /// The read for the rung whose band holds <paramref name="beforeLevel"/> (the quest ladder's <c>before_level</c>: the rung she moves to once the hand-in reaches it), or null with <paramref name="why"/>: no such rung, or a scroll of its gate
    /// that no price reads (a named <c>TODO(quest-hold-cash-price)</c>: no price is guessed). A line the buff bot covers, one her book holds at the gate's level or over, and one no scrivener sells (not payable in coin) adds nothing. Pure.
    /// </summary>
    /// <param name="ladder">The ladder.</param>
    /// <param name="beforeLevel">The level the hand-in is to reach.</param>
    /// <param name="catalog">The scrivener catalog.</param>
    /// <param name="knows">Whether her book holds a spell id.</param>
    /// <param name="botCovers">The profile the buff bot covers while its stop applies, or null.</param>
    /// <param name="priceOf">A scroll's price at the home vendors (<see cref="HuntingGround.PriceOf"/>), or null when none sells it.</param>
    /// <param name="focus">The focus the plan names first and its price, or null for none.</param>
    /// <param name="purse">Her coin and note faces.</param>
    /// <param name="payout">The expected sale payout of the loot she carries.</param>
    /// <param name="why">Why there is no read, or empty.</param>
    /// <param name="planned">Other scrolls on the destination shopping list.</param>
    public static GateCashRead? Of(Ladder ladder, int beforeLevel, ScrivenerCatalog catalog, Func<uint, bool> knows, BuffBotProfile? botCovers, Func<uint, int?> priceOf, (string Name, long Price)? focus, long purse, long payout, out string why, IEnumerable<ScrivenerSpell>? planned = null)
    {
        ArgumentNullException.ThrowIfNull(ladder);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(knows);
        ArgumentNullException.ThrowIfNull(priceOf);
        if (ladder.Rungs.FirstOrDefault(r => r.Band.Holds(beforeLevel)) is not { } rung)
        {
            why = string.Create(CultureInfo.InvariantCulture, $"TODO(quest-hold-cash-rung): no rung of the ladder holds level {beforeLevel}");
            return null;
        }

        var lines = new List<string>();
        long scrolls = 0;
        var priced = new HashSet<uint>();
        if (ladder.GateOf(rung.Key) is { } gate)
        {
            var book = RungGateRule.BookKnows(BuffProfiles.Climber, knows);
            foreach (var gateLine in gate.Lines)
            {
                if (BuffProfiles.Climber.LineNamed(gateLine.Line) is null && !BuffProfiles.Climber.BuffOrder.Any(l => string.Equals(l.DatRoot, gateLine.Line, StringComparison.Ordinal)))
                {
                    continue; // RungGateRule.LineOf names it loudly where the gate is read
                }

                var profile = RungGateRule.LineOf(BuffProfiles.Climber, gateLine.Line);
                if (botCovers is not null && BuffBotCover.Covers(botCovers, profile.Name))
                {
                    continue;
                }

                if (gateLine.Level < 1 || gateLine.Level > profile.Spells.Count || book(gateLine.Line, gateLine.Level) || catalog.Spell(profile.Spells[gateLine.Level - 1].Id) is not { } spell)
                {
                    continue; // held, or no scrivener sells it
                }

                if (priceOf(spell.ScrollWcid) is not { } price)
                {
                    why = string.Create(CultureInfo.InvariantCulture, $"TODO(quest-hold-cash-price): no vendor of the home ground prices {spell.Name} (scroll {spell.ScrollWcid}), a scroll of the {rung.Name} gate: no cash is read");
                    return null;
                }

                priced.Add(spell.ScrollWcid);
                scrolls += price;
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"{spell.Name} {price:N0}"));
            }
        }

        foreach (var spell in planned ?? [])
        {
            if (!knows(spell.SpellId) && priced.Add(spell.ScrollWcid) && priceOf(spell.ScrollWcid) is { } price)
            {
                scrolls += price;
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"{spell.Name} {price:N0}"));
            }
        }

        why = string.Empty;
        return new GateCashRead(rung.Key, rung.Name, focus?.Name, focus?.Price ?? 0, scrolls, purse, payout, lines);
    }
}
