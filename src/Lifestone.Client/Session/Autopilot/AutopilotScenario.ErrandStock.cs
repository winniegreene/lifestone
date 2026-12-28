using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The stock of a ladder errand's hunt (docs/autopilot-rules.md, "A hunt's stock"; docs/session.md section 131, "The hunt's stock"): before a hunt for a dropped item she brings the Prismatic Tapers that all but
/// guarantee the whole count in one hunt (<see cref="HuntStockRule"/>).
/// <list type="bullet">
/// <item><b>The need</b> (<see cref="ErrandStockOf"/>) is derived each time it is asked, from the quest file, what she holds, the hunt ground's spawn data and her own burn there, or the model before she has hunted it.</item>
/// <item><b>Every trip buys to it.</b> A logistics trip that begins while such an errand is due states the need (<see cref="StateErrandStock"/>), and the visit's burden budget holds the taper line at its trip line plus the
/// need, under the load line (<see cref="PackBudgetRule.Plan"/>).</item>
/// <item><b>At home and short</b> (<see cref="ErrandStocksFirst"/>): the errand asked from home with fewer tapers than that makes a trip first (<c>trigger=errand-stock</c>), its call kept (<see cref="ErrandCall"/>), and
/// is asked again at the trip's end (<see cref="ErrandPendingStarts"/>, <c>AutopilotScenario.ErrandPending.cs</c>). A trip that just ended with no kill since has bought what the load line and the purse allow, so the errand goes with what she has and the line says
/// the chance that gives: never a second trip.</item>
/// </list>
/// No trip is made for a sale first: an errand never waits for one (docs/autopilot-rules.md, "Errands do not wait for a sale").
/// </summary>
public sealed partial class AutopilotScenario
{
    /// <summary>The logistics station's spec for the trip that buys a hunt's stock before an errand from home (<c>trigger=errand-stock</c>).</summary>
    public static StationSpec ErrandStockTripSpec { get; } = new(LogisticsStation.StationName, StationKinds.Logistics, null, 600, new Dictionary<string, string>(StringComparer.Ordinal) { [JourneyPlans.TripArgument] = JourneyPlans.TripErrandStock });

    private readonly List<uint> _stockScratch = [];
    private readonly HashSet<string> _stockUnreadSaid = new(StringComparer.Ordinal);
    private PlainErrandStock? _errandStockPlain;

    /// <summary>The run's kills when the last logistics trip ended well (-1: none yet): a trip ended and no kill since means it just bought what the load line and the purse allow (the check after).</summary>
    private int _tripEndedAtKills = -1;

    /// <summary>
    /// The need of the open hunt of the errand <paramref name="key"/> as she stands, or null: the errand has no hunt for a dropped item still open, or a part of the derivation cannot be read. An unread part is named
    /// once (<c>TODO(m6-hunt-stock-unread)</c>) and leaves the stock as it is today. The stock is the tapers her bolts burn, so a role that casts nothing in the field has none.
    /// </summary>
    private HuntStockNeed? ErrandStockOf(string key, GameState state)
    {
        if (!state.Policy.Role.CastsInTheField || QuestOf(key) is not { } quest)
        {
            return null;
        }

        if (!state.Self.Inventory.IsKnown)
        {
            if (quest.Steps.Any(s => s.Kind == QuestStepKind.HuntUntil && s.Carriers is { Count: > 0 }) && _stockUnreadSaid.Add(key + ":pack"))
            {
                _log.Warn(LogCategory, $"autopilot quest: key={key}: errand stock: her pack is not read yet, so what she holds of the hunt's item and of its stock is not known: the hunt's stock is not sized now ({HuntStockRule.Tag})");
            }

            return null;
        }

        int Held(uint wcid) => GearInventory.CountOf(state, _stockScratch, wcid);
        if (HuntStockRule.OpenHunt(quest, Held, state.Self.Position?.CellId >> 16) is not { } open)
        {
            return null;
        }

        string? unread = null;
        HuntStockNeed? need = null;
        if (GroundCatalog.TryGet(open.Step.Ground!) is not { } ground)
        {
            unread = $"the hunt's ground {open.Step.Ground} is in no profile";
        }
        else if (!ComponentWeenies.TryGetByWcid(FociComponents.PrismaticTaperWcid, out var taper))
        {
            unread = "the component table holds no Prismatic Taper";
        }
        else
        {
            var carrier = HuntStockRule.BestCarrier(open.Step.Carriers!, w => HuntBurnModel.SlotsReached(ground, w), out var carrierWhy);
            var burn = HuntStockMemory.For(state).Measured(ground.Key, taper.Wcid, taper.Name, carrier, out var noMeasure);
            var noModel = string.Empty;
            burn ??= HuntBurnModel.Of(state, ground, carrier, _context.Spells, taper.ComponentId, taper.Name, Wardrobe.For(state).KeepCastChance, out noModel);
            if (burn is null)
            {
                unread = $"no burn a corpse is known: {noMeasure}; and no model: {noModel}";
            }
            else if (!(burn.PerCorpse > 0))
            {
                unread = $"the burn a corpse reads 0 ({burn.Source})";
            }
            else
            {
                var gain = ErrandGainRule.GainOf(quest, Held, w => HeldBurdenEach(state, w));
                need = HuntStockRule.Need(key, open.Step, open.Held, carrier, carrierWhy, taper.Wcid, taper.Name, burn, MageLootThresholds.LoadLineOf(ground)) is { } sized
                    ? sized with { GainBurden = gain.Burden, GainUnknown = gain.Unknown }
                    : null;
                unread = need is null ? string.Create(CultureInfo.InvariantCulture, $"no count of corpses gives {(open.Step.Count ?? 1) - open.Held} at {HuntStockRule.Confidence:0.##} with the shade {carrier.Shade:0.####}") : null;
            }
        }

        if (unread is not null && _stockUnreadSaid.Add(key + ":" + unread))
        {
            _log.Warn(LogCategory, $"autopilot quest: key={key}: errand stock: TODO(m6-hunt-stock-unread): {unread}: the hunt's stock is not sized, and the trip buys as it does for any ground ({HuntStockRule.Tag})");
        }

        return need;
    }

    /// <summary>The counters' stock line of <paramref name="wcid"/> that a home vendor sells, or -1.</summary>
    private int ErrandStockLine(uint wcid)
    {
        var i = LineIndexOf(_counters, wcid);
        return i >= 0 && !_counters.IsCarried(i) && _ground.VendorSelling(wcid) is not null ? i : -1;
    }

    /// <summary>
    /// A logistics trip begins: the need of the errand that comes next is stated for its visit's burden budget (<see cref="HuntStockMemory.Stated"/>), or cleared when none is due. The errand is the one a sale or stock
    /// trip was made for, else the first ladder errand that runs at her level, is allowed, waits for neither its roll nor its wield rule and has a hunt for a dropped item open.
    /// </summary>
    private void StateErrandStock()
    {
        if (_session is not { } session)
        {
            return;
        }

        var state = session.State;
        HuntStockNeed? need = null;
        if (_errandPending is { Ladder: true } waiting)
        {
            need = ErrandStockOf(waiting.Key, state);
        }
        else if (_options.LadderQuests && LadderInput() is { } input)
        {
            foreach (var call in AutopilotQuestRule.LadderCalls(input, QuestsAside, beforeOut: true))
            {
                if (call.Runs && Picks(input.Level).Allows(call.Quest.Key) && ErrandRoll(call.Quest.Key)?.Wait is null && ErrandWield(call.Quest.Key) is null && WeaponWait(call.Quest.Key, tell: false) is null && ErrandStockOf(call.Quest.Key, state) is { } due)
                {
                    need = due;
                    break;
                }
            }
        }

        HuntStockMemory.For(state).State(need);
        if (need is null)
        {
            return;
        }

        var held = GearInventory.CountOf(state, _stockScratch, need.Ware);
        var line = string.Create(CultureInfo.InvariantCulture, $"autopilot quest: key={need.Quest}: errand stock: the trip that begins buys for the errand that comes next: {need.Line()}; {held} held; the visit's burden budget holds the line at its trip line plus that, under the load line {need.LoadLinePercent}% ({HuntStockRule.Tag})");
        if (need.Burn.Measured)
        {
            _log.Info(LogCategory, line);
        }
        else
        {
            _log.Warn(LogCategory, line);
        }
    }

    /// <summary>
    /// The stock check before a ladder errand from home (see the class remarks): true when a trip buys first, with <paramref name="status"/> the trip begun here, or null at the fight's trip (the caller's trip buys, and
    /// its end asks the errand again). False: the errand goes now.
    /// </summary>
    private bool ErrandStocksFirst(QuestThen then, bool forced, string key, string from, bool ladder, QuestReason reason, string why, string? steps, out ScenarioStatus? status)
    {
        status = null;
        if (!ladder || then == QuestThen.Final || from != JourneyPlans.FromHome || _villaFetchKey == key || _session is not { } session)
        {
            return false;
        }

        var state = session.State;
        var memory = HuntStockMemory.For(state);
        if (ErrandStockOf(key, state) is not { } need)
        {
            if (memory.Stated?.Quest == key)
            {
                memory.State(null); // the hunt is made, or its need cannot be read: no trip buys for it any more
            }

            return false;
        }

        var c = CultureInfo.InvariantCulture;
        var prefix = $"autopilot quest: key={key}: errand stock:";
        var index = ErrandStockLine(need.Ware);
        if (index < 0)
        {
            if (_stockUnreadSaid.Add(key + ":no-line"))
            {
                _log.Warn(LogCategory, $"{prefix} TODO(m6-hunt-stock-no-line): {need.Line()}; no stock line of {_ground.Key} that a home vendor sells holds {need.WareName}: no trip can buy it, the errand goes with what she has ({HuntStockRule.Tag})");
            }

            return false;
        }

        memory.State(need);
        var floor = Math.Max(_counters.TripUnderOf(index), _counters.StopUnderOf(index));
        var target = (int)Math.Min(int.MaxValue / 2, (long)floor + need.Wares);
        var held = GearInventory.CountOf(state, _stockScratch, need.Ware);
        var reading = string.Create(c, $"{need.Line()}; over its trip line {floor} the target is {target}; held {held}: {need.CorpsesWith(held - floor)} corpses before the trip line, a chance of {need.ChanceWith(held - floor):0.###} of the {need.Missing} missing in one hunt");
        void Say(string text, bool loud)
        {
            if (loud || !need.Burn.Measured)
            {
                _log.Warn(LogCategory, text); // the model names what it does not count: said loudly until her own measure replaces it
            }
            else
            {
                _log.Info(LogCategory, text);
            }
        }

        if (held >= target)
        {
            Say($"{prefix} check before: {reading}: enough: the errand goes ({HuntStockRule.Tag})", loud: false);
            return false;
        }

        if (_tripEndedAtKills == _total.Kills + _tally.Kills)
        {
            // the check after: a trip ended and she has killed nothing since, so it bought what the load line and the purse allow: a second trip would buy nothing more (never a loop)
            Say($"{prefix} check after the trip (no kill since it ended): {reading}: {target - held} under the target, which the trip's own line names the cap of (burden or money); the errand goes with what she has, no second trip for it ({HuntStockRule.Tag})", loud: true);
            return false;
        }

        if (then == QuestThen.Trip)
        {
            _errandAfterTrip = true; // the trip the fight stopped for buys the stock; TripEnded asks the errand again from where it ends
            Say($"{prefix} check before: {reading}: {target - held} under the target: the trip the fight stopped for buys first; the errand from where it ends ({HuntStockRule.Tag})", loud: false);
            return true;
        }

        if (_errandPending is { } waiting && !string.Equals(waiting.Key, key, StringComparison.Ordinal))
        {
            ErrandPendingDropped($"was replaced by the stock trip before the errand {key} (one trip's call at a time)");
        }

        _errandPending = new ErrandCall(then, forced, key, from, ladder, reason, why, steps, ErrandWait.Stock);
        _errandStockPlain = new PlainErrandStock(need.WareName, target - held, need.Item.Name, need.Missing, need.Corpses);
        Say($"{prefix} check before: {reading}: {target - held} under the target: act: the logistics station first (trigger={HuntStockRule.Trigger}), then the errand from home ({HuntStockRule.Tag})", loud: false);
        status = BeginRun(AutopilotState.Trip, ErrandStockTripSpec, $"{why}: the stock trip before the errand {key} (trigger={HuntStockRule.Trigger})");
        return true;
    }

    /// <summary>The burden each of a held copy of weenie <paramref name="wcid"/> (the stack's burden over its size); null when she holds none.</summary>
    private int? HeldBurdenEach(GameState state, uint wcid)
    {
        GearInventory.Collect(state, _stockScratch);
        foreach (var guid in _stockScratch)
        {
            if (state.Objects.TryGet(guid, out var item) && item.Weenie.WeenieClassId == wcid)
            {
                return (item.Weenie.Burden ?? 0) / Math.Max(1, GearInventory.StackOf(state, item));
            }
        }

        return null;
    }
}
