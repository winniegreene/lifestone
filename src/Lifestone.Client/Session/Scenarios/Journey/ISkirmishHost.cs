using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.Magic;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The host supplies the objective, observations, movement, retreat and logging. The skirmish
/// uses the shared combat policy to choose spells and the session's cast tracker to send them.
/// </summary>
internal interface ISkirmishHost
{
    // ------------------------------------------------------------------ where it runs and logs

    /// <summary>The session the host plays in.</summary>
    IGameSessionView Session { get; }

    /// <summary>The journey's context (the spell table, the dats' readers).</summary>
    JourneyContext Context { get; }

    /// <summary>The host's attack watch (the hits for the dance under fire and the line's tally), or null when none runs.</summary>
    AttackWatch? Watch { get; }

    /// <summary>The bestiary's read of a creature kind for the host (named once a kind it does not hold).</summary>
    LegKindRead Kinds { get; }

    /// <summary>
    /// Optional account name for component formulas. Otherwise the skirmish uses the journey's
    /// formula account. Without either, only a focus permits a reliable component check.
    /// </summary>
    string? AccountName => null;

    /// <summary>
    /// The host's shot ledger, which the skirmish's checks and counts use too, so one cast is booked once on the leg; null (the travel leg's and the harm-heal station's): the skirmish keeps its own.
    /// </summary>
    ShotLedger? Shots => null;

    /// <summary>Writes one line to the host's log.</summary>
    /// <param name="text">The line.</param>
    void Log(string text);

    /// <summary>The seconds so far in which the host was held and not stepped (<see cref="IStationHeld"/>). They are no attacker's.</summary>
    double HeldSeconds => 0;

    // ------------------------------------------------------------------ the host's hands

    /// <summary>Waits until <paramref name="done"/> holds or <paramref name="max"/> seconds passed (the host's clock, held seconds excluded).</summary>
    /// <param name="done">The end test.</param>
    /// <param name="max">The bound in seconds.</param>
    IEnumerable<ActionHandle?> Until(Func<bool> done, double max);

    /// <summary>The first refusal code in the chat since <paramref name="mark"/>, or 0.</summary>
    /// <param name="mark">The chat mark.</param>
    uint RefusalSince(int mark);

    /// <summary>To the magic mode.</summary>
    IEnumerable<ActionHandle?> MagicNow();

    /// <summary>To the stance the character's role fights in (<see cref="RoleHands.FightMode"/>). The default is the magic mode.</summary>
    IEnumerable<ActionHandle?> FightStance() => MagicNow();

    /// <summary>To peace.</summary>
    IEnumerable<ActionHandle?> PeaceNow();

    /// <summary>A move of the fight in a player's words (<c>AutopilotPlain</c>), for a host that tells its moves (<see cref="IStationSays"/>). The default tells none.</summary>
    /// <param name="sentence">The sentence.</param>
    void Say(string sentence)
    {
    }

    /// <summary>Fails the host by name (throws).</summary>
    /// <param name="name">The failure's name.</param>
    /// <param name="detail">What was seen.</param>
    void Fail(string name, string detail);

    /// <summary>Where the client draws her, or null when unread.</summary>
    CellFrame? WhereSheStands();

    /// <summary>
    /// The step for a line (<c>Skirmish.Line.cs</c>): a walk on foot to <paramref name="spot"/> that never fails the host, stopped once <paramref name="maxSeconds"/> have passed; <paramref name="result"/> holds why it did not arrive, or
    /// null. The default: the host keeps its spot and does not walk.
    /// </summary>
    /// <param name="spot">The point with a clear line.</param>
    /// <param name="why">The walk in words (logged).</param>
    /// <param name="maxSeconds">The walk's bound.</param>
    /// <param name="result">Why the walk did not arrive.</param>
    /// <param name="doneWhen">Read each frame of the walk: true ends it there, as arrived (the approach for a line stops once her bolt has one).</param>
    IEnumerable<ActionHandle?> StepForLine(CellFrame spot, string why, double maxSeconds, LineStepResult result, Func<bool>? doneWhen = null)
    {
        result.Failure = "this host keeps its spot: it does not walk for a line";
        return [];
    }

    // ------------------------------------------------------------------ which creatures it fights and leaves

    /// <summary>The nearest attacker to fight now (the ones the host leaves skipped), false when none.</summary>
    /// <param name="guid">Its guid.</param>
    /// <param name="name">Its name.</param>
    /// <param name="metres">Its distance.</param>
    bool NextAttacker(out uint guid, out string name, out double metres);

    // Additional creatures attacking now. The job's own target remains available as a fallback.
    void GatherAttackers(List<Threat.ThreatStander> into) => into.Clear();

    /// <summary>The skirmish leaves <paramref name="guid"/>: for good (<paramref name="forRange"/> false) or until it attacks her again from within <paramref name="reach"/>.</summary>
    /// <param name="guid">The creature.</param>
    /// <param name="name">Its name.</param>
    /// <param name="forRange">True when left for standing beyond her reach.</param>
    /// <param name="why">Why, in words.</param>
    /// <param name="reach">Her reach it is fought again from.</param>
    void Leave(uint guid, string name, bool forRange, string why, double reach);

    /// <summary>Why the host stops for the creature, for the sentence the player reads (<see cref="Autopilot.AutopilotPlain.StopsToFight"/>).</summary>
    Autopilot.FightCause StopsFor(uint guid) => Autopilot.FightCause.Attacked;

    /// <summary>The words the target line carries when the target changes (the host publishes its health where it does).</summary>
    /// <param name="guid">The target.</param>
    /// <param name="name">Its name.</param>
    string NewTarget(uint guid, string name);

    /// <summary>The last attack heard on her, in words.</summary>
    string LastAttackWord();

    /// <summary>Why the skirmish ends, in words: what is still on her and why none is fought now.</summary>
    /// <param name="onTheRun">True when the run past named the set at its start.</param>
    string EndWhy(bool onTheRun);

    // ------------------------------------------------------------------ the run past

    /// <summary>True when the run past named the set to fight (the skirmish then asks <see cref="RunPastAgain"/> when the set is spent).</summary>
    bool OnTheRun { get; }

    /// <summary>The run past judged again where she stands: the words of the first she must fight, or null when none.</summary>
    string? RunPastAgain();

    // ------------------------------------------------------------------ when a retreat is due

    /// <summary>True when a retreat is due.</summary>
    bool RetreatIsDue { get; }

    /// <summary>Sets the retreat due.</summary>
    /// <param name="why">Its reason's token.</param>
    /// <param name="detail">What was seen.</param>
    void RetreatDue(string why, string detail);

    /// <summary>Why a way home begun now would not be over before the character's health is (<see cref="JourneyFacts.WayHomeShort"/>), or null. Then the fight-back's bound begins no retreat: the fight goes on.</summary>
    string? WayHomeShort() => Context.Facts.WayHomeShort?.Invoke(Session);

    /// <summary>A cell the walk may not enter: one of the dungeon ground it lies in.</summary>
    bool MayNotEnter(uint cell) => JourneyGrounds.DungeonOf(cell, Context.Dungeon)?.IsNoGo(cell) == true;

    /// <summary>
    /// Asked when the fight-back is short of the mana for its cast at <paramref name="guid"/> and neither the dance under fire nor a spare drink makes it. No fight path leaves on a mana line (docs/autopilot-rules.md, "Staying
    /// alive"), so no host's retreat is set due for it. True: the host takes the creature back for its own wait for the mana (the quest steps' one rest where nothing attacks her, and the step's own kill), and the fight-back ends.
    /// False, the default: the skirmish leaves that creature and the host goes on; its health line and the survival layer decide any leave.
    /// </summary>
    /// <param name="guid">The creature.</param>
    /// <param name="spell">The cast her mana does not pay.</param>
    /// <param name="lacking">The shortfall in words.</param>
    /// <param name="order">The combat order to ask when the vitals change during a safe rest.</param>
    bool WaitsForMana(uint guid, SpellInfo spell, string lacking, FightScenario.RecoveryOrder order) => false;

    /// <summary>
    /// Asked before each fight-back pick on a walking fight-back: when her health is under the host's retreat line, the host sets the retreat due (<see cref="RetreatDue"/>, why <c>health</c>) and the words come back; else null.
    /// The default, a host that keeps no retreat line, never leaves on health.
    /// </summary>
    /// <param name="name">The attacker's name, for the retreat's words.</param>
    /// <param name="guid">The attacker.</param>
    string? LeaveDue(string? name, uint guid) => null;

    /// <summary>A cast, a kill or the dance's mana the host counts (the crossing's measure).</summary>
    /// <param name="what">Which.</param>
    /// <param name="netted">The mana a dance cast netted.</param>
    void Counted(SkirmishTally what, double netted = 0);

    /// <summary>Told when a creature the skirmish was fighting is found dead (the kill's guid and name), so a host that loots its kills can note it. Nothing by default: a travel leg takes no loot.</summary>
    /// <param name="guid">The creature.</param>
    /// <param name="name">Its name.</param>
    void Killed(uint guid, string name) { }

    /// <summary>The host's measure gives the way on up, in words, or null.</summary>
    string? GivesUp();

    /// <summary>Asked before each cast: the words that end the fight-back under way now (the travel leg's portal run, docs/session.md section 196.6), or null: it goes on. None by default.</summary>
    string? EndsTheFight() => null;

    /// <summary>Asked of a fight-back on a way out instead of <see cref="EndsTheFight"/>: why he breaks it off for the way home it stands in (<c>TravelLeg.RunHome</c>), or null: it goes on. None by default.</summary>
    string? GoesHomeNow() => null;
}

/// <summary>How a step for a line ended (<see cref="ISkirmishHost.StepForLine"/>).</summary>
internal sealed class LineStepResult
{
    /// <summary>A usable Harm spell can answer a blocked lane without waiting for it to clear.</summary>
    public bool CanHarm { get; init; }

    /// <summary>The creature the walk leads to, or 0 (<see cref="TravelRequest.Beside"/>).</summary>
    public uint Beside { get; init; }

    /// <summary>Why the walk did not arrive, or null when it did.</summary>
    public string? Failure { get; set; }
}

/// <summary>What a <see cref="Skirmish"/> hands its host to count (<see cref="ISkirmishHost.Counted"/>).</summary>
internal enum SkirmishTally
{
    /// <summary>A cast at an attacker.</summary>
    Cast,

    /// <summary>An attacker killed.</summary>
    Kill,

    /// <summary>A cast of the dance under fire, with the mana it netted.</summary>
    DanceCast,
}
