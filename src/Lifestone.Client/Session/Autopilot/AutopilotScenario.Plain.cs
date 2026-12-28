using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>The scenario's moves in a player's words for the HUD (<see cref="AutopilotPlain"/>; docs/session.md section 212).</summary>
public sealed partial class AutopilotScenario
{
    private readonly List<uint> _plainScratch = [];
    private AutopilotStory _story = new();
    private HuntLease? _plainLease; // the lease last seen in the holder: its end is read after the runner clears it
    private QuestReason _questReason; // why the running errand's quest runs, as StartErrand's caller said

    /// <summary>What the fight's upkeep read when it last stopped the fight: the buff lines under the margin, or her health in percent. The next move takes it.</summary>
    private (int? RebuffDue, int? HealthPercent, int Stronger) _plainUpkeep;

    /// <summary>The last way out the travel rule chose (<see cref="AutopilotTravelRule.Out"/>): whether it recalls by her portal tie or ties on the way in.</summary>
    private TravelDecision? _plainOut;

    /// <summary>Use the fight's top bolt, even when a cheaper spell finishes a target. Between fights use the ladder's selected bolt.</summary>
    internal (string Name, int Held)? CombatScarab(GameState state)
    {
        var id = LootFight()?.SpellId ?? 0;
        if (id == 0 && _ladderBolt > 0 && _ladderBolt <= _ladderBoltLine.Count)
        {
            id = _ladderBoltLine[_ladderBolt - 1].Id;
        }

        if (id == 0 || _context.Spells is not { } spells || !spells.TryGetValue(id, out var spell) || HighestScarab(spell.Formula) is not { } scarab)
        {
            return null;
        }

        // Some combat components are sold away from home and have no line in the ground's counters.
        return (scarab.Name, GearInventory.CountOf(state, _plainScratch, scarab.Wcid));
    }

    internal static ComponentWeenie? HighestScarab(IReadOnlyList<uint> formula)
    {
        ComponentWeenie? best = null;
        var highest = 0;
        for (var i = 0; i < formula.Count; i++)
        {
            var power = SpellFormulaRules.PowerLevelOfComponent(formula[i]);
            if (power > highest && ComponentWeenies.TryGetByComponent(formula[i], out var scarab))
            {
                highest = power;
                best = scarab;
            }
        }

        return best;
    }

    internal static QuestReason LadderReason(Quest quest, bool early = false) =>
        quest.Ladder is { } band ? new QuestReason(QuestPurpose.Ladder, BandFrom: band.FromLevel, BandBefore: band.BeforeLevel, Early: early, AgainSeconds: band.Once ? null : quest.TimerSeconds ?? 0) : new QuestReason(QuestPurpose.Ladder);

    private QuestReason ErrandReason(Quest quest, bool early = false) =>
        quest.Specializes is { } gem && _session is { } session && NextCreditStep(session) is { ByGem: true } step ? new QuestReason(QuestPurpose.Ladder, GemSkill: gem.Name, GemCredits: step.Cost) : LadderReason(quest, early);

    /// <summary>The run's story, in a player's words. The host hands each scenario it installs the one story it keeps, so the story outlives a rebuild.</summary>
    public AutopilotStory Story
    {
        get => _story;
        set => _story = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>What she is doing and why, in a player's words, as of the last move.</summary>
    public PlainNow Plain { get; private set; } = new("Getting ready.", "The run has not started yet.", null);

    // Read the active scenario's own budget. A hand-back can carry time or shorten the budget.
    internal double? TimeLeft => _options.Minutes > 0 ? Math.Max(0, _options.Minutes * 60 - SecondsUsed) : null;

    internal bool LevelStopPending => _levelStopDue;

    private int? _plainKillTrip;
    private PlainTripFor _plainTripFor;
    private bool Banks => _session?.State.Policy.BanksWithBuffBot ?? true;

    internal int StopLevel => DenRunOrdered ? 0 : _options.Level;

    internal bool Hunting => _state == AutopilotState.Fight && _keeperBack is null && _fightStop is null;

    internal int TripAfterKills => _forcedTripDone ? 0 : _options.TripAfterKills;

    internal double? BotBuffLeft => _botTripWanted ? BotTripLeastNow : null;

    /// <summary>Only show a recall deadline while the normal trip wait is actually running. The bot uses buff expiry instead.</summary>
    internal double? TripRecallIn(in LogisticsVerdict verdict) =>
        verdict.IsUnderStop || (_botTripWanted && BuffBotApplies() && TripHourRule.Serves(verdict.Cause)) || TripWaitLimit is not { } limit
            ? null : _tripWait.Remaining(_clock, limit);

    /// <summary>Live progress on the ordered ground. Reading HuntLease.Met here would change the taper order.</summary>
    internal PlainNow HudNow
    {
        get
        {
            if (_session is { } session && AutopilotPlain.StaysAlive(session.State, Hunting && LootFight() is { PullRestWaiting: true }) is { } alive)
            {
                return alive;
            }

            if (!Hunting || _options.Leases.Current is not { Phase: LeasePhase.On } hunt || hunt.Ground != _ground.Key)
            {
                return Plain;
            }

            var why = hunt.EndAsked is not null || _leaseLullFor == hunt.Id ? "Waiting for a break in combat to end this hunt."
                : hunt.Until.Kind switch
                {
                    HuntUntilKind.Kills => string.Create(CultureInfo.InvariantCulture, $"Ordered hunt. {hunt.Kills:N0} of {hunt.Until.N:N0} {(hunt.Until.N == 1 ? "kill" : "kills")}."),
                    HuntUntilKind.Minutes when hunt.FirstKillUtc is null => $"The {PlainNumbers.Span(hunt.Until.N * 60.0)} hunt starts with the first kill.",
                    HuntUntilKind.Minutes => $"{PlainNumbers.Span(hunt.Until.N * 60.0 - hunt.FightSeconds)} of fighting left on this hunt.",
                    _ => Plain.Why,
                };
            return Plain with { Why = why };
        }
    }

    /// <summary>The scenario clock, in seconds, when <see cref="Plain"/>'s doing last changed: the HUD's "so far" reads from it, and a move that says the same thing keeps it.</summary>
    public double? PlainSince { get; private set; }

    /// <summary>The name of the hunting ground the run is built on, as the profile writes it.</summary>
    public string GroundName => _ground.Name;

    /// <summary>Set by the keeper's fight-back from another state: the fight that begins tells the story nothing and is not her coming back to the ground.</summary>
    private bool _plainFightBack;

    /// <summary>The state a fight-back resumes: it was told when it began, so its resume adds no story line.</summary>
    private AutopilotState? _plainResumed;

    /// <summary>What the errand of this key asks, each item named from the object table (a guid) or the item catalogue (a weenie class); null when the quest is no order's errand.</summary>
    private PlainErrand? PlainErrandNow(string key)
    {
        if (!_errandTakes.TryGetValue(key, out var take))
        {
            return null;
        }

        var items = new List<PlainErrandItem>(take.Ask.Items.Count);
        foreach (var item in take.Ask.Items)
        {
            var word = item switch
            {
                { Do: "buy" or "get", Args: [var w, ..] } => w,
                { Do: "give" or "use", Args: [_, var w] } => w,
                { Do: "equip", Args: [var w, ..] } => w,
                _ => null,
            };
            var name = InstructionKinds.WcidArg(word) is { } wcid ? ItemSources.NameOf(wcid)
                : InstructionKinds.GuidArg(word) is { } guid && _session?.State.Objects.TryGet(guid, out var piece) == true ? piece.Name
                : null;
            items.Add(new PlainErrandItem(item.Do, name));
        }

        return new PlainErrand(items);
    }

    /// <param name="from">The state left.</param>
    /// <param name="state">The state entered.</param>
    /// <param name="why">The log's why.</param>
    /// <param name="fee">The buff bot's stop going for the fee's scarabs first, or null.</param>
    /// <param name="story">False for a move inside a station that ended (the words go back to the station's own, with no line for the story).</param>
    private void NotePlain(AutopilotState from, AutopilotState state, string why, FeeStopAsk? fee = null, bool story = true)
    {
        var fightBack = _plainFightBack && state == AutopilotState.Fight;
        var resumed = _plainResumed == state;
        (_plainFightBack, _plainResumed) = (false, null);
        var spec = state is AutopilotState.KnownState or AutopilotState.Stopped ? null : _spec;
        // The trip and the direction by the specs the scenario made (the forced flag BeginRun read): no argument is read again here.
        var tripArgument = ReferenceEquals(spec, ErrandStockTripSpec) ? JourneyPlans.TripErrandStock
            : ReferenceEquals(spec, TopUpTripSpec) ? JourneyPlans.TripTopUp
            : spec?.Kind == StationKinds.Logistics && _tripForced ? JourneyPlans.TripForced
            : null;
        var direction = ReferenceEquals(spec, RungOutSpec) ? "out" : null;

        var desk = _trips ?? (_session is { } s ? TripDesk.For(s.State) : null);
        var destination = _rung?.GroundKey is { } key ? GroundCatalog.TryGet(key)?.Name : null;
        var quest = spec?.Kind == StationKinds.Quest && _questKey is { } questKey ? QuestOf(questKey) : null;
        var villa = PlainVillaStep(spec);
        var facts = new PlainFacts(
            state,
            from,
            spec?.Kind,
            direction,
            tripArgument,
            _retreating,
            _urgentRecall,
            state != AutopilotState.Stopped && StopDue() is not null,
            state == AutopilotState.Stopped ? StopName ?? why : null,
            desk?.Called ?? desk?.InHand,
            _ground.Name,
            destination,
            InGround(),
            _story.HuntedBefore,
            _story.LeftSinceHunt,
            _retreating && _suppliesLeave,
            quest?.Name,
            spec?.Kind == StationKinds.Quest ? _questReason : default,
            PlainHuntNow(),
            fee,
            villa,
            villa is not null && _villaOrder is not null,
            villa is not null && _storageOrder?.Storage is { } storage ? new PlainStorage(storage.Discard, storage.Guids.Count) : null,
            spec?.Kind == StationKinds.Quest && _run is QuestRun { HoldNow: { } hold } ? hold : null,
            _urgentRecall && _urgentNoLull,
            ReferenceEquals(spec, ErrandStockTripSpec) ? _errandStockPlain : null,
            ReferenceEquals(spec, UpkeepSpec) ? _plainUpkeep.RebuffDue : null,
            (_buffOptions ?? _options.Buff)?.RebuffMarginSeconds ?? 0,
            ReferenceEquals(spec, HealSpec) ? _plainUpkeep.HealthPercent : null,
            ReferenceEquals(spec, TownSaleSpec) ? _townSalePlain : null,
            spec?.Kind == StationKinds.Quest && _questKey is { } errandKey ? PlainErrandNow(errandKey) : null,
            _villaFetchHome && (ReferenceEquals(spec, RecallHomeSpec) || ReferenceEquals(spec, RungHomeSpec)),
            ReferenceEquals(spec, DenTravelSpec) && _plainOut is { PortalRecall: true },
            ReferenceEquals(spec, RungOutSpec) && _plainOut is { TiesPortal: true },
            (ReferenceEquals(spec, RecallHomeSpec) || ReferenceEquals(spec, RungHomeSpec)) && _errandPending is { Wait: ErrandWait.Home } waiting ? QuestPlain(waiting.Key) : null,
            spec?.Kind == StationKinds.Logistics && _order is { Kind: ScenarioOrderKind.Trip, Learn: { } school, Ended: false } ? SchoolLearnPlan.NameOf(school.School) : null,
            OwnPassSkipped: spec?.Kind == StationKinds.Buff && _station is SkippedPass { Why: null },
            OwnPassWhy: spec?.Kind == StationKinds.Buff ? (_station as SkippedPass)?.Why : null,
            Role: _session?.State.Policy.Role,
            RebuffStronger: ReferenceEquals(spec, UpkeepSpec) ? _plainUpkeep.Stronger : 0,
            ChestSet: spec?.Kind == StationKinds.Pathwarden && _session is { } atChest ? ArmourSet.FirstOf(atChest.State.Policy.Role) : null,
            NoBank: !Banks,
            TripFor: spec?.Kind == StationKinds.Logistics ? _plainTripFor : PlainTripFor.Counters);
        _plainUpkeep = default; // the move that follows the upkeep's stop takes it; a later move reads none
        if (spec?.Kind == StationKinds.Logistics && _plainKillTrip is { } goal && tripArgument == JourneyPlans.TripForced)
        {
            facts = facts with { KillTripGoal = goal };
            _plainKillTrip = null;
        }

        if (spec?.Kind == StationKinds.Logistics)
        {
            _plainTripFor = PlainTripFor.Counters;
        }

        var plain = AutopilotPlain.Describe(facts);
        if (fightBack)
        {
            plain = new PlainNow(plain.Doing, AutopilotPlain.AttackedOnHerWay, null);
        }

        if (ReferenceEquals(plain.Why, AutopilotPlain.NotExplained))
        {
            _log.Warn(LogCategory, $"TODO(hud-plain-why): the move {StateName(from)} -> {StateName(state)} (station kind {spec?.Kind ?? "none"}) has no plain words for the HUD; the log's why: {why}");
        }
        else if (ReferenceEquals(plain.Why, AutopilotPlain.VillaUnnamed))
        {
            _log.Warn(LogCategory, $"TODO(hud-plain-why): the villa move {StateName(from)} -> {StateName(state)} (spec {spec?.Name ?? "none"}, step {(villa is { } step ? VillaSchedule.Name(step) : "none")}) names no step the HUD has words for; the log's why: {why}");
        }

        if (fightBack)
        {
            // she fights where she stands and the state resumes: the story's hunt marks stay as they are
        }
        else if (spec?.Kind == StationKinds.DenFight)
        {
            (_story.HuntedBefore, _story.LeftSinceHunt) = (true, false);
        }
        else if (state is AutopilotState.Trip or AutopilotState.Death || (state == AutopilotState.Travel && spec?.Kind != StationKinds.DenTravel))
        {
            _story.LeftSinceHunt = true;
        }

        if (PlainSince is null || !string.Equals(Plain.Doing, plain.Doing, StringComparison.Ordinal))
        {
            PlainSince = _clock;
        }

        Plain = plain;
        if (story && !resumed && plain.Story is { } line)
        {
            _story.Add(_clock, line);
        }
    }

    /// <summary>The quest's hold the HUD last told: a change (it began, its numbers moved, it ended) is told again; the story gets the station's own lines (<see cref="IStationSays"/>).</summary>
    private QuestHoldNow? _plainHold;

    /// <summary>The running quest's hold, told on the HUD when it changes.</summary>
    private void NoteQuestHold()
    {
        var hold = _run is QuestRun run ? run.HoldNow : null;
        if (hold == _plainHold)
        {
            return;
        }

        _plainHold = hold;
        NotePlain(_state, _state, hold is null ? "the quest's hold ended" : "the quest's hold", story: false);
    }

    /// <summary>
    /// The ordered hunt this move belongs to, from the process's lease (<see cref="AutopilotOptions.Leases"/>): while it steers, when this run is built on its ground or the last rung read chose it; once over, when this run is on its
    /// ground. The lease last seen is kept, because the runner clears the holder as soon as it has read the end.
    /// </summary>
    private PlainHunt? PlainHuntNow()
    {
        if (_options.Leases.Current is { } now)
        {
            _plainLease = now;
        }

        if (_plainLease is not { } lease)
        {
            return null;
        }

        var here = string.Equals(lease.Ground, _ground.Key, StringComparison.Ordinal);
        var chosen = lease.Steers && RungOwner.IsOrderedReason(RungReason, lease.Id);
        if (lease.Steers ? !(here || chosen) : !here)
        {
            return null;
        }

        var item = lease.Until is { Kind: HuntUntilKind.Item, Wcid: { } wcid } ? PlainItemName(wcid) : null;
        var name = GroundCatalog.TryGet(lease.Ground)?.Name ?? lease.Ground;
        return new PlainHunt(name, AutopilotPlain.HuntUntilWords(lease.Until, item), lease.Steers ? null : AutopilotPlain.HuntOverWords(lease.Outcome, lease.Until, item), chosen) { Self = lease.Until.Rated };
    }

    /// <summary>The villa step a move runs: the station's step while the Trip state runs a villa station, the stone fetch while its quest runs, else null.</summary>
    private VillaStep? PlainVillaStep(StationSpec? spec) =>
        spec?.Kind == StationKinds.Villa && _villaActive ? _villaStep
        : spec?.Kind == StationKinds.Quest && _villaFetchKey is { } fetch && string.Equals(fetch, _questKey, StringComparison.Ordinal) ? VillaStep.WritFetch
        : null;

    /// <summary>An item's name: from a held one of that weenie, else the catalogs; null when neither names it.</summary>
    private string? PlainItemName(uint wcid)
    {
        if (_session is { } session)
        {
            GearInventory.Collect(session.State, _plainScratch);
            foreach (var guid in _plainScratch)
            {
                if (session.State.Objects.TryGet(guid, out var item) && item.Weenie.WeenieClassId == wcid && !string.IsNullOrWhiteSpace(item.Name))
                {
                    return item.Name;
                }
            }
        }

        return ItemSources.NameOf(wcid);
    }
}
