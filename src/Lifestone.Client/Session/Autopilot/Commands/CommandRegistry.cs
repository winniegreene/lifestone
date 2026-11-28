namespace Lifestone.Client.Session.Autopilot.Commands;

/// <summary>What a command does, as the runner acts on it (<see cref="CommandRunner"/>).</summary>
public enum CommandAction
{
    /// <summary>Not built: refused by name, <c>not-built: TODO(m6-cmd-&lt;name&gt;)</c>.</summary>
    Stub,

    /// <summary>Lists the commands, or one command's help. Answered at once.</summary>
    Help,

    /// <summary>The autopilot's state and the queue in one line. Answered at once.</summary>
    Status,

    /// <summary>The active order and the queue. Answered at once.</summary>
    Queue,

    /// <summary>Takes a queued order (or the active one before its safe point) off. Answered at once.</summary>
    Cancel,

    /// <summary>Takes every queued order off. Answered at once.</summary>
    Clear,

    /// <summary>The stop, which jumps the queue: a person's stops where she stands and empties the queue; a model's takes off the models' orders and recalls home unless a person's order runs.</summary>
    Stop,

    /// <summary>Stops where she stands at the next safe point; an order may resume her. Jumps the queue.</summary>
    Pause,

    /// <summary>Hands the controls back after a pause (a person's is their /auto). Jumps the queue.</summary>
    Resume,

    /// <summary>Recalls home and holds: the run ends cleanly at its next safe point.</summary>
    Home,

    /// <summary>The ladder's own loop: from another task by a re-seat, from off or done by a start.</summary>
    Ladder,

    /// <summary>The den run, once (its own task), then the ladder (or idle).</summary>
    DenRun,

    /// <summary>One logistics trip at the next safe point.</summary>
    Trip,

    /// <summary>Her own buff pass (or the bot's stop) at the next safe point.</summary>
    Rebuff,

    /// <summary>One quest's errand by the start-quest path at the next safe point.</summary>
    Quest,

    /// <summary>A town errand (go, get, buy, use, give, equip), fused with its group's adjacent errand items into one compiled quest, taken at home at the next safe point (docs/instructions.md section 3).</summary>
    Errand,

    /// <summary>The villa schedule's next step, or each step until the house is hers, taken at home at the next safe point; a model's order never runs the purchase (docs/instructions.md section 3, the villa row).</summary>
    Villa,

    /// <summary>A hunt of a named ground until its end: the take arms the process's lease, which steers her rung choice until it ends at a lull (docs/instructions.md section 3, the hunt row).</summary>
    Hunt,

    /// <summary>A pin or a keep, or the list of them: answered at once by <see cref="CommandRunner.Policy"/>, stored in the order book at once and in force at her next safe point; never queued (docs/instructions.md section 4, "Pins and keeps").</summary>
    Policy,

    /// <summary>Named pieces taken out of the villa's chests at home and held, pinned (docs/instructions.md section 3, the retrieve row); a model's is the owner role's alone.</summary>
    Retrieve,

    /// <summary>Named pieces taken out of the villa's chests at home and held on the discard list, dropped at home on her next town trip (docs/instructions.md section 3, the discard row); a model's is the owner role's alone.</summary>
    Discard,
}

/// <summary>One command of the registry.</summary>
/// <param name="Name">What the owner types after the slash.</param>
/// <param name="Group">Its group in the help (logistics, buffs, vitals, travel, hunting, quests, gear, items, villa, control, desk).</param>
/// <param name="Usage">Its usage line.</param>
/// <param name="Help">What it does, in plain words.</param>
/// <param name="Before">Its preconditions, checked before it acts (each refused by name).</param>
/// <param name="After">Its check after, and what its report says.</param>
/// <param name="Action">What the runner does.</param>
/// <param name="MinArgs">The fewest arguments.</param>
/// <param name="MaxArgs">The most arguments.</param>
/// <param name="Todo">For a stub: its TODO key; null when built.</param>
/// <param name="Aliases">Other names it answers to.</param>
public sealed record CommandSpec(string Name, string Group, string Usage, string Help, string Before, string After, CommandAction Action, int MinArgs = 0, int MaxArgs = 0, string? Todo = null, IReadOnlyList<string>? Aliases = null)
{
    /// <summary>True when the command acts; false for a loud stub.</summary>
    public bool Built => Todo is null;

    /// <summary>True for the commands answered at once, which never queue and never move her.</summary>
    public bool Answered => Action is CommandAction.Help or CommandAction.Status or CommandAction.Queue or CommandAction.Cancel or CommandAction.Clear or CommandAction.Policy;

    /// <summary>True for the controls, which jump the queue.</summary>
    public bool Control => Action is CommandAction.Stop or CommandAction.Pause or CommandAction.Resume;

    /// <summary>The stub's refusal: <c>not-built: TODO(&lt;its todo&gt;)</c>.</summary>
    public string StubRefusal => $"not-built: TODO({Todo})";
}

/// <summary>
/// The command registry (the owner's ruling of 2026-11-17: a robust command system for nearly every roadmap job on its own). Every command declares its name and arguments, help, preconditions, check after
/// and report; the runner (<see cref="CommandRunner"/>) acts on it by one path for the chat and the steer desk. A command whose work has no station yet is a loud stub: it is listed and refused with <c>not-built: TODO(m6-cmd-&lt;name&gt;)</c>.
/// </summary>
public sealed class CommandRegistry
{
    private const string Moves = "while she is not running it waits in the queue held (held:not-running), and under a task that is not the ladder's job it waits held too (held:not-job); a model's order is refused, never held, while a person has the controls (person-stopped: their stop, or their own reconnect); the kill switch is off (kill-switch)";
    private const string HomeBefore = "never held: while she is not running it is done at once (already: nothing runs to recall); a model's home is refused while a person has the controls (person-stopped); the kill switch is off (kill-switch)";
    private const string PauseBefore = "the autopilot is running (else refused not-running: a pause is never held); a model's pause is refused while a person has the controls (person-stopped); the kill switch is off (kill-switch)";
    private const string SafePoint = "it waits for the next safe point: the known state, or a fight's lull with no hostile in reach, after every survival and stop trigger (never mid-cast, never mid-portal, never during a trip or a death)";
    private const string StubBefore = "none: it is not built and is refused by name";
    private const string StubAfter = "the refusal names its TODO";

    /// <summary>The pins' and keeps' checks before, in <see cref="CommandRunner.Policy"/>'s order (docs/instructions.md section 4, "Pins and keeps").</summary>
    private const string PolicyBefore = "answered at once, never queued: the word reads (bad-args); a model's line is the owner's alone (owner-only), a person's always passes; an order book bound to her (no-book: another client holds it; book-unbound: her guid not read yet)";

    /// <summary>The pins' and keeps' check after.</summary>
    private const string PolicyAfter = "stored: saved in the order book at once and in force at her next safe point (status.queue.policy.read_revision), kept through every stop and /clear; already when nothing changes; with no word, the list";

    /// <summary>The town errands' checks before: the row's catalog check over the line, the queue's holds, then the take's live reads (docs/instructions.md section 3, Compiled errands; the owner's ruling 5).</summary>
    private const string ErrandBefore = "the row's catalog check over the line refuses by name (an unknown place, item, vendor or target; no source; no route); " + Moves + "; adjacent errand items of one group are one compiled quest, taken at home at the next safe point, where each item reads the world first (already true: it leaves the plan) and a fact it cannot run against refuses it by name (not held, no room, a wield the server refuses, a portal's level, a purse that cannot pay); a risk is a warning in its report, never a refusal";

    /// <summary>The town errands' check after.</summary>
    private const string ErrandAfter = "each item ends from the compiled quest's steps and its own proof read live: done, done:already, or failed:<step token>; the items after a failed one end cancelled:group-failed:<id>; each warning it ran past is named in its report; the group ends at home";

    /// <summary>The hunt's checks before: the row's line check, the queue's holds, then the take's reads (docs/instructions.md section 3, the hunt row; the owner's ruling 5).</summary>
    private const string HuntBefore = "the row's check over the line refuses by name (until-required: no end; bad-args: an end that does not read; unknown: no ground profile; unfightable: a ground the fight cannot walk); " + Moves + "; " + SafePoint + "; the take refuses only for a fact (not-level-up, trial-steers, level:unread, the entry portal's level range, portal:no-entry, level:rung-quest) and ends done:already when its end is met; a shut safety gate or a level outside the ground's band is a warning in its report, never a refusal; every later order waits behind it until it ends";

    /// <summary>The hunt's check after.</summary>
    private const string HuntAfter = "running lease-armed:<ground>, then lease-on:<ground> with its count; done:hunt:<ground>:<kind> with the count read when its end is met; cancelled:at-lull after a cancel, expired past its life, each at the next lull; cancelled:<stop> at once for a stop or the kill switch; failed:hunt:<ground>:death, :portal or :unfightable, or :run-ended when the run ended outside a move-on; then back to the ladder by her own rung";

    /// <summary>The villa's checks before: the row's line check, the queue's holds, then the schedule read on every change (docs/instructions.md section 3, the villa row).</summary>
    private const string VillaBefore = "the row's check over the line refuses a word other than step or owned (bad-args); " + Moves + "; the villa schedule is read on every change: refused villa-off with the switch off and not-level-up under another job; held villa-pace:<token> while no step is due, the house status is unread or a villa step runs, each step's reason named in its detail; a model's order whose next step is the purchase is refused not-built (a person's /villa buys it); " + SafePoint + ", at home (the way home first)";

    /// <summary>The villa's check after.</summary>
    private const string VillaAfter = "done:villa:<step> when that one step's station or stone fetch ended well (no other villa step follows it), or when her own schedule ran a step after the order was accepted; with owned, each step ends and the order is read again until done:already once the house is hers; failed:villa:<step>:<reason> when the step failed (not run again this run), a death or a cut taken again once";

    /// <summary>Retrieve's and discard's checks before: the row's line check, the roles, the queue's holds, then the chests' views read live (docs/instructions.md section 3, the retrieve and discard rows).</summary>
    private const string StorageBefore = "the row's check over the line refuses pieces that do not read (bad-args: 1 to 26 hex guids joined by commas, none twice); a model's line is the owner's alone (owner-only), a person's always passes; " + Moves + "; held villa-pace:status-unread while the house status is unread; refused no-villa with no owned house this file knows, walk-missing when the walk to its portal is not established, and not-in-storage for a piece no chest's last view lists (this session's, else an earlier session's); " + SafePoint + ", at home (the way home first)";

    /// <summary>Retrieve's and discard's check after: the take's ends, read from her packs.</summary>
    private const string StorageAfter = "the storage trip opens the chests that list the pieces (every chest unseen this session for one no view lists) and takes each into her main pack, check, act, check; failed:not-in-chest, failed:no-room or failed:take-refused name the first piece not taken, the rest still taken";

    private readonly Dictionary<string, CommandSpec> _byName = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A registry over <paramref name="specs"/>.</summary>
    /// <param name="specs">The commands.</param>
    public CommandRegistry(IEnumerable<CommandSpec> specs)
    {
        ArgumentNullException.ThrowIfNull(specs);
        All = [.. specs];
        foreach (var spec in All)
        {
            _byName.Add(spec.Name, spec);
            foreach (var alias in spec.Aliases ?? [])
            {
                _byName.Add(alias, spec);
            }
        }
    }

    /// <summary>Every command, in the help's order.</summary>
    public IReadOnlyList<CommandSpec> All { get; }

    /// <summary>The command <paramref name="name"/> answers to (a name or an alias, case-blind), or null.</summary>
    /// <param name="name">The name.</param>
    public CommandSpec? Find(string name) => _byName.GetValueOrDefault(name ?? string.Empty);

    /// <summary>The registry the game uses.</summary>
    public static CommandRegistry Default { get; } = new(Build());

    private static CommandSpec Stub(string name, string group, string usage, string help, int min = 0, int max = 0, IReadOnlyList<string>? aliases = null, string? todo = null) =>
        new(name, group, usage, help, StubBefore, StubAfter, CommandAction.Stub, min, max, todo ?? "m6-cmd-" + name, aliases);

    private static IEnumerable<CommandSpec> Build()
    {
        const string TripAfter = "done when the trip's station ended well (the run's trip count rose); failed:trip-given-up when it failed twice; the fight or errand it left resumes with its counts kept";

        // Logistics
        yield return new("trip", "logistics", "/trip", "One logistics trip now: recall home, sell by the pack rules, the buys with the scroll plan, the supplies, and back. An errand's hunt it cuts runs again from what she holds.", Moves + "; " + SafePoint + "; also an errand's fight in a lull", TripAfter, CommandAction.Trip);
        yield return new("sell", "logistics", "/sell", "A sell trip: the whole logistics trip (its sale is the first part; a sale-only visit is TODO(m6-cmd-sell-only)).", Moves + "; " + SafePoint, TripAfter, CommandAction.Trip);
        yield return new("restock", "logistics", "/restock", "A restock: the whole logistics trip (its supplies are its last part).", Moves + "; " + SafePoint, TripAfter, CommandAction.Trip);
        yield return new("learn", "logistics", "/learn [plan]", "With no argument or 'plan': a trip, whose buys follow the scroll plan (every spell she can learn and pay for). A single spell is TODO(m6-cmd-learn-spell).", Moves + "; " + SafePoint + "; a spell name is refused not-built", TripAfter, CommandAction.Trip, 0, 1);
        yield return new("buy", "logistics", "/buy <wcid> <have> [vendor]", "Buys an item at a catalog vendor until she holds the count, from home, as one errand. The counter keeps the trip's reserve; an order's buy that dips into it is paid and warned (purse-reserve).", ErrandBefore, ErrandAfter, CommandAction.Errand, 2, 3);

        // Buffs
        yield return new("rebuff", "buffs", "/rebuff [self|bot]", "Her own pass now, from her spell bar: every line due within a buff cycle is renewed. 'bot' visits the buff bot at home instead (home first when she is away).", Moves + "; " + SafePoint + "; 'bot': the bot applies to this run (else bot-off)", "done when the buff station (or the bot's stop) ended well; failed:buff:<why> otherwise; the loop goes on from where she stands", CommandAction.Rebuff, 0, 1);
        yield return Stub("buff", "buffs", "/buff <line>", "Casts one buff line now from her spell bar.", 1, 3);

        // Vitals
        yield return Stub("heal", "vitals", "/heal", "Heals to full now (the vitals guard does this by itself under its lines).");
        yield return Stub("rest", "vitals", "/rest", "Rests to full mana and stamina where she stands.");
        yield return Stub("dance", "vitals", "/dance", "The stamina-to-mana dance now (Revitalize, then Stamina to Mana).");

        // Travel
        yield return new("home", "travel", "/home", "Recalls home and holds: the run ends cleanly at its next safe point and the game stays open (then /auto or /ladder).", HomeBefore, "done when the run has ended at home (the stop's request name); done:already at once when no run was going", CommandAction.Home, Aliases: ["recall"]);
        yield return new("go", "travel", "/go <place> | npc <target>", "Travels to a travel place or to an NPC a catalog quest step names, only in a group whose next item acts there (alone: go-alone:no-purpose). A hunting ground goes by /hunt.", ErrandBefore, ErrandAfter, CommandAction.Errand, 1, 2);
        yield return Stub("walk", "travel", "/walk <x y | cell>", "Walks to a point by the exact controller.", 1, 3);

        // Hunting
        yield return new("ladder", "hunting", "/ladder", "Back to the ladder's normal loop: from another task by a re-seat (counts kept), from off or done by a start.", "no person's stop holds it; the kill switch is off; a re-seat waits for its safe point and at most one a minute (seat-rate)", "done when the dial runs the ladder's loop", CommandAction.Ladder);
        yield return new("den", "hunting", "/den", "The den run, once: the trip home with its sale, the bot, her own pass, a Black Spawn Den's entrance, a minute inside, the tie and home; then the ladder (or idle).", "no person's stop holds it; the kill switch is off; the den run's own checks (its level, the bot's lines, the book) refuse by name", "done when the den run's task ends by its own name; then the ladder starts again unless 'then idle'", CommandAction.DenRun);
        yield return new("hunt", "hunting", "/hunt <ground> <minutes|kills|level|item> <n> [wcid] | <ground> tapers", "Hunts a named ground until its end: minutes of fight there from the first kill, kills there, her level, a held count of an item (its wcid), or tapers: she sets off with the full keep of Prismatic Tapers and it ends once she holds under 25 there; then back to the ladder by her own rung. A cancel ends it at the next lull.", HuntBefore, HuntAfter, CommandAction.Hunt, 1, 4);

        // Quests
        yield return new("quest", "quests", "/quest <key>", "Starts the named quest's errand now by the start-quest path, from home (home first when she is away; a trip first when the pack is at the load line or short of slots).", Moves + "; the key is in the catalog (unknown-quest); the start-quest checks: its band, its level gate, a once-quest done, its timer, the run's selection, each refused by name; " + SafePoint, "done when the quest station ended with the quest done (task-done:quest:<key>); failed:quest:<key>:<why> otherwise; the ladder resumes", CommandAction.Quest, 1, 1);
        yield return new("quest-step", "quests", "/quest-step <key> <n>", "As /quest, starting at step n (1 is the first) and running to the end.", "as /quest; n is a step of the file (bad-args)", "as /quest", CommandAction.Quest, 2, 2);
        yield return Stub("combine", "quests", "/combine <item>", "Combines an item by its recipe now.", 1, 3);

        // Gear and character
        yield return new("equip", "gear", "/equip <guid|wcid> [pin [until level N | for N h]]", "Wears one held item: by its guid, or the first held unworn copy of its weenie class; 'pin' (a guid only) also pins it, forever or until she reaches level N or for N hours of real time. A great-cantrip piece it takes off, an unread wield requirement or a held-back caster is a warning. A model's equip that would take off a pinned piece is refused (slot-pinned); yours wears it and warns, and the pin stays. The gear pass's choice (/equip best) is TODO(m7-instr-equip-best).", ErrandBefore, ErrandAfter, CommandAction.Errand, 1, 5, Aliases: ["wear"]);
        yield return Stub("xp", "gear", "/xp [skill|attribute|lore] [amount]", "Spends experience by the existing rules.", 0, 2);
        yield return Stub("train", "gear", "/train <skill>", "Trains a skill with credits.", 1, 2);
        yield return new("pin", "gear", "/pin [guid [until level N | for N h]]", "Pins a held piece: her own gear choices and a model's orders never take it off, and a piece not worn is never sold, dropped for room or banked; your own wear still takes it off. It stands forever, or until she reaches level N (above hers now), or for N hours of real time from now. With no guid, lists the pins and how long each stands.", PolicyBefore + "; a lifetime she can reach (bad-until); she holds the piece (not-held); room for it (policy-full)", PolicyAfter, CommandAction.Policy, 0, 4);
        yield return new("unpin", "gear", "/unpin <guid|all|carried|worn>", "Ends a pin, whoever made it; all, carried or worn ends every pin, those of the pieces not worn, or those of the pieces worn.", PolicyBefore, PolicyAfter, CommandAction.Policy, 1, 1);

        // Items and NPCs
        yield return new("use", "items", "/use <target> [wcid]", "Uses a target a catalog quest step names, or a held item on it, where a catalog step pairs them with a check (else use:no-check).", ErrandBefore, ErrandAfter, CommandAction.Errand, 1, 2);
        yield return new("give", "items", "/give <npc> <wcid>", "Gives a held item to an NPC a catalog quest step names.", ErrandBefore, ErrandAfter, CommandAction.Errand, 2, 2);
        yield return new("get", "items", "/get <wcid> <have> [vendor|quest|ground]", "Gets an item until she holds the count: from a catalog vendor that sells it or a catalog quest's buy step. A ground's carriers are TODO(m7-instr-get-ground), a floor or chest item TODO(m7-instr-get-world-object).", ErrandBefore, ErrandAfter, CommandAction.Errand, 2, 3);
        yield return Stub("pickup", "items", "/pickup <item>", "Picks an item up.", 1, 3);
        yield return new("keep", "items", "/keep [wcid] [have]", "Keeps every stack of an item from the sale, a drop for room and the bank; have (from 1) is the count the report names. With no wcid, lists the keeps.", PolicyBefore + "; have is a whole number from 1 (bad-args); room for it (policy-full)", PolicyAfter, CommandAction.Policy, 0, 2);
        yield return new("unkeep", "items", "/unkeep <wcid>", "Ends a keep, whoever made it.", PolicyBefore, PolicyAfter, CommandAction.Policy, 1, 1);

        // Villa
        yield return new("villa", "villa", "/villa [step|owned]", "Runs the villa schedule's next step now, or every step until the house is hers; a model's order never buys it.", VillaBefore, VillaAfter, CommandAction.Villa, 0, 1);
        yield return new("retrieve", "villa", "/retrieve <guid,guid,...>", "Takes the named pieces out of the villa's chests at home and holds them, pinned, until /unpin. A piece the buff bot holds is TODO(m7-retrieve-koji).", StorageBefore + "; a piece the buff bot holds is refused not-built (TODO(m7-retrieve-koji))", StorageAfter + "; done:retrieved:<n> when every piece is in her packs; each piece held is pinned by the order", CommandAction.Retrieve, 1, 1);
        yield return new("discard", "villa", "/discard <guid,guid,...>", "Takes the named pieces out of the villa's chests at home and holds them on the discard list; her next town trip drops them at home to decay. A quest material is never discarded.", StorageBefore + "; refused koji-holds for a piece the buff bot holds (his own drop order discards it) and quest-material for a piece a quest she may still run uses", StorageAfter + "; done:held-to-discard when every piece is in her packs; each piece held goes on the discard list (status.queue.policy.discards) until the town trip drops it at home: appraised first, an attuned piece (ACE refuses its drop) struck and named", CommandAction.Discard, 1, 1);

        // Control
        yield return new(
            "stop",
            "control",
            "/stop",
            "A person's /stop: she stops where she stands, the controls are theirs (only their /auto gives it back) and the queue is emptied, their own orders too; the kill switch empties it as well. A model's stop (from the desk) takes off the models' orders only: a person's stay, and the run stops at its next safe point and recalls home unless a person's order runs (it runs on; a person stops it with /stop).",
            "none: a stop always acts",
            "done at once. A person's: every order ends person-stopped. A model's: the models' orders end stopped-by-<writer>; it names stopping (the run recalls home), person-order-runs (a person's order runs on) or stopped (no run was going)",
            CommandAction.Stop);
        yield return new("pause", "control", "/pause", "Stops where she stands at the next safe point; /resume (or an order's resume) gives it back.", PauseBefore + "; " + SafePoint, "done when the dial is interrupted by the order", CommandAction.Pause);
        yield return new("resume", "control", "/resume", "Gives the controls back after a pause (a person's /resume is their /auto).", "the dial is paused by an order (wrong-mode); a person's stop is given back only by a person", "done when the dial runs again", CommandAction.Resume);

        // Desk and queue
        yield return new("help", "desk", "/help [command]", "Lists the commands (built and not built), or one command's usage, preconditions and report.", "none", "the list, or the command's lines", CommandAction.Help, 0, 1);
        yield return new("status", "desk", "/status", "The autopilot's state, task, level, ground, the active order and the queue.", "none", "one line", CommandAction.Status);
        yield return new("queue", "desk", "/queue", "The active order and the orders queued behind it.", "none", "one line", CommandAction.Queue);
        yield return new("cancel", "desk", "/cancel [n|id]", "Takes a queued order off (the last one with no argument), or the active one before its safe point. A person's takes any order; a model's only its own (the owner's any model's), never a person's.", "the order is queued or still waiting for its safe point (too-late once taken); a model's: its own (not-yours)", "one line", CommandAction.Cancel, 0, 1);
        yield return new("clear", "desk", "/clear", "Takes every queued order off (the active one stays). A model's takes off only its own (the owner's every model's); a person's stay.", "none", "one line", CommandAction.Clear);
    }
}
