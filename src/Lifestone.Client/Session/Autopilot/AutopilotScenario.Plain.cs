using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>The scenario's moves in a player's words for the HUD (<see cref="AutopilotPlain"/>; docs/session.md section 212).</summary>
public sealed partial class AutopilotScenario
{
    private readonly List<uint> _plainScratch = [];
    private AutopilotStory _story = new();
    private HuntLease? _plainLease; // the lease last seen in the holder: its end is read after the runner clears it
    private QuestReason _questReason; // why the running errand's quest runs, as StartErrand's caller said

    private static QuestReason LadderReason(Quest quest, bool early = false) =>
        quest.Ladder is { } band ? new QuestReason(QuestPurpose.Ladder, BandFrom: band.FromLevel, BandBefore: band.BeforeLevel, Early: early) : new QuestReason(QuestPurpose.Ladder);

    /// <summary>The run's story, in a player's words. The host hands each scenario it installs the one story it keeps, so the story outlives a rebuild.</summary>
    public AutopilotStory Story
    {
        get => _story;
        set => _story = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>What she is doing and why, in a player's words, as of the last move.</summary>
    public PlainNow Plain { get; private set; } = new("Getting ready.", "The run has not started yet.", null);

    /// <summary>The scenario clock, in seconds, when <see cref="Plain"/>'s doing last changed: the HUD's "so far" reads from it, and a move that says the same thing keeps it.</summary>
    public double? PlainSince { get; private set; }

    /// <summary>The name of the hunting ground the run is built on, as the profile writes it.</summary>
    public string GroundName => _ground.Name;

    /// <param name="from">The state left.</param>
    /// <param name="state">The state entered.</param>
    /// <param name="why">The log's why.</param>
    /// <param name="fee">The buff bot's stop going for the fee's scarabs first, or null.</param>
    /// <param name="story">False for a move inside a station that ended (the words go back to the station's own, with no line for the story).</param>
    private void NotePlain(AutopilotState from, AutopilotState state, string why, FeeStopAsk? fee = null, bool story = true)
    {
        var spec = state is AutopilotState.KnownState or AutopilotState.Stopped ? null : _spec;
        // The trip and the direction by the specs the scenario made (the forced flag BeginRun read): no argument is read again here.
        var tripArgument = ReferenceEquals(spec, ErrandRoomTripSpec) ? JourneyPlans.TripErrandRoom
            : ReferenceEquals(spec, ErrandStockTripSpec) ? JourneyPlans.TripErrandStock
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
            _manaRetreating,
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
            ReferenceEquals(spec, ErrandStockTripSpec) ? _errandStockPlain : null);
        var plain = AutopilotPlain.Describe(facts);
        if (ReferenceEquals(plain.Why, AutopilotPlain.NotExplained))
        {
            _log.Warn(LogCategory, $"TODO(hud-plain-why): the move {StateName(from)} -> {StateName(state)} (station kind {spec?.Kind ?? "none"}) has no plain words for the HUD; the log's why: {why}");
        }
        else if (ReferenceEquals(plain.Why, AutopilotPlain.VillaUnnamed))
        {
            _log.Warn(LogCategory, $"TODO(hud-plain-why): the villa move {StateName(from)} -> {StateName(state)} (spec {spec?.Name ?? "none"}, step {(villa is { } step ? VillaSchedule.Name(step) : "none")}) names no step the HUD has words for; the log's why: {why}");
        }

        if (spec?.Kind == StationKinds.DenFight)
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
        if (story && plain.Story is { } line)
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
