using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Navigation;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Credentials;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.World;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Magic;
using Lifestone.Net.Session;
using Lifestone.ServerTools;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// Dora's build (<c>--scenario=dora-build</c>, docs/session.md section 219): finds or creates her, re-creates her when she is not the build asked for, grants the build one step at a time
/// (<see cref="DoraBuildSteps.Next"/>: check, act, check), runs her own buff pass, fills her vitals, optionally places her at a ground's arrival, hands her sheets to the host and logs off. Anything but a confirmed outcome fails the run
/// by the step's name; a step the read model still asks for after <see cref="SettleSeconds"/> fails by name.
/// </summary>
public sealed partial class DoraBuildScenario : IScenario
{
    /// <summary>The scenario's token.</summary>
    public const string ScenarioName = "dora-build";

    /// <summary>How long a step's effect, the character list or a log off may take to show in the read model, in seconds on the session clock.</summary>
    public const double SettleSeconds = 30;

    /// <summary>The item requests one line may take (each a stack, at most the weenie's most).</summary>
    public const int MaxSpawnsPerLine = 12;

    /// <summary>How far a lifestone is looked for round her after the place beside it, in metres (the bind station's own reach, <c>TravelStations</c>).</summary>
    public const float LifestoneMetres = 150f;

    /// <summary>How long her pack clear waits for an item's appraisal after its identify, in seconds: the town trip's drop pass's own wait (<c>ResupplyRun.DropAppraisalSeconds</c>).</summary>
    public const double ClearAppraisalSeconds = 3;

    /// <summary>How long her pack clear reads the pack for a dropped item to be gone after the drop's outcome, in seconds: the town trip's drop pass's own check after.</summary>
    public const double ClearGoneSeconds = 2;

    /// <summary>The limit on her buff pass, in seconds on the session clock: the ladder's own limit on one pass's mana wait (<c>LadderVitals.BuffPassWaitSeconds</c>'s default, 900 s).</summary>
    public const double BuffSeconds = 900;

    /// <summary>The sheets handed to the host at the end: what the rating and the simulator's checks read of her (<see cref="SteerPicture.Sheet"/>, the desk's own sections).</summary>
    public static IReadOnlyList<string> SheetSections { get; } = ["skills", "attributes", "spells", "buffs", SteerPicture.ArmourSection, "equipped", "inventory"];

    private DoraBuildPlan _plan;
    private readonly XpTableData _xp;
    private readonly CharacterCreateIntent _intent;
    private readonly IReadOnlyDictionary<uint, SpellInfo> _spells;
    private readonly BuffOptions _buff;
    private readonly HuntingGround _ground;
    private readonly HuntingGround? _hop;
    private readonly Action<string, string>? _sheet;
    private readonly ILogSink _log;
    private readonly double _arrivalSeconds;
    private readonly ReasonTimer _wait = new(SettleSeconds);
    private readonly Dictionary<uint, int> _spawns = [];
    private readonly List<string> _sent = [];
    private readonly FreshPurge _purge;
    private ActionHandle? _pending;
    private DoraStep? _last;
    private RebuffHostLogic? _rebuff;
    private string _buffPhase = "make";
    private BuffResult? _buffs;
    private IReadOnlyDictionary<uint, int>? _caps;
    private List<DoraClearLine>? _clear; // the lines her pack clear still drops; null until her pack is read by the pack rules
    private DoraClearLine? _clearing;
    private readonly HashSet<uint> _clearTried = []; // each item the clear takes once: one asked again means its drop did not take
    private string _clearPhase = "check";
    private int _clearDrops;
    private int _clearIdentifies;
    private double _clearAt;
    private string _clearOutcome = "none";
    private DoraStep? _trim; // the trim under way
    private string? _trimLast; // the last trim's line: the same one asked again means it took nothing
    private int _trimBefore;
    private int _trimActs;
    private double _trimAt;
    private string _trimOutcome = "none";
    private readonly List<uint> _trimScratch = [];
    private bool _afterBuffs; // the buff pass has ended: the grant steps run once more, then the start check, her vitals and the hop
    private ComponentNeeds? _passNeeds; // what the pass running now found the pack short of
    private int _buffRound; // 0 before her pass, 1 after it, 2 after the pass again for the components it lacked
    private bool _passAgain; // the first pass noted a need: once its components are granted, the pass runs again
    private bool _tieDone;
    private readonly HashSet<uint> _outfitLeft = [];
    private readonly Dictionary<uint, uint> _built = []; // a load's items made this run: the file's guid of the item to the built one's
    private uint _gemAnswered; // the skill whose gem's question this run answered
    private IEnumerator<ActionHandle?>? _wear;
    private ActionHandle? _wearHandle;
    private WieldResult? _wearResult;
    private string _wearLabel = string.Empty;
    private readonly DoraBuild.AcademyExit _exit = DoraBuild.AcademyExitFacts();
    private bool _exitPlaced;
    private uint _academyLandblock;
    private bool _bindTransit;
    private bool _bindAtStone;
    private double? _bindTransitSince;
    private long _xpAtGive;
    private bool _tokenAsked;
    private bool _tokenGiven;
    private bool _bindPlaced;
    private bool _hopTransit;
    private bool _vitalsSent;
    private bool _vitalsRecovered;
    private double _vitalsAt;
    private string _vitals = "none";
    private bool _bound;
    private long _bindMark = -1;
    private static readonly uint[] TieLevels = [BindStation.LifestoneTieSpell];
    private CastAttempt? _tie;
    private CastEnd? _tieEnd;
    private long _tieMark = -1;
    private ToolHandle<VitalsResult>? _tieFill;
    private int _tieFills;
    private double _tieFilledAt;
    private double _tieEndedAt;
    private string _tied = "no";
    private uint _boundCell;
    private string? _tieLogged;
    private bool _delete;
    private bool _recreated;
    private bool _createTried;
    private uint _oldGuid;
    private int _learns;
    private double _stageStart;
    private string _how = "found";

    /// <summary>A build scenario.</summary>
    /// <param name="plan">The build (<see cref="DoraBuild.Plan"/>).</param>
    /// <param name="xp">The dat's XpTable.</param>
    /// <param name="intent">Her creation intent (<see cref="DoraBuild.Intent"/>).</param>
    /// <param name="spells">The SpellTable's spells.</param>
    /// <param name="buff">The buff cycle's options, with her account's name for her formulas.</param>
    /// <param name="ground">The ground of her kit (<see cref="DoraBuild.GroundFor"/>): its lines are her supplies, its home town her bind.</param>
    /// <param name="log">Where it logs.</param>
    /// <param name="fresh">True (<c>--fresh-character</c>): delete the live Dora whatever she is and build a new one.</param>
    /// <param name="hop">A ground to place her at before the log off (the mod's <c>place</c>, the ground's arrival), or null: she stays where she is.</param>
    /// <param name="sheet">Takes each sheet at the end, by section name and JSON text; null: none is written.</param>
    /// <param name="arrivalSeconds">The limit on the arrival.</param>
    public DoraBuildScenario(DoraBuildPlan plan, XpTableData xp, CharacterCreateIntent intent, IReadOnlyDictionary<uint, SpellInfo> spells, BuffOptions buff, HuntingGround ground, ILogSink log, bool fresh = false, HuntingGround? hop = null, Action<string, string>? sheet = null, double arrivalSeconds = LoginScenario.DefaultArrivalSeconds)
    {
        _plan = plan ?? throw new ArgumentNullException(nameof(plan));
        _xp = xp ?? throw new ArgumentNullException(nameof(xp));
        _intent = intent ?? throw new ArgumentNullException(nameof(intent));
        _spells = spells ?? throw new ArgumentNullException(nameof(spells));
        _buff = buff ?? throw new ArgumentNullException(nameof(buff));
        _ground = ground ?? throw new ArgumentNullException(nameof(ground));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _delete = fresh;
        _hop = hop;
        _sheet = sheet;
        _arrivalSeconds = arrivalSeconds;
        _purge = new FreshPurge(_intent.Name, log, DoraBuild.LogCategory);
    }

    /// <inheritdoc/>
    public string Name => ScenarioName;

    /// <summary>The character the build makes: Dora, or the name a load under another name was given (<see cref="CharacterCreateIntent.Name"/>).</summary>
    private string Character => _intent.Name;

    private bool IsDora => string.Equals(Character, TestAccounts.DoraCharacter, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc/>
    public string Stage { get; private set; } = "start";

    /// <inheritdoc/>
    public string? Failure { get; private set; }

    /// <inheritdoc/>
    public double? WhereMaxMetres => null;

    /// <inheritdoc/>
    public long Unmatched => 0;

    /// <summary>The steps sent, in order.</summary>
    public IReadOnlyList<string> Sent => _sent;

    /// <summary>The verdict's fields: how she came to be (<c>found</c>, <c>created</c> or <c>recreated</c>), her level, her spells, the old copies purged, her buff pass, her bind with its landblock, her Lifestone Tie (<see cref="DoraBuild.TiedOnFoot"/> for a role that casts none), her Primary Portal Tie before a hop, and her vitals at the hand-off (<c>full</c> as read, <c>filled</c> by the mod's <c>vitals</c>, <c>none</c> before the step).</summary>
    public string VerdictFields(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"how={_how} level={state.Self.Qualities.Level} build_level={_plan.Level} spells={state.Self.Spellbook.Count} steps={_sent.Count} purged={_purge.Purged} buffs={(_buffs is { } b ? $"{b.Active}/{b.Wanted}" : "none")} misses={(_buffs is { Misses.Count: > 0 } m ? string.Join(",", m.Misses) : "none")} bound={(_bound ? "yes" : "no")} bound_at=0x{_boundCell >> 16:X4} tied={(state.Policy.Role.CastsInTheField ? _tied : DoraBuild.TiedOnFoot)} ptied={_ptied} hop={_hop?.Key ?? "none"} vitals={_vitals}");
    }

    /// <inheritdoc/>
    public ScenarioStatus Step(IGameSessionView session, double now)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (Failure is not null)
        {
            return ScenarioStatus.Failed;
        }

        var actions = session.Actions;
        switch (Stage)
        {
            case "done":
                return ScenarioStatus.Succeeded;

            case "start":
                _log.Info(DoraBuild.LogCategory, _plan.Describe());
                _pending = actions.Login(ActionSource.Host);
                return Go(session, "login");

            case "login":
                return Settled(out var login) ? (login.Kind == ActionOutcomeKind.Confirmed ? Go(session, "choosing") : Fail("login", login)) : ScenarioStatus.Running;

            case "choosing":
                return Choose(session);

            case "deleting":
                return Settled(out var deleted) ? (deleted.Kind == ActionOutcomeKind.Confirmed ? Go(session, "delete-verify") : Fail("deleting the old Dora through the retail character delete", deleted)) : ScenarioStatus.Running;

            case "delete-verify":
                if (session.State.Characters.Entries.Any(e => e.Guid == _oldGuid && e.PendingDeletion))
                {
                    _delete = false;
                    _recreated = true;
                    _how = "recreated";
                    _log.Warn(DoraBuild.LogCategory, "the old Dora is listed as pending deletion; creating the build's");
                    return Go(session, "choosing");
                }

                return Waiting(session, "the server has not listed the old Dora as pending deletion");

            case "creating":
                return Settled(out var created) ? (created.Kind == ActionOutcomeKind.Confirmed ? Go(session, "choosing") : Fail("creating the character", created)) : ScenarioStatus.Running;

            case "entering":
                return Settled(out var entered) ? (entered.Kind == ActionOutcomeKind.Confirmed ? Go(session, "arriving") : Fail("entering the world", entered)) : ScenarioStatus.Running;

            case "arriving":
                if (session.State.Self.Travel == SelfTravel.Present)
                {
                    return Go(session, _recreated ? "purging" : "kit");
                }

                return now - _stageStart > _arrivalSeconds
                    ? Fail(string.Create(CultureInfo.InvariantCulture, $"arriving: the player was not unhidden within {_arrivalSeconds:0.#} s (travel {session.State.Self.Travel})"))
                    : ScenarioStatus.Running;

            case "purging":
                return Purging(session);

            case "kit":
                return Kit(session);

            case "academy":
                return Academy(session);

            case "wear":
                return Wearing(session);

            case "clear":
                return Clearing(session, now);

            case "trim":
                return Trimming(session, now);

            case "bind":
                return Bind(session);

            case "portal-tie":
                return PortalTie(session, now);

            case "recreate-logoff":
                if (!Settled(out var left))
                {
                    return ScenarioStatus.Running;
                }

                if (left.Kind != ActionOutcomeKind.Confirmed)
                {
                    return Fail("logging off to re-create her", left);
                }

                return Go(session, "recreate-list");

            case "recreate-list":
                return session.State.Phase == SessionPhase.CharacterSelect ? Go(session, "choosing") : Waiting(session, "the character list has not come back after the log off (phase " + session.State.Phase + ")");

            case "buffs":
                return Buffs(session, now);

            case "vitals":
                return Vitals(session, now);

            case "hop":
                if (!Settled(out var placed))
                {
                    return ScenarioStatus.Running;
                }

                if (placed.Kind != ActionOutcomeKind.Confirmed)
                {
                    return Fail("placing her at the arrival of '" + _hop!.Key + "'", placed);
                }

                return Go(session, "hop-arriving");

            case "hop-arriving":
                return HopArriving(session, now);

            case "logging-off":
                if (!Settled(out var off))
                {
                    return ScenarioStatus.Running;
                }

                if (off.Kind != ActionOutcomeKind.Confirmed)
                {
                    return Fail("logging off", off);
                }

                _pending = actions.Quit(ActionSource.Host);
                return Go(session, "quitting");

            case "quitting":
                if (!Settled(out var quit))
                {
                    return ScenarioStatus.Running;
                }

                if (quit.Kind != ActionOutcomeKind.Sent)
                {
                    return Fail("quitting", quit);
                }

                Stage = "done";
                return ScenarioStatus.Succeeded;

            default:
                return Fail($"TODO(dora-build-stage): unknown stage '{Stage}'");
        }
    }

    private ScenarioStatus Choose(IGameSessionView session)
    {
        var characters = session.State.Characters;
        foreach (var c in characters.Entries)
        {
            if (!string.Equals(c.Name, Character, StringComparison.OrdinalIgnoreCase) || c.PendingDeletion)
            {
                continue;
            }

            if (!IsDora)
            {
                // A load under another name makes a new character and never enters or replaces one (the launcher chose a name no live character bears): one that is there is a finding.
                return Fail($"choosing: the account already holds a character named {Character}; a load under another name than Dora's makes a new character and never builds on one that exists");
            }

            if (_delete)
            {
                // The live copy goes through the retail delete; the new copy purges it once it is in the world (section 42's order).
                _oldGuid = c.Guid;
                _log.Warn(DoraBuild.LogCategory, "deleting the live Dora through the retail character delete; the build's is created next");
                _pending = session.Actions.DeleteCharacter(c.Guid, ActionSource.Host);
                return Go(session, "deleting");
            }

            _pending = session.Actions.EnterWorld(c.Guid, ActionSource.Host);
            return Go(session, "entering");
        }

        if (_createTried)
        {
            return Waiting(session, "the character the server confirmed is not in the character list");
        }

        if (characters.SlotCount > 0 && characters.Entries.Count >= characters.SlotCount)
        {
            return Fail(string.Create(CultureInfo.InvariantCulture, $"choosing: the account has no free character slot ({characters.Entries.Count} of {characters.SlotCount} used: old copies pending deletion count until ACE expires them or the mod purges them)"));
        }

        _createTried = true;
        _delete = false;
        if (!_recreated)
        {
            _how = "created";
        }

        _log.Info(DoraBuild.LogCategory, "creating Dora with the build's starting attributes: " + _plan.Build.StartLine);
        _pending = session.Actions.CreateCharacter(_intent, ActionSource.Host);
        return Go(session, "creating");
    }

    private ScenarioStatus Purging(IGameSessionView session)
    {
        switch (_purge.Poll(session, out var failure))
        {
            case FreshPurgeProgress.Asking:
                return ScenarioStatus.Running;
            case FreshPurgeProgress.Failed when _purge.RefusedAsOwnCharacter:
                // The installed mod does not list her among the re-created names (CharPurgeRules.Recreated): the old copy stays pending until ACE expires it, and still takes a character slot until then.
                _log.Warn(DoraBuild.LogCategory, "purge: the installed server mod answered own-character, so it does not list Dora as re-created: the old copy stays pending deletion (reinstall the mod, setup-server.ps1 -ModOnly, to purge it)");
                return Go(session, "kit");
            case FreshPurgeProgress.Failed:
                return Fail(failure!);
            default:
                return Go(session, "kit");
        }
    }

    private ScenarioStatus Kit(IGameSessionView session)
    {
        if (_pending is { } handle)
        {
            if (handle.Outcome is not { } outcome)
            {
                return ScenarioStatus.Running;
            }

            _pending = null;
            if (outcome.Kind != ActionOutcomeKind.Confirmed && !(outcome.Kind == ActionOutcomeKind.Sent && _last!.Kind == DoraStepKind.AnswerGem)) // ACE sends nothing back for an answer: the skill's class is the check
            {
                return Fail(_last!.Label, outcome);
            }

            _log.Info(DoraBuild.LogCategory, _last!.Label + (outcome.Kind == ActionOutcomeKind.Sent ? ": sent" : ": confirmed") + (outcome.Detail is null ? string.Empty : " (" + outcome.Detail + ")"));
            _wait.Reset();
            if (_last.Kind == DoraStepKind.Build)
            {
                // Check after: the mod's answer names the built item, of the file item's weenie, in the pack asked.
                if (handle is not ToolHandle<ItemBuildResult> { Result: { } made } || made.Wcid != _last.Id || made.Container != _buildExpect)
                {
                    return Fail(_last.Label + ": the mod's answer does not name an item of that weenie in the pack asked");
                }

                _built[_last.Item] = made.Guid;
                _builtArriving = made.Guid;
                _log.Info(DoraBuild.LogCategory, string.Create(CultureInfo.InvariantCulture, $"build: 0x{_last.Item:X8} -> 0x{made.Guid:X8} {made.Name} in 0x{made.Container:X8} at {made.Position}: {made.Ints} int, {made.Int64s} int64, {made.Floats} float, {made.Bools} bool, {made.Strings} string, {made.Dids} did, {made.Iids} iid, {made.Spells} spell"));
            }
        }

        var self = session.State.Self;
        if (!self.Qualities.IsKnown || !self.Inventory.IsKnown || !self.Spellbook.IsKnown)
        {
            return Waiting(session, "the player description, the inventory or the spell book has not arrived");
        }

        if (!string.Equals(self.Name, Character, StringComparison.OrdinalIgnoreCase))
        {
            return Fail($"the entered character is not {Character}: nothing is sent for it");
        }

        // The mod answers before ACE's CreateObject of the built item reaches her client: wait, bounded by the stage's wait, until it is in her pack.
        if (_builtArriving != 0)
        {
            if (!self.Inventory.Contains(_builtArriving) || !session.State.Objects.TryGet(_builtArriving, out _))
            {
                return Waiting(session, string.Create(CultureInfo.InvariantCulture, $"the built item 0x{_builtArriving:X8} has not arrived in her pack"));
            }

            _builtArriving = 0;
        }

        var next = DoraBuildSteps.Next(_plan, _xp, Read(session.State), _afterBuffs);
        switch (next.Kind)
        {
            case DoraStepKind.Done when _afterBuffs && _passAgain:
                // Check, act, check: the components the first pass lacked are granted (the grant steps above); the pass runs once more, and a level it still skips fails the build by name.
                _passAgain = false;
                _rebuff = null;
                _log.Info(DoraBuild.LogCategory, "buffs: the components her pass lacked are granted: her pass runs once more");
                return Go(session, "buffs");
            case DoraStepKind.Done when _afterBuffs && !_ptieDone:
                return StartPortalTie(session);
            case DoraStepKind.Done when _afterBuffs:
                if (_plan.Copy is { } source)
                {
                    // Check after the whole build: her sheet field by field against the source's as last saved; any difference fails the build.
                    foreach (var allowed in DoraCopy.Allowed)
                    {
                        _log.Info(DoraBuild.LogCategory, "copy: not compared: " + allowed);
                    }

                    var differences = DoraCopy.Compare(source, DoraCopy.SheetOf(session.State, source.Items));
                    if (differences.Count > 0)
                    {
                        foreach (var d in differences)
                        {
                            _log.Error(DoraBuild.LogCategory, "copy: differs: " + d.Text);
                        }

                        return Fail(string.Create(CultureInfo.InvariantCulture, $"copy: Dora is not a copy of {source.Name}: {differences.Count} field(s) differ, first {differences[0].Text}"));
                    }

                    _log.Info(DoraBuild.LogCategory, string.Create(CultureInfo.InvariantCulture, $"copy: her sheet is {source.Name}'s field by field: level {source.Level}, {source.Attributes.Count} attributes, {source.Vitals.Count} vitals, {source.Skills.Count} skills, {source.Spells.Count} spells, {source.Items.Count} items ({source.Worn.Count} worn, {source.Items.Count(i => i.IsPack)} side packs)"));
                }

                // Her buff pass burns components; the grant steps above have put every line back at its fit. The run's own start then reads her as the hand-off leaves her.
                switch (StartCheck(session.State))
                {
                    case null:
                        return Waiting(session, "the pack's list or a held item's description has not arrived for the start check");
                    case { Length: > 0 } fault when _plan.Copy is not null:
                        // A copy's supplies are the source's, not her build's fit: what the run's own start would do with them is what her test is for.
                        _log.Warn(DoraBuild.LogCategory, "copy: the run's own start check would not start her where she stands (report only, her supplies are the source's): " + fault);
                        break;
                    case { Length: > 0 } fault:
                        return Fail(fault);
                }

                return Go(session, "vitals");
            case DoraStepKind.Done when _plan.Copy is not null || !session.State.Policy.Role.CastsInTheField:
                // A copy is the file as saved. Her own pass would burn components the file carries (a live load lost a Pyreal Scarab and 42 Prismatic Tapers to it) and her enchantments are not carried, so her
                // buffs come from her play, as the source's do.
                _log.Info(DoraBuild.LogCategory, next.Label);
                _log.Info(DoraBuild.LogCategory, "buffs: " + (_plan.Copy is null
                    ? $"no pass in the build: {session.State.Policy.Role.Title} puts a weapon away to cast, and the play does that"
                    : "no pass for a copy: it is the file as saved, and the pass would burn components the file carries; her buffs come from her play"));
                if (!session.State.Policy.Role.CastsInTheField)
                {
                    _log.Info(DoraBuild.LogCategory, "tie: none is cast: " + (session.State.Policy.Role.HomeByCommand ? "the way home is the /lifestone command" : "the way home is on foot"));
                }

                _afterBuffs = true;
                return Go(session, "kit");
            case DoraStepKind.Done:
                _log.Info(DoraBuild.LogCategory, next.Label);
                return Go(session, "buffs");
            case DoraStepKind.Fault:
                return Fail(next.Label);
            case DoraStepKind.Sort:
                return Sort(session);
            case DoraStepKind.Clear:
                return Clear(session, next);
            case DoraStepKind.Budget:
                return Budget(session);
            case DoraStepKind.Trim:
                return Trim(session, next);
            case DoraStepKind.Wear:
                return Wear(session, next);
            case DoraStepKind.LeaveAcademy:
                _log.Info(DoraBuild.LogCategory, next.Label);
                _sent.Add(next.Label);
                return Go(session, "academy");
            case DoraStepKind.Bind:
                _log.Info(DoraBuild.LogCategory, next.Label);
                _sent.Add(next.Label);
                return Go(session, "bind");
            case DoraStepKind.Recreate when _recreated || _how == "created":
                return Fail("the Dora this run created is still not the build: " + next.Label);
            case DoraStepKind.Recreate:
                _log.Warn(DoraBuild.LogCategory, "re-create: " + next.Label);
                _delete = true;
                _last = null;
                _caps = null;
                _clear = null;
                _trimLast = null;
                _outfitLeft.Clear();
                _built.Clear();
                (_builtArriving, _gemAnswered) = (0, 0);
                (_exitPlaced, _tokenAsked, _tokenGiven, _bindPlaced, _bound, _bindMark) = (false, false, false, false, false, -1);
                (_academyLandblock, _xpAtGive, _bindTransit, _bindTransitSince, _bindAtStone) = (0, 0, false, null, false);
                (_tie, _tieEnd, _tieMark, _tieFill, _tieFills, _tied, _tieLogged) = (null, null, -1, null, 0, "no", null);
                ResetPortalTie();
                _pending = session.Actions.LogOff(ActionSource.Host);
                return Go(session, "recreate-logoff");
        }

        if (_last is { } before && string.Equals(before.Label, next.Label, StringComparison.Ordinal))
        {
            return Waiting(session, "the read model still asks: " + next.Label);
        }

        if (next.Kind == DoraStepKind.Build && _plan.Built.First(i => i.Guid == next.Item) is { Place: CharacterItemPlace.Pack } inPack && !_built.ContainsKey(inPack.Container))
        {
            return Fail(string.Create(CultureInfo.InvariantCulture, $"{next.Label}: the file puts it in the side pack 0x{inPack.Container:X8}, which no earlier item of the file builds"));
        }

        if (next.Kind == DoraStepKind.Spawn)
        {
            var n = _spawns[next.Id] = _spawns.GetValueOrDefault(next.Id) + 1;
            if (n > MaxSpawnsPerLine)
            {
                return Fail(string.Create(CultureInfo.InvariantCulture, $"item {next.Id}: {MaxSpawnsPerLine} requests did not bring the line to its count ({next.Label})"));
            }
        }

        // Each grant is a chunk of the table: one more than the chunks the whole table takes means a grant taught nothing.
        var learnRounds = (_plan.Spells.Count / PlayerTools.MaxSpellIds) + 2;
        if (next.Kind == DoraStepKind.Learn && ++_learns > learnRounds)
        {
            return Fail(string.Create(CultureInfo.InvariantCulture, $"spells: {learnRounds} grants and her book still lacks some of the table's {_plan.Spells.Count} ({next.Label})"));
        }

        var tools = session.Tools;
        var actions = session.Actions;
        _pending = next.Kind switch
        {
            DoraStepKind.Xp => tools.AddXp(next.Amount, ActionSource.Host),
            DoraStepKind.Train => actions.TrainSkill(next.Id, checked((int)next.Amount), ActionSource.Host),
            DoraStepKind.Raise => next.Raise!.Kind switch
            {
                MageStatKind.Attribute => actions.RaiseAttribute(next.Raise.Id, checked((uint)next.Amount), ActionSource.Host),
                MageStatKind.Vital => actions.RaiseVital(next.Raise.Id, checked((uint)next.Amount), ActionSource.Host),
                _ => actions.RaiseSkill(next.Raise.Id, checked((uint)next.Amount), ActionSource.Host),
            },
            DoraStepKind.UseGem => actions.Use(next.Item, ActionSource.Host),
            DoraStepKind.AnswerGem => AnswerGem(session, next.Id),
            DoraStepKind.Learn => tools.LearnSpells(next.Spells!, ActionSource.Host),
            DoraStepKind.Spawn => tools.SpawnItem(next.Id, checked((int)Math.Min(next.Amount, int.MaxValue)), ActionSource.Host),
            DoraStepKind.Build => BuildOf(session, next),
            DoraStepKind.Unwield => actions.MoveToPack(next.Item, 0, 0, ActionSource.Host),
            DoraStepKind.Wield => actions.Wield(next.Item, (EquipMask)next.Mask, ActionSource.Host),
            _ => throw new InvalidOperationException("TODO(dora-build-step): no action for " + next.Kind),
        };
        _last = next;
        _sent.Add(next.Label);
        _wait.Reset();
        _log.Info(DoraBuild.LogCategory, next.Label);
        return ScenarioStatus.Running;
    }

    /// <summary>
    /// The mod's <c>item build</c> for the file's item <paramref name="step"/> names: into the main pack, or into the side pack the file had it in (built earlier: the file lists a pack before its contents), at its order in
    /// that container; a worn item goes last, and is then worn. The rows are the file's less the five the pack sets, an instance id that named the source character re-pointed to her (<see cref="CharacterItem.SentRows"/>).
    /// </summary>
    private ToolHandle<ItemBuildResult> BuildOf(IGameSessionView session, DoraStep step)
    {
        var piece = _plan.Built.First(i => i.Guid == step.Item);
        var self = session.State.Self.Guid;
        var container = piece.Place == CharacterItemPlace.Pack ? _built[piece.Container] : 0u; // the step's caller has checked that the side pack is built (Kit)

        _buildExpect = container == 0 ? self : container;
        // The place the file saved it at (PropertyInt 53, which the pack sets from the position and the build does not send): ACE numbers the items that take a pack slot (a side pack, a focus) apart from the others,
        // so the index among the file's items of its kind (piece.Order) is the fallback only.
        var saved = piece.Rows.Where(r => r.Kind == ItemRowKind.Int && r.Id == 53).Select(r => (int?)Math.Clamp(r.Whole, 0, ToolRequestParser.MaxItemPosition)).FirstOrDefault();
        var position = piece.Place == CharacterItemPlace.Worn ? ToolRequestParser.MaxItemPosition : saved ?? piece.Order;
        return session.Tools.BuildItem(piece.Wcid, container, position, piece.SentRows(_plan.Copy!.Guid, self), ActionSource.Host);
    }

    /// <summary>
    /// One outfit piece, check, act, check: the climber's wear rule says what is in its way (<see cref="PathwardenWear.Plan"/>: her creation clothes come off, a piece of the set itself in the way leaves this one in the pack,
    /// by name), then the one wear routine puts it on (<see cref="Wardrobe.PutOn"/>) and reads it worn.
    /// </summary>
    private ScenarioStatus Wear(IGameSessionView session, DoraStep step)
    {
        var state = session.State;
        var worn = PathwardenWear.WornOf(state);
        var set = DoraBuild.StaysOn(_plan.Outfit.Select(p => p.Wcid), worn, _built.Values);
        var plan = PathwardenWear.Plan(step.Item, worn, PathwardenWear.CoverageOf(state, step.Item), step.Mask, set, Wardrobe.For(state).IsPinned);
        if (plan.Blocker is { } copyBlocker && _built.ContainsValue(step.Item))
        {
            // The source wears every built item at once, so one in another's way is a finding, not a piece to leave.
            return Fail(string.Create(CultureInfo.InvariantCulture, $"{step.Label}: {copyBlocker.Name} (0x{copyBlocker.Guid:X8}) covers its parts and does not come off"));
        }

        if (plan.Blocker is { } blocker)
        {
            _outfitLeft.Add(step.Id);
            _log.Warn(DoraBuild.LogCategory, string.Create(CultureInfo.InvariantCulture, $"{step.Label}: left in her pack: {blocker.Name} (0x{blocker.Guid:X8}, wcid {blocker.Wcid}) covers 0x{blocker.Coverage & plan.Coverage:X} of its parts 0x{plan.Coverage:X} and does not come off, as on a climber (ACE refuses the wield while it is worn, Creature_Equipment.cs:50-58, 93-101)"));
            return ScenarioStatus.Running;
        }

        _wearResult = new WieldResult();
        _wearLabel = step.Label;
        _wearHandle = null;
        _wear = Wardrobe.PutOn(
            session,
            new WieldRequest(step.Item) { Name = step.Label, Valid = step.Mask, Source = ActionSource.Host, TakeOff = [.. plan.TakeOff.Select(w => new WieldBlocker(w.Guid, w.Name))], WornSeconds = SettleSeconds },
            _wearResult).GetEnumerator();
        _sent.Add(step.Label);
        _log.Info(DoraBuild.LogCategory, step.Label + (plan.TakeOff.Count > 0 ? "; first off: " + string.Join(", ", plan.TakeOff.Select(w => w.Name)) : string.Empty));
        return Go(session, "wear");
    }

    private ScenarioStatus Wearing(IGameSessionView session)
    {
        if (_wearHandle is { Outcome: null })
        {
            return ScenarioStatus.Running;
        }

        if (_wear!.MoveNext())
        {
            _wearHandle = _wear.Current;
            return ScenarioStatus.Running;
        }

        _wear.Dispose();
        _wear = null;
        var result = _wearResult!;
        if (result.Refusal is { } refusal && refusal != Wardrobe.WornAlready)
        {
            return Fail(_wearLabel + ": " + refusal + ": " + result.Why);
        }

        _log.Info(DoraBuild.LogCategory, _wearLabel + ": worn" + (result.TakenOff.Count > 0 ? "; taken off first: " + string.Join(", ", result.TakenOff.Select(b => b.Name)) : string.Empty));
        return Go(session, "kit");
    }

    /// <summary>True while ACE holds her as inside the Academy: its RecallsDisabled when her description carries it, else the Academy's own people in view.</summary>
    private bool InAcademy(GameState state) =>
        state.Self.Qualities.TryGetBool(DoraBuild.RecallsDisabledProperty, out var disabled) ? disabled : state.Objects.All.Any(o => o.Weenie.WeenieClassId == _exit.NpcWcid);

    private static uint HeldGuidOf(GameState state, uint wcid)
    {
        var inv = state.Self.Inventory;
        foreach (var e in inv.Carried)
        {
            if (state.Objects.TryGet(e.Guid, out var o) && o.Weenie.WeenieClassId == wcid)
            {
                return e.Guid;
            }
        }

        return 0;
    }

    /// <summary>
    /// The Academy's exit, check, act, check: a place into Jonathan's room (the mod's <c>place</c>; her cheats are allowed), a use of him until the Exit Token is in her pack, the token given back, and then the server's own
    /// teleport: she is out once RecallsDisabled is off and she stands in the world again.
    /// </summary>
    private ScenarioStatus Academy(IGameSessionView session)
    {
        var state = session.State;
        if (_pending is { } handle)
        {
            if (handle.Outcome is not { } outcome)
            {
                return ScenarioStatus.Running;
            }

            _pending = null;
            if (outcome.Kind != ActionOutcomeKind.Confirmed)
            {
                return Fail("leaving the Academy", outcome);
            }

            _wait.Reset();
        }

        if (state.Self.Travel != SelfTravel.Present || state.Self.Position is not { } here)
        {
            return Waiting(session, "she is not standing in the world (travel " + state.Self.Travel + ")");
        }

        if (!InAcademy(state))
        {
            // Jonathan's exit (quests/academy-skip.json's source) clears RecallsDisabled first, then teleports her and awards the experience last: the
            // build's experience step must read her total after that award, or the award lands on top of the level's total.
            if (_tokenGiven && ((here.CellId >> 16) == _academyLandblock || state.Self.Qualities.TotalExperience <= _xpAtGive))
            {
                return Waiting(session, string.Create(CultureInfo.InvariantCulture, $"the exit's teleport and its experience award (she stands in 0x{here.CellId:X8}, experience {state.Self.Qualities.TotalExperience:N0}, {_xpAtGive:N0} at the give)"));
            }

            _log.Info(DoraBuild.LogCategory, string.Create(CultureInfo.InvariantCulture, $"academy: she is out: RecallsDisabled is off, she stands in cell 0x{here.CellId:X8}, experience {state.Self.Qualities.TotalExperience:N0}"));
            return Go(session, "kit");
        }

        if (!_exitPlaced)
        {
            _exitPlaced = true;
            var cell = (here.CellId & 0xFFFF0000u) | (_exit.RoomCell & 0xFFFFu);
            _log.Info(DoraBuild.LogCategory, string.Create(CultureInfo.InvariantCulture, $"academy: place into Jonathan's room, cell 0x{cell:X8}"));
            _pending = session.Tools.Place(new TeleportDestination("Jonathan's room", [], new WorldLocation("Jonathan's room", new CellPosition(cell, _exit.RoomPoint), true, 0), "quests/academy-skip.json, the walk to Jonathan"), ActionSource.Host);
            return ScenarioStatus.Running;
        }

        var jonathan = state.Objects.All.FirstOrDefault(o => o.Weenie.WeenieClassId == _exit.NpcWcid);
        if (jonathan is null)
        {
            return Waiting(session, "Jonathan is not in view after the place into his room");
        }

        var token = HeldGuidOf(state, _exit.TokenWcid);
        if (token == 0)
        {
            if (_tokenAsked)
            {
                return Waiting(session, "the Exit Token has not come to her pack after Jonathan's use");
            }

            _tokenAsked = true;
            _log.Info(DoraBuild.LogCategory, "academy: use Jonathan for the Exit Token");
            _pending = session.Actions.Use(jonathan.Guid, ActionSource.Host);
            return ScenarioStatus.Running;
        }

        if (_tokenGiven)
        {
            return Waiting(session, "the server has not taken her out of the Academy after the Exit Token's give");
        }

        _tokenGiven = true;
        (_academyLandblock, _xpAtGive) = (here.CellId >> 16, state.Self.Qualities.TotalExperience);
        _log.Info(DoraBuild.LogCategory, "academy: give the Exit Token back to Jonathan");
        _pending = session.Actions.Give(jonathan.Guid, token, 1, ActionSource.Host);
        return ScenarioStatus.Running;
    }

    /// <summary>The hop's check after the place: she stands in the landblock of the ground's arrival once the place's transit has ended (<see cref="DoraBuild.HopArrival"/>).</summary>
    private ScenarioStatus HopArriving(IGameSessionView session, double now)
    {
        var self = session.State.Self;
        var present = self.Travel == SelfTravel.Present && self.Position is not null;
        var cell = self.Position?.CellId ?? 0;
        _hopTransit |= self.Travel != SelfTravel.Present;
        switch (DoraBuild.HopArrival(present, cell, _hop!.Arrival.Cell, _hopTransit, now - _stageStart, SettleSeconds))
        {
            case DoraBuild.HopVerdict.Arrived:
                _log.Info(DoraBuild.LogCategory, string.Create(CultureInfo.InvariantCulture, $"hop: she stands in cell 0x{cell:X8} after the place's transit, the landblock of the arrival of '{_hop.Key}' (cell 0x{_hop.Arrival.Cell:X8})"));
                return Finish(session);
            case DoraBuild.HopVerdict.ArrivedUnseen:
                _log.Warn(DoraBuild.LogCategory, string.Create(CultureInfo.InvariantCulture, $"hop: the place showed no portal space within {SettleSeconds:0} s; she stands in cell 0x{cell:X8}, the landblock of the arrival of '{_hop.Key}'"));
                return Finish(session);
            case DoraBuild.HopVerdict.Elsewhere:
                return Waiting(session, string.Create(CultureInfo.InvariantCulture, $"she stands in cell 0x{cell:X8} after the place, not in the landblock 0x{_hop.Arrival.Cell >> 16:X4} of the arrival of '{_hop.Key}' (transit {(_hopTransit ? "seen" : "not seen")})"));
            default:
                return present ? ScenarioStatus.Running : Waiting(session, "she is not standing in the world after the place at the arrival of '" + _hop.Key + "' (travel " + self.Travel + ")");
        }
    }

    /// <summary>Her bind, check, act, check: a place at her home town's lifestone point (the ground's profile), the lifestone found by its flag, its use, and ACE's own line that the bind took.</summary>
    private ScenarioStatus Bind(IGameSessionView session)
    {
        var state = session.State;
        if (_pending is { } handle)
        {
            if (handle.Outcome is not { } outcome)
            {
                return ScenarioStatus.Running;
            }

            _pending = null;
            if (outcome.Kind != ActionOutcomeKind.Confirmed)
            {
                return Fail("binding at " + _ground.Home.Town + "'s lifestone", outcome);
            }

            _wait.Reset();
        }

        if (!_bindPlaced)
        {
            _bindPlaced = true;
            var home = _ground.Home;
            _log.Info(DoraBuild.LogCategory, string.Create(CultureInfo.InvariantCulture, $"bind: place at {home.Town}'s lifestone point, cell 0x{home.LifestoneCell:X8}"));
            _pending = session.Tools.Place(new TeleportDestination(home.Town + "'s lifestone", [], new WorldLocation(home.Town + "'s lifestone", new CellPosition(home.LifestoneCell, home.LifestonePoint), true, 0), "the ground profile's home"), ActionSource.Host);
            return ScenarioStatus.Running;
        }

        if (state.Self.Travel != SelfTravel.Present || state.Self.Position is not { } here)
        {
            _bindTransit = true;
            return Waiting(session, "she is not standing in the world after the place (travel " + state.Self.Travel + ")");
        }

        // Live 2026-11-30 14:50:42 UTC: the place's confirmation comes before her portal space, and a use sent then was confirmed 15 s later but did
        // nothing. The use waits for the place's own transit to end; a place that never leaves Present goes on after the build's settle bound, by name.
        if (!_bindTransit && _bindMark < 0)
        {
            _bindTransitSince ??= session.Clock.Now;
            if (session.Clock.Now - _bindTransitSince.Value < SettleSeconds)
            {
                return ScenarioStatus.Running;
            }

            _log.Warn(DoraBuild.LogCategory, string.Create(CultureInfo.InvariantCulture, $"bind: the place showed no portal space within {SettleSeconds:0} s; the lifestone is used where she stands (cell 0x{here.CellId:X8})"));
            _bindTransit = true;
        }

        if (_bindMark < 0)
        {
            if (!state.Objects.NearestWithFlags(WorldObjectTable.LifestoneFlag, in here, LifestoneMetres, out var lifestone))
            {
                return Waiting(session, string.Create(CultureInfo.InvariantCulture, $"no lifestone within {LifestoneMetres:0} m of her in cell 0x{here.CellId:X8}"));
            }

            // Live 2026-11-30 14:53:34 UTC: from the recall point the use went to the server's walk to the stone (confirmed after 15 s), which a
            // headless body never takes, and ACE's Lifestone.ActOnUse sent nothing (it answers only inside the use radius). She is placed beside
            // the stone itself first, 1 m off its origin toward where she stands, so the use is answered where she is.
            if (!_bindAtStone && state.Objects.TryGet(lifestone, out var stone) && stone.Position is { } at)
            {
                _bindAtStone = true;
                _bindTransit = false;
                _bindTransitSince = null;
                var away = here.CellId >> 16 == at.CellId >> 16 ? here.Origin - at.Origin : Vector3.UnitX;
                away.Z = 0;
                var spot = at.Origin + (away.LengthSquared() > 1e-4f ? Vector3.Normalize(away) : Vector3.UnitX);
                _log.Info(DoraBuild.LogCategory, string.Create(CultureInfo.InvariantCulture, $"bind: place beside the lifestone 0x{lifestone:X8} (cell 0x{at.CellId:X8}, 1 m off its origin)"));
                _pending = session.Tools.Place(new TeleportDestination("beside the lifestone", [], new WorldLocation("beside the lifestone", new CellPosition(at.CellId, spot), true, 0), "the lifestone's own position"), ActionSource.Host);
                return ScenarioStatus.Running;
            }

            _bindMark = state.Chat.Total; // the chat keeps 500 lines: a count stops moving once her spells' learn lines fill it
            _log.Info(DoraBuild.LogCategory, string.Create(CultureInfo.InvariantCulture, $"bind: use the lifestone 0x{lifestone:X8}"));
            _pending = session.Actions.Use(lifestone, ActionSource.Host);
            return ScenarioStatus.Running;
        }

        if (SaidSince(state, _bindMark, DoraBuild.BoundLine))
        {
            _bound = true;
            _boundCell = here.CellId;
            _log.Info(DoraBuild.LogCategory, string.Create(CultureInfo.InvariantCulture, $"bind: bound at {_ground.Home.Town}'s lifestone (cell 0x{here.CellId:X8})"));
            return Go(session, "kit");
        }

        return Waiting(session, "the server has not said the bind took (\"" + DoraBuild.BoundLine + "\")");
    }

    /// <summary>True when a chat line since <paramref name="mark"/> (a <c>Chat.Total</c>) holds <paramref name="text"/>. The chat keeps 500 lines, so the mark is a total, not an index.</summary>
    private static bool SaidSince(GameState state, long mark, string text)
    {
        for (var i = (int)Math.Max(0, state.Chat.Count - (state.Chat.Total - mark)); i < state.Chat.Count; i++)
        {
            if (state.Chat[i].Text.Contains(text, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Her Lifestone Tie, check, act, check (<see cref="DoraBuild.TieNext"/>): cast at the lifestone she bound at and still stands beside, in the magic mode her buff pass left, with ACE's own line that it linked.
    /// Running while it goes on; null once it ended (<c>tied=yes|no|skipped</c> on the verdict); a tie that did not link fails a build that hops.
    /// </summary>
    private ScenarioStatus? Tie(IGameSessionView session, double now)
    {
        var state = session.State;
        var book = state.Self.Spellbook;
        uint lifestone = 0;
        if (state.Self.Position is { } here)
        {
            _ = state.Objects.NearestWithFlags(WorldObjectTable.LifestoneFlag, in here, LifestoneMetres, out lifestone);
        }

        if (_tie is { } attempt && _tieEnd == CastEnd.Running && (_tieEnd = attempt.Step(now)) != CastEnd.Running)
        {
            _tieEndedAt = now;
        }

        if (_tieFill is { } fill)
        {
            if (fill.Outcome is not { } filled)
            {
                return ScenarioStatus.Running;
            }

            _tieFill = null;
            if (filled.Kind != ActionOutcomeKind.Confirmed)
            {
                return Fail("tie: the mod's vitals", filled);
            }

            _tieFilledAt = now;
            _log.Info(DoraBuild.LogCategory, "tie: the server set her vitals: " + (fill.Result is { } r ? DoraBuild.VitalsText(r.After, r.Max) + "; before " + DoraBuild.VitalsText(r.Before, r.Max) : "no result"));
        }

        uint? mana = state.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var held, out _) ? held : null;
        var need = _spells.TryGetValue(BindStation.LifestoneTieSpell, out var info) ? GearCasts.ManaCeiling(info, state.Self.Inventory.Equipped.Count) : 0;
        var step = DoraBuild.TieNext(
            book.Knows(BindStation.LifestoneTieSpell), book.Knows(RecallHome.LifestoneRecallSpell), lifestone, mana, need, _tieEnd,
            _tieMark >= 0 && SaidSince(state, _tieMark, DoraBuild.TiedLine), _tieFills, now - _tieFilledAt, now - _tieEndedAt);
        if (_tieLogged != step.Why)
        {
            _tieLogged = step.Why;
            _log.Info(DoraBuild.LogCategory, "tie: " + step.Why);
        }

        switch (step.Kind)
        {
            case DoraTieKind.Fill:
                _tieFills++;
                _sent.Add("vitals");
                _tieFill = session.Tools.FillVitals(ActionSource.Host);
                return ScenarioStatus.Running;
            case DoraTieKind.Cast:
                _tieMark = state.Chat.Total;
                _tie = new CastAttempt(session.Actions, state, _log, _spells);
                _tieEnd = _tie.Start(new CastRequest { Levels = TieLevels, Rules = CastRules.Travel(RecallHome.MaxFizzles), Purpose = "tie", Target = lifestone }, now);
                _tieEndedAt = now;
                return ScenarioStatus.Running;
            case DoraTieKind.Wait:
                return ScenarioStatus.Running;
            case DoraTieKind.Tied:
                _tied = "yes";
                return null;
            default:
                _tied = step.Kind == DoraTieKind.Skipped ? "skipped" : "no";
                if (DoraBuild.TieFault(step, _hop?.Key) is { } fault)
                {
                    return Fail(fault);
                }

                _log.Warn(DoraBuild.LogCategory, $"tie: tied={_tied}: {step.Why}; she stands at home, where the autopilot's own bind ties her before its first recall");
                return null;
        }
    }

    /// <summary>
    /// The run's own start under <c>restock = grant</c>, read on her as built before the hand-off (<see cref="AutopilotRestockRule.AtStart"/>): the kit check's reading of the ground (<see cref="StartupAudit.ReadKit"/>, as the
    /// session's first audit reads it, with loot on), the session's top-up as a fresh session reads it (<see cref="SupplyTopUp.Read"/>) and the supply fit (<see cref="PackBudgetRead.Fit"/>). A start that would still go to
    /// town fails the build by name, and the fit is read at the line where the game slows her (<see cref="StockFitRule.GameSlowsPercent"/>) (<see cref="DoraBuild.StartFault"/>): what the build gives and what the run checks are one rule. Empty when the run would start where she stands
    /// (logged, with any line it tops up in place); null while the pack is not read.
    /// </summary>
    private string? StartCheck(GameState state)
    {
        var counters = TripDesk.For(state).Reading(_ground);
        var kit = StartupAudit.ReadKit(state, _ground, counters, lootOn: true, saleMade: false);
        if (kit.Unread)
        {
            return null;
        }

        var topUp = SupplyTopUp.Read(counters, new PackRoomMemory(), _ground.Key);
        var fit = PackBudgetRead.Fit(state, _ground, counters, StockFitRule.GameSlowsPercent);
        var start = AutopilotRestockRule.AtStart(AutopilotRestock.Grant, state.Policy.CheatFree, kit.Verdict, AutopilotRestockRule.StartLines(counters), topUp.Short, kit.FloorShort, fit);
        if (DoraBuild.StartFault(_ground.Key, start, out var note) is { } fault)
        {
            return fault;
        }

        _log.Info(DoraBuild.LogCategory, $"start check on {_ground.Key}: no trip and under the burden line ({kit.Verdict.Reason}; {fit?.Summary() ?? "the supply fit is not read"}){(note is null ? string.Empty : "; the run tops up in place at its start: " + note)}");
        return string.Empty;
    }

    /// <summary>
    /// Reads her supply fit once before her supplies (<see cref="DoraBuild.SupplyCaps"/>), and again after each buff pass, and logs its numbers and every cut; the next read of her carries the caps. Supplies that do not fit under
    /// the burden line even with each line just clear of its trip line fail the build by name: she would start over the line.
    /// </summary>
    private ScenarioStatus Budget(IGameSessionView session)
    {
        var state = session.State;
        var counters = TripDesk.For(state).Reading(_ground);
        if (counters.Check(state).Kind == LogisticsKind.Unread)
        {
            return Waiting(session, "the pack's list or a held item's description has not arrived, so her supply fit cannot be read");
        }

        _caps = DoraBuild.SupplyCaps(state, _ground, counters, out var fit, _plan.Items.Where(i => i.Supply).Select(i => i.Wcid).ToHashSet()); // what she holds over a target is trimmed after it
        if (_caps is null || fit is null)
        {
            _caps = null;
            return Waiting(session, "her Strength or her burden is not read, so her supply fit cannot be planned");
        }

        _wait.Reset();
        _log.Info(DoraBuild.LogCategory, fit.Summary());
        foreach (var cut in fit.CutLines())
        {
            _log.Info(DoraBuild.LogCategory, "supply fit: cut " + cut);
        }

        return fit.Verdict == StockFitVerdict.Over
            ? Fail($"supply fit: her supplies do not fit under the burden line on {_ground.Key} even with each line just clear of its trip line ({fit.Summary()})")
            : ScenarioStatus.Running;
    }

    /// <summary>
    /// Her own buff pass: a start pass (<see cref="BuffCycle.Start"/>), which casts each line at the level her book and skill give unless that level or a higher one already stands with time to spare. A re-buff pass
    /// (<see cref="BuffCycle.StartRebuff"/>, what the auto-buff's driver starts) reads only the time left, so the Pathwarden set's own level II lines, which never run out, kept her own higher levels from being cast
    /// (the live build of 2026-11-30 15:19:07 UTC: "Focus Self stands at level II with Infinity s left ... not cast again"). The cycle is the play host's (<see cref="RebuffHostLogic"/> makes it, for her profile by her
    /// name: the climber's, every line from her own book), with its driver stood down; the steps are the buff scenario's: the armour ledger's seed, the magic mode, the pass, the peace mode.
    /// A pass that does not end within <see cref="BuffSeconds"/> fails by name.
    /// </summary>
    private ScenarioStatus Buffs(IGameSessionView session, double now)
    {
        if (_rebuff is null)
        {
            _passNeeds = new ComponentNeeds(); // the pass names each level it skips for want of a component (BuffCycle.NoteComponent)
            _rebuff = new RebuffHostLogic(_buff with { Auto = true, DriverUnattended = true, ComponentNeeds = _passNeeds }, _log) { StandDownWhile = static () => true };
            _rebuff.SetSpells(_spells);
            _buffPhase = "make";
        }

        if (now - _stageStart > BuffSeconds)
        {
            return Fail(string.Create(CultureInfo.InvariantCulture, $"buffs: no pass of her own ended within {BuffSeconds:0} s (phase {_buffPhase}, profile {(_rebuff.HasProfile ? "found" : "none")}, cycle {(_rebuff.Cycle is { } c ? c.Stage : "not made")})"));
        }

        if (_pending is { } handle)
        {
            if (handle.Outcome is not { } outcome)
            {
                return ScenarioStatus.Running;
            }

            _pending = null;
            if (outcome.Kind != ActionOutcomeKind.Confirmed)
            {
                return Fail("buffs: the combat mode (phase " + _buffPhase + ")", outcome);
            }
        }

        switch (_buffPhase)
        {
            case "make":
                _rebuff.Tick(session); // binds her, finds her profile and makes the cycle; the driver stands down and starts nothing
                if (_rebuff.Cycle is not { } made)
                {
                    return ScenarioStatus.Running;
                }

                _buffPhase = made.SeedPending && made.StartSeed(now) ? "seed" : "magic";
                return ScenarioStatus.Running;

            case "seed":
                if (_rebuff.Cycle!.StepSeed() == BuffStatus.Running)
                {
                    return ScenarioStatus.Running;
                }

                _buffPhase = "magic";
                return ScenarioStatus.Running;

            case "magic":
                _pending = session.Actions.SetCombatMode(CombatMode.Magic, ActionSource.Host);
                _buffPhase = "start";
                return ScenarioStatus.Running;

            case "start":
                if (!_rebuff.Cycle!.Start(now))
                {
                    return Fail("buffs: the cycle would not start a pass (one is running)");
                }

                _buffPhase = "pass";
                return ScenarioStatus.Running;

            case "pass":
                if (_rebuff.Cycle!.Step(now) == BuffStatus.Running)
                {
                    return ScenarioStatus.Running;
                }

                _buffPhase = "tie";
                return ScenarioStatus.Running;

            case "tie":
                if (!_tieDone && Tie(session, now) is { } tying)
                {
                    return tying; // still in the magic mode of her pass, beside the lifestone she bound at
                }

                _tieDone = true; // the pass again casts no second tie

                _pending = session.Actions.SetCombatMode(CombatMode.NonCombat, ActionSource.Host);
                _buffPhase = "peace";
                return ScenarioStatus.Running;
        }

        if (_rebuff.Cycle is { Status: not BuffStatus.Running, Result: { } result })
        {
            _rebuff.Dispose();
            if (result.Failure is { } failure)
            {
                return Fail("buffs: " + failure);
            }

            _buffs = result;
            _log.Info(DoraBuild.LogCategory, string.Create(CultureInfo.InvariantCulture, $"buffs: her own pass ended: {result.Active}/{result.Wanted} lines active, levels {result.Levels}, misses {(result.Misses.Count > 0 ? string.Join(", ", result.MissDetails) : "none")}"));
            var noted = _passNeeds!;
            var scratch = new List<uint>();
            if (++_buffRound > 1 && noted.Count > 0)
            {
                return Fail("buffs: her pass again still skips a level for want of a component after the grant: " + DoraBuild.NeedsText(noted, w => GearInventory.CountOf(session.State, scratch, w)));
            }

            if (noted.Count > 0 && _plan.Copy is { } copied)
            {
                // A load holds the file's items and no more: what her pass lacks, the source lacks too.
                _log.Warn(DoraBuild.LogCategory, "copy: her pass skipped a level for want of a component, and a copy is granted only " + copied.Name + "'s lines: " + DoraBuild.NeedsText(noted, w => GearInventory.CountOf(session.State, scratch, w)));
            }
            else if (noted.Count > 0)
            {
                var needs = DoraBuild.NeedGrants(noted, _ground);
                _log.Warn(DoraBuild.LogCategory, "buffs: her pass skipped a level for want of a component: " + DoraBuild.NeedsText(noted, w => GearInventory.CountOf(session.State, scratch, w)) + "; granted: " + string.Join("; ", needs.Select(n => string.Create(CultureInfo.InvariantCulture, $"{n.Count} x {n.Wcid} ({n.What})"))));
                _plan = _plan with { Items = DoraBuild.WithNeeds(_plan.Items, needs) };
                _passAgain = true;
            }

            _afterBuffs = true; // the grant steps once more: the needs, then her pack read again, then what the pass burned put back at each line's fit (read again), then the pass again or the start check, her vitals, then the hop
            _caps = null;
            _clear = null;
            _trimLast = null;
            return Go(session, "kit");
        }

        return Fail("buffs: the pass ended with no result (cycle " + _rebuff.Cycle?.Stage + ")");
    }

    /// <summary>
    /// Her vitals at the hand-off, after her buff pass and the start check (<see cref="DoraBuild.VitalsStep"/>): read the three, ask the mod's <c>vitals</c> verb when any is under its maximum,
    /// read them full within <see cref="SettleSeconds"/>, ask once more as the one recovery, then fail by name. Then the hop, or the end.
    /// </summary>
    private ScenarioStatus Vitals(IGameSessionView session, double now)
    {
        if (_pending is { } handle)
        {
            if (handle.Outcome is not { } outcome)
            {
                return ScenarioStatus.Running;
            }

            _pending = null;
            if (outcome.Kind != ActionOutcomeKind.Confirmed)
            {
                return Fail("vitals: the mod's vitals", outcome);
            }

            var reply = (handle as ToolHandle<VitalsResult>)?.Result;
            _log.Info(DoraBuild.LogCategory, "vitals: the server set them: " + (reply is null ? "no result" : DoraBuild.VitalsText(reply.After, reply.Max) + "; before " + DoraBuild.VitalsText(reply.Before, reply.Max)));
            _vitalsSent = true;
            _vitalsAt = now;
        }

        var verdict = DoraBuild.ReadVitals(session.State.Self.Qualities, out var current, out var max);
        var text = verdict == DoraBuild.VitalsVerdict.Unknown ? "a vital is missing from her description" : DoraBuild.VitalsText(current, max);
        switch (DoraBuild.VitalsStep(verdict, _vitalsSent, _vitalsRecovered, now - (_vitalsSent ? _vitalsAt : _stageStart), SettleSeconds))
        {
            case DoraBuild.VitalsMove.Done:
                _vitals = _vitalsSent ? "filled" : "full";
                _log.Info(DoraBuild.LogCategory, "vitals: " + (_vitalsSent ? "full after the fill: " : "full at the hand-off: ") + text);
                return AfterVitals(session);
            case DoraBuild.VitalsMove.Send:
                _log.Info(DoraBuild.LogCategory, "vitals: low at the hand-off: " + text + "; asking the server mod to fill them");
                return AskVitals(session);
            case DoraBuild.VitalsMove.Recover:
                _vitalsRecovered = true;
                _log.Warn(DoraBuild.LogCategory, string.Create(CultureInfo.InvariantCulture, $"vitals: recovery: the read model still shows {text} {SettleSeconds:0} s after the fill; asking the server mod once more"));
                return AskVitals(session);
            case DoraBuild.VitalsMove.Fail:
                return Fail(string.Create(CultureInfo.InvariantCulture, $"vitals: {(_vitalsSent ? "still short after the fill and its one recovery" : "unread")} after {SettleSeconds:0} s: {text}"));
            default:
                return ScenarioStatus.Running;
        }
    }

    private ScenarioStatus AskVitals(IGameSessionView session)
    {
        _sent.Add("vitals");
        _pending = session.Tools.FillVitals(ActionSource.Host);
        return ScenarioStatus.Running;
    }

    /// <summary>The hop when one is asked for, else the end.</summary>
    private ScenarioStatus AfterVitals(IGameSessionView session)
    {
        if (_hop is not null)
        {
            _pending = session.Tools.Place(_hop.ArrivalDestination(), ActionSource.Host);
            return Go(session, "hop");
        }

        return Finish(session);
    }

    /// <summary>The sheets, the verdict and the log off.</summary>
    private ScenarioStatus Finish(IGameSessionView session)
    {
        if (_sheet is not null)
        {
            foreach (var section in SheetSections)
            {
                _sheet(section, SteerPicture.Sheet(section, session, null, new SteerSheetArgs(Log: _log)));
            }
        }

        _log.Info(DoraBuild.LogCategory, "verdict " + VerdictFields(session.State));
        _pending = session.Actions.LogOff(ActionSource.Host);
        return Go(session, "logging-off");
    }

    /// <summary>Dora as the read model holds her (<see cref="DoraSnapshot"/>).</summary>
    /// <param name="state">The session's read model.</param>
    public DoraSnapshot Read(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var q = state.Self.Qualities;
        var start = new Dictionary<uint, uint>();
        var stats = new Dictionary<(MageStatKind, uint), DoraStat>();
        foreach (var (_, id) in CharacterBuild.AttributeNames)
        {
            if (q.TryGetAttribute(id, out var a))
            {
                start[id] = a.Start;
                stats[(MageStatKind.Attribute, id)] = new DoraStat((int)a.Ranks, a.Experience, false);
            }
        }

        foreach (var r in _plan.Raises)
        {
            if (r.Kind == MageStatKind.Vital && q.TryGetVital(r.Id, out var v))
            {
                stats[(r.Kind, r.Id)] = new DoraStat((int)v.Ranks, v.Experience, false);
            }
        }

        foreach (var id in _plan.Raises.Where(r => r.Kind == MageStatKind.Skill).Select(r => r.Id).Concat(_plan.Train.Select(t => t.Skill)).Concat(_plan.Untrained).Distinct())
        {
            if (q.TryGetSkill(id, out var s))
            {
                stats[(MageStatKind.Skill, id)] = new DoraStat(s.Ranks, s.Experience, s.AdvancementClass < HeadlessCharacter.TrainedSkill, s.AdvancementClass >= HeadlessCharacter.SpecializedSkill);
            }
        }

        var inv = state.Self.Inventory;
        var held = new List<DoraHeld>();
        void Add(uint guid, uint location)
        {
            if (state.Objects.TryGet(guid, out var o))
            {
                held.Add(new DoraHeld(guid, o.Weenie.WeenieClassId, o.Weenie.StackSize is { } st and > 0 ? st : 1, o.Weenie.ValidLocations ?? 0, location, o.Weenie.MaxStackSize ?? 0));
            }
        }

        foreach (var e in inv.Pack)
        {
            Add(e.Guid, 0);
        }

        foreach (var pack in inv.SidePacks)
        {
            Add(pack.Guid, 0);
            foreach (var e in inv.ItemsIn(pack.Guid))
            {
                Add(e.Guid, 0);
            }
        }

        foreach (var e in inv.Equipped)
        {
            Add(e.Guid, e.Location);
        }

        var mine = _plan.Spells.ToHashSet();
        var foreign = state.Self.Spellbook.Spells.Keys.Where(id => !mine.Contains(id)).ToArray();
        return new DoraSnapshot(q.Level, q.TotalExperience, q.AvailableExperience, q.AvailableSkillCredits, start, stats, [.. _plan.Spells.Where(id => !state.Self.Spellbook.Knows(id))], state.Self.Spellbook.Count, held, _caps, InAcademy(state), _bound, _outfitLeft, foreign.Length, foreign.Length > 0 ? foreign.Min() : 0, KitBlocked(state), _clear, _built, _plan.Gems.FirstOrDefault(g => GemQuestion(state, g.Skill) is not null)?.Skill ?? _gemAnswered);
    }

    private static PendingConfirmation? GemQuestion(GameState state, uint skill) =>
        state.PendingConfirmations.FirstOrDefault(c => c.Text.Contains(SpecializeSkills.Question(DoraCopy.SkillName(skill)), StringComparison.Ordinal));

    private ActionHandle AnswerGem(IGameSessionView session, uint skill)
    {
        var question = GemQuestion(session.State, skill) ?? throw new InvalidOperationException("TODO(dora-build-step): no question of the gem of " + DoraCopy.SkillName(skill) + " is open to answer");
        _gemAnswered = skill;
        return session.Actions.RespondToConfirmation(question.Type, question.Context, accepted: true, ActionSource.Host);
    }

    /// <summary>The ground's worn kit lines her outfit blocks as she stands (<see cref="DoraBuild.KitBlocked"/>).</summary>
    private Dictionary<uint, string> KitBlocked(GameState state)
    {
        if (!_ground.Supplies.Kit.Any(k => k.Slot == KitSlot.Worn))
        {
            return [];
        }

        (uint, uint, uint)? Held(uint wcid)
        {
            var guid = HeldGuidOf(state, wcid);
            return guid != 0 && state.Objects.TryGet(guid, out var o) ? (guid, o.Weenie.Priority ?? 0, o.Weenie.ValidLocations ?? 0) : null;
        }

        return DoraBuild.KitBlocked(_ground, PathwardenWear.WornOf(state), _plan.Outfit.Select(p => p.Wcid).ToHashSet(), Held, Wardrobe.For(state).IsPinned);
    }

    /// <summary>Her pack read by the pack rules (<see cref="DoraBuild.ClearOf"/>): the town trip's whole answer on each item (<see cref="SaleVerdict.Of"/> over <see cref="SaleContext.For"/>), her build's lines kept.</summary>
    private List<DoraClearLine> ClearLines(GameState state)
    {
        var book = SaleContext.For(state, _ground, Character, _spells);
        var pack = SaleVerdict.Read(state).Select(p => new DoraPackItem(
            p.Guid,
            p.Item.Weenie.WeenieClassId,
            p.Item.Name,
            p.Item.Weenie.StackSize is { } stack and > 0 ? stack : 1,
            (int)(p.Item.Weenie.Burden ?? 0),
            GearScore.Attuned(state.Appraisals.TryGet(p.Guid, out var appraisal) ? appraisal : null),
            SaleVerdict.Of(p.Guid, p.Item, p.InSidePack, book))).ToList();
        if (_plan.Copy is null)
        {
            var lines = DoraBuild.BuildLines(_plan, _ground);
            lines.UnionWith(DoraBuild.Hands(state));
            return DoraBuild.ClearOf(pack, lines, KitBlocked(state));
        }

        // The sale's read leaves the side packs and the foci out; they take her seven pack slots, so a load reads them too (after the contents of the packs, which must go before their pack).
        foreach (var side in state.Self.Inventory.SidePacks)
        {
            if (state.Objects.TryGet(side.Guid, out var held))
            {
                pack.Add(new DoraPackItem(
                    side.Guid, held.Weenie.WeenieClassId, held.Name, 1, (int)(held.Weenie.Burden ?? 0),
                    GearScore.Attuned(state.Appraisals.TryGet(side.Guid, out var sideAppraisal) ? sideAppraisal : null), default, InPackSlot: true));
            }
        }

        return DoraBuild.PurgeOf(pack, _built.Values.ToHashSet());
    }

    /// <summary>
    /// Reads her pack by the pack rules before her supply fit, and logs each item that goes with its rule and burden, then what stays: the next read of her carries what goes (<see cref="DoraSnapshot.Clear"/>).
    /// </summary>
    private ScenarioStatus Sort(IGameSessionView session)
    {
        var state = session.State;
        var inv = state.Self.Inventory;
        if (inv.Carried.Any(e => !state.Objects.TryGet(e.Guid, out _)))
        {
            return Waiting(session, "a held item's description has not arrived, so her pack cannot be read by the pack rules");
        }

        var lines = ClearLines(state);
        _clear = [.. lines.Where(l => l.Goes)];
        _wait.Reset();
        foreach (var (_, why) in KitBlocked(state))
        {
            _log.Info(DoraBuild.LogCategory, "kit: not granted: " + why);
        }

        foreach (var go in _clear)
        {
            _log.Info(DoraBuild.LogCategory, "clear: goes: " + go.Text + ": " + go.Why);
        }

        var stays = lines.Where(l => !l.Goes).ToList();
        _log.Info(DoraBuild.LogCategory, string.Create(
            CultureInfo.InvariantCulture,
            $"clear: {_clear.Count} item(s) go, burden {_clear.Sum(l => l.Item.Burden)}; {stays.Count} stay, burden {stays.Sum(l => l.Item.Burden)}: {(stays.Count == 0 ? "none" : string.Join("; ", stays.Select(l => l.Text)))}"));
        return ScenarioStatus.Running;
    }

    /// <summary>One item of her pack clear: the clear stage takes it (<see cref="Clearing"/>).</summary>
    private ScenarioStatus Clear(IGameSessionView session, DoraStep step)
    {
        if (!_clearTried.Add(step.Item))
        {
            return Fail("clear: the pack rules still ask to clear an item this clear already took: " + step.Label);
        }

        _clearing = _clear!.First(l => l.Item.Guid == step.Item);
        (_clearPhase, _clearDrops, _clearIdentifies, _clearOutcome) = ("check", 0, 0, "none");
        _sent.Add(step.Label);
        _log.Info(DoraBuild.LogCategory, step.Label);
        return Go(session, "clear");
    }

    /// <summary>
    /// One item of her pack clear, check, act, check, as the town trip's drop pass: check before (still in her pack; appraised, since ACE refuses the drop of an attuned item and only the appraisal reads it: an item with
    /// none is identified, once more as the one recovery, then the clear fails by name; with it the rules are asked again), act (the drop: ACE puts it at her feet, where it rots), check after (gone from her pack within
    /// <see cref="ClearGoneSeconds"/>; still held, it is dropped once more as the one recovery, then the clear fails by name). Her pack is then read again.
    /// </summary>
    private ScenarioStatus Clearing(IGameSessionView session, double now)
    {
        if (_pending is { } handle)
        {
            if (handle.Outcome is not { } outcome)
            {
                return ScenarioStatus.Running;
            }

            _pending = null;
            _clearOutcome = outcome.Kind + (outcome.Detail is null ? string.Empty : " (" + outcome.Detail + ")");
            _clearAt = now;
        }

        var state = session.State;
        var line = _clearing!;
        var item = line.Item;
        var what = string.Create(CultureInfo.InvariantCulture, $"'{item.Name}' 0x{item.Guid:X8}");
        if (_clearPhase == "check")
        {
            if (!state.Self.Inventory.Contains(item.Guid) || state.Self.Inventory.TryGetEquipped(item.Guid, out _))
            {
                _log.Info(DoraBuild.LogCategory, $"clear: {what} is no longer in her pack: not dropped");
                return Cleared(session);
            }

            if (!state.Appraisals.TryGet(item.Guid, out _))
            {
                if (_clearIdentifies > 0 && now - _clearAt < ClearAppraisalSeconds)
                {
                    return ScenarioStatus.Running;
                }

                if (_clearIdentifies >= 2)
                {
                    return Fail(string.Create(CultureInfo.InvariantCulture, $"clear: {what} has no appraisal {ClearAppraisalSeconds:0} s after its identify and its one recovery (last {_clearOutcome}): ACE refuses the drop of an attuned item, which only the appraisal reads"));
                }

                if (_clearIdentifies++ == 0)
                {
                    _log.Info(DoraBuild.LogCategory, $"clear: check before the drop: {what} has no appraisal, and ACE refuses the drop of an attuned item, which only the appraisal reads: it is identified first");
                }
                else
                {
                    _log.Warn(DoraBuild.LogCategory, string.Create(CultureInfo.InvariantCulture, $"clear: recovery: {what} has no appraisal {ClearAppraisalSeconds:0} s after its identify ({_clearOutcome}): identified once more"));
                }

                _clearAt = now;
                _pending = session.Actions.Identify(item.Guid, ActionSource.Host);
                return ScenarioStatus.Running;
            }

            if (ClearLines(state).FirstOrDefault(l => l.Item.Guid == item.Guid) is not { Goes: true } again)
            {
                _log.Info(DoraBuild.LogCategory, $"clear: {what}: the rules asked again with its appraisal keep it: not dropped");
                return Cleared(session);
            }

            _clearing = line = again;
            _clearPhase = line.Removes ? "remove" : "drop";
        }

        if (_clearPhase == "remove")
        {
            _clearDrops++;
            _clearPhase = "removing";
            _clearAt = now;
            _pending = session.Tools.RemoveItem(item.Guid, ActionSource.Host);
            return ScenarioStatus.Running;
        }

        if (_clearPhase == "drop")
        {
            _clearDrops++;
            _clearPhase = "dropping";
            _clearAt = now;
            _pending = session.Actions.Drop(item.Guid, ActionSource.Host);
            return ScenarioStatus.Running;
        }

        if (!state.Self.Inventory.Contains(item.Guid))
        {
            _log.Info(DoraBuild.LogCategory, string.Create(CultureInfo.InvariantCulture, $"clear: {(line.Removes ? "removed" : "dropped")} {line.Text} ({_clearOutcome}); check after: gone from her pack"));
            return Cleared(session);
        }

        if (now - _clearAt < ClearGoneSeconds)
        {
            return ScenarioStatus.Running;
        }

        if (_clearDrops < 2)
        {
            _log.Warn(DoraBuild.LogCategory, string.Create(CultureInfo.InvariantCulture, $"clear: recovery: {what} is still in her pack {ClearGoneSeconds:0} s after it was sent away ({_clearOutcome}): sent once more"));
            _clearPhase = line.Removes ? "remove" : "drop";
            return ScenarioStatus.Running;
        }

        return Fail(string.Create(CultureInfo.InvariantCulture, $"clear: {what} is still in her pack after it was sent away and its one recovery ({_clearOutcome}): {line.Rule} would not keep it"));
    }

    /// <summary>One trim of a supply line she holds over her fit's target: the trim stage takes it (<see cref="Trimming"/>).</summary>
    private ScenarioStatus Trim(IGameSessionView session, DoraStep step)
    {
        if (string.Equals(_trimLast, step.Label, StringComparison.Ordinal))
        {
            return Fail("trim: her pack still asks the same trim after it was made: " + step.Label);
        }

        _trimLast = step.Label;
        _trim = step;
        (_trimActs, _trimOutcome) = (0, "none");
        _trimBefore = GearInventory.CountOf(session.State, _trimScratch, step.Id);
        _sent.Add(step.Label);
        _log.Info(DoraBuild.LogCategory, step.Label);
        return Go(session, "trim");
    }

    /// <summary>
    /// One trim, check, act, check: check before (the stack still in her pack; no pin or standing keep holds it or its ware, else the build fails by name, since it would ask the same trim again), act (a stack not larger
    /// than the amount is dropped, else the amount is split off it onto the ground: <see cref="IActionApi.SplitTo3D"/>), check after (her count of the ware down by the amount within <see cref="ClearGoneSeconds"/> of the outcome;
    /// unchanged, the act is sent once more as the one recovery, then the build fails by name). Her pack is then read again.
    /// </summary>
    private ScenarioStatus Trimming(IGameSessionView session, double now)
    {
        if (_pending is { } handle)
        {
            if (handle.Outcome is not { } outcome)
            {
                return ScenarioStatus.Running;
            }

            _pending = null;
            _trimOutcome = outcome.Kind + (outcome.Detail is null ? string.Empty : " (" + outcome.Detail + ")");
            _trimAt = now;
        }

        var state = session.State;
        var step = _trim!;
        var count = GearInventory.CountOf(state, _trimScratch, step.Id);
        var target = _trimBefore - (int)step.Amount;
        if (_trimActs > 0)
        {
            if (count <= target)
            {
                _log.Info(DoraBuild.LogCategory, string.Create(CultureInfo.InvariantCulture, $"trim: item {step.Id}: {_trimBefore} -> {count} ({_trimOutcome}); check after: down by {_trimBefore - count}"));
                return Go(session, "kit");
            }

            if (now - _trimAt < ClearGoneSeconds)
            {
                return ScenarioStatus.Running;
            }

            if (count < _trimBefore)
            {
                _log.Warn(DoraBuild.LogCategory, string.Create(CultureInfo.InvariantCulture, $"trim: item {step.Id}: {_trimBefore} -> {count}, short of {target} ({_trimOutcome}): her pack is read again"));
                return Go(session, "kit");
            }

            if (_trimActs >= 2)
            {
                return Fail(string.Create(CultureInfo.InvariantCulture, $"trim: item {step.Id} still {count} after the trim and its one recovery ({_trimOutcome}): {step.Label}"));
            }

            _log.Warn(DoraBuild.LogCategory, string.Create(CultureInfo.InvariantCulture, $"trim: recovery: item {step.Id} still {count} {ClearGoneSeconds:0} s after the trim ({_trimOutcome}): sent once more"));
        }

        if (!state.Self.Inventory.Contains(step.Item) || !state.Objects.TryGet(step.Item, out var stack))
        {
            _log.Info(DoraBuild.LogCategory, string.Create(CultureInfo.InvariantCulture, $"trim: the stack 0x{step.Item:X8} is no longer in her pack: her pack is read again"));
            return Go(session, "kit");
        }

        if (Wardrobe.For(state).IsPinned(step.Item) || OrderKeeps.For(state).ReasonOf(step.Id) is not null)
        {
            return Fail(string.Create(CultureInfo.InvariantCulture, $"trim: a pin or a standing keep holds item {step.Id} (0x{step.Item:X8}): the build does not trim it, and her supply fit planned it trimmed"));
        }

        _trimActs++;
        _trimAt = now;
        var size = stack.Weenie.StackSize is { } st and > 0 ? st : 1;
        _pending = size <= step.Amount
            ? session.Actions.Drop(step.Item, ActionSource.Host)
            : session.Actions.SplitTo3D(step.Item, checked((int)step.Amount), ActionSource.Host);
        return ScenarioStatus.Running;
    }

    /// <summary>One item of the clear is done: her pack is read by the rules again before the next.</summary>
    private ScenarioStatus Cleared(IGameSessionView session)
    {
        _clearing = null;
        _clear = null;
        return Go(session, "kit");
    }

    private bool Settled(out ActionOutcome outcome)
    {
        if (_pending?.Outcome is { } o)
        {
            _pending = null;
            outcome = o;
            return true;
        }

        outcome = default;
        return false;
    }

    private ScenarioStatus Go(IGameSessionView session, string stage)
    {
        Stage = stage;
        _stageStart = session.Clock.Now;
        _wait.Reset();
        return ScenarioStatus.Running;
    }

    private uint _builtArriving;
    private uint _buildExpect; // the pack the last build asked for: the character's own guid for the main pack

    private ScenarioStatus Waiting(IGameSessionView session, string reason) =>
        _wait.Expired(session.Clock.Now, reason)
            ? Fail(string.Create(CultureInfo.InvariantCulture, $"still waiting after {SettleSeconds:0.#} s: {reason}"))
            : ScenarioStatus.Running;

    private ScenarioStatus Fail(string step, in ActionOutcome outcome) =>
        Fail(step + ": " + outcome.Kind + (outcome.Detail is null ? string.Empty : " (" + outcome.Detail + ")"));

    private ScenarioStatus Fail(string why)
    {
        Failure = "dora build: " + why + " (stage " + Stage + ")";
        _log.Error(DoraBuild.LogCategory, Failure);
        Stage = "failed";
        return ScenarioStatus.Failed;
    }
}
