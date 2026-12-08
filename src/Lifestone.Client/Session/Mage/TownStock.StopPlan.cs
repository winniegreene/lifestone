using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;
using Lifestone.ServerTools;

namespace Lifestone.Client.Session.Mage;

/// <summary>A keep the last visit's pack budget cut, which the stop buys to.</summary>
/// <param name="Line">The line as the profile has it.</param>
/// <param name="Keep">The keep the stop buys to: the cut, never under the line's trip line.</param>
public readonly record struct TownStockPackCut(TownStockLine Line, int Keep);

/// <summary>The buff bot's fee line as the stop buys it: the keep read now, and one lot toward it.</summary>
/// <param name="Line">The line before the fee's keep is put on it.</param>
/// <param name="Fee">The fee's keep and budget, read now.</param>
/// <param name="Held">The count held.</param>
/// <param name="Lot">The lot one visit buys.</param>
/// <param name="Keep">The keep the lot is counted toward.</param>
public sealed record TownStockFeeNote(TownStockLine Line, FeeKeep Fee, int Held, int Lot, int Keep);

/// <summary>One vendor's town stock as a way out that passes his town's door plans it now.</summary>
/// <param name="Lines">The vendor's lines with the keeps the stop buys to.</param>
/// <param name="Verdicts">The rule's verdict for each line, in the lines' order.</param>
/// <param name="PackCuts">The keeps the last visit's pack budget cut.</param>
/// <param name="Fee">The buff bot's fee line, or null when the vendor sells none.</param>
public sealed record TownStockStopPlan(IReadOnlyList<TownStockLine> Lines, IReadOnlyList<TownStockVerdict> Verdicts, IReadOnlyList<TownStockPackCut> PackCuts, TownStockFeeNote? Fee);

public static partial class TownStock
{
    /// <summary>
    /// The stop's plan for one vendor from the read model, with the keeps the stop buys to: the last visit's pack budget cut of a line (never of a drink the stamina dance covers, nor of a scarab her book burns), the buff bot's fee
    /// keep read now, then <see cref="Plan(IReadOnlyList{TownStockLine}, HuntingGround, GameState, Func{uint, string?}, IReadOnlyDictionary{uint, SpellInfo}?, string?, Func{TownStockLine, long}?, bool)"/>. It moves nothing and logs
    /// nothing: the way out's stop logs what it returns, and the HUD reads the same verdicts.
    /// </summary>
    /// <param name="vendorLines">The vendor's lines, in the profile's order.</param>
    /// <param name="ground">The ground.</param>
    /// <param name="state">The read model.</param>
    /// <param name="facts">The run's facts: the stops given up, the light rule, the bot and the villa.</param>
    /// <param name="spells">The spell table, or null.</param>
    /// <param name="ditch">True while the stamina dance covers her mana (<see cref="DrinkDitch.Now"/>).</param>
    /// <param name="danceWhy">That read's words.</param>
    public static TownStockStopPlan StopPlan(IReadOnlyList<TownStockLine> vendorLines, HuntingGround ground, GameState state, JourneyFacts facts, IReadOnlyDictionary<uint, SpellInfo>? spells, bool ditch, string? danceWhy)
    {
        ArgumentNullException.ThrowIfNull(vendorLines);
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(facts);
        var lines = vendorLines.ToList();
        var room = PackRoomMemory.For(state);
        var scarabs = ScarabStock.Of(state.Self.Spellbook, spells);
        var cuts = new List<TownStockPackCut>();
        for (var i = 0; i < lines.Count; i++)
        {
            if ((ditch && DrinkDitch.IsDrink(lines[i].Wcid)) || scarabs.Covers(lines[i].Wcid))
            {
                continue; // a drink the dance covers is not bought at all; the budget never cuts a scarab her book burns
            }

            if (room.KeepOf(lines[i].Wcid) is { } cut && Math.Max(lines[i].TripUnder, cut) is var keep && keep < lines[i].Keep)
            {
                cuts.Add(new TownStockPackCut(lines[i], keep));
                lines[i] = lines[i] with { Keep = keep };
            }
        }

        TownStockFeeNote? note = null;
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].Wcid != BuffBotWire.FeeWcid)
            {
                continue;
            }

            // BuffBotFee: the keep is read at each buy, and a buy never spends into the villa's reserve
            var fee = BuffBotFee.KeepFor(ground, state, facts, spells);
            var vendor = lines[i].Vendor.Guid;
            var profileKeep = ground.TownStock.First(l => l.Wcid == lines[i].Wcid && l.Vendor.Guid == vendor).Keep;
            var keep = lines[i].Keep < profileKeep ? Math.Min(lines[i].Keep, fee.Keep) : fee.Keep; // a cut of the pack budget above stands
            var held = GearInventory.CountOf(state, [], lines[i].Wcid);
            note = new TownStockFeeNote(lines[i], fee, held, BuffBotFee.LotOf(keep, held), keep);
            lines[i] = lines[i] with { Keep = Math.Max(lines[i].TripUnder, keep) }; // the rule buys one lot of it at most (Decide)
        }

        var budget = note?.Fee.Budget;
        var verdicts = Plan(lines, ground, state, facts.TownStockGivenUp, spells, ditch ? danceWhy : null, l => l.Wcid == BuffBotWire.FeeWcid && budget is { } b ? b : long.MaxValue, facts.LightTownStock);
        return new TownStockStopPlan(lines, verdicts, cuts, note);
    }

    /// <summary>The whole ground's town stock as its stops plan it now (<see cref="StopPlan"/> a vendor, in the profile's order of vendors), the stamina dance read here.</summary>
    /// <param name="ground">The ground.</param>
    /// <param name="state">The read model.</param>
    /// <param name="facts">The run's facts.</param>
    /// <param name="spells">The spell table, or null.</param>
    public static IReadOnlyList<TownStockVerdict> Outlook(HuntingGround ground, GameState state, JourneyFacts facts, IReadOnlyDictionary<uint, SpellInfo>? spells)
    {
        ArgumentNullException.ThrowIfNull(ground);
        if (ground.TownStock.Count == 0)
        {
            return [];
        }

        var ditch = DrinkDitch.Now(state, spells, out var danceWhy);
        var all = new List<TownStockVerdict>(ground.TownStock.Count);
        foreach (var vendor in ground.TownStock.Select(l => l.Vendor.Guid).Distinct())
        {
            all.AddRange(StopPlan([.. ground.TownStock.Where(l => l.Vendor.Guid == vendor)], ground, state, facts, spells, ditch, danceWhy).Verdicts);
        }

        return all;
    }
}
