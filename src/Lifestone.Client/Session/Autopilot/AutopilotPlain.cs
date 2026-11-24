using System.Globalization;
using System.Text.RegularExpressions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>The facts a move is described from, read by the scenario at the move.</summary>
/// <param name="State">The state entered.</param>
/// <param name="From">The state left.</param>
/// <param name="Kind">The station's kind (<see cref="StationKinds"/>), or null for a state with no station.</param>
/// <param name="Direction">The rung change's direction argument, or null.</param>
/// <param name="TripArgument">The logistics station's trip argument, or null.</param>
/// <param name="Retreating">True when the move is the way home of a retreat.</param>
/// <param name="ManaRetreat">True when that retreat is for mana.</param>
/// <param name="UrgentRecall">True when the move is the urgent recall: a supply line is out with a hostile on her.</param>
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
public readonly record struct PlainFacts(
    AutopilotState State,
    AutopilotState From,
    string? Kind,
    string? Direction,
    string? TripArgument,
    bool Retreating,
    bool ManaRetreat,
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
    QuestHoldNow? Hold = null);

/// <summary>A retrieve or discard order as the HUD tells it, read from the live order at the move.</summary>
/// <param name="Discard">True for a discard, false for a retrieve.</param>
/// <param name="Count">The pieces it names.</param>
public sealed record PlainStorage(bool Discard, int Count);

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
public readonly record struct QuestReason(QuestPurpose Purpose, bool HandIn = false, int WritsHeld = 0, int WritsWanted = 0, string? WritGoal = null, int BandFrom = 0, int BandBefore = 0)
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
public sealed record PlainHunt(string Ground, string Until, string? Over, bool Chosen);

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

    /// <summary>A move in a player's words.</summary>
    /// <param name="f">The move's facts.</param>
    public static PlainNow Describe(in PlainFacts f)
    {
        var ground = Place(f.Ground);
        if (f.State == AutopilotState.Stopped && f.Hunt is { } hunt && f.StopName?.StartsWith(AutopilotHostLogic.MoveOnReason, StringComparison.Ordinal) == true && (hunt.Over is not null || hunt.Chosen))
        {
            var at = Place(hunt.Ground);
            return hunt.Over is { } over
                ? new($"Leaving {at}.", "Her ordered hunt is over: " + over, $"Ordered hunt in {at} over: {over}")
                : new($"Moving to {at}.", $"Ordered to hunt there until {hunt.Until}.", $"Ordered to hunt in {at} until {hunt.Until}.");
        }

        if (f.State == AutopilotState.Stopped)
        {
            var why = StopReason(f.StopName);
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
            case StationKinds.DenFight when f.Hunt is { Over: null } ordered:
                return new($"Hunting in {ground}.", $"Ordered to hunt here until {ordered.Until}.", !f.HuntedBefore ? $"Started hunting in {ground}." : f.LeftSinceHunt ? $"Back in {ground}." : null);

            case StationKinds.DenFight:
                return !f.HuntedBefore ? new($"Hunting in {ground}.", "Earning experience.", $"Started hunting in {ground}.")
                    : f.LeftSinceHunt ? new($"Hunting in {ground}.", "Back to hunting.", $"Back in {ground}.")
                    : new($"Hunting in {ground}.", "Earning experience.", null);

            case StationKinds.Logistics:
            {
                var why = TripReason(f.Trip, f.TripArgument);
                return new("On a trip to town.", why, (f.InGround ? $"Left {ground}: " : "Trip to town: ") + Lower(why));
            }

            case StationKinds.BuyTrip:
                return new("Buying supplies.", "She needs a supply only one shop sells.", "Went to buy a rare supply.");

            case StationKinds.DenTravel when f.Hunt is { Over: null } ordered && f.From != AutopilotState.Trip:
                return new($"Travelling to {ground}.", $"Ordered to hunt there until {ordered.Until}.", $"Ordered to hunt in {ground} until {ordered.Until}.");

            case StationKinds.DenTravel:
                return new(
                    $"Travelling to {ground}.",
                    f.From == AutopilotState.Trip ? "Supplies done; back to hunting." : "To hunt there.",
                    f.From == AutopilotState.Trip ? $"Heading back to {ground}." : $"Heading to {ground}.");

            case StationKinds.RecallHome:
            case StationKinds.RungChange when !string.Equals(f.Direction, "out", StringComparison.Ordinal):
            {
                var why = HomeReason(f);
                return new("Heading home.", why, (f.InGround ? $"Left {ground}: " : "Went home: ") + Lower(why));
            }

            case StationKinds.RungChange when f.Hunt is { Over: null } ordered:
            {
                var to = Place(ordered.Ground);
                return new($"Moving to {to}.", $"Ordered to hunt there until {ordered.Until}.", $"Ordered to hunt in {to} until {ordered.Until}.");
            }

            case StationKinds.RungChange:
            {
                var to = Place(f.Destination ?? f.Ground);
                return new($"Moving to {to}.", "A better hunting ground for her level.", $"Moving on to {to}.");
            }

            case StationKinds.Buff:
                return f.State == AutopilotState.Upkeep
                    ? new("Recasting her buffs.", "Some were about to wear off.", "Recast her buffs.")
                    : new("Casting her buffs.", "Before she heads out to hunt.", "Cast her buffs.");

            case StationKinds.BuffBot:
                return new("Getting buffs from the buff bot.", "Its buffs are stronger than her own.", "Got buffs from the buff bot.");

            case StationKinds.HarmHeal:
                return new("Healing up.", "Her health was low.", "Stopped to heal.");

            case StationKinds.Bind:
                return new("Binding to the lifestone.", "So she comes back here if she dies.", "Bound to the lifestone.");

            case StationKinds.Death:
                return new("Recovering from a death.", "She died and is getting back on her feet.", f.InGround ? $"Died in {ground}." : "Died.");

            case StationKinds.Quest when f.Hold is { } hold:
                return QuestHoldWords(hold);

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
                return new("Opening the Pathwarden's chest.", "It holds a robe, gloves and boots for a new character.", "Collected the Pathwarden's gear.");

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
        return string.Create(CultureInfo.InvariantCulture, $"Handing in {hold.Quest} will bring her to level {hold.Level} once she earns {hold.Short:N0} more experience here.");
    }

    /// <summary>The story's line when the hold begins.</summary>
    /// <param name="hold">The hold.</param>
    public static string QuestHoldStory(QuestHoldNow hold)
    {
        ArgumentNullException.ThrowIfNull(hold);
        return string.Create(CultureInfo.InvariantCulture, $"Stayed to hunt in {hold.Place}: handing in {hold.Quest} will bring her to level {hold.Level} with {hold.Short:N0} more experience.");
    }

    /// <summary>The story's line when the hold ends: the hand-in now reaches the level, or how much it is still short.</summary>
    /// <param name="place">The dungeon's name.</param>
    /// <param name="quest">The quest's name.</param>
    /// <param name="level">The level the hand-in is to reach.</param>
    /// <param name="short">The experience still short (0: none).</param>
    public static string QuestHoldOver(string place, string quest, int level, long @short) => @short <= 0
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
    public static string TripReason(TripOrder? order, string? tripArgument = null)
    {
        if (order is { } o)
        {
            var v = o.Verdict;
            var line = v.Line?.Name;
            switch (v.Cause)
            {
                case LogisticsCause.StockLow when line is not null:
                    return string.Create(CultureInfo.InvariantCulture, $"Low on {Plural(line)} ({v.Held:N0} left).");
                case LogisticsCause.StockStop when line is not null:
                    return string.Create(CultureInfo.InvariantCulture, $"Almost out of {Plural(line)} ({v.Held:N0} left).");
                case LogisticsCause.Burden:
                    return string.Create(CultureInfo.InvariantCulture, $"Her pack is too heavy ({v.BurdenPercent}% load).");
                case LogisticsCause.Slots:
                case LogisticsCause.FullPack:
                    return "Her pack is full of loot to sell.";
                case LogisticsCause.Cadence:
                    return "Her regular trip to sell loot.";
                case LogisticsCause.Sale:
                    return v.SalePayout > 0
                        ? string.Create(CultureInfo.InvariantCulture, $"To sell loot (about {v.SalePayout:N0} pyreals) and buy supplies.")
                        : "To sell loot and buy supplies.";
                case LogisticsCause.Learn:
                    return v.Learn?.Spell?.Name is { } spell ? $"To buy a new spell: {spell}." : "To buy a new spell.";
                case LogisticsCause.Foci:
                    return v.Focus?.Focus.Name is { } focus ? $"To buy {Article(focus)}." : "To buy a spell focus.";
                case LogisticsCause.Hour:
                    return string.Create(CultureInfo.InvariantCulture, $"An hour of hunting done ({v.Held} min); time to sell.");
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
            JourneyPlans.TripErrandRoom => "To make room before an errand.",
            JourneyPlans.TripTopUp => "To stock up for the session.",
            _ => "To sell loot and restock.",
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
            QuestPurpose.Ladder when reason.BandFrom > 0 && reason.BandBefore > reason.BandFrom => string.Create(c, $"A quest for levels {reason.BandFrom} to {reason.BandBefore - 1}, done once on the way up."),
            QuestPurpose.Ladder => "A quest for her level, done once on the way up.",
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
    public static string StopReason(string? stop)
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

        if (stop.StartsWith("logistics-stop", StringComparison.Ordinal))
        {
            return "She ran out of a supply she cannot buy.";
        }

        if (stop.StartsWith("failed", StringComparison.Ordinal))
        {
            return "Something went wrong that it could not fix.";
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
        (FinishGoals.Wand, FinishEnd.Done) => "the Atlan wand is done",
        (FinishGoals.Wand, FinishEnd.OutOfReach) => "the Atlan wand is out of reach at this level",
        (FinishGoals.Wand, _) => "the Atlan wand is switched off for this run",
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

    /// <summary>Under the hold, a goal's step can start now: she leaves the hunt for it.</summary>
    /// <param name="what">The goal in a player's words.</param>
    public static string FinishWork(string what) => $"Heading home to work on {what}: it can go on now.";

    /// <summary>An objective failed and is set aside: the why first, then when she tries again, from the live clock.</summary>
    /// <param name="what">The objective in a player's words.</param>
    /// <param name="minutes">The whole minutes until it is weighed again.</param>
    public static string SetAsideFor(string what, int minutes) =>
        string.Create(CultureInfo.InvariantCulture, $"Could not finish {what}. Trying again in {minutes} {(minutes == 1 ? "minute" : "minutes")}.");

    /// <summary>Her rest to recharge a bar no potion or spell of hers can fill (the vitals policy's rest).</summary>
    /// <param name="bar">The bar: "health", "stamina" or "mana".</param>
    /// <param name="lying">True when she lies down for it.</param>
    public static string RestsFor(string bar, bool lying) =>
        lying ? $"Low on {bar} with nothing to restore it: lying down to rest, only until she has enough to go on." : $"Low on {bar} with nothing to restore it: resting on her feet, only until she has enough to go on.";

    /// <summary>She goes on short of stamina, as nothing of hers restores it and she does not rest for it.</summary>
    /// <param name="stamina">Her stamina now.</param>
    /// <param name="max">Her maximum stamina.</param>
    public static string GoesOnTired(uint stamina, uint max) =>
        string.Create(CultureInfo.InvariantCulture, $"Low on stamina ({stamina} of {max}) with nothing to restore it: going on without a rest.");

    /// <summary>An objective she died in is weighed again while she is still weakened by that death: it waits until she has recovered.</summary>
    /// <param name="what">The objective in a player's words.</param>
    public static string WaitsToRecover(string what) => $"She died working on {what} and is still weakened: waiting to recover before trying it again.";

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

    /// <summary>An ordered hunt's end in a player's words: <c>200 kills</c>, <c>30 minutes of hunting</c>, <c>level 12</c>, <c>5 Prismatic Tapers</c>.</summary>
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
                _ when item is not null => $"she holds {HuntUntilWords(until, item)}.",
                _ => "she holds what she was sent for.",
            };
        }

        switch (outcome)
        {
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

    private static string HomeReason(in PlainFacts f) =>
        f.SuppliesLeave && f.Trip is not null ? TripReason(f.Trip)
        : f.Retreating ? (f.ManaRetreat ? "Low on mana with enemies close." : "Too dangerous to stay.")
        : f.UrgentRecall ? "Out of a supply with enemies close."
        : f.StopPending ? "The run is ending."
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
