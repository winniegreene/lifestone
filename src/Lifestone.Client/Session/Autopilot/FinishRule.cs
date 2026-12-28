using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>The end goals a climb may be asked to finish before its level stop (<c>--autopilot-finish</c>; docs/session.md section 213).</summary>
[Flags]
public enum FinishGoals
{
    /// <summary>None: the level stop is never held.</summary>
    None = 0,

    /// <summary>The Atlan wand, a war mage's: the ladder errand that makes one (<see cref="FinishRule.ErrandOf"/>).</summary>
    Wand = 1,

    /// <summary>The villa: the purchase of her house by the villa track.</summary>
    Villa = 2,

    /// <summary>The turn-ins: a held trophy due for its turn-in, and a kill task whose kills are complete.</summary>
    TurnIns = 4,

    /// <summary>The Atlan sword, a swordsman's: the ladder errand that makes one.</summary>
    Sword = 8,

    /// <summary>Every goal. A role with another weapon has its own in the wand's place (<see cref="FinishRule.For"/>).</summary>
    All = Wand | Villa | TurnIns,
}

/// <summary>Where one end goal stands (<see cref="FinishRule.Decide"/>).</summary>
public enum FinishEnd
{
    /// <summary>Not done yet: it holds the level stop, whether she can work it now or waits for it.</summary>
    Open,

    /// <summary>Done, or nothing of it is owed.</summary>
    Done,

    /// <summary>Out of reach at the level she stops at: the stop level is under the errand's band, the settings file's level for it or the purchase's level, or the band has passed, or passes first, with the quest undone.</summary>
    OutOfReach,

    /// <summary>The launch switched off what runs it: the quests, the villa track, the loot, or the run is not the level up job's own loop.</summary>
    Off,

    /// <summary>The option does not name it.</summary>
    NotAsked,
}

/// <summary>What is known of the errand that makes the Atlan weapon of her ladder.</summary>
/// <param name="QuestsRunIt">True when the ladder's quests are on and her quest picks allow the errand at her level.</param>
/// <param name="Call">The errand's own decision (<see cref="AutopilotQuestRule.LadderCalls"/>), or null when the catalog read holds no such errand.</param>
/// <param name="FirstPlaceKnown">True when the quest's first place is in a travel place: a <c>no-route</c> refusal is then only where she stands now.</param>
/// <param name="RollWait">The roll the errand's start waits for (her chance is under the floor), in words with its numbers, or null.</param>
/// <param name="RecoverWait">Why the errand's start waits for her vitae after her death in it, in words, or null.</param>
/// <param name="WieldWait">The wield rule the errand's start waits for (her base skill is under what the weapon asks), in words with its numbers, or null.</param>
/// <param name="WaitsForLevel">With the quests on, the settings file's first level for the errand when it is above hers (<see cref="AutopilotQuestPicks.WaitsForLevel"/>), or null.</param>
public sealed record FinishWand(bool QuestsRunIt, LadderErrandCall? Call, bool FirstPlaceKnown, string? RollWait = null, string? RecoverWait = null, string? WieldWait = null, int? WaitsForLevel = null)
{
    /// <summary>The creature of the errand's hunt that no weapon in his packs hurts, in words, or null.</summary>
    public string? WeaponWait { get; init; }

    /// <summary>The goal the weapon is (<see cref="FinishRule.WeaponOf"/>).</summary>
    public FinishGoals Goal { get; init; } = FinishGoals.Wand;

    /// <summary>The errand's key, or null when no quest of hers makes the weapon.</summary>
    public string? Errand { get; init; } = FinishRule.WandKey;
}

/// <summary>What is known of the villa's purchase.</summary>
/// <param name="TrackOn">True when the villa track runs (the switch, in the level up job's own loop).</param>
/// <param name="Read">The villa schedule's own inputs, or null while the pack is unread.</param>
/// <param name="MinLevel">The level the purchase asks (the block's guardian's MinLevel).</param>
/// <param name="MoneyCanGrow">True when the hunt loots, so the sale's money rises.</param>
/// <param name="MoneyPerHour">The run's money trend in pyreals an hour (the cycle line's <c>per_h</c>), or null while its span is not read.</param>
public sealed record FinishVilla(bool TrackOn, VillaInput? Read, int MinLevel, bool MoneyCanGrow, double? MoneyPerHour = null);

/// <summary>One turn-in owed now: a held trophy whose turn-in runs, or a kill task whose counter reads complete.</summary>
/// <param name="Key">The quest's key.</param>
/// <param name="KillTask">True for a kill task's talk, false for a trophy's hand-in.</param>
/// <param name="Aside">The set-aside standing on it in words (<see cref="SetAside.Text"/>), or null.</param>
/// <param name="OutOfBand">Why the quest's own level band refuses the talk, or null.</param>
public sealed record FinishTurnIn(string Key, bool KillTask, string? Aside, string? OutOfBand);

/// <summary>What <see cref="FinishRule.Decide"/> reads.</summary>
/// <param name="Asked">The goals the option names.</param>
/// <param name="LevelUpLoop">True in the level up job's own loop (not a task, not the den run): the errands and the villa track run nowhere else.</param>
/// <param name="Level">Her level.</param>
/// <param name="StopLevel">The level the run stops at (<c>--autopilot-level</c>), or 0 for none.</param>
/// <param name="Wand">The wand's errand.</param>
/// <param name="Villa">The villa's purchase.</param>
/// <param name="TurnIns">The turn-ins owed now.</param>
/// <param name="TrophiesUnread">Why the held trophies cannot be read now (the pack is unread, no rung is chosen), or null when they are read.</param>
public sealed record FinishInput(FinishGoals Asked, bool LevelUpLoop, int Level, int StopLevel, FinishWand Wand, FinishVilla Villa, IReadOnlyList<FinishTurnIn> TurnIns, string? TrophiesUnread = null);

/// <summary>One goal's verdict.</summary>
/// <param name="Goal">The goal.</param>
/// <param name="End">Where it stands.</param>
/// <param name="Token">The reason as a token (kebab case), for the log's fields.</param>
/// <param name="Why">The reason in words, with every number and the failure's stop name.</param>
/// <param name="Plain">The goal in a player's words, for the HUD: <c>the villa (4 of 5 writs)</c>.</param>
/// <param name="WaitsForLevel">The level an open goal waits for before it can start, inside the run, or null.</param>
public sealed record FinishGoalVerdict(FinishGoals Goal, FinishEnd End, string Token, string Why, string Plain, int? WaitsForLevel = null)
{
    /// <summary>The goal's token: <c>wand</c>, <c>villa</c>, <c>turn-ins</c>.</summary>
    public string Name => FinishRule.Name(Goal);

    /// <summary>One clause for a log line: <c>villa: open (writs-short): ...</c>.</summary>
    public string Clause => $"{Name}: {FinishRule.Name(End)} ({Token}): {Why}";
}

/// <summary>The rule's answer: every goal with its end.</summary>
/// <param name="Goals">The weapon of her ladder, the villa and the turn-ins, in that order; an asked weapon that is another role's stands before them.</param>
public sealed record FinishVerdict(IReadOnlyList<FinishGoalVerdict> Goals)
{
    /// <summary>The goals still open.</summary>
    public IReadOnlyList<FinishGoalVerdict> Open => [.. Goals.Where(g => g.End == FinishEnd.Open)];

    /// <summary>The asked goals that are closed.</summary>
    public IReadOnlyList<FinishGoalVerdict> Closed => [.. Goals.Where(g => g.End is not (FinishEnd.Open or FinishEnd.NotAsked))];

    /// <summary>The asked goals the run cannot finish as it was launched: out of reach at its stop level, or switched off.</summary>
    public IReadOnlyList<FinishGoalVerdict> Unreachable => [.. Goals.Where(g => g.End is FinishEnd.OutOfReach or FinishEnd.Off)];

    /// <summary>The open goals that wait for a level inside the run.</summary>
    public IReadOnlyList<FinishGoalVerdict> Waiting => [.. Goals.Where(g => g is { End: FinishEnd.Open, WaitsForLevel: not null })];

    /// <summary>True while a goal is open: the level stop is held.</summary>
    public bool Holds => Goals.Any(g => g.End == FinishEnd.Open);

    /// <summary>The log's fields, one a goal: <c>wand=open villa=done turn-ins=not-asked</c>. Two verdicts with the same fields hold the same set of open goals.</summary>
    public string Fields => string.Join(' ', Goals.Select(g => $"{g.Name}={FinishRule.Name(g.End)}"));

    /// <summary>Every asked goal's clause, the open ones first, or <c>none asked</c>.</summary>
    public string Clauses => Open.Concat(Closed).Select(g => g.Clause).DefaultIfEmpty("none asked").Aggregate((a, b) => a + "; " + b);

    /// <summary>The fields as a stopped run ends them: a goal still open reads <c>undone</c>.</summary>
    public string StopFields => string.Join(' ', Goals.Select(g => $"{g.Name}={(g.End == FinishEnd.Open ? FinishRule.Undone : FinishRule.Name(g.End))}"));

    /// <summary>The clauses as a run stopped by <paramref name="stop"/> ends them: a goal still open is undone because the run was stopped, with where it stood.</summary>
    public string StopClauses(string stop) =>
        Open.Select(g => $"{g.Name}: {FinishRule.Undone}: the run was stopped ({stop}) with it at ({g.Token}): {g.Why}").Concat(Closed.Select(g => g.Clause)).DefaultIfEmpty("none asked").Aggregate((a, b) => a + "; " + b);
}

/// <summary>
/// The finish rule, pure (docs/session.md section 213): which end goals a climb was asked to finish are still open when its level stop comes due. The wand and the villa are part of the run: each stays open until it is
/// done, whatever failed and however slowly it comes. A goal closes undone only when the game's own rules put it out of reach at the stop level, or the launch switched off what runs it. A kill task whose kills are
/// complete holds the stop until its talk is made; a held trophy alone does not, because the stop's own way home hands it in.
/// </summary>
public static class FinishRule
{
    /// <summary>The Atlan wand's quest key (its file <c>atlan-wand.json</c>, whose <c>ladder</c> object is its band).</summary>
    public const string WandKey = "atlan-wand";

    /// <summary>The option's words. The first two are the weapons, a role's own each (<see cref="WeaponOf"/>).</summary>
    public static IReadOnlyList<string> Words { get; } = ["wand", "sword", "villa", "turn-ins"];

    /// <summary>The goal's token.</summary>
    public static string Name(FinishGoals goal) => goal switch
    {
        FinishGoals.Wand => Words[0],
        FinishGoals.Sword => Words[1],
        FinishGoals.Villa => Words[2],
        FinishGoals.TurnIns => Words[3],
        _ => throw new ArgumentOutOfRangeException(nameof(goal), goal, "one goal has a name"),
    };

    /// <summary>The Atlan weapon the role's ladder ends with: the kind it fights with.</summary>
    public static FinishGoals WeaponOf(CharacterRole role)
    {
        ArgumentNullException.ThrowIfNull(role);
        return role.Attack == RoleAttack.Swing ? FinishGoals.Sword : FinishGoals.Wand;
    }

    /// <summary>The ladder errand among <paramref name="quests"/> that makes the weapon, or null. Its reward says so by the end of its name, after the stone set in it (the Minor Smoldering Atlan Wand).</summary>
    public static Quest? ErrandOf(FinishGoals weapon, IEnumerable<Quest> quests) =>
        quests.FirstOrDefault(q => q.Ladder is not null && q.Done.Item?.Name.EndsWith("Atlan " + Name(weapon), StringComparison.OrdinalIgnoreCase) == true);

    /// <summary>The goals as the role has them: <c>all</c> means its own weapon. A weapon asked by its word stays as asked, and <see cref="Decide"/> refuses another role's by name.</summary>
    public static FinishGoals For(FinishGoals asked, CharacterRole role) =>
        asked == FinishGoals.All ? WeaponOf(role) | FinishGoals.Villa | FinishGoals.TurnIns : asked;

    /// <summary>A weapon's reason token when no quest of hers makes it: it is another role's, or its errand is not in the catalog.</summary>
    public const string NoQuest = "no-quest";

    /// <summary>The weapon's reason token while it is due and its start waits for its roll: the hold then owes a spend to each cycle's check.</summary>
    public const string WaitsForRoll = "waits-for-roll";

    /// <summary>The weapon's reason token while it is due and its start waits for the base skill the weapon asks to be wielded: the hold owes a spend to each cycle's check, as for the roll.</summary>
    public const string WaitsForWield = "waits-for-wield";

    /// <summary>The weapon's reason token while it is due and its start waits for a weapon that hurts what its hunt meets: no spend brings one, a corpse does.</summary>
    public const string WaitsForWeapon = "waits-for-weapon";

    /// <summary>The stop line's word for a goal still open when the run was stopped.</summary>
    public const string Undone = "undone";

    /// <summary>The end's token: <c>open</c>, <c>done</c>, <c>out-of-reach</c>, <c>off</c>, <c>not-asked</c>.</summary>
    public static string Name(FinishEnd end) => end switch
    {
        FinishEnd.Open => "open",
        FinishEnd.Done => "done",
        FinishEnd.OutOfReach => "out-of-reach",
        FinishEnd.Off => "off",
        _ => "not-asked",
    };

    /// <summary>The option's value of <paramref name="goals"/>: <c>none</c>, <c>all</c>, or the words separated by commas.</summary>
    public static string Text(FinishGoals goals) => goals switch
    {
        FinishGoals.None => "none",
        FinishGoals.All => "all",
        _ => string.Join(',', Each.Where(g => goals.HasFlag(g)).Select(Name)),
    };

    /// <summary>Reads the option's value: <c>none</c>, <c>all</c>, or a comma-separated list of <see cref="Words"/>, each once. Null with <paramref name="error"/> naming what is wrong.</summary>
    /// <param name="value">The option's value.</param>
    /// <param name="error">Why the value was refused, or null.</param>
    public static FinishGoals? Parse(string? value, out string? error)
    {
        error = null;
        var text = (value ?? string.Empty).Trim();
        switch (text)
        {
            case "none":
                return FinishGoals.None;
            case "all":
                return FinishGoals.All;
        }

        var goals = FinishGoals.None;
        foreach (var raw in text.Split(','))
        {
            var word = raw.Trim();
            var at = Words.ToList().IndexOf(word);
            if (at < 0)
            {
                error = $"'{value}' is not none, all or a list of {string.Join(", ", Words)}" + (word.Length == 0 ? " (an empty word)" : $" ('{word}')");
                return null;
            }

            if (goals.HasFlag(Each[at]))
            {
                error = $"'{value}' names '{word}' twice";
                return null;
            }

            goals |= Each[at];
        }

        return goals;
    }

    /// <summary>The verdict: each goal's end, with its reason.</summary>
    public static FinishVerdict Decide(FinishInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var own = input.Wand.Goal;
        var others = Weapons.Where(w => w != own && input.Asked.HasFlag(w)).Select(NotHers);
        return new([.. others, Gate(input, own, Weapon), Gate(input, FinishGoals.Villa, Villa), Gate(input, FinishGoals.TurnIns, TurnIns)]);
    }

    private static readonly FinishGoals[] Each = [FinishGoals.Wand, FinishGoals.Sword, FinishGoals.Villa, FinishGoals.TurnIns]; // as Words
    private static readonly FinishGoals[] Weapons = [FinishGoals.Wand, FinishGoals.Sword];

    private const string VillaPlain = "the villa";
    private const string TurnInsPlain = "her hand-ins";

    /// <summary>The goal in a player's words.</summary>
    public static string PlainOf(FinishGoals goal) => goal switch
    {
        FinishGoals.Wand or FinishGoals.Sword => "the Atlan " + Name(goal),
        FinishGoals.Villa => VillaPlain,
        _ => TurnInsPlain,
    };

    private static FinishGoalVerdict NotHers(FinishGoals weapon) => new(weapon, FinishEnd.Off, NoQuest, $"no quest of hers makes {PlainOf(weapon)}", PlainOf(weapon));

    private static FinishGoalVerdict Gate(FinishInput input, FinishGoals goal, Func<FinishInput, FinishGoalVerdict> decide)
    {
        if (!input.Asked.HasFlag(goal))
        {
            return new(goal, FinishEnd.NotAsked, "not-asked", "the option does not name it", PlainOf(goal));
        }

        return input.LevelUpLoop
            ? decide(input)
            : new(goal, FinishEnd.Off, "not-the-level-up-loop", "the run is not the level up job's own loop, which alone runs the errands and the villa track", PlainOf(goal));
    }

    private static FinishGoalVerdict Weapon(FinishInput input)
    {
        var c = CultureInfo.InvariantCulture;
        var wand = input.Wand;
        var plain = PlainOf(wand.Goal);
        FinishGoalVerdict End(FinishEnd end, string token, string why) => new(wand.Goal, end, token, why, plain);
        if (wand.Errand is not { } key)
        {
            return NotHers(wand.Goal);
        }

        if (!wand.QuestsRunIt && wand.WaitsForLevel is null)
        {
            return End(FinishEnd.Off, "quests-off", $"the ladder's quests are off or the quest selection does not name {key}");
        }

        if (wand.Call is not { } call)
        {
            return End(FinishEnd.Off, "no-errand", $"the quest catalog read holds no ladder errand {key}");
        }

        if (call.Refusal is "done-once" or "not-due")
        {
            return End(FinishEnd.Done, call.Refusal, call.Why);
        }

        if (call.Quest.Ladder is { } band)
        {
            if (band.Passed(input.Level))
            {
                return call.Missed
                    ? End(FinishEnd.OutOfReach, "band-passed", call.Why + ": its band has passed with the quest undone, and it is not run past its band")
                    : End(FinishEnd.Done, "band-passed-done", call.Why + ", and the quest is recorded done");
            }

            if (input.StopLevel > 0 && input.StopLevel < band.FromLevel)
            {
                return End(FinishEnd.OutOfReach, "below-band", string.Create(c, $"out of reach at this level: the run stops at level {input.StopLevel}, under the errand's first level {band.FromLevel} ({band})"));
            }
        }

        // Under the settings file's level the picks refuse it, which is a wait, not a switch: the stop level and the errand's band decide whether that level comes in this run.
        if (wand.WaitsForLevel is { } at)
        {
            if (call.Quest.Ladder is { } ladder && ladder.Passed(at))
            {
                return End(FinishEnd.OutOfReach, "band-passes-first", string.Create(c, $"out of reach: the settings file runs {key} from level {at}, and the errand's band ({ladder}) has passed by then"));
            }

            return input.StopLevel > 0 && input.StopLevel < at
                ? End(FinishEnd.OutOfReach, "below-file-level", string.Create(c, $"out of reach at this level: the run stops at level {input.StopLevel}, under level {at}, where the settings file first runs {key}"))
                : new(wand.Goal, FinishEnd.Open, "waits-for-level", string.Create(c, $"the settings file runs {key} from level {at} and she is level {input.Level}: it waits for that level"), plain, at);
        }

        if (call.Runs)
        {
            if (wand.RecoverWait is { } recover)
            {
                return End(FinishEnd.Open, "waits-to-recover", $"due, and its start waits for her vitae: {recover}");
            }

            if (wand.WieldWait is { } wield)
            {
                return End(FinishEnd.Open, WaitsForWield, $"due, and its start waits for its wield rule: {wield}; her level-ups and her experience buy toward it");
            }

            if (wand.WeaponWait is { } weapon)
            {
                return End(FinishEnd.Open, WaitsForWeapon, $"due, and its start waits for a weapon: {weapon}; one she finds ends the wait");
            }

            return wand.RollWait is { } roll
                ? End(FinishEnd.Open, WaitsForRoll, $"due, and its start waits for its roll: {roll}; her level-ups and her experience buy toward it")
                : End(FinishEnd.Open, "due", call.Why);
        }

        return call.Refusal switch
        {
            AutopilotQuestRule.SetAsideRefusal => End(FinishEnd.Open, call.Refusal, call.Why),
            "level-out-of-band" => End(FinishEnd.Open, "below-band-yet", call.Why + ": she has not reached the errand's first level yet"),
            "no-route" when wand.FirstPlaceKnown => End(FinishEnd.Open, "no-route-here", call.Why + ": read again as she moves"),
            _ => End(FinishEnd.Open, call.Refusal ?? "refused", call.Why + ": read again at each way home"),
        };
    }

    private static FinishGoalVerdict Villa(FinishInput input)
    {
        var c = CultureInfo.InvariantCulture;
        FinishGoalVerdict End(FinishEnd end, string token, string why, string? plain = null) => new(FinishGoals.Villa, end, token, why, plain ?? VillaPlain);
        var villa = input.Villa;
        if (!villa.TrackOn)
        {
            return End(FinishEnd.Off, "track-off", "the villa track is off");
        }

        if (villa.Read is { Status: HouseOwnership.Owned })
        {
            return End(FinishEnd.Done, "owns-house", "the account owns a house");
        }

        if (input.StopLevel > 0 && input.StopLevel < villa.MinLevel)
        {
            return End(FinishEnd.OutOfReach, "below-purchase-level", string.Create(c, $"out of reach at this level: the run stops at level {input.StopLevel}, under the purchase's level {villa.MinLevel}"));
        }

        if (villa.Read is not { } read)
        {
            return End(FinishEnd.Open, "pack-unread", "the pack is not read yet");
        }

        if (read.Status == HouseOwnership.Unknown)
        {
            return End(FinishEnd.Open, "status-unread", "the house status is asked and not answered yet");
        }

        var price = read.Block.Price;
        var held = read.Held;
        var writs = string.Create(c, $"{held.Writs} of {price.Writs} writs");
        var money = string.Create(c, $"{held.Money:N0} of {price.Pyreals:N0} pyreals");
        var plain = held.Writs < price.Writs ? $"{VillaPlain} ({writs})"
            : held.Lockpicks < price.Lockpicks ? $"{VillaPlain} (its lockpick)"
            : held.Money < price.Pyreals ? $"{VillaPlain} ({money})"
            : VillaPlain;
        if (held.Money < price.Pyreals && !villa.MoneyCanGrow)
        {
            return End(FinishEnd.Off, "loot-off", $"{money} are held and the hunt does not loot, so no sale raises them");
        }

        var trend = villa.MoneyPerHour is { } perHour ? string.Create(c, $"the run's money trend is {perHour:+#,0;-#,0;0} pyreals an hour") : "the run's money trend is not read yet";
        var stands = string.Create(c, $"no house is owned: {writs}, {held.Lockpicks} of {price.Lockpicks} lockpicks, {money}{(held.Money < price.Pyreals ? "; " + trend : string.Empty)}");

        // The step the purchase needs next: a set-aside on it is what she waits for.
        string? Aside(VillaStep step) => read.Aside.TryGetValue(step, out var text) ? $"the villa step {VillaSchedule.Name(step)} is set aside ({text})" : null;
        if (held.Writs < price.Writs)
        {
            var (_, stones, need) = WritRule.Need(held.Writs, read.Stones, price.Writs, read.HalfPending);
            var waits = Aside(VillaStep.WritHandIn)
                ?? (stones > 0 ? Aside(VillaStep.WritFetch) ?? (read.Caves.Any(cave => cave.RouteTodo is null) ? null : $"every stone cave is set aside, held by creatures she cannot beat, or without a walk, and stones are still to fetch ({need})") : null);
            if (waits is not null)
            {
                return End(FinishEnd.Open, "writs-wait", $"{stands}; {waits}; the writs are still short ({need})", plain);
            }
        }

        if (held.Lockpicks < price.Lockpicks && Aside(VillaStep.LockpickBuy) is { } pick)
        {
            return End(FinishEnd.Open, "lockpick-wait", $"{stands}; {pick}", plain);
        }

        if (Aside(VillaStep.Purchase) is { } purchase)
        {
            return End(FinishEnd.Open, "purchase-wait", $"{stands}; {purchase}", plain);
        }

        var token = held.Writs < price.Writs ? "writs-short" : held.Lockpicks < price.Lockpicks ? "lockpick-short" : held.Money < price.Pyreals ? "money-short" : "purchase-due";
        return End(FinishEnd.Open, token, stands, plain);
    }

    private static FinishGoalVerdict TurnIns(FinishInput input)
    {
        FinishGoalVerdict End(FinishEnd end, string token, string why, string? plain = null) => new(FinishGoals.TurnIns, end, token, why, plain ?? TurnInsPlain);
        var tasks = input.TurnIns.Where(t => t.KillTask).ToList();
        var trophies = input.TurnIns.Where(t => !t.KillTask).ToList();
        var trophyNote = input.TrophiesUnread is { } unread ? $"; the held trophies are not read ({unread})"
            : trophies.Count > 0 ? $"; held and due, handed in on the stop's own way home: {string.Join(", ", trophies.Select(t => t.Key))}"
            : string.Empty;
        var open = tasks.Where(t => t.OutOfBand is null).ToList();
        if (open.Count > 0)
        {
            var plain = open.Count == 1 ? "1 hand-in" : string.Create(CultureInfo.InvariantCulture, $"{open.Count} hand-ins");
            return End(FinishEnd.Open, open.Any(t => t.Aside is null) ? "owed" : "owed-set-aside", "kill tasks complete, their talk owed: " + string.Join(", ", open.Select(t => t.Aside is { } aside ? $"{t.Key} (set aside: {aside})" : t.Key)) + trophyNote, plain);
        }

        if (tasks.Count > 0)
        {
            return End(FinishEnd.OutOfReach, "out-of-band", "every kill task whose kills are complete is out of its quest's level band: " + string.Join(", ", tasks.Select(t => $"{t.Key} ({t.OutOfBand})")) + trophyNote);
        }

        return End(FinishEnd.Done, trophies.Count > 0 ? "trophies-at-the-stop" : "none-owed", "no kill task's kills are complete with its talk owed" + trophyNote);
    }
}
