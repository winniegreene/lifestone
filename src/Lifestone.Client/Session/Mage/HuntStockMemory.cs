using System.Globalization;
using System.Runtime.CompilerServices;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Mage;

/// <summary>Her measured burn of one ware in the hunts of one ground this session (<see cref="HuntStockMemory.UseOn"/>).</summary>
/// <param name="Ground">The ground.</param>
/// <param name="Ware">The ware's weenie class.</param>
/// <param name="Carrier">The carrier whose looted corpses are counted.</param>
/// <param name="Corpses">The corpses of that carrier she looted.</param>
/// <param name="Burned">The ware that left her pack between the hunts' starts and their last looted carrier corpse, whatever she cast it on.</param>
public sealed record HuntUse(string Ground, uint Ware, uint Carrier, int Corpses, int Burned)
{
    /// <summary>The ware a looted corpse of the carrier cost her.</summary>
    public double PerCorpse => Corpses > 0 ? (double)Burned / Corpses : 0;
}

/// <summary>
/// What the session remembers of a hunt's stock (docs/session.md section 131, "The hunt's stock"): the need the autopilot stated for the errand that comes next, which the trip's burden budget buys to, and her own burn in the
/// hunts she has made. One per session; a new login measures afresh and starts from the model (<see cref="HuntBurnModel"/>). Game thread only.
/// </summary>
public sealed class HuntStockMemory
{
    private static readonly ConditionalWeakTable<GameState, HuntStockMemory> PerSession = new();
    private readonly Dictionary<(string Ground, uint Ware), Tally> _use = [];
    private string? _ground;
    private uint _ware;
    private int _last;

    private sealed class Tally
    {
        public int Burned;
        public readonly Dictionary<uint, int> Corpses = [];
    }

    /// <summary>The memory of a session, made on first use.</summary>
    /// <param name="state">The session's read model.</param>
    public static HuntStockMemory For(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return PerSession.GetValue(state, static _ => new HuntStockMemory());
    }

    /// <summary>The need of the errand that comes next, or null: the trip's burden budget buys the ware to its line plus this (<see cref="PackBudgetRule.Plan"/>).</summary>
    public HuntStockNeed? Stated { get; private set; }

    /// <summary>States the need of the errand that comes next, or none (null).</summary>
    /// <param name="need">The need, or null.</param>
    public void State(HuntStockNeed? need) => Stated = need;

    /// <summary>A hunt for a dropped item begins on <paramref name="ground"/> with <paramref name="held"/> of <paramref name="ware"/>.</summary>
    /// <param name="ground">The ground's key.</param>
    /// <param name="ware">The ware's weenie class.</param>
    /// <param name="held">The count held now.</param>
    public void Begin(string ground, uint ware, int held)
    {
        ArgumentNullException.ThrowIfNull(ground);
        (_ground, _ware, _last) = (ground, ware, held);
    }

    /// <summary>
    /// A corpse of the carrier <paramref name="carrier"/> was looted in the hunt begun (<see cref="Begin"/>), with <paramref name="held"/> of the ware now: the corpse counts, with what left the pack since the last looted
    /// carrier corpse. A count that rose (a stack looted) starts the next stretch from the new count and adds nothing.
    /// </summary>
    /// <param name="carrier">The carrier's weenie class.</param>
    /// <param name="held">The count held now.</param>
    public void Looted(uint carrier, int held)
    {
        if (_ground is null)
        {
            return;
        }

        if (!_use.TryGetValue((_ground, _ware), out var tally))
        {
            _use[(_ground, _ware)] = tally = new Tally();
        }

        tally.Burned += Math.Max(0, _last - held);
        tally.Corpses[carrier] = tally.Corpses.GetValueOrDefault(carrier) + 1;
        _last = held;
    }

    /// <summary>Her burn of <paramref name="ware"/> in the hunts of <paramref name="ground"/> this session against the looted corpses of <paramref name="carrier"/>, or null before the first of them.</summary>
    /// <param name="ground">The ground's key.</param>
    /// <param name="ware">The ware's weenie class.</param>
    /// <param name="carrier">The carrier's weenie class.</param>
    public HuntUse? UseOn(string ground, uint ware, uint carrier) =>
        _use.TryGetValue((ground, ware), out var tally) && tally.Corpses.GetValueOrDefault(carrier) is > 0 and var corpses ? new HuntUse(ground, ware, carrier, corpses, tally.Burned) : null;

    /// <summary>
    /// The fewest looted carrier corpses a measure must hold before it replaces the model: the corpses one item takes on average, <c>1 / shade</c> rounded up. A shorter measure is a few corpses' luck.
    /// </summary>
    /// <param name="shade">The carrier's shade.</param>
    public static int LeastCorpses(double shade) => shade > 0 ? (int)Math.Min(int.MaxValue / 2, Math.Ceiling(1 / shade)) : int.MaxValue / 2;

    /// <summary>Her measure as a corpse's cost when it is long enough (<see cref="LeastCorpses"/>), or null with <paramref name="why"/>.</summary>
    /// <param name="ground">The hunt's ground.</param>
    /// <param name="ware">The ware.</param>
    /// <param name="wareName">Its name.</param>
    /// <param name="carrier">The carrier the need is sized on.</param>
    /// <param name="why">Why the measure is not used.</param>
    public HuntBurn? Measured(string ground, uint ware, string wareName, QuestCarrier carrier, out string why)
    {
        ArgumentNullException.ThrowIfNull(carrier);
        var c = CultureInfo.InvariantCulture;
        var least = LeastCorpses(carrier.Shade);
        if (UseOn(ground, ware, carrier.Wcid) is not { } use)
        {
            why = $"no hunt on {ground} has looted a {carrier.Name} corpse this session";
            return null;
        }

        if (use.Corpses < least)
        {
            why = string.Create(c, $"her measure on {ground} is {use.Burned} {wareName} over {use.Corpses} looted {carrier.Name} corpse(s), under the {least} one item takes on average at {carrier.Shade:0.####}");
            return null;
        }

        why = string.Empty;
        return new HuntBurn(use.PerCorpse, true, string.Create(c, $"her own measure on {ground} this session: {use.Burned} burned over {use.Corpses} looted {carrier.Name} corpses, every cast between them counted"));
    }
}
