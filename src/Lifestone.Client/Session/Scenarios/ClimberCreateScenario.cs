using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Dat;
using Lifestone.Net.Session;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// M6 item 0 a3a (D5, D6, D7): the climber's creation, <c>--scenario=climber-create --fresh-character</c> on the account <c>test</c>. It is <see cref="MageBuildScenario"/>'s fresh-character pattern (M4 D44, D45) without a build: the live Winnie is never entered; it is deleted
/// from the character list through the retail character delete, the list must show it pending, the new Winnie is created with <see cref="MageTemplate.ClimberCreationIntent"/> (the traditional mage's attributes, War Magic and Life Magic specialised (no Alchemy, D34), no Melee Defense, the credits of
/// <see cref="MageTemplate.PlanClimberCreation"/>), entered, checked against <see cref="MageTemplate.ClimberCheck"/> (level 1) and only then does the server mod's char purge remove the old copies of the name (<see cref="FreshPurge"/>: the purge only after the creation succeeded, until the
/// mod answers unknown-character, never another name). Nothing is granted and nobody is placed: the character stays where the server put it (the Training Academy's start) and logs off.
/// <para><b>On screen</b> (M6 onscreen start, owner ruling 2026-11-19: the whole run in one game window; <c>--login-check=climber-start</c>): with an <see cref="IClimberScreens"/> the same script acts through the retail screens instead of the Action API.
/// The game's own login brings the character list (no login is sent); the live copy is selected and deleted on the character screen (the typed word, the Please Wait dialog) and the list must show it pending, as here; the new copy is made
/// through character creation's pages set to <see cref="ClimberChargenPlan.From"/> (the same <see cref="MageTemplate.ClimberCreationIntent"/>) and Finish, and the client enters the world with it at once (retail's
/// <c>CPlayerSystem::LogOnCharacter</c>); then the same status, template check and purge, the same verdict line, and the character stays in the world (<see cref="Stage"/> <c>done</c>) for the journey that follows in the same session.</para>
/// <para><b>A climber a start keeps alive</b> (<see cref="JourneyPlan.KeepsLiving"/>) is deleted only when asked for (<see cref="ClimberStartKind.Recreate"/>): <see cref="ClimberStartRule"/> says when a start is refused. A resume
/// (<see cref="ClimberStartKind.Resume"/>) enters the living one, checks it, deletes and purges nothing, and reads what is left of its first journey (<see cref="Journey"/>).</para>
/// <para><b>Verdict</b> (<c>[climber] verdict ...</c>): <c>fresh=recreated|created|resumed purged=&lt;n&gt; granted=&lt;n&gt; template=ok|short level=&lt;n&gt;</c>. <c>granted</c> is the mod-verb tally (<see cref="ModVerbCounts.Granted"/>) since the session began, not a literal: the run asks for no item, no experience and no spell.</para>
/// </summary>
public sealed class ClimberCreateScenario : IScenario
{
    /// <summary>The scenario's token (<c>--scenario=climber-create</c>).</summary>
    public const string ScenarioName = "climber-create";

    /// <summary>The log category of the scenario's lines (<c>[climber] ...</c>).</summary>
    public const string LogCategory = "climber";

    /// <summary>How long any one wait (the list, the arrival, the model) may take, in seconds on the session clock.</summary>
    public const double WaitSeconds = 30;

    /// <summary>On screen: how long the game's own login may take to bring the character list, in seconds on the session clock (the throwaway check's <see cref="ThrowawayLegScenario.ListSeconds"/>).</summary>
    public const double ListSeconds = ThrowawayLegScenario.ListSeconds;

    private readonly IReadOnlyList<uint> _retailClasses;
    private readonly MageTemplate.ClimberCreationPlan _plan;
    private readonly ILogSink _log;
    private readonly FreshPurge _purge;
    private readonly double _arrivalSeconds;
    private readonly string? _orderLine;
    private ActionHandle? _pending;
    private ToolHandle<ToolStatus>? _status;
    private uint _oldGuid;
    private bool _decided;
    private bool _createTried;
    private string? _how;
    private TemplateCheck? _check;
    private readonly string _name;
    private readonly JourneyPlan _row;
    private readonly ClimberStartKind _start;
    private readonly CharacterPolicy _policy;
    private readonly IClimberScreens? _screens;
    private readonly ClimberChargenPlan? _chargen;
    private ScreenOp? _op;
    private int _level = -1;
    private ModVerbCounts _mark;
    private bool _marked;
    private ModVerbCounts _now;
    private double _stageStart;

    /// <summary>
    /// Every item the lists of a resumed character have named. The model lets go of an entry whose object does not come (<see cref="State.GameStateReducer.ObjectlessHeldSeconds"/>), also before the arrival is over, and a pack short of one
    /// would decide what is left of the journey wrongly.
    /// </summary>
    private readonly HashSet<uint> _named = [];

    /// <summary>The creation scenario.</summary>
    /// <param name="retailClasses"><see cref="HeadlessCharacter.RetailSkillClasses"/> of the dats.</param>
    /// <param name="plan">What the creation credits pay for (<see cref="PlanFromDats"/>).</param>
    /// <param name="log">Where the scenario logs.</param>
    /// <param name="climber">Which climber to create: the character the caller was asked for (its journey plan's, <see cref="JourneyPlans.ClimberAt"/>). A name with no row in <see cref="JourneyPlans.Climbers"/> is refused.</param>
    /// <param name="policy">How the character plays, from its settings file (<see cref="CharacterPolicy.Of"/>): the creation's attributes (<c>endurance_for_coordination</c>) and look.</param>
    /// <param name="arrivalSeconds">The limit on the arrival.</param>
    /// <param name="orderLine">M6 item 14 S3: the line that says which skill order the plan was made in and why (<see cref="MageTemplate.ClimberOrderLine"/>), logged once at the start; null: none is logged.</param>
    /// <param name="screens">M6 onscreen start: the retail screens the delete and the creation go through (the game window); null: the Action API (the headless host), as before.</param>
    /// <param name="start">What was asked: a start the climber's row or its settings file does not allow throws <see cref="ArgumentException"/> here, before anything is sent (<see cref="ClimberStartRule.Refusal"/>).</param>
    public ClimberCreateScenario(IReadOnlyList<uint> retailClasses, MageTemplate.ClimberCreationPlan plan, ILogSink log, string climber, CharacterPolicy policy, double arrivalSeconds = LoginScenario.DefaultArrivalSeconds, string? orderLine = null, IClimberScreens? screens = null, ClimberStartKind start = ClimberStartKind.Create)
    {
        _policy = policy ?? throw new ArgumentNullException(nameof(policy));
        _orderLine = orderLine;
        _retailClasses = retailClasses ?? throw new ArgumentNullException(nameof(retailClasses));
        _plan = plan ?? throw new ArgumentNullException(nameof(plan));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _arrivalSeconds = arrivalSeconds;
        _name = climber ?? throw new ArgumentNullException(nameof(climber));
        _row = JourneyPlans.ClimberByName(climber) ?? throw new ArgumentException($"{climber} is no climber a start makes ({string.Join(", ", JourneyPlans.Climbers.Select(p => p.Character))}): nothing is made or deleted", nameof(climber));
        _start = start;
        Journey = _row;
        if (ClimberStartRule.Refusal(_row, policy, start) is { } unasked)
        {
            throw new ArgumentException(unasked, nameof(start));
        }

        if (policy.Role.CreationRefusal(plan) is { } refusal)
        {
            throw new ArgumentException($"{climber} is not created: {refusal}", nameof(plan)); // before the delete of the one that stands
        }

        _purge = new FreshPurge(_name, log, LogCategory);
        _screens = screens;
        _chargen = screens is null ? null : ClimberChargenPlan.From(_name, retailClasses, plan, policy); // the screens are set to the very intent the Action API would send
    }

    /// <summary>
    /// The creation credits' plan read from the dats: the Aluvian heritage's skill credits and the SkillTable's trained and specialised costs through <c>CharGenData</c> (<c>ACCharGenData::GetSkillTrainedCost</c> and <c>GetSkillSpecializedCost</c>, 11.4186 0x005C26D0).
    /// </summary>
    /// <param name="dats">The opened dats.</param>
    /// <param name="buffBot">M6 item 14 S3: the buff bot's option (<c>--autopilot-buff-bot</c>, <see cref="Autopilot.AutopilotOptions.BuffBot"/>): the order the credits are planned in (<see cref="MageTemplate.ClimberOrder"/>).</param>
    public static MageTemplate.ClimberCreationPlan PlanFromDats(DatSet dats, bool buffBot) => PlanOf(CharacterRole.WarMage, dats, buffBot);

    /// <summary><see cref="PlanFromDats"/> for a role (<see cref="CharacterPolicy.Role"/>).</summary>
    /// <param name="role">What kind of climber is created.</param>
    /// <param name="dats">The opened dats.</param>
    /// <param name="buffBot">The buff bot's option.</param>
    public static MageTemplate.ClimberCreationPlan PlanOf(CharacterRole role, DatSet dats, bool buffBot)
    {
        ArgumentNullException.ThrowIfNull(dats);
        var charGen = CharGenData.Load(dats);
        var skills = SkillTableData.Load(dats);
        var heritage = charGen.GetHeritage(HeadlessCharacter.Heritage);
        return MageTemplate.PlanCreation(
            role,
            (int)heritage.SkillCredits,
            id => charGen.GetSkillTrainedCost(id, HeadlessCharacter.Heritage, skills),
            id => charGen.GetSkillSpecializedCost(id, HeadlessCharacter.Heritage, skills),
            buffBot);
    }

    /// <inheritdoc/>
    public string Name => ScenarioName;

    /// <inheritdoc/>
    public string Stage { get; private set; } = "start";

    /// <inheritdoc/>
    public string? Failure { get; private set; }

    /// <inheritdoc/>
    public double? WhereMaxMetres => null;

    /// <inheritdoc/>
    public long Unmatched => 0;

    /// <summary>The creation plan the run uses.</summary>
    public MageTemplate.ClimberCreationPlan Plan => _plan;

    /// <summary>True when the delete and the creation go through the retail screens (the game window), not the Action API.</summary>
    public bool OnScreen => _screens is not null;

    /// <summary>What the character-creation pages are set to (on screen), or null for the Action API's path.</summary>
    public ClimberChargenPlan? Chargen => _chargen;

    /// <summary>The climber this run creates.</summary>
    public string Climber => _name;

    /// <summary>The first journey that follows: the climber's plan, or what is left of it once a resume has read where the character stands.</summary>
    public JourneyPlan Journey { get; private set; }

    /// <summary>True once the template check passed (the verdict's <c>template=ok</c>).</summary>
    public bool TemplateOk => _check is { AllMet: true };

    /// <summary>The template check after the arrival, or null before it.</summary>
    public TemplateCheck? Check => _check;

    /// <summary>How many old copies were purged.</summary>
    public int Purged => _purge.Purged;

    /// <summary>The mod-verb grants since the session began (the verdict's <c>granted=</c>: the counter's tally, never a literal).</summary>
    public int Granted => (_now.Since(_mark)).Granted;

    /// <summary><c>fresh=recreated|created|resumed purged=&lt;n&gt; granted=&lt;n&gt; template=ok|short level=&lt;n&gt;</c> (and <c>template_short=</c> when short).</summary>
    public string VerdictFields()
    {
        var template = _check is { AllMet: true } ? "template=ok" : "template=short" + (_check is null ? " template_short=not_entered" : " template_short=" + MageBuildScenario.ShortField(_check));
        return string.Create(CultureInfo.InvariantCulture, $"fresh={_how ?? "none"} purged={_purge.Purged} granted={Granted} {template} level={_level}");
    }

    /// <inheritdoc/>
    public ScenarioStatus Step(IGameSessionView session, double now)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (Failure is not null)
        {
            return ScenarioStatus.Failed;
        }

        if (Stage == "done")
        {
            return ScenarioStatus.Succeeded;
        }

        if (!_marked)
        {
            _marked = true;
            _mark = session.Tools.Verbs.Counts;
            if (_orderLine is not null)
            {
                _log.Info(LogCategory, _orderLine);
            }

            foreach (var line in _plan.LoudLines)
            {
                _log.Warn(LogCategory, line);
            }

            _log.Info(LogCategory, "creation credits: " + string.Join(", ", _plan.Paid.Select(p => $"{MageTemplate.SkillName(p.Skill)} {(p.Class == HeadlessCharacter.SpecializedSkill ? "specialised" : "trained")} {p.Cost}")) + string.Create(CultureInfo.InvariantCulture, $"; {_plan.Spent} of {_plan.Credits} spent, {_plan.Left} left"));
        }

        _now = session.Tools.Verbs.Counts;
        if (_start == ClimberStartKind.Resume)
        {
            var inventory = session.State.Self.Inventory;
            _named.UnionWith(inventory.Carried.Select(e => e.Guid));
            _named.UnionWith(inventory.Equipped.Select(e => e.Guid));
        }

        _op?.Advance(session.Clock.Now);
        var actions = session.Actions;
        switch (Stage)
        {
            case "start":
                if (_screens is not null)
                {
                    _log.Info(LogCategory, "on screen: the character list comes by the game's own login; " + (_start == ClimberStartKind.Resume ? "the living character is entered from it" : "the delete and the creation go through the retail screens"));
                    return Go(session, "list"); // the game's session host logs in by itself
                }

                _pending = actions.Login(ActionSource.Host);
                return Go(session, "login");

            case "list":
                return OnList(session);

            case "screen-select":
                return AfterOp(session, "selecting the live " + _name + " on the character list", () =>
                {
                    _op = _screens!.DeleteSelected();
                    return Go(session, "screen-delete");
                });

            case "screen-delete":
                return AfterOp(session, "deleting the live " + _name + " through the character screen", () => Go(session, "recreate-verify"));

            case "screen-chargen":
                return AfterOp(session, "setting character creation's pages to the climber's template", () =>
                {
                    _op = _screens!.Finish(_name);
                    return Go(session, "screen-finish");
                });

            case "screen-finish":
                return AfterFinish(session);

            case "screen-entering":
                if (session.State.Phase is SessionPhase.EnteringWorld or SessionPhase.InWorld)
                {
                    return Go(session, "arriving");
                }

                return Waiting(session, "the client has not begun entering the world with the character just created (phase " + session.State.Phase + ")");

            case "login":
                if (Settled(out var login))
                {
                    return login.Kind == ActionOutcomeKind.Confirmed ? Go(session, "choosing") : Fail(session, "login", login);
                }

                break;

            case "choosing":
                return Choose(session);

            case "recreate-delete":
                if (Settled(out var deleted))
                {
                    return deleted.Kind == ActionOutcomeKind.Confirmed ? Go(session, "recreate-verify") : Fail(session, "fresh-character: deleting the old character through the client's retail character delete", deleted);
                }

                break;

            case "recreate-verify":
                foreach (var listed in session.State.Characters.Entries)
                {
                    if (listed.Guid == _oldGuid && listed.PendingDeletion)
                    {
                        _how = "recreated";
                        _log.Warn(LogCategory, "fresh=recreated: the old " + _name + " is listed as pending deletion (restorable until the new copy has been created and checked); creating the climber");
                        return Go(session, "choosing");
                    }
                }

                return Waiting(session, "the server has not listed the old character as pending deletion");

            case "creating":
                if (Settled(out var created))
                {
                    if (created.Kind != ActionOutcomeKind.Confirmed)
                    {
                        return Fail(session, "creating the character", created);
                    }

                    _log.Info(LogCategory, "created " + _name);
                    return Go(session, "choosing");
                }

                break;

            case "entering":
                if (Settled(out var entered))
                {
                    return entered.Kind == ActionOutcomeKind.Confirmed ? Go(session, "arriving") : Fail(session, "entering the world", entered);
                }

                break;

            case "arriving":
                if (session.State.Self.Travel == SelfTravel.Present)
                {
                    _status = session.Tools.Status(ActionSource.Host);
                    _pending = _status;
                    return Go(session, "status");
                }

                if (session.Clock.Now - _stageStart > _arrivalSeconds)
                {
                    return Fail(session, string.Create(CultureInfo.InvariantCulture, $"arriving: the player was not unhidden within {_arrivalSeconds:0.#} s (travel {session.State.Self.Travel})"));
                }

                break;

            case "status":
                if (Settled(out var status))
                {
                    if (status.Kind != ActionOutcomeKind.Confirmed || _status?.Result is not { } reported)
                    {
                        return Fail(session, "asking the server mod for its status", status);
                    }

                    if (!string.Equals(reported.Access, PlayerTools.PlayerAccess, StringComparison.Ordinal))
                    {
                        return Fail(session, $"status: the account's access level is {reported.Access}, above {PlayerTools.PlayerAccess} (owner decision D11)");
                    }

                    if (_start != ClimberStartKind.Resume && !reported.Verbs.Contains(FreshPurge.RequiredVerb, StringComparer.Ordinal)) // a resume purges nothing
                    {
                        return Fail(session, $"status: the server mod does not report the '{FreshPurge.RequiredVerb}' verb the fresh character's purge uses (a stale mod: server setup -ModOnly)");
                    }

                    return Go(session, "checking");
                }

                break;

            case "checking":
                return Checking(session);

            case "resuming":
                return Resuming(session);

            case "oath":
                return _oath.Ready(session, _log) ? Finished(session) : ScenarioStatus.Running;

            case "purging":
                return Purging(session);

            case "logging-off":
                if (Settled(out var loggedOff))
                {
                    if (loggedOff.Kind != ActionOutcomeKind.Confirmed)
                    {
                        return Fail(session, "logging off", loggedOff);
                    }

                    _pending = actions.Quit(ActionSource.Host);
                    return Go(session, "quitting");
                }

                break;

            case "quitting":
                if (Settled(out var quit))
                {
                    if (quit.Kind != ActionOutcomeKind.Sent)
                    {
                        return Fail(session, "quitting", quit);
                    }

                    _log.Info(LogCategory, "verdict " + VerdictFields());
                    Stage = "done";
                    return ScenarioStatus.Succeeded;
                }

                break;

            default:
                return Fail(session, $"TODO(state): unknown climber-create stage '{Stage}'");
        }

        return ScenarioStatus.Running;
    }

    private ScenarioStatus Choose(IGameSessionView session)
    {
        var characters = session.State.Characters;
        foreach (var c in characters.Entries)
        {
            if (!string.Equals(c.Name, _name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (c.PendingDeletion)
            {
                continue; // a pending row of the name is an old copy; the new copy purges it
            }

            if (!_decided)
            {
                if (ClimberStartRule.RefusalAtTheList(_row, lives: true, _start) is { } keeps)
                {
                    return Fail(session, keeps);
                }

                if (_start == ClimberStartKind.Resume)
                {
                    _decided = true;
                    _how = "resumed";
                    _log.Info(LogCategory, "resume: entering the living " + _name + "; nothing is deleted or made");
                    session.Actions.SelectCharacter(c.Guid, ActionSource.Host);
                    _pending = session.Actions.EnterWorld(c.Guid, ActionSource.Host);
                    return Go(session, "entering");
                }

                if (NoFreeSlot(characters) is { } none)
                {
                    return Fail(session, $"{none}, and a deleted copy keeps its slot until the server drops it: the living {_name} is not deleted, since no new one could be made");
                }

                // M4 D44: the live copy is never entered. It is deleted through the retail delete and the new copy purges it once created and checked (D45).
                _decided = true;
                _oldGuid = c.Guid;
                _log.Warn(LogCategory, "fresh-character: deleting the live " + _name + " from the character list through the retail character delete (it is not entered); the new copy purges it after the creation");
                if (_screens is not null)
                {
                    _op = _screens.SelectCharacter(_name);
                    return Go(session, "screen-select");
                }

                _pending = session.Actions.DeleteCharacter(c.Guid, ActionSource.Host);
                return Go(session, "recreate-delete");
            }

            _log.Info(LogCategory, "entering the character just created " + _name);
            _pending = session.Actions.EnterWorld(c.Guid, ActionSource.Host);
            return Go(session, "entering");
        }

        if (!_decided && ClimberStartRule.RefusalAtTheList(_row, lives: false, _start) is { } nobody)
        {
            return Fail(session, nobody);
        }

        if (_createTried)
        {
            return Fail(session, "choosing: the character the server confirmed is not in the character list");
        }

        if (NoFreeSlot(characters) is { } full)
        {
            return Fail(session, $"{full}, so {_name} was not created; no other character is touched");
        }

        _createTried = true;
        if (!_decided)
        {
            _decided = true;
            _how = "created"; // no live copy was listed, so there is nothing to delete
        }

        if (_screens is not null)
        {
            _log.Info(LogCategory, "absent; creating " + _name + " through character creation's pages, set to the climber's creation intent");
            _op = _screens.OpenCharGenAs(_chargen!);
            return Go(session, "screen-chargen");
        }

        _log.Info(LogCategory, "absent; creating " + _name + " with the climber's creation intent");
        _pending = session.Actions.CreateCharacter(MageTemplate.ClimberCreationIntent(_name, _retailClasses, _plan, _policy), ActionSource.Host);
        return Go(session, "creating");
    }

    /// <summary>Said when the account can take no new character, else null. The server's list counts a copy that is pending deletion (ACE <c>GameMessageCharacterList</c>).</summary>
    private static string? NoFreeSlot(CharacterListState characters) => characters.SlotCount > 0 && characters.Entries.Count >= characters.SlotCount
        ? string.Create(CultureInfo.InvariantCulture, $"choosing: the account has no free character slot ({characters.Entries.Count} of {characters.SlotCount} used)")
        : null;

    private ScenarioStatus Checking(IGameSessionView session)
    {
        var self = session.State.Self;
        if (!self.Qualities.IsKnown || self.Name is null)
        {
            return Waiting(session, "the player description has not arrived");
        }

        if (!string.Equals(self.Name, _name, StringComparison.OrdinalIgnoreCase))
        {
            return Fail(session, "the entered character is not " + _name + ": nothing is sent for it");
        }

        var resumed = _start == ClimberStartKind.Resume;
        _level = self.Qualities.Level;
        _check = MageTemplate.ClimberCheck(_policy, self.Qualities, _plan, resumed);
        _log.Info(LogCategory, "template check: " + _check.Summary);
        if (!_check.AllMet)
        {
            // The purge comes only after the creation succeeded: a short creation leaves the old copy restorable.
            return Fail(session, "template " + _check.Summary + (resumed ? $". -Resume is for a run that was cut short before the level up job began: -SkipCreate goes on with {_name}" : string.Empty));
        }

        return Go(session, resumed ? "resuming" : "purging");
    }

    /// <summary>A resume, before anything is done: what is left of the first journey, read from where the character stands and what it holds once every object its lists have named is there.</summary>
    private ScenarioStatus Resuming(IGameSessionView session)
    {
        var missing = _named.Count(g => !session.State.Objects.Contains(g));
        if (missing > 0)
        {
            return Waiting(session, string.Create(CultureInfo.InvariantCulture, $"{missing} of the objects {_name} holds have not arrived"));
        }

        if (!session.State.Self.Inventory.ListsComplete)
        {
            return Fail(session, $"resume: the list of what {_name} holds could not be read, so what is left of the first journey is not known");
        }

        var resume = JourneyResume.Of(_row, ResumeState.Of(session.State));
        foreach (var line in resume.Lines)
        {
            _log.Info(LogCategory, line);
        }

        if (resume.Left is not { } left)
        {
            return Fail(session, resume.Refusal!);
        }

        Journey = left;
        return Finished(session);
    }

    private ScenarioStatus Purging(IGameSessionView session)
    {
        switch (_purge.Poll(session, out var failure))
        {
            case FreshPurgeProgress.Asking:
                return ScenarioStatus.Running;
            case FreshPurgeProgress.Failed:
                if (_purge.RefusedAsOwnCharacter && (_how == "created" || _row.KeepsLiving))
                {
                    // A run that deleted nothing has no old copy to clear. A climber a start keeps alive is made again only when asked, so its old copies do not pile up, and the server clears each by itself:
                    // CharacterHandler.CharacterDelete (ACE) stamps the copy with now plus char_delete_time, and Session.CheckCharactersForDeletion drops it at the account's first log in or log off after that.
                    // The re-create of any other climber needs the mod that lists its name, and fails here without it.
                    _log.Warn(LogCategory, "purge: the installed mod answered own-character, so it does not list " + _name + " as re-created; " + (_how == "created"
                        ? "this run deleted nothing, so there is nothing to purge" + (_row.KeepsLiving ? string.Empty : ". Re-creating this character will need the mod updated")
                        : "the old copy stays pending deletion and holds a character slot until the server drops it by itself (its char_delete_time)"));
                    return Finished(session);
                }

                return Fail(session, failure!);
            default:
                if (_how == "recreated" && _purge.Purged == 0)
                {
                    return Fail(session, "purge: the old copy was not purged (the mod answered unknown-character for the first ask, though the retail delete left the old " + _name + " pending deletion)");
                }

                return Finished(session);
        }
    }

    /// <summary>The creation is done: the Action API's run logs off and quits; the on-screen run stays in the world (the journey follows in the same session) and says its verdict now.</summary>
    private readonly WrenOath _oath = new();

    private ScenarioStatus Finished(IGameSessionView session)
    {
        if (_name == "Qwinnie" && WrenOffice.Enabled && Stage != "oath")
            return Go(session, "oath");

        if (_screens is null)
        {
            _pending = session.Actions.LogOff(ActionSource.Host);
            return Go(session, "logging-off");
        }

        _now = session.Tools.Verbs.Counts;
        _log.Info(LogCategory, "verdict " + VerdictFields());
        Stage = "done";
        return ScenarioStatus.Succeeded;
    }

    /// <summary>On screen: the character list has come (the game's own login) with its data check complete.</summary>
    private ScenarioStatus OnList(IGameSessionView session)
    {
        var state = session.State;
        if (state.Phase == SessionPhase.Failed)
        {
            return Fail(session, "the character list: the connection failed (" + (state.FailureMessage ?? "no reason given") + ")");
        }

        if (state.Phase != SessionPhase.CharacterSelect)
        {
            return session.Clock.Now - _stageStart > ListSeconds
                ? Fail(session, string.Create(CultureInfo.InvariantCulture, $"the character list did not come within {ListSeconds:0} s (phase {state.Phase}, data check {state.DataCheck})"))
                : ScenarioStatus.Running;
        }

        if (state.DataCheck != DataCheckState.Complete)
        {
            return Fail(session, "the character list came without a completed data check (" + state.DataCheck + ")");
        }

        _log.Info(LogCategory, "on screen: the character list: " + string.Join(", ", state.Characters.Entries.Select(c => c.Name + (c.PendingDeletion ? " (pending deletion)" : string.Empty))));
        return Go(session, "choosing");
    }

    /// <summary>On screen: the operation running now, polled; when it is done well, <paramref name="next"/> runs; a failed one fails the run by name.</summary>
    private ScenarioStatus AfterOp(IGameSessionView session, string what, Func<ScenarioStatus> next)
    {
        if (_op is not { Done: true } op)
        {
            return ScenarioStatus.Running; // each operation has its own limits (ScreenFrameOp.Until)
        }

        _op = null;
        return op.Failure is { } failure ? Fail(session, what + ": " + failure) : next();
    }

    /// <summary>On screen: Finish's answer: null text is the server's acceptance (character creation closed and the client enters the world at once), a dialog's text is a refusal.</summary>
    private ScenarioStatus AfterFinish(IGameSessionView session)
    {
        if (_op is not { Done: true } op)
        {
            return ScenarioStatus.Running;
        }

        _op = null;
        if (op.Failure is { } failure)
        {
            return Fail(session, "finishing character creation with the name " + _name + ": " + failure);
        }

        if (op.Text is { } refusal)
        {
            return Fail(session, "finishing character creation: the server refused " + _name + "; the retail dialog said: " + refusal);
        }

        _log.Info(LogCategory, "created " + _name + " through character creation; the client enters the world with it at once");
        return Go(session, "screen-entering");
    }

    private ScenarioStatus Waiting(IGameSessionView session, string reason) =>
        session.Clock.Now - _stageStart > WaitSeconds ? Fail(session, string.Create(CultureInfo.InvariantCulture, $"{Stage}: still waiting after {WaitSeconds:0.#} s: {reason}")) : ScenarioStatus.Running;

    private bool Settled(out ActionOutcome outcome)
    {
        if (_pending is { Outcome: { } done })
        {
            _pending = null;
            outcome = done;
            return true;
        }

        outcome = default;
        return false;
    }

    private ScenarioStatus Go(IGameSessionView session, string stage)
    {
        Stage = stage;
        _stageStart = session.Clock.Now;
        return ScenarioStatus.Running;
    }

    private ScenarioStatus Fail(IGameSessionView session, string step, in ActionOutcome outcome) =>
        Fail(session, step + ": " + outcome.Kind + (outcome.Code == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" (code 0x{outcome.Code:X})")) + (outcome.Detail is null ? string.Empty : ": " + outcome.Detail));

    private ScenarioStatus Fail(IGameSessionView session, string why)
    {
        _now = session.Tools.Verbs.Counts;
        Failure = why;
        _log.Error(LogCategory, why);
        _log.Info(LogCategory, "verdict " + VerdictFields());
        return ScenarioStatus.Failed;
    }
}
