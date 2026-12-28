using System.Globalization;
using System.Text.RegularExpressions;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>The facts a move is described from, read by the scenario at the move.</summary>
/// <param name="State">The state entered.</param>
/// <param name="From">The state left.</param>
/// <param name="Kind">The station's kind (<see cref="StationKinds"/>), or null for a state with no station.</param>
/// <param name="Direction">The rung change's direction argument, or null.</param>
/// <param name="TripArgument">The logistics station's trip argument, or null.</param>
/// <param name="Retreating">True when the move is the way home of a retreat.</param>
/// <param name="UrgentRecall">True when the move is the urgent recall: a supply line is out.</param>
/// <param name="StopPending">True when a stop rule or a stop request is due.</param>
/// <param name="StopName">The stop's token once stopped, else null.</param>
/// <param name="Trip">The trip the trigger called or the station holds, or null.</param>
/// <param name="Ground">The hunting ground's name as the profile writes it.</param>
/// <param name="Destination">The name of the ground a rung change goes to, or null.</param>
/// <param name="InGround">True when she stands in the hunting ground.</param>
/// <param name="HuntedBefore">True when a fight began earlier in the story.</param>
/// <param name="LeftSinceHunt">True when she left the ground (a trip, a way home, a death) since the last fight began.</param>
/// <param name="SuppliesLeave">True when the retreat's way home left a quest's fight for the trip its supplies called.</param>
/// <param name="QuestName">The quest's name as its file writes it, or null outside a quest.</param>
/// <param name="Quest">Why the quest runs, as its caller said.</param>
/// <param name="Hunt">The ordered hunt this move belongs to (its way out, its fight, or its way back once over), or null.</param>
/// <param name="Fee">The buff bot's stop went for the fee's scarabs first (what it read), or null.</param>
/// <param name="Villa">The villa step this move runs: the villa station's step, or <see cref="VillaStep.WritFetch"/> for the quest that fetches its stone; null for any other move.</param>
/// <param name="VillaOrdered">True when that step runs for a villa order.</param>
/// <param name="Storage">The retrieve or discard order the villa's storage trip runs for, or null.</param>
/// <param name="Hold">The quest's hold while it runs (she hunts its dungeon before handing it in), or null.</param>
/// <param name="NoLull">True when that urgent recall leaves a fight-back that owed a trip and never got a lull.</param>
/// <param name="ErrandStock">The stock a trip buys before an errand's hunt, or null.</param>
/// <param name="RebuffDue">For the fight's rebuff: the buff lines that were under the re-buff margin, or null when not read at the move.</param>
/// <param name="RebuffMarginSeconds">That margin in seconds.</param>
/// <param name="HealthPercent">For the heal in place: her health in percent when the fight stopped for it, or null when not read at the move.</param>
/// <param name="TownSale">For the town stop's sale: what it sells, read at the move, or null.</param>
/// <param name="Errand">For an order's errand: what its items ask, read at the move, or null.</param>
/// <param name="NextStoneFromHome">True when the way home is for the villa's next stone fetch, which no way on from where she stands reaches.</param>
/// <param name="PortalRecall">True when the way out is Primary Portal Recall to the ground's portal.</param>
/// <param name="TiesPortal">True when the way out ties to the ground's portal on the way in.</param>
/// <param name="ErrandAfterHome">For the way home an errand called on the ground waits for: the quest in a player's words, or null.</param>
/// <param name="KillTripGoal">The configured kill count that called this trip, if any.</param>
/// <param name="LearnSchool">For a trip made for a school order: the school's name as the game shows it (<c>War Magic</c>), or null.</param>
/// <param name="OwnPassSkipped">True when the character's own buffs are passed over: its settings file turns them off.</param>
/// <param name="OwnPassWhy">Why his own pass is passed over for now (<see cref="AutopilotPlain.BuffsUnpaidWhy"/>), or null.</param>
/// <param name="Role">Whose moves these are, or null for the war mage's words.</param>
/// <param name="RebuffStronger">Of <paramref name="RebuffDue"/>, the lines that stand past the margin at a lower level than he casts now.</param>
/// <param name="ChestSet">For the Pathwarden's chest: the armour the role takes there, or null for the mage's robe.</param>
/// <param name="NoBank">True for a character that leaves nothing with the buff bot: its town stop only sells.</param>
/// <param name="TripFor">What a trip that a start makes is for, when the counters do not call it.</param>
public readonly record struct PlainFacts(
    AutopilotState State,
    AutopilotState From,
    string? Kind,
    string? Direction,
    string? TripArgument,
    bool Retreating,
    bool UrgentRecall,
    bool StopPending,
    string? StopName,
    TripOrder? Trip,
    string Ground,
    string? Destination,
    bool InGround,
    bool HuntedBefore = false,
    bool LeftSinceHunt = false,
    bool SuppliesLeave = false,
    string? QuestName = null,
    QuestReason Quest = default,
    PlainHunt? Hunt = null,
    FeeStopAsk? Fee = null,
    VillaStep? Villa = null,
    bool VillaOrdered = false,
    PlainStorage? Storage = null,
    QuestHoldNow? Hold = null,
    bool NoLull = false,
    PlainErrandStock? ErrandStock = null,
    int? RebuffDue = null,
    double RebuffMarginSeconds = 0,
    int? HealthPercent = null,
    PlainTownSale? TownSale = null,
    PlainErrand? Errand = null,
    bool NextStoneFromHome = false,
    bool PortalRecall = false,
    bool TiesPortal = false,
    string? ErrandAfterHome = null,
    string? LearnSchool = null,
    int? KillTripGoal = null,
    bool OwnPassSkipped = false,
    string? OwnPassWhy = null,
    CharacterRole? Role = null,
    int RebuffStronger = 0,
    ArmourSet? ChestSet = null,
    bool NoBank = false,
    PlainTripFor TripFor = PlainTripFor.Counters);

/// <summary>What a trip is for (<see cref="PlainFacts.TripFor"/>).</summary>
public enum PlainTripFor
{
    /// <summary>What the counters say.</summary>
    Counters,

    /// <summary>A caster: she holds too few.</summary>
    Caster,

    /// <summary>A focus she began with and has no more.</summary>
    Focus,
}

/// <summary>The town stop's sale as the HUD tells it, read from the live state at the move.</summary>
/// <param name="Town">The town.</param>
/// <param name="LoadPercent">Her load in percent of what she can carry.</param>
/// <param name="Burden">The burden of what she sells.</param>
public sealed record PlainTownSale(string Town, int LoadPercent, long Burden);

/// <summary>The stock she buys before an errand's long hunt, read from the live state at the move.</summary>
/// <param name="Ware">The supply's name.</param>
/// <param name="Buying">How many more she goes to buy.</param>
/// <param name="Item">The hunted item's name.</param>
/// <param name="Missing">How many of it she still needs.</param>
/// <param name="Kills">The kills the stock is sized for.</param>
public sealed record PlainErrandStock(string Ware, int Buying, string Item, int Missing, int Kills);

/// <summary>A retrieve or discard order as the HUD tells it, read from the live order at the move.</summary>
/// <param name="Discard">True for a discard, false for a retrieve.</param>
/// <param name="Count">The pieces it names.</param>
public sealed record PlainStorage(bool Discard, int Count);

/// <summary>What she does when one of a group too many for her at once is chasing her (<see cref="AutopilotPlain.ChasedByGroup"/>).</summary>
public enum ChasedMove
{
    /// <summary>She takes another way round the rest.</summary>
    GoesRound,

    /// <summary>No way goes round: she turns back.</summary>
    TurnsBack,

    /// <summary>She runs on.</summary>
    RunsOn,
}

/// <summary>Why an errand's quest runs: who called it.</summary>
public enum QuestPurpose
{
    /// <summary>No caller said; the HUD shows <see cref="AutopilotPlain.NotExplained"/>.</summary>
    None,

    /// <summary>A quest of her level band, run once on the climb.</summary>
    Ladder,

    /// <summary>A trophy she carries is turned in.</summary>
    Trophy,

    /// <summary>A kill task's talk: taking it, or handing it in.</summary>
    KillTask,

    /// <summary>A stone fetched for the villa's Writs of Refuge.</summary>
    VillaWrit,

    /// <summary>The owner's order.</summary>
    Order,

    /// <summary>The quest the run was told to start with.</summary>
    StartQuest,

    /// <summary>A quest she had to leave, taken up again.</summary>
    Resume,
}

/// <summary>Why an errand's quest runs, with the numbers its sentence names.</summary>
/// <param name="Purpose">Who called it.</param>
/// <param name="HandIn">For a kill task: true for the hand-in, false for taking the task.</param>
/// <param name="WritsHeld">For the villa: the Writs of Refuge held.</param>
/// <param name="WritsWanted">For the villa: the writs wanted.</param>
/// <param name="WritGoal">For the villa: what the writs are for (<c>purchase+rent</c>, <c>rent</c>, <c>next-rent</c>).</param>
/// <param name="BandFrom">For a ladder quest: the first level of its band.</param>
/// <param name="BandBefore">For a ladder quest: the level its band ends before.</param>
/// <param name="Early">For a ladder quest: taken one level under its band, before the walk out, because the quest's own levels admit her.</param>
/// <param name="AgainSeconds">For a ladder quest that comes again: the seconds from one time to the next, or null for one done once.</param>
/// <param name="GemSkill">For the gem that specializes a skill: the skill's name.</param>
/// <param name="GemCredits">For that gem: the skill credits it costs, which she has.</param>
public readonly record struct QuestReason(QuestPurpose Purpose, bool HandIn = false, int WritsHeld = 0, int WritsWanted = 0, string? WritGoal = null, int BandFrom = 0, int BandBefore = 0, bool Early = false, int? AgainSeconds = null, string? GemSkill = null, int GemCredits = 0)
{
    /// <summary>A reason that names its purpose only.</summary>
    /// <param name="purpose">Who called it.</param>
    public static implicit operator QuestReason(QuestPurpose purpose) => new(purpose);
}

/// <summary>An ordered hunt as the HUD tells it, read from the live lease at the move.</summary>
/// <param name="Ground">The ground's name as the profile writes it.</param>
/// <param name="Until">Its end in a player's words (<see cref="AutopilotPlain.HuntUntilWords"/>).</param>
/// <param name="Over">Why it is over, in a player's words (<see cref="AutopilotPlain.HuntOverWords"/>), or null while it runs.</param>
/// <param name="Chosen">True when the last rung read chose its ground: a move-on stop is the way out to it.</param>
public sealed record PlainHunt(string Ground, string Until, string? Over, bool Chosen)
{
    /// <summary>What the rating weighed when the hunt is her own switch (<see cref="Rating.RatedSwitch"/>), read from the live lease; null for an ordered hunt.</summary>
    public Rating.RatedSwitchFacts? Self { get; init; }
}

/// <summary>
/// The autopilot's moves in a player's words, for the HUD (docs/session.md section 212). No internal names reach the text: no state or station tokens, keys, ids or decision numbers.
/// <see cref="Jargon"/> is the check the tests run over every sentence.
/// </summary>
public static partial class AutopilotPlain
{
    /// <summary>The words a sentence says when no plain reason is written for a move yet (the scenario logs <c>TODO(hud-plain-why)</c> beside it).</summary>
    public const string NotExplained = "Not explained yet.";

    /// <summary>The why of a villa move whose step the HUD cannot name (the scenario logs <c>TODO(hud-plain-why)</c> beside it).</summary>
    public const string VillaUnnamed = "Storing and sorting what she owns.";

    /// <summary>The why of a move the owner ordered, the same as an ordered quest's.</summary>
    public const string Ordered = "You asked for it.";

    /// <summary>The panel's words while the hands of a role that swings are swapped for its own buffs, or null when no swap is going on.</summary>
    /// <param name="move">What the swap is doing.</param>
    /// <param name="hands">The weapon and the shield it moves (<see cref="Fighter.HandsAside.InWords"/>).</param>
    /// <param name="spent">True when they come back with buffs still due that the mana did not pay for.</param>
    /// <param name="cut">True when they come back because something can attack, with buffs still to cast.</param>
    /// <param name="uncast">True when they come back and no buff could be cast.</param>
    public static PlainNow? Hands(Fighter.HandsMove move, string hands, bool spent, bool cut, bool uncast = false) => move switch
    {
        Fighter.HandsMove.PuttingAway => new($"Putting away {hands}.", "Her buffs are due, and no spell can be cast with a weapon or a shield in hand.", $"Put away {hands} to cast her buffs."),
        Fighter.HandsMove.Aside => new("Casting her buffs.", $"She takes {hands} back once they are cast.", null),
        Fighter.HandsMove.TakingBack when uncast => new($"Taking back {hands}.", "No buff could be cast, so she goes on with the ones she has.", $"Took back {hands}: no buff could be cast."),
        Fighter.HandsMove.TakingBack when spent => new($"Taking back {hands}.", "Her mana is spent, so she goes on with the buffs it paid for.", $"Took back {hands}: her mana paid for some of her buffs, and she goes on with those."),
        Fighter.HandsMove.TakingBack when cut => new($"Taking back {hands}.", "Something can attack her here, so the rest of her buffs wait.", $"Took back {hands} with buffs still to cast: something could attack her."),
        Fighter.HandsMove.TakingBack => new($"Taking back {hands}.", "The casting is over.", $"Took back {hands}."),
        Fighter.HandsMove.TakingUp => new($"Taking up {hands}.", "She does not go on with an empty hand while her packs hold something for it.", $"Took up {hands}: one of her hands was empty."),
        _ => null,
    };

    /// <summary>The panel's words once a role that swings turned health into stamina.</summary>
    /// <param name="health">The health it took.</param>
    /// <param name="stamina">The stamina it gave.</param>
    /// <param name="healed">True when that health is healed again.</param>
    /// <param name="inFight">True when it was done with creatures on her.</param>
    public static PlainNow TurnedHealth(long health, long stamina, bool healed, bool inFight = false)
    {
        var did = string.Create(CultureInfo.InvariantCulture, $"Turned {health} health into {stamina} stamina{(healed ? ", then healed" : string.Empty)}.");
        return new PlainNow(did, inFight ? "Her stamina was gone, and with more of it she can win this fight." : "Her stamina was low, and this was quicker than a rest.", did);
    }

    /// <summary>The why of a hunt that goes on without the buffs a role that swings casts itself, for want of what the casting needs.</summary>
    /// <param name="noCaster">True when no wand is held, false when the packs have no room for the weapon and the shield.</param>
    public static string NoPassWhy(bool noCaster) => noCaster
        ? "She holds no wand, so she casts no buffs of her own until she has one."
        : "Her packs have no room for her weapon and her shield, so she casts no buffs of her own until they have.";

    /// <summary>The why of going on without a pass whose buffs are due.</summary>
    public const string BuffsUnpaidWhy = "Her mana does not pay for the buffs that are due, so she goes on with the ones she has.";

    /// <summary>The why of going on without a pass that has nothing to cast.</summary>
    public const string NoBuffDueWhy = "None of her buffs needs casting now.";

    /// <summary>The why of a hunt that goes on while the buffs of a role that swings are due.</summary>
    public const string BuffsWaitWhy = "Some of her buffs are off or running out. She casts them once nothing can attack her: it takes her weapon and shield out of her hands.";

    /// <summary>As <see cref="BuffsWaitWhy"/>, when each of them stands and he can cast it at a higher level.</summary>
    public const string StrongerBuffsWaitWhy = "She can cast some of her buffs at a higher level now. She does once nothing can attack her: it takes her weapon and shield out of her hands.";

    /// <summary>A move in a player's words.</summary>
    /// <param name="f">The move's facts.</param>
    public static PlainNow Describe(in PlainFacts f)
    {
        var ground = Place(f.Ground);
        if (f.State == AutopilotState.Stopped && f.Hunt is { } hunt && f.StopName?.StartsWith(AutopilotHostLogic.MoveOnReason, StringComparison.Ordinal) == true && (hunt.Over is not null || hunt.Chosen))
        {
            var at = Place(hunt.Ground);
            if (hunt.Self is { } self)
            {
                return hunt.Over is { } done
                    ? new($"Leaving {at}.", "Her own pick of this ground is over: " + done, $"Left {at}: {done}")
                    : new($"Moving to {at}.", SwitchWhy(self), SwitchStory(at, self));
            }

            return hunt.Over is { } over
                ? new($"Leaving {at}.", "Her ordered hunt is over: " + over, $"Ordered hunt in {at} over: {over}")
                : new($"Moving to {at}.", $"Ordered to hunt there until {hunt.Until}.", $"Ordered to hunt in {at} until {hunt.Until}.");
        }

        if (f.State == AutopilotState.Stopped)
        {
            var why = StopReason(f.StopName, f.Role is { HomeByCommand: true });
            return new("Stopped.", why, "Stopped: " + Lower(why));
        }

        if (f.Fee is { } fee)
        {
            var ware = Plural(fee.Ware);
            var town = Place(fee.Town);
            return new(
                $"Buying {ware} in {town}.",
                string.Create(CultureInfo.InvariantCulture, $"The buff bot charges one a visit, and she has {fee.Held:N0} left."),
                string.Create(CultureInfo.InvariantCulture, $"Went to {town} for {ware}: {fee.Held:N0} left to pay the buff bot."));
        }

        if (f.State == AutopilotState.KnownState)
        {
            return new("Getting her bearings.", "Checking where she is and what she carries.", null);
        }

        switch (f.Kind)
        {
            case StationKinds.DenFight when f.Hunt is { Over: null, Self: { } self }:
                return new($"Hunting in {ground}.", SwitchWhy(self), !f.HuntedBefore ? $"Started hunting in {ground}." : f.LeftSinceHunt ? $"Back in {ground}." : null);

            case StationKinds.DenFight when f.Hunt is { Over: null } ordered:
                return new($"Hunting in {ground}.", $"Ordered to hunt here until {ordered.Until}.", !f.HuntedBefore ? $"Started hunting in {ground}." : f.LeftSinceHunt ? $"Back in {ground}." : null);

            case StationKinds.DenFight:
                return !f.HuntedBefore ? new($"Hunting in {ground}.", "Earning experience.", $"Started hunting in {ground}.")
                    : f.LeftSinceHunt ? new($"Hunting in {ground}.", "Earning experience.", $"Back in {ground}.")
                    : new($"Hunting in {ground}.", "Earning experience.", null);

            case StationKinds.Logistics:
            {
                var why = f.LearnSchool is { } school ? $"Ordered to buy every {school} spell she does not know yet."
                    : f.KillTripGoal is { } goal ? string.Create(CultureInfo.InvariantCulture, $"She reached the town trip goal of {goal:N0} {(goal == 1 ? "kill" : "kills")}.")
                    : f.TripFor == PlainTripFor.Caster ? "To buy a wand, orb or staff to cast with."
                    : f.TripFor == PlainTripFor.Focus ? "To replace a lost spell focus."
                    : TripReason(f.Trip, f.TripArgument, f.ErrandStock);
                return new("On a trip to town.", why, (f.InGround ? $"Left {ground}: " : "Trip to town: ") + Lower(why));
            }

            case StationKinds.TownSale when f.TownSale is { } sale:
                return new(
                    $"Selling loot in {Place(sale.Town)}.",
                    string.Create(CultureInfo.InvariantCulture, $"Her load is {sale.LoadPercent}%. Selling this loot would free {sale.Burden:N0} burden."),
                    string.Create(CultureInfo.InvariantCulture, $"Stopped to sell in {Place(sale.Town)} at {sale.LoadPercent}% load."));

            case StationKinds.TownSale:
                return new("Selling loot in town.", "She is in town, so she sells her loot before she heads out.", "Stopped to sell loot before heading out.");

            case StationKinds.BuyTrip:
                return new("Buying supplies.", "She needs a supply only one shop sells.", "Went to buy a rare supply.");

            case StationKinds.DenTravel when f.Hunt is { Over: null, Self: { } self } && f.From != AutopilotState.Trip:
                return new($"Travelling to {ground}.", SwitchWhy(self), SwitchStory(ground, self));

            case StationKinds.DenTravel when f.Hunt is { Over: null } ordered && f.From != AutopilotState.Trip:
                return new($"Travelling to {ground}.", $"Ordered to hunt there until {ordered.Until}.", $"Ordered to hunt in {ground} until {ordered.Until}.");

            case StationKinds.DenTravel when f.PortalRecall:
                return new(
                    $"Recalling to {ground}.",
                    f.From == AutopilotState.Trip ? "Supplies done; her portal tie takes her straight back." : "Her portal tie takes her straight there.",
                    $"Started recalling to {ground} by her portal tie.");

            case StationKinds.DenTravel:
                return new(
                    $"Travelling to {ground}.",
                    f.From == AutopilotState.Trip ? "Supplies done; back to hunting." : "To hunt there.",
                    f.From == AutopilotState.Trip ? $"Heading back to {ground}." : $"Heading to {ground}.");

            case StationKinds.RecallHome:
            case StationKinds.RungChange when !string.Equals(f.Direction, "out", StringComparison.Ordinal):
            {
                var why = HomeReason(f);
                return new(f.Role is { HomeByCommand: true } && f.Kind == StationKinds.RecallHome ? "Heading home by the lifestone command." : "Heading home.", why, (f.InGround ? $"Left {ground}: " : "Went home: ") + Lower(why));
            }

            case StationKinds.RungChange when f.Hunt is { Over: null, Self: { } self } picked:
            {
                var to = Place(picked.Ground);
                return new($"Moving to {to}.", SwitchWhy(self), SwitchStory(to, self));
            }

            case StationKinds.RungChange when f.Hunt is { Over: null } ordered:
            {
                var to = Place(ordered.Ground);
                return new($"Moving to {to}.", $"Ordered to hunt there until {ordered.Until}.", $"Ordered to hunt in {to} until {ordered.Until}.");
            }

            case StationKinds.RungChange when f.TiesPortal:
            {
                var to = Place(f.Destination ?? f.Ground);
                return new($"Moving to {to}.", "She ties to its portal on the way in, so after town she can recall straight back.", $"Moving on to {to}; tying to its portal on the way in.");
            }

            case StationKinds.RungChange:
            {
                var to = Place(f.Destination ?? f.Ground);
                return new($"Moving to {to}.", "A better hunting ground for her level.", $"Moving on to {to}.");
            }

            case StationKinds.Buff when f.OwnPassSkipped:
                return new("Going on without casting buffs.", "Casting this character's own buffs is turned off.", "Cast no buffs: they are turned off for this character.");

            case StationKinds.Buff when f.OwnPassWhy is { } goesOn:
                return new("Going on without casting buffs.", goesOn, null);

            case StationKinds.Buff when f.Role is { CastsInTheField: false }:
                return new("Seeing to her buffs.", f.State == AutopilotState.Upkeep ? OwnRebuffWhy(f.RebuffDue, f.RebuffStronger, f.RebuffMarginSeconds)
                    : f.InGround ? "Getting ready to resume the hunt." : "Getting ready to leave for the hunt.", null); // the story tells it once his hands move (Hands)

            case StationKinds.Buff:
                return f.State == AutopilotState.Upkeep
                    ? new("Recasting her buffs.", f.RebuffDue is > 0 and var due ? RebuffWhy(due, f.RebuffMarginSeconds) : "Some were about to wear off.", "Started refreshing her buffs.")
                    : new("Casting her buffs.", f.InGround ? "Getting ready to resume the hunt." : "Getting ready to leave for the hunt.", "Started casting her buffs.");

            case StationKinds.BuffBot:
                return new("Getting buffs from the buff bot.", "To renew her buffs before she leaves town.", "Went to the buff bot.");

            case StationKinds.HarmHeal:
                return new("Healing up.", f.HealthPercent is { } health ? HealthFellTo(health) : "Her health was low.", "Stopped to heal.");

            case StationKinds.Bind:
                return new("Binding to the lifestone.", "So she comes back here if she dies.", "Started binding to the lifestone.");

            case StationKinds.Death:
                return new("Recovering from a death.", "She died and is getting back on her feet.", f.InGround ? $"Died in {ground}." : "Died.");

            case StationKinds.Quest when f.Hold is { } hold:
                return QuestHoldWords(hold);

            case StationKinds.Quest when f.Errand is { } errand:
            {
                var asked = ErrandWords(errand);
                return new($"Doing what you asked: {asked}.", Ordered, $"Began what you asked: {asked}.");
            }

            case StationKinds.Quest:
            {
                var name = f.QuestName is null ? "an unnamed quest" : Place(f.QuestName);
                var why = QuestWhy(f.Quest);
                if (f is { Villa: VillaStep.WritFetch, VillaOrdered: true })
                {
                    return new($"On a quest: {name}.", ReferenceEquals(why, NotExplained) ? Ordered : $"{Ordered} {why}", $"Ordered to fetch a stone for the villa: {name}.");
                }

                return new($"On a quest: {name}.", why, ReferenceEquals(why, NotExplained) ? $"Started the quest {name}." : $"Quest: {name}. {why}");
            }

            case StationKinds.Pathwarden:
                return new("Opening the Pathwarden's chest.", f.ChestSet is { } set ? $"It holds her first armour: {Joined([.. set.Pieces.Select(p => p.Name.Replace("Pathwarden ", string.Empty, StringComparison.Ordinal))])}." : "It holds a robe, gloves and boots for a new character.", "Went to collect the Pathwarden's gear.");

            case StationKinds.Academy:
                return new("Doing the Academy's training.", "The training quest for a new character.", "Started the Academy's training.");

            case StationKinds.DenRun:
                return new($"Making a quick run to {ground}.", "To check the way in.", $"Quick run to {ground}.");

            case StationKinds.Villa when f.Storage is { } storage:
                return StorageWords(storage);

            case StationKinds.Villa when f.Villa is { } step && VillaWords(step) is { } villa:
                return f.VillaOrdered ? new(villa.Doing, Ordered, villa.Ordered) : new(villa.Doing, villa.Why, villa.Story);

            case StationKinds.Villa:
                return new("Working at her house.", VillaUnnamed, "Went to her house.");

            default:
                return new("Busy.", NotExplained, null);
        }
    }

    /// <summary>The quest's hold in a player's words: she hunts its dungeon before handing it in, with the level the hand-in is to reach and the experience still short, read live.</summary>
    /// <param name="hold">The hold.</param>
    public static PlainNow QuestHoldWords(QuestHoldNow hold)
    {
        ArgumentNullException.ThrowIfNull(hold);
        return new($"Hunting in {hold.Place}.", QuestHoldWhy(hold), QuestHoldStory(hold));
    }

    /// <summary>Why she hunts before handing the quest in, with the numbers.</summary>
    /// <param name="hold">The hold.</param>
    public static string QuestHoldWhy(QuestHoldNow hold)
    {
        ArgumentNullException.ThrowIfNull(hold);
        return hold.Short <= 0 && hold.CashShort > 0
            ? string.Create(CultureInfo.InvariantCulture, $"Hunting {hold.Place} for loot: {hold.CashShort:N0} pyreals short of {hold.CashFor}.")
            : string.Create(CultureInfo.InvariantCulture, $"Handing in {hold.Quest} will bring her to level {hold.Level} once she earns {hold.Short:N0} more experience here.");
    }

    /// <summary>The story's line when the hold begins.</summary>
    /// <param name="hold">The hold.</param>
    public static string QuestHoldStory(QuestHoldNow hold)
    {
        ArgumentNullException.ThrowIfNull(hold);
        return hold.Short <= 0 && hold.CashShort > 0
            ? string.Create(CultureInfo.InvariantCulture, $"Stayed to hunt {hold.Place} for loot: {hold.CashShort:N0} pyreals short of {hold.CashFor}.")
            : string.Create(CultureInfo.InvariantCulture, $"Stayed to hunt in {hold.Place}: handing in {hold.Quest} will bring her to level {hold.Level} with {hold.Short:N0} more experience.");
    }

    /// <summary>The story's line when the hold ends: the hand-in now reaches the level, or how much it is still short.</summary>
    /// <param name="place">The dungeon's name.</param>
    /// <param name="quest">The quest's name.</param>
    /// <param name="level">The level the hand-in is to reach.</param>
    /// <param name="short">The experience still short (0: none).</param>
    /// <param name="cashShort">The coin still short of the next rung's way in (0: none).</param>
    /// <param name="cashFor">What the coin is for (<see cref="GateCashRead.For"/>), or null with none short.</param>
    public static string QuestHoldOver(string place, string quest, int level, long @short, long cashShort = 0, string? cashFor = null) => @short <= 0 && cashShort > 0
        ? string.Create(CultureInfo.InvariantCulture, $"Left {place} to hand in {quest}: nothing more to hunt there, {cashShort:N0} pyreals still short of {cashFor}.")
        : @short <= 0
        ? string.Create(CultureInfo.InvariantCulture, $"Left {place} to hand in {quest}: it will bring her to level {level}.")
        : string.Create(CultureInfo.InvariantCulture, $"Left {place} to hand in {quest}: nothing more to hunt there, {@short:N0} experience short of level {level}.");

    /// <summary>The trip to the villa's chests for a retrieve or discard order, in a player's words: the why first, with the count of pieces asked for.</summary>
    /// <param name="storage">The order.</param>
    public static PlainNow StorageWords(PlainStorage storage)
    {
        ArgumentNullException.ThrowIfNull(storage);
        var pieces = Pieces(storage.Count);
        return storage.Discard
            ? new("Taking pieces out of the villa's chests.", $"You marked {pieces} to throw away.", $"Went to the villa: you marked {pieces} to throw away.")
            : new("Taking pieces out of the villa's chests.", $"You asked for {pieces} back.", $"Went to the villa: you asked for {pieces} back.");
    }

    /// <summary>The story's line when the town trip dropped pieces on the discard list at home, with the count dropped.</summary>
    /// <param name="count">The pieces dropped.</param>
    public static string DiscardsDropped(int count) => $"Left {Pieces(count)} at home to decay: you marked them to throw away.";

    /// <summary>The story's line when she dropped pieces she carried where she stood, at the owner's discard: the piece by name, or the count of several.</summary>
    /// <param name="names">The pieces dropped, by name.</param>
    public static string CarriedDropped(IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return names.Count == 1 ? $"Dropped {names[0]}: you asked her to discard it." : $"Dropped {Pieces(names.Count)}: you asked her to discard them.";
    }

    /// <summary>
    /// The story's line when a pin ended by its lifetime (docs/instructions.md section 16, "2026-11-26, pin lifetimes"): <c>Stopped keeping Amuli Robe on: she reached level 60.</c>, or for a piece not worn <c>Stopped holding on
    /// to Amuli Robe: the time you set is up.</c>
    /// </summary>
    /// <param name="name">The piece's name, or null when she no longer holds it.</param>
    /// <param name="worn">True when she wears it.</param>
    /// <param name="until">The lifetime that ended it.</param>
    public static string PinEnded(string? name, bool worn, PinUntil until)
    {
        var piece = string.IsNullOrWhiteSpace(name) ? "a piece she no longer carries" : name;
        var why = until.Kind == PinUntilKind.Level ? string.Create(CultureInfo.InvariantCulture, $"she reached level {until.Level}.") : "the time you set is up.";
        return worn ? $"Stopped keeping {piece} on: {why}" : $"Stopped holding on to {piece}: {why}";
    }

    /// <summary>
    /// What the owner's armour rule did at a stop, in a player's words, the reason first (docs/autopilot-rules.md, "Gear and supplies"): pieces saved with the buff bot or in the villa while she wears her robe, the pieces of a full
    /// set fetched, the set put on, or the swap undone.
    /// </summary>
    /// <param name="e">The event, with its count read from the stop.</param>
    /// <param name="robe">True for a role that starts in a mage's robe, false for one whose first armour is a set of pieces (<see cref="ArmourSet.FirstOf"/>).</param>
    public static string ArmourStory(ArmourStoreEvent e, bool robe = true)
    {
        var (worn, before) = robe ? ("her robe", "the robe") : ("what she wears", "what she wore");
        return OutfitStory(e) ?? e.Kind switch
        {
            ArmourStoreEventKind.Banked => $"Saving armour for a full set of cantrip armour: left {Pieces(e.Count)} with {BuffBotWire.Name} rather than carry them.",
            ArmourStoreEventKind.Stored => $"Saving armour for a full set of cantrip armour: put {Pieces(e.Count)} in the villa's chests rather than carry them.",
            ArmourStoreEventKind.FetchedFromBot => $"A full set of cantrip armour beats {worn}: took back {Pieces(e.Count)} of it from {BuffBotWire.Name}.",
            ArmourStoreEventKind.FetchedFromVilla => $"A full set of cantrip armour beats {worn}: took {Pieces(e.Count)} of it out of the villa's chests.",
            ArmourStoreEventKind.SetWorn when e.Dark > 0 => $"Her cantrip armour serves her better than {before}: put on the full set of {Pieces(e.Count)}, {Pieces(e.Dark)} of it waiting on her Arcane Lore to light.",
            ArmourStoreEventKind.SetWorn => $"Her cantrip armour serves her better than {before}: put on the full set of {Pieces(e.Count)}.",
            _ => $"Could not put on the full set of cantrip armour, so {before} went back on.",
        };
    }

    private static string Pieces(int count) => count == 1 ? "1 piece" : string.Create(CultureInfo.InvariantCulture, $"{count} pieces");

    /// <summary>A villa station's step in a player's words: what she does, why her own schedule runs it, its story line, and its story line when ordered; null for a step with no villa station.</summary>
    /// <param name="step">The step.</param>
    public static (string Doing, string Why, string Story, string Ordered)? VillaWords(VillaStep step)
    {
        var merchant = LockpickFacts.Merchant.Name;
        var agent = WritFacts.HoltburgAgent.Name;
        return step switch
        {
            VillaStep.Rent => ("Paying the villa's rent.", "Its rent is due soon, and she carries it.", "Went to pay the villa's rent: it is due soon.", "Ordered to pay the villa's rent."),
            VillaStep.Purchase => ("Buying the villa.", "She carries its full price.", "Went to buy the villa: she carries its full price.", "Ordered to buy the villa."),
            VillaStep.LockpickBuy => ($"Buying a Crude Lockpick from the {merchant}.", "The villa's price takes a Crude Lockpick.", $"Went to the {merchant}: the villa's price takes a Crude Lockpick.", $"Ordered to buy a Crude Lockpick from the {merchant}."),
            VillaStep.WritHandIn => ($"Handing stones to the {agent}.", "Her minor stones buy Writs of Refuge for the villa.", $"Went to the {agent}: her minor stones buy Writs of Refuge.", $"Ordered to hand stones to the {agent}."),
            VillaStep.Storage => ("Storing her finds at the villa.", "Her best finds go into the villa's chests.", "Went to her villa: to store her best finds.", "Ordered to store her finds at the villa."),
            _ => null,
        };
    }

    /// <summary>Why a trip to town was called, as one short sentence.</summary>
    /// <param name="order">The trip the trigger called, or null.</param>
    /// <param name="tripArgument">The station's trip argument, read when no order says why.</param>
    /// <param name="stock">The stock the trip buys before an errand's hunt, or null.</param>
    public static string TripReason(TripOrder? order, string? tripArgument = null, PlainErrandStock? stock = null)
    {
        if (tripArgument == JourneyPlans.TripErrandStock)
        {
            return stock is null
                ? "A long hunt is next: buying the supplies it burns first."
                : string.Create(CultureInfo.InvariantCulture, $"A long hunt is next ({stock.Missing:N0} more {Plural(stock.Item)} take about {stock.Kills:N0} kills): buying {stock.Buying:N0} more {Plural(stock.Ware)} first.");
        }

        if (order is { } o)
        {
            if (VerdictReason(o.Verdict) is { } reason)
            {
                return reason;
            }

            switch (o.Trigger)
            {
                case "buff-bot":
                    return "Her buffs from the buff bot are running out.";
                case "lapsed-line":
                    return "A buff wore off and she cannot recast it there.";
            }
        }

        return tripArgument switch
        {
            JourneyPlans.TripForced => "Her regular trip to sell loot.",
            JourneyPlans.TripTopUp => "To stock up for the session.",
            _ => "To sell loot and restock.",
        };
    }

    /// <summary>
    /// Why the counters' verdict calls a trip, as one short sentence, or null for a cause it does not name. A stock line judged against its own keep (the taper line while a hunt fills it) is topped up, not low: any use
    /// calls the trip.
    /// </summary>
    /// <param name="v">The verdict.</param>
    internal static string? VerdictReason(in LogisticsVerdict v)
    {
        var line = v.Line?.Name;
        return v.Cause switch
        {
            LogisticsCause.StockLow when v.KitUses is { } uses && v.Line is { } kits => KitsLow(uses, kits.StopUnder > 0),
            LogisticsCause.StockLow when v.Line is { Keep: > 0 } full && v.Threshold >= full.Keep =>
                string.Create(CultureInfo.InvariantCulture, $"Topping up her {Plural(full.Name)} ({v.Held:N0} of {full.Keep:N0})."),
            LogisticsCause.StockLow when line is not null => string.Create(CultureInfo.InvariantCulture, $"Low on {Plural(line)} ({v.Held:N0} left)."),
            LogisticsCause.StockStop when line is not null => string.Create(CultureInfo.InvariantCulture, $"Almost out of {Plural(line)} ({v.Held:N0} left)."),
            LogisticsCause.Burden => string.Create(CultureInfo.InvariantCulture, $"Her pack is too heavy ({v.BurdenPercent}% load)."),
            LogisticsCause.Slots => string.Create(CultureInfo.InvariantCulture, $"Only {v.Held} free pack {(v.Held == 1 ? "slot" : "slots")}. She needs {v.Threshold}."),
            LogisticsCause.FullPack => string.Create(CultureInfo.InvariantCulture, $"She left {v.Held:N0} {(v.Held == 1 ? "item" : "items")} behind to stay within her load limit."),
            LogisticsCause.Cadence => "Her regular trip to sell loot.",
            LogisticsCause.Sale => v.SalePayout > 0
                ? string.Create(CultureInfo.InvariantCulture, $"To sell loot (about {v.SalePayout:N0} pyreals) and buy supplies.")
                : "To sell loot and buy supplies.",
            LogisticsCause.Learn => v.Learn?.Spell?.Name is { } spell ? $"To buy a new spell: {spell}." : "To buy a new spell.",
            LogisticsCause.Foci => v.Focus?.Focus.Name is { } focus ? $"To buy {Article(focus)}." : "To buy a spell focus.",
            LogisticsCause.CycleFull => string.Create(CultureInfo.InvariantCulture, $"Selling to make room for loot ({v.BurdenPercent}% load, {v.LinePercent}% limit)."),
            LogisticsCause.Hour => string.Create(CultureInfo.InvariantCulture, $"Time to sell after {v.Held:N0} {(v.Held == 1 ? "minute" : "minutes")} of hunting."),
            _ => null,
        };
    }

    private static string HowOften(int? againSeconds)
    {
        if (againSeconds is not { } seconds)
        {
            return "done once on the way up";
        }

        var (count, unit) = seconds >= 86400 && seconds % 86400 == 0 ? (seconds / 86400, "day") : (seconds / 3600, "hour");
        return count switch
        {
            0 => "done again whenever she can",
            1 => $"done again every {unit}",
            _ => string.Create(CultureInfo.InvariantCulture, $"done again every {count} {unit}s"),
        };
    }

    /// <summary>Why a quest runs, as one short sentence; <see cref="NotExplained"/> when its caller did not say.</summary>
    /// <param name="reason">The caller's reason.</param>
    public static string QuestWhy(QuestReason reason)
    {
        var c = CultureInfo.InvariantCulture;
        return reason.Purpose switch
        {
            QuestPurpose.VillaWrit => string.Create(c, $"Two stones buy a Writ of Refuge, and writs buy {WritGoal(reason.WritGoal)}: {reason.WritsHeld} of {reason.WritsWanted} writs held."),
            QuestPurpose.Ladder when reason.GemSkill is { } skill => HasCreditsFor(skill, reason.GemCredits),
            QuestPurpose.Ladder when reason.Early && reason.BandFrom > 0 => string.Create(c, $"To save a walk: it opens at level {reason.BandFrom}, her next, and she can already take it, so she does it before heading out."),
            QuestPurpose.Ladder when reason.BandFrom > 0 && reason.BandBefore > reason.BandFrom => string.Create(c, $"A quest for levels {reason.BandFrom} to {reason.BandBefore - 1}, {HowOften(reason.AgainSeconds)}."),
            QuestPurpose.Ladder => $"A quest for her level, {HowOften(reason.AgainSeconds)}.",
            QuestPurpose.Trophy => "To hand in a trophy she carries for its reward.",
            QuestPurpose.KillTask => reason.HandIn ? "To hand in a finished kill task." : "To take a kill task.",
            QuestPurpose.Order => Ordered,
            QuestPurpose.StartQuest => "The run was told to start with it.",
            QuestPurpose.Resume => "Finishing a quest she had to leave.",
            _ => NotExplained,
        };
    }

    private static string WritGoal(string? goal) => goal switch
    {
        "purchase+rent" => "the villa and its first rent",
        "rent" => "the villa's rent",
        "next-rent" => "the villa's next rent",
        _ => "the villa",
    };

    /// <summary>Why the run stopped, as one short sentence.</summary>
    /// <param name="stop">The stop's token (<see cref="AutopilotScenario.StopName"/>), or null.</param>
    /// <param name="byCommand">True when the way home is the lifestone command, not the recall spell.</param>
    public static string StopReason(string? stop, bool byCommand = false)
    {
        if (string.IsNullOrEmpty(stop))
        {
            return "The run ended.";
        }

        if (stop.StartsWith("level", StringComparison.Ordinal))
        {
            return "She reached her target level.";
        }

        if (stop.StartsWith("minutes", StringComparison.Ordinal))
        {
            return "The run's time is up.";
        }

        if (stop.StartsWith("request", StringComparison.Ordinal))
        {
            return "Someone asked it to stop.";
        }

        if (stop.StartsWith(AutopilotRestockRule.StopPrefix, StringComparison.Ordinal))
        {
            var item = stop[AutopilotRestockRule.StopPrefix.Length..].Replace('_', ' ');
            return $"{item} stock is low. Her settings say to stop instead of restocking.";
        }

        if (stop.StartsWith("logistics-stop", StringComparison.Ordinal))
        {
            return "She is short of a required supply.";
        }

        if (stop.StartsWith(LastResortRule.StopPrefix, StringComparison.Ordinal))
        {
            return stop[LastResortRule.StopPrefix.Length..] switch
            {
                "timed-out" => "Lifestone recall timed out without confirmation.",
                "not-arrived" => "She could not confirm her arrival at the lifestone.",
                "wrong-home" => "Her lifestone took her to the wrong place.",
                "no-sanctuary" => "She has no lifestone to recall to.",
                "busy" => "She was too busy to recall.",
                _ => "She could not recall to her lifestone.",
            };
        }

        switch (stop)
        {
            case AutopilotScenario.NoBindStop:
                return byCommand ? "The lifestone command still failed after binding again." : "Lifestone Recall still failed after binding again.";
            case AutopilotScenario.ReconnectFailedStop:
                return "She could not reconnect to the game.";
            case AutopilotScenario.SessionClosedStop:
            case AutopilotScenario.NoReconnectStop:
                return "The game session ended.";
        }

        if (stop.StartsWith("failed", StringComparison.Ordinal))
        {
            if (stop.Contains(":" + FightScenario.SwingStalled, StringComparison.Ordinal))
            {
                return SwingsUnanswered; // the hunt's fight, or a fight-back on a walk (fight-back:<leg>:swing-stalled)
            }

            return "Autopilot could not recover from an error.";
        }

        if (stop.StartsWith("body-lost", StringComparison.Ordinal))
        {
            return BodyLostStop;
        }

        if (stop.Contains("death", StringComparison.Ordinal))
        {
            return "She died and the run ended.";
        }

        return "The run ended.";
    }

    /// <summary>The level stop's hold: the level she reached, then each goal she stays out for, its count read from the live state.</summary>
    public static string FinishHold(int level, FinishVerdict verdict)
    {
        ArgumentNullException.ThrowIfNull(verdict);
        return string.Create(CultureInfo.InvariantCulture, $"Reached level {level}. Staying out to finish: {string.Join("; ", verdict.Open.Select(g => g.Plain))}.");
    }

    /// <summary>The hold's end: how each goal she stayed out for ended.</summary>
    /// <param name="verdict">The finish rule's verdict, with no goal open.</param>
    /// <param name="stayedFor">The goals a hold stood for: a goal that was never open is left out.</param>
    public static string FinishOver(FinishVerdict verdict, FinishGoals stayedFor)
    {
        ArgumentNullException.ThrowIfNull(verdict);
        var ends = verdict.Closed.Where(g => stayedFor.HasFlag(g.Goal)).Select(FinishEnded).ToList();
        return ends.Count == 0 ? "Nothing left to stay out for." : $"Nothing left to stay out for: {string.Join("; ", ends)}.";
    }

    private static string FinishEnded(FinishGoalVerdict goal) => (goal.Goal, goal.End) switch
    {
        _ when goal.Token == FinishRule.NoQuest => $"no quest of hers makes {goal.Plain}",
        (FinishGoals.Wand or FinishGoals.Sword, FinishEnd.Done) => $"{goal.Plain} is done",
        (FinishGoals.Wand or FinishGoals.Sword, FinishEnd.OutOfReach) => $"{goal.Plain} is out of reach at this level",
        (FinishGoals.Wand or FinishGoals.Sword, _) => $"{goal.Plain} is switched off for this run",
        (FinishGoals.Villa, FinishEnd.Done) => "the villa is hers",
        (FinishGoals.Villa, FinishEnd.OutOfReach) => "the villa is out of reach at this level",
        (FinishGoals.Villa, _) => "the villa is switched off for this run",
        (_, FinishEnd.Done) => "nothing is left to hand in",
        (_, FinishEnd.OutOfReach) => "her hand-ins are out of reach at this level",
        _ => "her hand-ins are switched off for this run",
    };

    /// <summary>The run's start with a goal it cannot finish as it was launched: said at once, so a wrong launch is seen before the climb.</summary>
    /// <param name="verdict">The finish rule's verdict.</param>
    public static string FinishUnreachable(FinishVerdict verdict)
    {
        ArgumentNullException.ThrowIfNull(verdict);
        return $"This run cannot finish everything it was asked to: {string.Join("; ", verdict.Unreachable.Select(FinishEnded))}.";
    }

    /// <summary>The run's start with a goal that waits for a level inside the run: said once, with the level from the verdict.</summary>
    /// <param name="verdict">The finish rule's verdict.</param>
    public static string FinishWaits(FinishVerdict verdict)
    {
        ArgumentNullException.ThrowIfNull(verdict);
        return string.Create(CultureInfo.InvariantCulture, $"Later in this climb: {string.Join("; ", verdict.Waiting.Select(g => $"{g.Plain} waits for level {g.WaitsForLevel}"))}.");
    }

    /// <summary>Under the hold, a goal's step can start now: she leaves the hunt for it.</summary>
    /// <param name="what">The goal in a player's words.</param>
    public static string FinishWork(string what) => $"Heading home to work on {what}: it can go on now.";

    /// <summary>A quest that opens at her next level is taken now, before she walks out, because it already lets her in.</summary>
    /// <param name="quest">The quest in a player's words.</param>
    /// <param name="ground">Where she would have walked out to, as the profile names it.</param>
    /// <param name="opensAt">The level the climb would have sent her at.</param>
    public static string QuestBeforeWalkOut(string quest, string ground, int opensAt) =>
        string.Create(CultureInfo.InvariantCulture, $"Doing {quest} before heading out to {Place(ground)}: it opens at level {opensAt}, her next, and already lets her in, so one walk out and back is saved.");

    /// <summary>An ordered quest needs a skill she has not trained: she trains it from her unspent credits before setting out.</summary>
    /// <param name="skill">The skill's name.</param>
    /// <param name="quest">The quest's name.</param>
    /// <param name="credits">The credits it costs.</param>
    public static string TrainsSkillFor(string skill, string quest, int credits) =>
        string.Create(CultureInfo.InvariantCulture, $"Training {skill} for {quest} ({credits} {(credits == 1 ? "credit" : "credits")}).");

    /// <summary>An ordered quest needs a skill higher than hers: she raises it with her unspent experience before setting out.</summary>
    /// <param name="skill">The skill's name.</param>
    /// <param name="level">The level the quest asks.</param>
    /// <param name="quest">The quest's name.</param>
    public static string RaisesSkillFor(string skill, uint level, string quest) =>
        string.Create(CultureInfo.InvariantCulture, $"Raising {skill} to {level} for {quest}.");

    /// <summary>An ordered quest is refused: she has too few skill credits to train what it needs. Nothing was spent.</summary>
    /// <param name="skill">The skill's name.</param>
    /// <param name="needed">The credits it costs.</param>
    /// <param name="has">The credits she has.</param>
    public static string SkillCreditsShort(string skill, int needed, int has) =>
        string.Create(CultureInfo.InvariantCulture, $"Needs {needed} skill credits for {skill}; she has {has}.");

    /// <summary>An ordered quest is refused: her unspent experience cannot raise the skill it needs high enough. Nothing was spent.</summary>
    /// <param name="skill">The skill's name.</param>
    /// <param name="level">The level the quest asks.</param>
    /// <param name="quest">The quest's name.</param>
    /// <param name="cost">The experience the raise costs.</param>
    /// <param name="has">Her unspent experience.</param>
    public static string SkillExperienceShort(string skill, uint level, string quest, long cost, long has) =>
        string.Create(CultureInfo.InvariantCulture, $"Raising {skill} to {level} for {quest} costs {cost:N0} experience; she has {has:N0} to spend.");

    /// <summary>An ordered quest is refused: the skill it needs cannot be raised that high at all. Nothing was spent.</summary>
    /// <param name="skill">The skill's name.</param>
    /// <param name="level">The level the quest asks.</param>
    /// <param name="quest">The quest's name.</param>
    public static string SkillOutOfReach(string skill, uint level, string quest) =>
        string.Create(CultureInfo.InvariantCulture, $"{skill} cannot be raised to {level} for {quest}.");

    /// <summary>She picks a lock in her way, with what she has left to pick with.</summary>
    /// <param name="what">The door or chest by name.</param>
    /// <param name="usesLeft">The uses her lockpicks have left, read live.</param>
    public static string PicksLock(string what, int usesLeft) =>
        string.Create(CultureInfo.InvariantCulture, $"Picking the lock on the {what} ({usesLeft} lockpick {(usesLeft == 1 ? "use" : "uses")} left).");

    /// <summary>She pulled a lever that opens a door for a short time: she goes through before it shuts.</summary>
    /// <param name="door">The door by name.</param>
    /// <param name="seconds">How long it stays open.</param>
    public static string LeverOpensDoor(string door, int seconds) =>
        string.Create(CultureInfo.InvariantCulture, $"Pulled the lever: the {door} stays open {seconds} seconds, going through now.");

    /// <summary>A quest's reward is kept unworn: its spells need more Arcane Lore than she has, both read live.</summary>
    /// <param name="item">The item's name.</param>
    /// <param name="need">The Arcane Lore its spells need.</param>
    /// <param name="lore">Her Arcane Lore now.</param>
    public static string KeepsUntilLore(string item, int need, int lore) =>
        string.Create(CultureInfo.InvariantCulture, $"Keeping {item} in her pack for now: its magic needs Arcane Lore {need}, and hers is {lore}. She puts it on once her lore gets there.");

    /// <summary>A quest's weapon is made before she may wield it: it waits in the pack. Both figures are of the skill without buffs, which is what the weapon asks.</summary>
    /// <param name="item">The item's name.</param>
    /// <param name="skill">The skill's name.</param>
    /// <param name="need">The skill it asks.</param>
    /// <param name="held">Hers now.</param>
    public static string KeepsUntilSkill(string item, string skill, int need, int held) =>
        string.Create(CultureInfo.InvariantCulture, $"Keeping the {item} in her pack for now: it asks for {need} {skill} before any buff, and she has {held}. She takes it in hand once she gets there.");

    /// <summary>A quest's hunt meets a creature that no weapon in her packs hurts: it waits for one that does.</summary>
    /// <param name="what">The quest in a player's words.</param>
    /// <param name="creature">The creature's name.</param>
    public static string WaitsForWeapon(string what, string creature) => $"Putting off {what}: no weapon she has can hurt the {creature}. She sets out once she finds one that does.";

    /// <summary>A quest leads to a creature that is too much for her with the weapon she has.</summary>
    /// <param name="what">The quest in a player's words.</param>
    /// <param name="creature">The creature's name.</param>
    public static string WaitsForCave(string what, string creature) => $"Putting off {what}: the {creature} there is too much for her with the weapon she holds. She sets out once she can beat one.";

    /// <summary>A quest makes its piece with a trade skill that would fail her too often yet.</summary>
    public static string WaitsForRoll(string what, string skill) => $"Putting off {what}: her {skill} is too low for what she has to make there. She sets out once it has grown.";

    /// <summary>A quest makes a piece she could not use yet.</summary>
    public static string WaitsForWield(string what) => $"Putting off {what}: she could not use what it makes yet. She sets out once she can.";

    /// <summary>A quest's walk asks for longer buffs than she has on.</summary>
    /// <param name="what">The quest, in words.</param>
    /// <param name="visits">True when she visits the buff bot on this run.</param>
    public static string WaitsForWalkBuffs(string what, bool visits) =>
        $"Putting off {what}: she needs fresh buffs from {KojiName} for the way" + (visits ? ". She sets out with the next ones." : ", and those visits are off for now.");

    /// <summary>A quest leads to creatures she can beat one by one, but not as many as can come at her there.</summary>
    /// <param name="what">The quest in a player's words.</param>
    /// <param name="many">How many can come together.</param>
    public static string WaitsForCavePack(string what, int many) =>
        string.Create(CultureInfo.InvariantCulture, $"Putting off {what}: {many} creatures there can come at her at once, which is too many for her now. She sets out once she can beat them together.");

    /// <summary>A quest with a fight in it waits for the buff bot's round.</summary>
    public static string WaitsForRound(string what) => $"Putting off {what}: she needs fresh buffs from {KojiName} for its fights. She sets out with the next ones.";

    /// <summary>A quest's chest holds a piece that would make her pack too heavy: she leaves it.</summary>
    /// <param name="item">The piece's name.</param>
    /// <param name="chest">The chest's name.</param>
    public static string LeavesInChest(string item, string chest) => $"Left the {item} in the {chest}: it would make her pack too heavy.";

    /// <summary>A quest's creature is gone from its place and carries what she came for: she waits until the server makes it again.</summary>
    /// <param name="creature">The creature's name.</param>
    /// <param name="seconds">The longest it stays away.</param>
    public static string WaitsForItsReturn(string creature, int seconds) =>
        string.Create(CultureInfo.InvariantCulture, $"Waiting up to {(int)Math.Ceiling(seconds / 60.0)} minutes for the {creature} to come back: it carries what she needs.");

    /// <summary>A quest's walk leads to what she beats only under the buff bot's buffs, and they would run out on the way, or are not on her: she does not set out.</summary>
    /// <param name="where">Where the walk goes, from its "to" on.</param>
    /// <param name="left">The seconds they still last, 0 when one of them is not on her.</param>
    public static string RoundTooShort(string where, double left) =>
        $"Not going {where} yet: " + (left < 60 ? $"she needs {KojiName}'s buffs for what waits there." : RoundLasts(left) + ", too short for what waits there.");

    /// <summary>A quest's creature is gone from its place, and the buff bot's buffs would run out before it is back and beaten.</summary>
    /// <param name="creature">The creature's name.</param>
    /// <param name="left">The seconds they still last, 0 when one of them is not on her.</param>
    public static string RoundTooShortToWait(string creature, double left) =>
        $"Not waiting for the {creature} to come back: " + (left < 60 ? $"she needs {KojiName}'s buffs to fight it." : RoundLasts(left) + ", too short for the wait and the fight.");

    private static string RoundLasts(double seconds) =>
        string.Create(CultureInfo.InvariantCulture, $"{KojiName}'s buffs last {(int)(seconds / 60)} more {((int)(seconds / 60) == 1 ? "minute" : "minutes")}");

    /// <summary>A trap on her walk hurt her, drained her mana or stripped her buffs: she stops to put it right before she goes on.</summary>
    /// <param name="stop">The stop: heal, mana or rebuff.</param>
    /// <param name="where">Where the walk goes.</param>
    public static string TrapStop(string stop, string where) => stop switch
    {
        "heal" => $"A trap hurt her on the way {where}: healing to full before she goes on.",
        "mana" => $"A trap drained her mana on the way {where}: waiting for it to come back before she goes on.",
        _ => $"A trap stripped her spells on the way {where}: casting them again before she goes on.",
    };

    /// <summary>The chest a single key opens: what she will take from it, in order, before it shuts again.</summary>
    /// <param name="chest">The chest's name.</param>
    /// <param name="takes">The pieces she takes, in order.</param>
    /// <param name="seconds">How long it stays open.</param>
    public static string ChestTakes(string chest, IReadOnlyList<string> takes, int seconds) =>
        string.Create(CultureInfo.InvariantCulture, $"Opening the {chest} with its one key: taking {string.Join(", ", takes)} in that order before it shuts in {seconds} seconds.");

    /// <summary>The chest shut before she took a piece the quest needs, and no second key comes to her.</summary>
    /// <param name="item">The piece left in it.</param>
    /// <param name="chest">The chest's name.</param>
    public static string ChestShutOn(string item, string chest) => $"The {chest} shut with {item} still in it, and she has no second key: she stops here.";

    /// <summary>She leaves a dungeon by the lifestone recall because it is faster than walking out.</summary>
    /// <param name="town">The town her lifestone is in.</param>
    /// <param name="dungeon">The dungeon's name.</param>
    public static string RecalledOutOfDungeon(string town, string dungeon) => $"Recalled to the {town} lifestone: faster than walking out of {dungeon}.";

    /// <summary>The lifestone recall did not take her out, so she walks out of the dungeon.</summary>
    /// <param name="dungeon">The dungeon's name.</param>
    public static string RecallFailedWalksOut(string dungeon) => $"The lifestone recall did not work, so she walks out of {dungeon}.";

    /// <summary>She lowers a skill one step at the Temple of Forgetfulness, with what it gives back, read live.</summary>
    /// <param name="skill">The skill's name.</param>
    /// <param name="from">Its class now ("specialized", "trained").</param>
    /// <param name="to">Its class after.</param>
    /// <param name="temple">The temple's name.</param>
    /// <param name="credits">The skill credits it frees.</param>
    /// <param name="experience">The experience it gives back.</param>
    public static string DowngradesSkill(string skill, string from, string to, string temple, int credits, long experience) =>
        string.Create(CultureInfo.InvariantCulture, $"Downgrading {skill} from {from} to {to} at {temple} (frees {credits} skill {(credits == 1 ? "credit" : "credits")}; {experience:N0} experience back).");

    /// <summary>The downgrade is done, with what came back.</summary>
    /// <param name="skill">The skill's name.</param>
    /// <param name="now">Its class now.</param>
    /// <param name="credits">The credits freed.</param>
    /// <param name="experience">The experience back.</param>
    public static string SkillDowngraded(string skill, string now, int credits, long experience) =>
        string.Create(CultureInfo.InvariantCulture, $"{skill} is {now} now: {credits} skill {(credits == 1 ? "credit" : "credits")} and {experience:N0} experience back.");

    /// <summary>She goes for the gem that specializes a skill, since she has what it costs.</summary>
    /// <param name="skill">The skill's name.</param>
    /// <param name="credits">The skill credits it costs.</param>
    /// <param name="place">Where its warden stands.</param>
    public static string SpecializesSkill(string skill, int credits, string place) => $"{HasCreditsFor(skill, credits)[..^1]}: going to its warden at {place} for the gem.";

    /// <summary>She has the gem that specializes a skill from a run that was cut: no walk to the warden.</summary>
    /// <param name="skill">The skill's name.</param>
    public static string UsesHeldGem(string skill) => $"She already carries the gem that specializes {skill}: using it.";

    /// <summary>A skill is specialized, with its base value before and after.</summary>
    /// <param name="skill">The skill's name.</param>
    /// <param name="before">Its base value before.</param>
    /// <param name="after">Its base value after.</param>
    public static string SkillSpecialized(string skill, uint before, uint after) => string.Create(CultureInfo.InvariantCulture, $"{skill} is specialized now: {before} before, {after} now.");

    /// <summary>A specialization refused: it is done.</summary>
    /// <param name="skill">The skill's name.</param>
    public static string SpecializedAlready(string skill) => $"{skill} is specialized already.";

    /// <summary>A specialization refused: she has too few skill credits.</summary>
    /// <param name="skill">The skill's name.</param>
    /// <param name="credits">The skill credits it costs.</param>
    /// <param name="held">The skill credits she has.</param>
    public static string SpecializingCostsMore(string skill, int credits, int held) =>
        string.Create(CultureInfo.InvariantCulture, $"Specializing {skill} costs {credits} skill {(credits == 1 ? "credit" : "credits")}, and she has {held}.");

    /// <summary>A specialization refused by the game: too few skill credits.</summary>
    /// <param name="skill">The skill's name.</param>
    public static string SpecializingRefusedCredits(string skill) => $"She has too few skill credits to specialize {skill}.";

    /// <summary>A specialization refused: the game allows no more specialized skills.</summary>
    /// <param name="skill">The skill's name.</param>
    public static string TooManySpecialized(string skill) => $"{skill} can't be specialized: she has as many specialized skills as the game allows.";

    /// <summary>The trips to a skill's warden are given up: the climb goes on with the skill as it is.</summary>
    /// <param name="skill">The skill's name.</param>
    /// <param name="trips">The trips made for it.</param>
    public static string GoesOnUnspecialized(string skill, int trips) =>
        string.Create(CultureInfo.InvariantCulture, $"Could not specialize {skill}{(trips > 1 ? $" in {trips} trips" : string.Empty)}: going on without it.");

    /// <summary>Why she goes to a warden: she has the skill credits that specializing the skill costs.</summary>
    /// <param name="skill">The skill's name.</param>
    /// <param name="credits">The skill credits it costs.</param>
    public static string HasCreditsFor(string skill, int credits) =>
        string.Create(CultureInfo.InvariantCulture, $"She has the {credits} skill {(credits == 1 ? "credit" : "credits")} that specializing {skill} costs.");

    /// <summary>A downgrade refused: the skill is not trained.</summary>
    /// <param name="skill">The skill's name.</param>
    public static string SkillNotTrained(string skill) => $"{skill} is not trained.";

    /// <summary>A downgrade refused: the game keeps the skill trained.</summary>
    /// <param name="skill">The skill's name.</param>
    public static string CannotUntrain(string skill) => $"{skill} can't be untrained.";

    /// <summary>A downgrade refused: an augmentation holds the skill specialized.</summary>
    /// <param name="skill">The skill's name.</param>
    public static string SpecialisedByAugmentation(string skill) => $"{skill} is specialized by an augmentation and can't be lowered.";

    /// <summary>A downgrade refused: a quest she may still do needs the skill.</summary>
    /// <param name="skill">The skill's name.</param>
    /// <param name="quest">The quest's name.</param>
    public static string SkillStillNeeded(string skill, string quest) => $"{skill} is still needed for {quest}.";

    /// <summary>A downgrade refused: she wears an item that needs the skill.</summary>
    /// <param name="item">The item's name.</param>
    /// <param name="skill">The skill's name.</param>
    public static string WieldsItemNeeding(string item, string skill) => $"She wields the {item}, which needs {skill}.";

    /// <summary>A downgrade refused by the game: something she wields needs the skill.</summary>
    /// <param name="skill">The skill's name.</param>
    public static string WieldsSomethingNeeding(string skill) => $"She wields something that needs {skill}.";

    /// <summary>The stop in another town on the way out, made for a supply under the count she restocks at; the seller's other wares are topped up there.</summary>
    /// <param name="town">The town.</param>
    /// <param name="ware">The supply that called the stop.</param>
    /// <param name="held">How many of it she holds.</param>
    /// <param name="restockUnder">The count under which she restocks it.</param>
    /// <param name="also">The seller's other wares topped up while she is there.</param>
    public static string TownStockStop(string town, string ware, int held, int restockUnder, IReadOnlyList<string> also)
    {
        ArgumentNullException.ThrowIfNull(also);
        var head = string.Create(CultureInfo.InvariantCulture, $"Stopping in {Place(town)} on the way out: down to {held} {Plural(ware)}, and she restocks under {restockUnder}.");
        return also.Count == 0 ? head : head + $" Topping up {string.Join(" and ", also.Select(Plural))} while she is there.";
    }

    /// <summary>A trip refused: no way there is known.</summary>
    /// <param name="place">The place's name.</param>
    public static string NoWayTo(string place) => $"No known way to {place}.";

    /// <summary>A warden of the temple has no gem for her yet, in his own words.</summary>
    /// <param name="warden">The warden's name.</param>
    /// <param name="line">His line.</param>
    public static string WardenWaits(string warden, string line) => $"The {warden} has no gem for her yet: \"{line}\"";

    /// <summary>She buys the herbs the temple's Guardian may ask for, with the count and the cost read live.</summary>
    /// <param name="count">The herbs she lacks.</param>
    /// <param name="vendor">The vendor's name.</param>
    /// <param name="cost">What they cost, in pyreals.</param>
    /// <param name="guardian">The Guardian's name.</param>
    public static string BuysHerbs(int count, string vendor, long cost, string guardian) =>
        string.Create(CultureInfo.InvariantCulture, $"Buying {count} {(count == 1 ? "herb" : "herbs")} from {vendor} for {cost:N0} pyreals: the {guardian} asks for one of them.");

    /// <summary>A downgrade refused: her coin and notes do not pay for the herbs.</summary>
    /// <param name="count">The herbs she lacks.</param>
    /// <param name="cost">What they cost.</param>
    /// <param name="purse">Her coin and trade notes.</param>
    public static string HerbsCostMore(int count, long cost, long purse) =>
        string.Create(CultureInfo.InvariantCulture, $"Not enough money for the Guardian's herbs: {count} cost {cost:N0} pyreals, and she has {purse:N0}.");

    /// <summary>A downgrade refused: no way is known to the vendor of the herbs.</summary>
    /// <param name="vendor">The vendor's name.</param>
    public static string NoWayToHerbs(string vendor) => $"No known way to {vendor}, who sells the Guardian's herbs.";

    /// <summary>The temple's Guardian turned her away, in his own words.</summary>
    /// <param name="guardian">The Guardian's name.</param>
    /// <param name="line">His line.</param>
    public static string GuardianRefuses(string guardian, string line) => $"The {guardian} turned her away: \"{line}\"";

    /// <summary>The temple's Guardian named his herb: she gives it to him.</summary>
    /// <param name="guardian">The Guardian's name.</param>
    /// <param name="herb">The herb's name.</param>
    public static string GuardianAsks(string guardian, string herb) => $"The {guardian} asks for {herb}: giving it to him.";

    /// <summary>She is inside the temple, on her way to the wardens.</summary>
    /// <param name="temple">The temple's name.</param>
    /// <param name="portal">The portal to the wardens' rooms.</param>
    public static string InsideTemple(string temple, string portal) => $"Inside {temple}: going down to the {portal}.";

    /// <summary>A quest part with a time limit ran past it: she stops the quest.</summary>
    /// <param name="quest">The quest's name.</param>
    public static string OutOfTime(string quest) => $"Ran out of time on {quest}: stopping it.";

    /// <summary>After shopping, a job that starts in town is due: she does it before heading back out.</summary>
    /// <param name="what">The job in a player's words.</param>
    public static string StaysInTownFor(string what) => $"Staying in town after shopping: {what} starts here, so she does it before heading back out.";

    /// <summary>A job that starts from town is called while she stands in town before her stop there: she sells, banks if she has a bank, then starts it.</summary>
    /// <param name="what">The job in a player's words.</param>
    /// <param name="banks">False for a character that leaves nothing with the buff bot.</param>
    public static string TownStopFirst(string what, bool banks = true) => $"In town before heading out: she sells {(banks ? "and banks " : "")}first, then {what}.";

    /// <summary>An objective failed and is set aside: the why first, then when she tries again, from the live clock.</summary>
    /// <param name="what">The objective in a player's words.</param>
    /// <param name="minutes">The whole minutes until it is weighed again.</param>
    public static string SetAsideFor(string what, int minutes) =>
        string.Create(CultureInfo.InvariantCulture, $"Could not finish {what}. Trying again in {minutes} {(minutes == 1 ? "minute" : "minutes")}.");

    /// <summary>The one villa the settings file names belongs to somebody else: the why first, then when it is looked at again.</summary>
    /// <param name="house">The villa's number.</param>
    /// <param name="minutes">The whole minutes until it is weighed again.</param>
    public static string VillaTaken(uint house, int minutes) =>
        string.Create(CultureInfo.InvariantCulture, $"Villa {house} belongs to somebody else, and no other is wanted. Looking again in {minutes} {(minutes == 1 ? "minute" : "minutes")}.");

    /// <summary>An order that asked for several tries lost one and has tries left: the why first, then that she goes back to it.</summary>
    /// <param name="what">The hunt or the way in a player's words.</param>
    /// <param name="failed">The tries lost so far.</param>
    /// <param name="tries">The tries the order asked for.</param>
    public static string OrderTryFailed(string what, int failed, int tries) =>
        string.Create(CultureInfo.InvariantCulture, $"Could not finish {what}. You asked for {tries} tries, so she goes back to it ({failed} of {tries} used).");

    /// <summary>An order that asked for several tries lost the last one: she hunts elsewhere and the ladder weighs the place again after its set-aside.</summary>
    /// <param name="what">The hunt or the way in a player's words.</param>
    /// <param name="tries">The tries the order asked for.</param>
    /// <param name="minutes">The whole minutes until the ladder weighs it again.</param>
    public static string OrderTriesUsed(string what, int tries, int minutes) =>
        string.Create(CultureInfo.InvariantCulture, $"Could not finish {what} in the {tries} tries you asked for. She hunts elsewhere and weighs it again in {minutes} {(minutes == 1 ? "minute" : "minutes")}.");

    /// <summary>An objective is set aside before any walk because a portal on its way lets through only those who have done its quest, and she has not: the portal first; she tries again once she holds the quest, and goes on to the next objective meanwhile.</summary>
    /// <param name="what">The objective in a player's words.</param>
    /// <param name="portal">The portal's name as the travel file gives it (<c>Facility Hub: Blackmire Temple</c>).</param>
    public static string PortalNeedsQuest(string what, string portal) =>
        $"Skipped {what}: {PortalWords(portal)} needs a quest she has not done. Trying again once she has done it.";

    /// <summary>The same when the travel file names no such portal.</summary>
    /// <param name="what">The objective in a player's words.</param>
    public static string PortalNeedsQuestUnnamed(string what) =>
        $"Skipped {what}: a portal on the way needs a quest she has not done. Trying again once she has done it.";

    /// <summary>A portal's travel-file name in a sentence: <c>Facility Hub: Blackmire Temple</c> is "the Blackmire Temple portal in the Facility Hub"; a place's name is its portal ("the Tusker Barracks portal"); notes in brackets are cut.</summary>
    /// <param name="name">The portal's name as the travel file gives it, or the place's.</param>
    internal static string PortalWords(string name)
    {
        name = Place(name);
        var colon = name.IndexOf(": ", StringComparison.Ordinal);
        var (place, own) = colon < 0 ? (null, name) : (name[..colon], name[(colon + 2)..]);
        var noun = own.Contains("Portal", StringComparison.OrdinalIgnoreCase) ? own : own + " portal";
        var article = own.Contains("'s ", StringComparison.Ordinal) || own.StartsWith("the ", StringComparison.Ordinal) ? string.Empty : "the ";
        return article + noun + (place is null ? string.Empty : " in the " + place);
    }

    /// <summary>Her rest to recharge a bar no potion or spell of hers can fill (the vitals policy's rest).</summary>
    /// <param name="bar">The bar: "health", "stamina" or "mana".</param>
    /// <param name="lying">True when she lies down for it.</param>
    public static string RestsFor(string bar, bool lying) =>
        $"Low on {bar} with nothing to restore it: {(lying ? "lying down to rest" : "resting on her feet")}, only until she has enough to go on.";

    /// <summary>A quest's fight ran her out of mana with no drink held and nothing attacking her: she rests until she can cast again, then fights on.</summary>
    /// <param name="lying">True when she lies down for it.</param>
    public static string RestsForManaInFight(bool lying) =>
        lying
            ? "Out of mana in a fight, with no potion to drink and nothing attacking her: lying down until she can cast again, then fighting on."
            : "Out of mana in a fight, with no potion to drink and nothing attacking her: resting on her feet until she can cast again, then fighting on.";

    /// <summary>A hostile creature stands where a walk cannot go round it, or too near for its next jump: she fights it, then walks on.</summary>
    /// <param name="creature">The creature's name.</param>
    /// <param name="walk">The walk in a player's words ("to the Greenmire Cheese"), or null for one with no name a player knows.</param>
    public static string FightsInTheWay(string creature, string? walk = null)
    {
        var to = walk is null ? string.Empty
            : walk.StartsWith("to ", StringComparison.Ordinal) || walk.StartsWith("back to ", StringComparison.Ordinal) ? " " + walk
            : " to " + walk;
        return $"{Upper(Article(creature))} stood in the only way{to}: fighting it, then walking on.";
    }

    /// <summary>A quest's fight is over and she takes what is worth carrying from the corpse of what she killed.</summary>
    /// <param name="creature">The creature's name.</param>
    public static string LootsTheKill(string creature) => $"The {creature} is dead: taking what is worth carrying from its corpse.";

    /// <summary>A sleeping group on her way is more than she can fight at once: she takes another way round it.</summary>
    /// <param name="leader">The name of the creature the route would wake first.</param>
    /// <param name="count">The creatures in the group.</param>
    /// <param name="alike">True when every one of them bears the leader's name.</param>
    public static string GoesRoundGroup(string leader, int count, bool alike) =>
        count == 1 ? $"Too strong to fight ahead ({Article(leader)}): going around it." : $"Too many to fight at once ahead ({Pack(leader, count, alike)}): going around them.";

    /// <summary>A sleeping group on her way is more than she can fight at once, and no way goes round it: she turns back.</summary>
    /// <param name="leader">The name of the creature the route would wake first.</param>
    /// <param name="count">The creatures in the group.</param>
    /// <param name="alike">True when every one of them bears the leader's name.</param>
    public static string NoWayRoundGroup(string leader, int count, bool alike) =>
        count == 1 ? $"Too strong to fight ahead ({Article(leader)}), and no way around it: turning back." : $"Too many to fight at once ahead ({Pack(leader, count, alike)}), and no way around them: turning back.";

    /// <summary>A creature too dangerous to fight is chasing her: she does not stand for it and leaves the errand.</summary>
    /// <param name="name">The creature's name.</param>
    /// <param name="level">Its level, or null when not read.</param>
    public static string DeadlyChaser(string name, int? level) =>
        level is { } l
            ? $"Chased by one too dangerous to fight ({Article(name)}, level {l.ToString(CultureInfo.InvariantCulture)}): leaving rather than fighting it."
            : $"Chased by one too dangerous to fight ({Article(name)}): leaving rather than fighting it.";

    /// <summary>A creature on her way she cannot beat, and no way goes round it: she stops short of it and gives the errand up for now.</summary>
    /// <param name="name">The creature's name.</param>
    /// <param name="level">Its level, or null when unread.</param>
    public static string DeadlyOnRoute(string name, int? level) =>
        level is { } l
            ? $"Too dangerous to pass ({Article(name)}, level {l.ToString(CultureInfo.InvariantCulture)}), and no way around it: stopping short and leaving this errand for later."
            : $"Too dangerous to pass ({Article(name)}), and no way around it: stopping short and leaving this errand for later.";

    /// <summary>One of a group more than she can fight at once is chasing her: she does not stop to fight it as it comes, and goes round the rest, turns back, or runs on.</summary>
    /// <param name="leader">The name of the creature the group is known by.</param>
    /// <param name="count">The creatures in the group.</param>
    /// <param name="alike">True when every one of them bears the leader's name.</param>
    /// <param name="then">What she does instead.</param>
    public static string ChasedByGroup(string leader, int count, bool alike, ChasedMove then)
    {
        var who = count == 1 ? $"Too strong to fight coming after her ({Article(leader)})" : $"Too many to fight at once coming after her ({Pack(leader, count, alike)})";
        return then switch
        {
            ChasedMove.GoesRound => $"{who}: not stopping to fight, going around {(count == 1 ? "it" : "them")}.",
            ChasedMove.TurnsBack => $"{who}, and no way around {(count == 1 ? "it" : "them")}: turning back.",
            _ => $"{who}: not stopping to fight, running on.",
        };
    }

    /// <summary>Creatures are after her near the portal her walk ends at: she runs on into it instead of stopping to fight, as none follows her through.</summary>
    /// <param name="portal">The portal in a player's words (<see cref="PortalWords"/>).</param>
    /// <param name="nearest">The name of the nearest creature after her.</param>
    /// <param name="count">The creatures after her.</param>
    /// <param name="alike">True when every one of them bears the nearest one's name.</param>
    /// <param name="metres">The metres left to the portal.</param>
    public static string RunsIntoPortal(string portal, string nearest, int count, bool alike, double metres)
    {
        var who = count == 1 ? Article(nearest) : alike ? string.Create(CultureInfo.InvariantCulture, $"{count} {Plural(nearest)}") : string.Create(CultureInfo.InvariantCulture, $"{count} creatures, the nearest {Article(nearest)},");
        return string.Create(CultureInfo.InvariantCulture, $"Running into {portal}: {who} after her, {Math.Max(1, Math.Round(metres)):0} m to go.");
    }

    private static string Pack(string leader, int count, bool alike) =>
        alike ? string.Create(CultureInfo.InvariantCulture, $"{count} {Plural(leader)}") : string.Create(CultureInfo.InvariantCulture, $"a pack of {count} led by {Article(leader)}");

    /// <summary>She goes on short of stamina, as nothing of hers restores it and she does not rest for it.</summary>
    /// <param name="stamina">Her stamina now.</param>
    /// <param name="max">Her maximum stamina.</param>
    public static string GoesOnTired(uint stamina, uint max) =>
        string.Create(CultureInfo.InvariantCulture, $"Low on stamina ({stamina} of {max}) with nothing to restore it: going on without a rest.");

    /// <summary>An objective she died in is weighed again while she is still weakened by that death: it waits until she has recovered.</summary>
    /// <param name="what">The objective in a player's words.</param>
    public static string WaitsToRecover(string what) => $"She died working on {what} and is still weakened: waiting to recover before trying it again.";

    /// <summary>The buff bot's buffs did not land and her own casts of them, made twice, left some down: she goes out without them.</summary>
    /// <param name="lines">The buffs still down, by name.</param>
    public static string GoesOnWithout(IReadOnlyList<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return $"Could not get {string.Join(", ", lines)} from the buff bot or her own casts: going on without {(lines.Count == 1 ? "it" : "them")}, and trying again at her next visit home.";
    }

    /// <summary>A trip from the field for the spells a new ground wants, which no hold keeps waiting.</summary>
    /// <param name="place">The ground the spells open.</param>
    public static string GateSpellsNow(string place) => $"Heading to town for the spells {place} needs: she can pay for them now, so they do not wait for her regular trip.";

    /// <summary>The trip made from home, before the way out, for the spells a new ground wants.</summary>
    /// <param name="place">The ground the spells open.</param>
    public static string GateSpellsBeforeLeaving(string place) => $"Shopping before heading out: she can pay for the spells {place} needs, so she buys them first.";

    /// <summary>The spells the next ground needs are bought in town before any errand, the why first.</summary>
    /// <param name="spells">The spell's name, or "the spells" when the sale of her loot pays several.</param>
    /// <param name="town">The town she buys in.</param>
    /// <param name="place">The ground the spells open.</param>
    public static string GateFirstShopping(string spells, string town, string place) => $"Buying {spells} in {town}: {place} needs it, so it comes before any errand.";

    /// <summary>The scrolls the next ground needs were bought and read in town, the why first.</summary>
    /// <param name="spells">The spells' names.</param>
    /// <param name="town">The town she bought in.</param>
    /// <param name="place">The ground the spells open.</param>
    public static string GateFirstBought(string spells, string town, string place) => $"Bought {spells} in {town}: {place} needs it.";

    /// <summary>An errand is skipped because the next ground is open to her.</summary>
    /// <param name="errand">The errand's quest, in her words.</param>
    /// <param name="place">The ground that is open.</param>
    public static string ErrandSkippedOpen(string errand, string place) => $"Skipped {errand}: {place} is open, so she heads there first.";

    /// <summary>A trip home whose new spells opened the next ground: she goes there from town, not back to the old one.</summary>
    /// <param name="place">The ground she moves to.</param>
    public static string OpenedInTown(string place) => $"Her new spells open {place}: heading straight there from town instead of going back.";

    /// <summary>She ran out of a component that only buffs she may do without use: those buffs wait for her next trip home rather than a trip of their own.</summary>
    /// <param name="component">The component's name.</param>
    /// <param name="buffs">The buffs that use it, by name.</param>
    public static string SkipsUntilTrip(string component, IReadOnlyList<string> buffs)
    {
        ArgumentNullException.ThrowIfNull(buffs);
        var names = buffs.Count == 0 ? "the buffs that use them" : string.Join(" and ", buffs);
        var one = buffs.Count == 1;
        return $"Out of {Plural(component)}, which only {names} {(one ? "uses" : "use")}: going on without {(one ? "it" : "them")} until her next trip home.";
    }

    /// <summary>A component only her own buffs use is low, as she casts nothing in the field: no trip is made for it.</summary>
    /// <param name="component">The component's name.</param>
    /// <param name="held">How many are left.</param>
    public static string OwnBuffsShort(string component, int held) =>
        string.Create(CultureInfo.InvariantCulture, $"{(held > 0 ? "Low on" : "Out of")} {Plural(component)}{(held > 0 ? $" ({held} left)" : string.Empty)}, which only her own buffs use: she buys more on her next trip home.");

    /// <summary>The town trip failed twice: she goes back to hunting with what she holds, the supplies still short named.</summary>
    /// <param name="shortOf">The supplies under their stop line, by name; empty when none is short.</param>
    public static string TripGivenUp(IReadOnlyList<string> shortOf)
    {
        ArgumentNullException.ThrowIfNull(shortOf);
        return shortOf.Count == 0
            ? "Could not finish the town trip: back to hunting with what she holds."
            : $"Could not finish the town trip: back to hunting with what she holds, short of {string.Join(", ", shortOf.Select(Plural))}.";
    }

    /// <summary>A starter focus is missing from her pack, which only something major does: she goes home at once to buy another.</summary>
    /// <param name="lost">Each focus missing, by the item's name and its school in words.</param>
    public static string GoesHomeForFoci(IReadOnlyList<(string Focus, string School)> lost)
    {
        ArgumentNullException.ThrowIfNull(lost);
        return $"Lost her {string.Join(" and ", lost.Select(l => l.Focus))}: going home to replace {(lost.Count == 1 ? "it" : "them")}.";
    }

    /// <summary>A starter focus is not in her pack: she casts its school with the full set of components until she buys it back.</summary>
    /// <param name="lost">Each focus missing, by the item's name and its school in words.</param>
    /// <param name="waits">True for a role that casts nothing in the field: its pack holds no full set, so its own buffs of the school wait (<see cref="BurnPlanInput.OwnBuffsOnly"/>).</param>
    public static string CastsWithoutFoci(IReadOnlyList<(string Focus, string School)> lost, bool waits = false)
    {
        ArgumentNullException.ThrowIfNull(lost);
        var one = lost.Count == 1;
        if (waits)
        {
            return $"Her {string.Join(" and ", lost.Select(l => l.Focus))} {(one ? "is" : "are")} not in her pack: her own {string.Join(" and ", lost.Select(l => l.School))} buffs wait until she buys {(one ? "it" : "them")} back.";
        }

        return $"Her {string.Join(" and ", lost.Select(l => l.Focus))} {(one ? "is" : "are")} not in her pack: she casts {string.Join(" and ", lost.Select(l => l.School))} with the full set of components until she buys {(one ? "it" : "them")} back.";
    }

    /// <summary>Every focus is held, so her spells need far fewer components: her Sack was swapped for a Pack like her others.</summary>
    /// <param name="vendor">The vendor the Pack came from.</param>
    public static string SackSwapped(string vendor) => $"Holds all four foci, so she needs far fewer components: swapped her Sack for a Pack from {vendor}.";

    /// <summary>The swap of her Sack for a Pack could not be done: the why first, then when she tries again, from the live clock.</summary>
    /// <param name="why">The reason in a player's words.</param>
    /// <param name="minutes">The whole minutes until it is tried again.</param>
    public static string SackSwapAside(string why, int minutes) =>
        string.Create(CultureInfo.InvariantCulture, $"Could not swap her Sack for a Pack: {why}. Trying again in {minutes} {(minutes == 1 ? "minute" : "minutes")}.");

    /// <summary>The swap of her Sack for a Pack, as the objective a set-aside hands back.</summary>
    public const string SackSwapWords = "the swap of her Sack for a Pack";

    /// <summary>Her side packs and foci had moved out of the order she keeps them in, and she put them back.</summary>
    public static string PacksReordered() => "Her packs were out of order: put her foci back on top and her major-cantrip finds in the lowest pack.";

    /// <summary>A set-aside objective's time has passed.</summary>
    /// <param name="what">The objective in a player's words.</param>
    public static string TryingAgain(string what) => $"Trying {what} again.";

    /// <summary>She can cast every buff the buff bot gives her: she stops visiting it and buffs herself wherever she is.</summary>
    /// <param name="total">The bot's buffs, read from its profile.</param>
    public static string SelfBuffsOn(int total) =>
        string.Create(CultureInfo.InvariantCulture, $"She can cast all {total} of the buff bot's buffs herself now, so she buffs herself wherever she is and no longer visits the bot.");

    /// <summary>She can no longer cast every buff the buff bot gives her: she visits it again.</summary>
    /// <param name="covered">The bot's buffs she can cast, read live.</param>
    /// <param name="total">The bot's buffs.</param>
    public static string SelfBuffsOff(int covered, int total) =>
        string.Create(CultureInfo.InvariantCulture, $"She can cast only {covered} of the buff bot's {total} buffs herself now, so she visits the bot again.");

    /// <summary>She casts enough of the buff bot's buffs at its level to buff herself from now on (the owner's ruling of 2026-11-27): she stays out until her supplies call her home.</summary>
    /// <param name="bot">The bot's name.</param>
    /// <param name="covered">The bot's buffs she casts at its level, read live.</param>
    /// <param name="total">The bot's buffs.</param>
    public static string CutOverOn(string bot, int covered, int total) =>
        string.Create(CultureInfo.InvariantCulture, $"Buffing herself now: casts {covered} of {bot}'s {total} buffs at level VII.");

    /// <summary>She no longer casts enough of the buff bot's buffs at its level: his buffs call her home again.</summary>
    /// <param name="bot">The bot's name.</param>
    /// <param name="covered">The bot's buffs she casts at its level, read live.</param>
    /// <param name="total">The bot's buffs.</param>
    /// <param name="need">The buffs she must cast to buff herself.</param>
    public static string CutOverOff(string bot, int covered, int total, int need) =>
        string.Create(CultureInfo.InvariantCulture, $"Back to {bot} for buffs: casts only {covered} of his {total} buffs at level VII, and needs {need}.");

    /// <summary>A villa step in a player's words, by the step's name in the logs.</summary>
    /// <param name="step">The step's name (<c>VillaSchedule.Name</c>).</param>
    public static string VillaStepWords(string step) => step switch
    {
        Housing.WritHandInStation.StationName => "the hand-in for the villa's writs",
        Housing.LockpickBuyStation.StationName => "the villa's lockpick",
        Housing.VillaPurchaseStation.StationName => "the villa's purchase",
        Housing.RentStation.StationName => "the villa's rent",
        Housing.StorageTripStation.StationName => "the trip to the villa's chests",
        _ => "a stone for the villa's writs",
    };

    /// <summary>A trip's end in town that starts her move to another hunting ground, for <see cref="StaysInTownFor"/>.</summary>
    public const string SwitchJob = "her move to another hunting ground";

    /// <summary>Her first departure from town waits for the rating's start pick (<see cref="Rating.FirstPickGate"/>).</summary>
    public const string WeighsGrounds = "Waiting in town a moment: she is working out which hunting ground pays best before she sets off.";

    /// <summary>The share more experience an hour she leaves her usual ground for, in percent (<see cref="Rating.GroundPickRule.LeaveGain"/>).</summary>
    private static double GroundPickPercent => Rating.GroundPickRule.LeaveGain * 100;

    /// <summary>Why she switched ground by herself: the rating's gain over the ground she left, read from the live lease.</summary>
    /// <param name="self">What the rating weighed.</param>
    public static string SwitchWhy(Rating.RatedSwitchFacts self)
    {
        ArgumentNullException.ThrowIfNull(self);
        if (self.FromXpPerHour == 0)
        {
            return $"Her usual hunt at {Place(self.FromName)} looks too dangerous.";
        }

        return string.Create(CultureInfo.InvariantCulture, $"It pays {self.GainPercent} % more experience an hour than {Place(self.FromName)} at her level.");
    }

    /// <summary>The story's line of her own switch: <c>Moved to the Tusker Quarters: it pays 28 % more experience an hour than the Armory at her level.</c></summary>
    /// <param name="to">The ground she moves to, as <see cref="Place"/> names it.</param>
    /// <param name="self">What the rating weighed.</param>
    public static string SwitchStory(string to, Rating.RatedSwitchFacts self) => $"Moved to {to}: {Lower(SwitchWhy(self))}";

    /// <summary>An ordered hunt's end in a player's words: <c>200 kills</c>, <c>30 minutes of hunting</c>, <c>level 12</c>, <c>5 Prismatic Tapers</c>, <c>her Prismatic Tapers run low</c>.</summary>
    /// <param name="until">The end.</param>
    /// <param name="item">The item's name with <see cref="HuntUntilKind.Item"/>, read from her pack or the catalogs; null when neither names it.</param>
    public static string HuntUntilWords(HuntUntil until, string? item = null)
    {
        ArgumentNullException.ThrowIfNull(until);
        var c = CultureInfo.InvariantCulture;
        return until.Kind switch
        {
            HuntUntilKind.Kills => string.Create(c, $"{until.N:N0} {(until.N == 1 ? "kill" : "kills")}"),
            HuntUntilKind.Minutes => string.Create(c, $"{until.N:N0} {(until.N == 1 ? "minute" : "minutes")} of hunting"),
            HuntUntilKind.Level => string.Create(c, $"level {until.N}"),
            HuntUntilKind.Tapers => "her Prismatic Tapers run low",
            HuntUntilKind.Rating => "another ground pays better",
            HuntUntilKind.Item when item is not null => string.Create(c, $"{until.N:N0} {(until.N == 1 ? item : Plural(item))}"),
            _ => string.Create(c, $"she holds {until.N:N0} of what she was sent for"),
        };
    }

    /// <summary>Why an ordered hunt is over, as the end of a sentence: <c>she made 200 kills.</c>, <c>the order was cancelled.</c>, <c>she died.</c></summary>
    /// <param name="outcome">The lease's end (<see cref="HuntLease.Outcome"/>), or null.</param>
    /// <param name="until">Its end.</param>
    /// <param name="item">The item's name, as for <see cref="HuntUntilWords"/>.</param>
    public static string HuntOverWords(string? outcome, HuntUntil until, string? item = null)
    {
        ArgumentNullException.ThrowIfNull(until);
        var c = CultureInfo.InvariantCulture;
        if (outcome is null)
        {
            return "it ended.";
        }

        if (outcome.StartsWith("done:", StringComparison.Ordinal))
        {
            return until.Kind switch
            {
                HuntUntilKind.Kills => $"she made {HuntUntilWords(until)}.",
                HuntUntilKind.Minutes => string.Create(c, $"she hunted there for {until.N:N0} {(until.N == 1 ? "minute" : "minutes")}."),
                HuntUntilKind.Level => string.Create(c, $"she reached level {until.N}."),
                HuntUntilKind.Tapers => "she was down to her last Prismatic Tapers.",
                HuntUntilKind.Rating when until.Rated is { } was => string.Create(c, $"it no longer pays {GroundPickPercent:0} % more experience an hour than {Place(was.FromName)}."),
                HuntUntilKind.Rating => "it no longer pays enough more than her usual ground.",
                _ when item is not null => $"she holds {HuntUntilWords(until, item)}.",
                _ => "she holds what she was sent for.",
            };
        }

        switch (outcome)
        {
            case "cancelled:hunt-order":
                return "you ordered another hunt.";
            case "cancelled:at-lull":
                return "the order was cancelled.";
            case "expired":
                return "the order ran out of time.";
        }

        if (outcome.StartsWith("cancelled:", StringComparison.Ordinal))
        {
            return "she was stopped.";
        }

        // a failure reads failed:hunt:<ground>:<fact>, the fact a token of OrderedHuntRefusal or the runner's
        var fact = outcome.Split(':', 4) is { Length: 4 } parts ? parts[3] : string.Empty;
        return fact switch
        {
            "death" => "she died.",
            "portal" => "the portal there no longer lets her in.",
            "run-ended" => "the run ended.",
            _ => "she can no longer hunt there.",
        };
    }

    /// <summary>A place's name as a player would say it: the profile's and the travel file's notes in brackets and their "and the walk to" tails cut.</summary>
    /// <param name="name">The name as a profile or the travel file writes it.</param>
    public static string Place(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "an unnamed place";
        }

        var cut = name;
        var bracket = cut.IndexOf(" (", StringComparison.Ordinal);
        if (bracket > 0)
        {
            cut = cut[..bracket];
        }

        var and = cut.IndexOf(" and the ", StringComparison.Ordinal);
        if (and > 0)
        {
            cut = cut[..and];
        }

        return cut.Trim();
    }

    /// <summary>
    /// The first jargon the text holds, or null when it reads plain: a hex number, a decision or item number (<c>D52</c>, <c>M6</c>), a branch tag (<c>m6-</c>), a <c>TODO</c>, a <c>key:value</c> token, or one of the
    /// internal words (rung, station, keeper, cycle, verdict, counters, scenario).
    /// </summary>
    /// <param name="text">The text.</param>
    public static string? Jargon(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var m = JargonPattern().Match(text);
        return m.Success ? m.Value : null;
    }

    [GeneratedRegex(@"0x[0-9A-Fa-f]+|\bm\d+-|\b[DM]\d+\b|TODO|\b[a-z]+[a-z-]*:[a-z]|\b(rung|rungs|station|stations|keeper|cycle|cycles|verdict|counters|scenario|wcid|landblock)\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex JargonPattern();

    /// <summary>She has not the components to cast her recall, so she uses the lifestone command.</summary>
    public const string LifestoneForTapers = "Not enough tapers or scarabs to cast her recall: using the lifestone command.";

    /// <summary>Why she recalls out of a fight-back that owed a trip and never got a lull.</summary>
    public const string NoLullRecall = "Due in town, but enemies kept coming: recalling home while she can still pay for it.";

    /// <summary>The same where the way home is the lifestone command, which costs nothing and holds her still until it goes.</summary>
    public const string NoLullCommand = "Due in town, but enemies kept coming: going home while her health still lasts the lifestone command.";

    private static string HomeReason(in PlainFacts f) =>
        f.SuppliesLeave && f.Trip is not null ? TripReason(f.Trip)
        : f.Retreating ? "Too dangerous to stay."
        : f.UrgentRecall && f.Trip is { Trigger: "buff-bot" } ? "Her buffs are expiring and combat has not let up."
        : f.UrgentRecall && f.NoLull ? f.Role is { HomeByCommand: true } ? NoLullCommand : NoLullRecall
        : f.UrgentRecall && f.Trip is { } trip ? TripReason(trip)
        : f.UrgentRecall ? "She needs to get back to town right away."
        : f.NextStoneFromHome ? "The next stone's cave cannot be reached from here: home first."
        : f.StopPending ? "The run is ending."
        : f.ErrandAfterHome is { } errand ? $"To sell {(f.NoBank ? "" : "and bank ")}first, then {errand}."
        : f.Trip is not null ? TripReason(f.Trip)
        : "To start from town.";

    private static string Lower(string sentence) => sentence.Length > 1 && char.IsUpper(sentence[0]) && !char.IsUpper(sentence[1]) ? char.ToLowerInvariant(sentence[0]) + sentence[1..] : sentence;

    /// <summary>An item's name in the plural: <c>Prismatic Tapers</c>, <c>Scarabs of Lead</c>.</summary>
    /// <param name="item">The item's name.</param>
    internal static string Plural(string item)
    {
        var of = item.IndexOf(" of ", StringComparison.Ordinal);
        var head = of > 0 ? item[..of] : item;
        var plural = head.EndsWith('s') ? head : head + "s";
        return of > 0 ? plural + item[of..] : plural;
    }

    private static string Article(string item) => "aeiouAEIOU".Contains(item[0], StringComparison.Ordinal) ? "an " + item : "a " + item;
}
