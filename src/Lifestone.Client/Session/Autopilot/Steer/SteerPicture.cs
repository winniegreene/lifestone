using System.Text.Json;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Threat;
using Lifestone.Client.Session.Travel;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Autopilot.Steer;

/// <summary>What the live picture is drawn from.</summary>
/// <param name="Session">The session.</param>
/// <param name="Logic">The dial.</param>
/// <param name="Utc">The time.</param>
/// <param name="Sequence">The picture's number, rising.</param>
/// <param name="Run">The run folder's name.</param>
/// <param name="Build">This build's version.</param>
/// <param name="DeskOpen">True while the desk answers orders.</param>
/// <param name="RebuffMarginSeconds">The seconds left under which a buff counts as due.</param>
/// <param name="OverlayVersion">The standing rules' version.</param>
/// <param name="SeatedOverlay">The version in force in the scenario running; null before any.</param>
/// <param name="RunningOrder">The id of an order that has acted and not ended; null when none.</param>
/// <param name="ObserveOnly">True when this run refuses every order that could change what the character does.</param>
/// <param name="Desk">What the desk itself knows (M7 slice S2: the boot, the queue, the counters, the cursors); null writes those fields with their empty value.</param>
/// <param name="OrdersOn">True when the run takes the command orders and the instructions (<c>--autopilot-steer-orders=on</c>; M7 slice S3: <c>orders</c>, so a reader knows before it writes one).</param>
/// <param name="Timers">The quest timers, for the <c>goals</c> block's wand; null when none are known.</param>
public readonly record struct SteerStatusInput(IGameSessionView Session, AutopilotHostLogic Logic, DateTimeOffset Utc, long Sequence, string Run, string Build, bool DeskOpen, double RebuffMarginSeconds, int OverlayVersion, int? SeatedOverlay, string? RunningOrder, bool ObserveOnly = false, SteerDeskPicture? Desk = null, bool OrdersOn = false, QuestTimers? Timers = null);

/// <summary>The <c>sec</c> counters (M7 slice S2): each rises when the sheet it names would read differently, so a reader knows what changed without asking for it. They start at 0 when the desk opens.</summary>
/// <param name="Inv">The pack (the <c>inventory</c> sheet).</param>
/// <param name="Eq">The worn set (<c>equipped</c>, <c>gear</c>).</param>
/// <param name="Spells">The spellbook (<c>spells</c>).</param>
/// <param name="Bars">The spell bars and the item hotbar (<c>spellbar</c>).</param>
/// <param name="Buffs">The enchantments (<c>buffs</c>; a buff timing out by itself publishes nothing, so remaining seconds age without a rise).</param>
/// <param name="Skills">Skills, attributes and vitals' ranks (<c>skills</c>, <c>attributes</c>).</param>
/// <param name="Quests">The quest timers (<c>quests</c>).</param>
public readonly record struct SteerSec(long Inv, long Eq, long Spells, long Bars, long Buffs, long Skills, long Quests);

/// <summary>One desk order not yet final (<c>desk.waiting</c>).</summary>
/// <param name="Id">The order's id.</param>
/// <param name="Kind">Its kind.</param>
/// <param name="Line">The command line it runs.</param>
/// <param name="Name">Where it stands (<c>queued</c>, <c>waiting</c>, <c>taken</c>, ...).</param>
public readonly record struct SteerWaiting(string Id, string Kind, string Line, string Name);

/// <summary>What the desk adds to the live picture from its own state (M7 slice S2). Filled by the desk on the game thread for each write.</summary>
/// <param name="Boot">This process's boot id: the client's start in epoch milliseconds, from the host (constant for the process).</param>
/// <param name="Orders">The command runner, or null.</param>
/// <param name="Sec">The counters.</param>
/// <param name="Waiting">The desk's orders not yet final.</param>
/// <param name="EventsSeq">The last event's <c>seq</c>.</param>
/// <param name="Built">The built commands' names.</param>
/// <param name="Run">The process's run tally; null writes <c>run_tally</c> null.</param>
/// <param name="Stats">The process's stats record; null writes <c>stats_record</c> null.</param>
public sealed record SteerDeskPicture(long Boot, CommandRunner? Orders, SteerSec Sec, IReadOnlyList<SteerWaiting> Waiting, long EventsSeq, IReadOnlyList<string> Built, SteerRunTally? Run = null, StatsRecord? Stats = null);

/// <summary>
/// The character and the dial as JSON (the steer contract, sections 6 and 8): <c>status.json</c> and the sections of <c>sheet</c>. Read-only over the session's read model: nothing here sends anything. A value the state does not hold yet is <c>null</c>, never a
/// guess. Fields that belong to later slices are written with their empty value: <c>rung.held</c> false, <c>desk.waiting</c> empty.
/// </summary>
public static partial class SteerPicture
{
    /// <summary>
    /// The sections that answer <c>done</c> to a <c>sheet</c> order naming only the section (the live play check asks each once that way, and the timed save writes them); <c>since</c> and
    /// <c>limit</c> are optional (M7 slice S2: <c>queue</c> to <c>vendor</c>, docs/instructions.md section 6). <see cref="ExamineSection"/>, which needs an item, is in <see cref="AllSections"/> only.
    /// </summary>
    public static IReadOnlyList<string> Sections { get; } = ["skills", "attributes", "spells", "buffs", "inventory", "equipped", "wren", "quests", QueueSection, "gear", "spellbar", "nearby", "chat", "actions", "house", "vendor", ArmourSection, DollSection, RecentSection];

    /// <summary>
    /// Every section a <c>sheet</c> order may name: <see cref="Sections"/>, <see cref="ExamineSection"/>, which refuses an order with no <c>guid</c> (<c>no-guid</c>), <see cref="AwaySection"/>, which judges the pieces the order gives,
    /// and <see cref="SettingsSection"/>, her settings file. The timed save leaves these three out.
    /// </summary>
    public static IReadOnlyList<string> AllSections { get; } = [.. Sections, ExamineSection, AwaySection, SettingsSection];

    /// <summary>The section the desk answers from its own history (<see cref="SteerHistory"/>): the last 15 minutes of game stats.</summary>
    public const string RecentSection = "recent";

    /// <summary>The queue's section; the desk also mirrors its body to <see cref="OrderDesk.QueueFile"/> whenever the queue moved (M7 slice S3).</summary>
    public const string QueueSection = "queue";

    private const uint HealthMax = MageTemplate.MaxHealth;
    private const uint StaminaMax = MageTemplate.MaxStamina;
    private const uint ManaMax = MageTemplate.MaxMana;

    /// <summary>The live picture.</summary>
    /// <param name="input">Its sources.</param>
    public static string Status(in SteerStatusInput input)
    {
        var (session, logic, utc, sequence, run, build, deskOpen, margin, overlayVersion, seatedOverlay, runningOrder, observeOnly, desk, ordersOn, timers) = input;
        var state = session.State;
        var self = state.Self;
        var q = self.Qualities;
        var dial = logic.Status;
        var scenario = logic.Scenario;
        return SteerJson.Text(w =>
        {
            w.WriteStartObject();
            w.WriteNumber("v", SteerOrder.Version);
            w.WriteString("at_utc", SteerJson.Utc(utc));
            w.WriteNumber("seq", sequence);
            w.WriteString("run", run);
            w.WriteString("build", build);
            w.WriteBoolean("observe_only", observeOnly);
            w.WriteBoolean("orders", ordersOn); // M7 slice S3: the run takes command orders and instructions (--autopilot-steer-orders=on)
            WriteNullable(w, "boot", desk?.Boot);
            if (desk is { Boot: > 0 } && logic.Options.SettingsLive is { } settings)
            {
                w.WriteStartObject("autopilot_reload");
                w.WriteString("file", settings.File);
                w.WriteString("boot", desk.Boot.ToString(System.Globalization.CultureInfo.InvariantCulture));
                w.WriteNumber("revision", settings.Revision);
                w.WriteNumber("read_revision", settings.ReadRevision);
                w.WriteBoolean("pending", settings.HasPending);
                w.WriteEndObject();
            }

            w.WriteStartObject("character");
            w.WriteString("name", self.Name);
            w.WriteString("guid", self.Guid == 0 ? null : SteerJson.Guid(self.Guid));
            w.WriteEndObject();

            WriteWorkshop(w, state, utc);

            w.WriteStartObject("session");
            w.WriteString("phase", state.Phase.ToString());
            w.WriteEndObject();

            w.WriteStartObject("dial");
            w.WriteString("mode", dial.Mode.ToString().ToLowerInvariant());
            w.WriteString("state", dial.State);
            WriteSentence(w, state, "decision", dial.LastDecision);
            WriteSentence(w, state, "next_trigger", dial.NextTrigger);
            w.WriteNumber("cycle", dial.Cycle);
            w.WriteString("job", dial.Job);
            WriteNullable(w, "seated_overlay", seatedOverlay);
            w.WriteBoolean("person_hold", logic.PersonHold);
            w.WriteBoolean("kill_switch", session.Actions.KillSwitch);
            w.WriteEndObject();
            if (scenario is null)
            {
                w.WriteNull("audit_done");
            }
            else
            {
                w.WriteBoolean("audit_done", scenario.AuditDone);
            }

            WritePlace(w, state, scenario);

            var level = AutopilotHostLogic.LevelOf(session);
            w.WriteNumber("level", level);
            var goals = SteerRun.Of(logic);
            w.WriteStartObject("xp");
            w.WriteNumber("total", q.TotalExperience);
            w.WriteNumber("unassigned", q.AvailableExperience);
            WriteNullableReal(w, "level_share", LevelShare(session.XpTable?.CharacterLevelXpList, level, q.TotalExperience));
            WriteNullable(w, "to_next", XpToNext(session.XpTable?.CharacterLevelXpList, level, q.TotalExperience));
            WriteNullable(w, "to_target", XpToTarget(session.XpTable?.CharacterLevelXpList, goals is { StopLevel: > 0 } ? goals.StopLevel : null, q.TotalExperience));
            w.WriteEndObject();

            if (q.TryGetVitae(out var vitae))
            {
                w.WriteNumber("vitae", vitae.Enchantment.StatModValue);
            }
            else
            {
                w.WriteNumber("vitae", 1.0);
            }

            w.WriteStartObject("vitals");
            WriteVital(w, "health", q, HealthMax);
            WriteVital(w, "stamina", q, StaminaMax);
            WriteVital(w, "mana", q, ManaMax);
            w.WriteEndObject();

            if (scenario?.Rung is { } rung)
            {
                w.WriteStartObject("rung");
                w.WriteString("key", rung.Key);
                w.WriteString("ground", rung.GroundKey);
                WriteSentence(w, state, "reason", scenario.RungReason);
                w.WriteBoolean("held", false);
                w.WriteString("displaced", scenario.RungDisplaced); // the reason a steer replaced: a due trophy job's job:<quest> under an ordered hunt
                w.WriteEndObject();
            }
            else
            {
                w.WriteNull("rung");
            }

            WriteGoals(w, session, goals, timers);
            WriteStock(w, session, logic);
            WriteNullable(w, "burden", self.Inventory.Burden);
            WriteNullable(w, "capacity", q.TryGetAttributeLevels(MageTemplate.Strength, out _, out _) ? Fighter.LootContext.CapacityOf(state, buffed: true) : null);
            WriteNullable(w, "free_slots", self.Inventory is { IsKnown: true, ListsComplete: true } ? PackView.MainPackFree(state) : null); // the pack's own read, with or without a run; null until whole lists arrive (it answers the whole capacity before them, and counts only what it heard when a description's lists could not be read)
            w.WriteNumber("pyreals", PurseView.CoinUnreadAsZero(state));

            CountBuffs(q, session.Clock.Now, margin, out var up, out var due);
            w.WriteStartObject("buffs");
            w.WriteNumber("up", up);
            w.WriteNumber("due", due);
            w.WriteEndObject();

            w.WriteStartObject("overlay");
            w.WriteNumber("version", overlayVersion);
            w.WriteEndObject();

            w.WriteStartObject("desk");
            w.WriteBoolean("open", deskOpen);
            w.WriteStartArray("waiting");
            if (desk is not null)
            {
                foreach (var waiting in desk.Waiting)
                {
                    w.WriteStartObject();
                    w.WriteString("id", waiting.Id);
                    w.WriteString("kind", waiting.Kind);
                    w.WriteString("line", waiting.Line);
                    w.WriteString("name", waiting.Name);
                    w.WriteEndObject();
                }
            }

            w.WriteEndArray();
            w.WriteString("running", runningOrder);
            w.WriteEndObject();

            WriteQueue(w, desk?.Orders, scenario, state, utc);
            WriteThreat(w, session, logic);
            WriteSec(w, desk);
            if (desk?.Run is { } tally)
            {
                tally.Write(w, utc, scenario?.SecondsUsed);
            }
            else
            {
                w.WriteNull("run_tally");
            }

            if (desk?.Stats is { } stats)
            {
                stats.WriteStatus(w);
            }
            else
            {
                w.WriteNull("stats_record");
            }

            w.WriteStartObject("cursors");
            WriteNullable(w, "boot", desk?.Boot);
            WriteNullable(w, "events_seq", desk?.EventsSeq);
            w.WriteNumber("chat_total", state.Chat.Total);
            w.WriteNumber("actions_total", session.ActionLog.Total);
            w.WriteNumber("state_version", state.Version); // rises with every change of the read model, positions included: not a "something she cares about changed" signal (sec and the others are)
            WriteNullable(w, "queue_version", desk?.Orders?.QueueVersion);
            w.WriteEndObject();

            w.WriteStartObject("registry");
            w.WriteNumber("version", InstructionKinds.Version); // M7 slice S3: the instruction registry's own version
            w.WriteStartArray("built");
            if (desk is not null)
            {
                foreach (var name in desk.Built)
                {
                    w.WriteStringValue(name);
                }
            }

            w.WriteEndArray();
            w.WriteEndObject();

            w.WriteEndObject();
        });
    }

    /// <summary>The place block: the run's class, and where she stands with no run needed (the landblock, the travel file's place, the hunting ground's profile).</summary>
    private static void WritePlace(Utf8JsonWriter w, GameState state, AutopilotScenario? scenario)
    {
        w.WriteStartObject("place");
        w.WriteString("class", scenario is null ? "unknown" : PlaceClass(AutopilotScenario.Classify(state, scenario.Ground)));
        if (state.Self.Position is { } at)
        {
            var landblock = (ushort)(at.CellId >> 16);
            var place = TravelRoutes.Default.PlaceAt(landblock);
            w.WriteString("cell", SteerJson.Guid(at.CellId));
            w.WriteString("landblock", SteerJson.Landblock(landblock));
            w.WriteStartArray("xyz");
            w.WriteNumberValue(Math.Round(at.Origin.X, 2));
            w.WriteNumberValue(Math.Round(at.Origin.Y, 2));
            w.WriteNumberValue(Math.Round(at.Origin.Z, 2));
            w.WriteEndArray();
            w.WriteBoolean("indoors", !LandDefs.IsOutdoorCell(at.CellId));
            w.WriteString("place_key", place?.Key);
            w.WriteString("place_name", place?.Name);
            w.WriteString("ground_key", GroundAt(at.CellId, scenario?.Ground)?.Key);
        }
        else
        {
            foreach (var name in PlaceFields)
            {
                w.WriteNull(name);
            }
        }

        w.WriteEndObject();
    }

    private static readonly string[] PlaceFields = ["cell", "landblock", "xyz", "indoors", "place_key", "place_name", "ground_key"];

    private static string PlaceClass(AutopilotPlace place) => place switch
    {
        AutopilotPlace.Unknown => "unknown",
        AutopilotPlace.Home => "home",
        AutopilotPlace.Ground => "ground",
        AutopilotPlace.Elsewhere => "elsewhere",
        AutopilotPlace.Dead => "dead",
        _ => place.ToString().ToLowerInvariant(),
    };

    private static readonly GroundLibrary.Index<Dictionary<ushort, HuntingGround>> GroundsByLandblock = new(snapshot =>
    {
        var table = new Dictionary<ushort, HuntingGround>();
        foreach (var ground in snapshot.Grounds)
        {
            foreach (var landblock in ground.Landblocks)
            {
                table.TryAdd(landblock, ground); // the profiles share no landblock today; were two to, the first in key order would answer (the run's own ground is asked first)
            }
        }

        return table;
    });

    /// <summary>The hunting ground whose landblocks hold <paramref name="cell"/>: the run's own ground first, then the profiles in key order; null when none.</summary>
    /// <param name="cell">A cell id.</param>
    /// <param name="ground">The run's ground, or null.</param>
    public static HuntingGround? GroundAt(uint cell, HuntingGround? ground) =>
        ground is not null && ground.InLandblocks(cell) ? ground : GroundsByLandblock.Value.GetValueOrDefault((ushort)(cell >> 16));

    private static void WriteQueue(Utf8JsonWriter w, CommandRunner? orders, AutopilotScenario? scenario, GameState state, DateTimeOffset utc)
    {
        if (orders is null)
        {
            w.WriteNull("queue");
            return;
        }

        w.WriteStartObject("queue");
        w.WriteNumber("version", orders.QueueVersion);
        w.WriteNumber("edit_version", orders.MembershipVersion); // M7 slice S3: the version a queue edit's expect_version names
        WriteBrief(w, "active", orders.Active, progress: true);
        var queued = orders.Queued;
        w.WriteNumber("queued_n", queued.Count);
        w.WriteStartArray("next");
        for (var i = 0; i < queued.Count && i < SteerLimits.QueueNext; i++)
        {
            w.WriteStartObject();
            WriteBriefFields(w, queued[i]);
            w.WriteEndObject();
        }

        w.WriteEndArray();
        WriteBrief(w, "paused", orders.Paused, progress: false);
        WriteHeld(w, orders);
        w.WriteNull("default"); // slice S9: the default activity
        WriteLease(w, orders.Lease, scenario);
        WritePolicy(w, orders.PolicyStore, scenario, state, utc);
        w.WriteEndObject();
    }

    /// <summary>
    /// A pin's lifetime (docs/instructions.md section 16, "2026-11-26, pin lifetimes"): <c>until</c> is null while any claim stands forever, else <c>{"level":n}</c>, <c>{"utc":"..."}</c>, or both when its claims differ (it
    /// ends once both have passed); <c>ends_in</c> is null with it, else <c>{"levels":n}</c> (left from her live level; null while her level is not read) and <c>{"seconds":n}</c> (whole seconds left, from 0) for the parts it has.
    /// </summary>
    internal static void WritePinUntil(Utf8JsonWriter w, PolicyPin pin, GameState state, DateTimeOffset utc)
    {
        WritePinUntilOnly(w, pin);
        var (level, at) = pin.Lifetime();
        if (level is null && at is null)
        {
            w.WriteNull("ends_in");
            return;
        }

        w.WriteStartObject("ends_in");
        if (level is { } left)
        {
            if (state.Self.Qualities.TryGetInt(PlayerQualities.LevelProperty, out var hers) && hers > 0)
            {
                w.WriteNumber("levels", Math.Max(0, left - hers));
            }
            else
            {
                w.WriteNull("levels");
            }
        }

        if (at is { } end)
        {
            w.WriteNumber("seconds", (long)Math.Ceiling(Math.Max(0, (end - utc).TotalSeconds)));
        }

        w.WriteEndObject();
    }

    /// <summary>
    /// The pins and keeps (<c>queue.policy</c>; docs/instructions.md section 4, "Pins and keeps"): the policy's revision, <c>read_revision</c> (the revision the run read at its last safe point, null with no run: a pin or keep is
    /// in force once it is at least the revision), each pin with its name, whether she wears it and its claimants, each keep with its count, what she holds of it and its claimants, and each piece on the discard list with its
    /// name, claimants and time (section 4, "The discard list"). Each pin writes its lifetime, <c>until</c>, and what is left of it, <c>ends_in</c> (<see cref="WritePinUntil"/>). Null when none stands.
    /// </summary>
    private static void WritePolicy(Utf8JsonWriter w, OrderPolicy? policy, AutopilotScenario? scenario, GameState state, DateTimeOffset utc)
    {
        if (policy is null || (policy.Pins.Count == 0 && policy.Keeps.Count == 0 && policy.Discards.Count == 0))
        {
            w.WriteNull("policy");
            return;
        }

        w.WriteStartObject("policy");
        w.WriteNumber("revision", policy.Revision);
        WriteNullable(w, "read_revision", scenario?.PolicyRead);
        w.WriteStartArray("pins");
        foreach (var pin in policy.Pins)
        {
            w.WriteStartObject();
            w.WriteString("guid", SteerJson.Guid(pin.Guid));
            w.WriteString("name", state.Objects.TryGet(pin.Guid, out var item) ? item.Name : null);
            w.WriteBoolean("worn", state.Self.Inventory.Find(pin.Guid) is { Held: true, Kind: InventoryPlaceKind.Equipped });
            w.WriteStartArray("by");
            foreach (var by in pin.By)
            {
                w.WriteStringValue(by);
            }

            w.WriteEndArray();
            WritePinUntil(w, pin, state, utc);
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteStartArray("keeps");
        var scratch = new List<uint>();
        foreach (var keep in policy.Keeps)
        {
            w.WriteStartObject();
            w.WriteNumber("wcid", keep.Wcid);
            w.WriteNumber("have", keep.Have);
            w.WriteNumber("held", GearInventory.CountOf(state, scratch, keep.Wcid));
            w.WriteStartArray("by");
            foreach (var by in keep.By)
            {
                w.WriteStringValue(by);
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteStartArray("discards");
        foreach (var discard in policy.Discards)
        {
            w.WriteStartObject();
            w.WriteString("guid", SteerJson.Guid(discard.Guid));
            w.WriteString("name", discard.Name);
            w.WriteStartArray("by");
            foreach (var by in discard.By)
            {
                w.WriteStringValue(by);
            }

            w.WriteEndArray();
            w.WriteString("utc", SteerJson.Utc(discard.Utc));
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteEndObject();
    }

    /// <summary>
    /// The ordered hunt (<c>queue.lease</c>): its ground, its end, where it stands, its tries when it asked for more than one (<c>tries</c>, <c>tries_failed</c>), what it counted and the risks it runs past (each warning's token), and <c>due</c>, the trophy job the rung read displaced (<c>job:&lt;quest&gt;</c>), or
    /// null. Null with no lease.
    /// </summary>
    private static void WriteLease(Utf8JsonWriter w, HuntLease? lease, AutopilotScenario? scenario)
    {
        if (lease is null)
        {
            w.WriteNull("lease");
            return;
        }

        var progress = lease.Progress;
        w.WriteStartObject("lease");
        w.WriteString("id", lease.Id);
        w.WriteString("ground", lease.Ground);
        w.WriteStartObject("until");
        w.WriteString("kind", lease.Until.KindWord);
        WriteNullable(w, "n", lease.Until.Kind is HuntUntilKind.Tapers or HuntUntilKind.Rating ? null : lease.Until.N); // tapers and her own switch take no n
        WriteNullable(w, "wcid", lease.Until.Wcid);
        w.WriteEndObject();
        w.WriteString("phase", lease.Phase switch { LeasePhase.Armed => "armed", LeasePhase.On => "on", _ => "ended" });
        if (lease.Tries > 1)
        {
            w.WriteNumber("tries", lease.Tries); // only an order that asked for more than one try
            w.WriteNumber("tries_failed", lease.FailedTries);
        }

        w.WriteNumber("kills", progress.Kills);
        w.WriteNumber("fight_s", progress.FightSeconds);
        w.WriteString("first_kill_utc", progress.FirstKillUtc is { } first ? SteerJson.Utc(first) : null);
        w.WriteString("end_asked", progress.EndAsked);
        w.WriteStartArray("warnings");
        foreach (var warning in lease.Warnings)
        {
            var at = warning.IndexOf(": ", StringComparison.Ordinal);
            w.WriteStringValue(at < 0 ? warning : warning[..at]);
        }

        w.WriteEndArray();
        w.WriteString("due", scenario?.RungDisplaced is { } displaced && displaced.StartsWith(RungOwner.JobPrefix, StringComparison.Ordinal) ? displaced : null);
        w.WriteEndObject();
    }

    /// <summary>The held entries by their reason (<c>{"not-running": 2}</c>; M7 slice S3: held, not drained), the reasons in ordinal order.</summary>
    private static void WriteHeld(Utf8JsonWriter w, CommandRunner orders)
    {
        w.WriteStartObject("held");
        if (orders.Queued.Count > 0)
        {
            var held = new Dictionary<string, int>(StringComparer.Ordinal);
            orders.CountHeld(held);
            foreach (var (why, n) in held.OrderBy(h => h.Key, StringComparer.Ordinal))
            {
                w.WriteNumber(why, n);
            }
        }

        w.WriteEndObject();
    }

    private static void WriteBrief(Utf8JsonWriter w, string name, CommandEntry? entry, bool progress)
    {
        if (entry is null)
        {
            w.WriteNull(name);
            return;
        }

        w.WriteStartObject(name);
        WriteBriefFields(w, entry);
        if (progress)
        {
            w.WriteNull("progress"); // a hunt's count is queue.lease's; a group's step is not written
        }

        w.WriteEndObject();
    }

    private static void WriteBriefFields(Utf8JsonWriter w, CommandEntry entry)
    {
        w.WriteString("id", entry.Id);
        w.WriteString("kind", entry.Spec?.Name ?? entry.Request?.Name);
        w.WriteString("name", entry.Name);
    }

    /// <summary>
    /// The threat block, from the one threat board (no second detector): what is in reach by the run's aggro reach, who is attacking her by the retreat rule's reach and window,
    /// the hits in that window, and the seconds since the last hit (null before any). A lull is no hit from anyone: read <c>recent_hits</c> and <c>last_hit_s</c>, not a list.
    /// </summary>
    private static void WriteThreat(Utf8JsonWriter w, IGameSessionView session, AutopilotHostLogic logic)
    {
        var board = ThreatBoard.For(session);
        var now = session.Clock.Now;
        var reach = logic.Options.AggroReachMetres;
        var window = HostileWatch.AttackQuietSeconds;
        w.WriteStartObject("threat");
        w.WriteNumber("reach_m", reach);
        w.WriteNumber("in_reach", board.Ask(session, ThreatQuery.AwakeNear(reach), now).Count);
        w.WriteNumber("attack_reach_m", HostileReach.DefaultMetres);
        w.WriteNumber("attackers", AttackersOnHer(session));
        w.WriteNumber("window_s", window);
        w.WriteNumber("recent_hits", board.Window(null, now, window).Hits);
        var lull = board.Lull(now, window);
        var last = lull.LastAt;
        if (double.IsNegativeInfinity(last))
        {
            w.WriteNull("last_hit_s");
            w.WriteNull("last_hit_by");
        }
        else
        {
            w.WriteNumber("last_hit_s", Math.Round(now - last, 1));
            w.WriteString("last_hit_by", lull.LastBy.Length == 0 ? null : lull.LastBy);
        }

        w.WriteEndObject();
    }

    /// <summary>The creatures attacking her now: the threat board's creatures on her within the retreat rule's reach and quiet window (status.json's <c>threat.attackers</c> and the HUD's count).</summary>
    /// <param name="session">The session.</param>
    public static int AttackersOnHer(IGameSessionView session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var now = session.Clock.Now;
        return ThreatBoard.For(session).Ask(session, ThreatQuery.OnHer(HostileReach.DefaultMetres, HostileWatch.AttackQuietSeconds), now).Count;
    }

    private static void WriteSec(Utf8JsonWriter w, SteerDeskPicture? desk)
    {
        if (desk is null)
        {
            w.WriteNull("sec");
            return;
        }

        var s = desk.Sec;
        w.WriteStartObject("sec");
        w.WriteNumber("inv", s.Inv);
        w.WriteNumber("eq", s.Eq);
        w.WriteNumber("spells", s.Spells);
        w.WriteNumber("bars", s.Bars);
        w.WriteNumber("buffs", s.Buffs);
        w.WriteNumber("skills", s.Skills);
        w.WriteNumber("quests", s.Quests);
        w.WriteEndObject();
    }

    /// <summary>One section of the character sheet.</summary>
    /// <param name="section">One of <see cref="Sections"/>.</param>
    /// <param name="session">The session.</param>
    /// <param name="timers">The quest timers, or null when none are known.</param>
    /// <param name="args">The order's optional arguments and the desk's runner (the <c>queue</c> section reads it).</param>
    public static string Sheet(string section, IGameSessionView session, QuestTimers? timers, SteerSheetArgs args = default)
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(session);
        var utc = session.Clock.Time.GetUtcNow();
        return SteerJson.Text(w =>
        {
            w.WriteStartObject();
            w.WriteNumber("v", SteerOrder.Version);
            w.WriteString("section", section);
            w.WriteString("at_utc", SteerJson.Utc(utc));
            switch (section)
            {
                case QueueSection:
                    WriteQueueSheet(w, session.State, args.Orders);
                    break;
                case "gear":
                    WriteGearSheet(w, session.State, args.Orders?.PolicyStore);
                    break;
                case "spellbar":
                    WriteSpellbarSheet(w, session);
                    break;
                case "nearby":
                    WriteNearbySheet(w, session, args);
                    break;
                case "chat":
                    WriteChatSheet(w, session, args, utc);
                    break;
                case "actions":
                    WriteActionsSheet(w, session, args, utc);
                    break;
                case "house":
                    WriteHouseSheet(w, session, utc, timers, args.Run);
                    break;
                case "vendor":
                    WriteVendorSheet(w, session);
                    break;
                case "skills":
                    WriteSkills(w, session);
                    break;
                case "attributes":
                    WriteAttributes(w, session.State.Self.Qualities);
                    break;
                case "spells":
                    WriteSpells(w, session);
                    break;
                case "buffs":
                    WriteBuffs(w, session);
                    break;
                case "inventory":
                    WriteInventory(w, session.State);
                    break;
                case "wren":
                    WriteWrenSheet(w, session.State, utc);
                    break;
                case "equipped":
                    WriteEquipped(w, session.State);
                    break;
                case "quests":
                    WriteQuests(w, session, timers, args.Run, utc);
                    break;
                case ArmourSection:
                    WriteArmourSheet(w, session, args);
                    break;
                case AwaySection:
                    WriteAwaySheet(w, session, args);
                    break;
                case DollSection:
                    WriteDollSheet(w, session, args.Ui);
                    break;
                case ExamineSection:
                    WriteExamineSheet(w, session, args);
                    break;
                default:
                    throw new ArgumentException($"no such section: {section}", nameof(section));
            }

            w.WriteEndObject();
        });
    }

    /// <summary>The experience still needed for the next level by the XpTable's cumulative list, or null without a table or past its end.</summary>
    /// <param name="levelXp">The XpTable's <c>CharacterLevelXpList</c>, or null.</param>
    /// <param name="level">The level.</param>
    /// <param name="total">The total experience.</param>
    public static long? XpToNext(IReadOnlyList<ulong>? levelXp, int level, long total)
    {
        if (levelXp is null || level < 1 || level + 1 >= levelXp.Count)
        {
            return null;
        }

        return Math.Max(0, (long)levelXp[level + 1] - total);
    }

    /// <summary>The share of her level's span of experience earned, 0 to 1, by the same cumulative list as <see cref="XpToNext"/>; null where that is null.</summary>
    /// <param name="levelXp">The XpTable's <c>CharacterLevelXpList</c>, or null.</param>
    /// <param name="level">The level.</param>
    /// <param name="total">The total experience.</param>
    public static double? LevelShare(IReadOnlyList<ulong>? levelXp, int level, long total)
    {
        if (levelXp is null || level < 1 || level + 1 >= levelXp.Count)
        {
            return null;
        }

        var from = (long)levelXp[level];
        var span = (long)levelXp[level + 1] - from;
        return span <= 0 ? null : Math.Clamp((double)(total - from) / span, 0, 1);
    }

    /// <summary>The experience still needed for <paramref name="target"/> by the XpTable's cumulative list; null without a table or a target, past the table's end, or when she is at or past it.</summary>
    /// <param name="levelXp">The XpTable's <c>CharacterLevelXpList</c>, or null.</param>
    /// <param name="target">The run's target level (<c>goals.target_level</c>), or null.</param>
    /// <param name="total">The total experience.</param>
    public static long? XpToTarget(IReadOnlyList<ulong>? levelXp, int? target, long total)
    {
        if (levelXp is null || target is not { } t || t < 1 || t >= levelXp.Count)
        {
            return null;
        }

        var left = (long)levelXp[t] - total;
        return left > 0 ? left : null;
    }

    /// <summary>How many timed enchantments are up and how many are inside the re-buff margin; the permanent ones and the vitae are neither.</summary>
    /// <param name="q">The qualities.</param>
    /// <param name="now">Session-clock seconds.</param>
    /// <param name="margin">The margin in seconds.</param>
    /// <param name="up">The enchantments up.</param>
    /// <param name="due">Those due.</param>
    public static void CountBuffs(PlayerQualities q, double now, double margin, out int up, out int due)
    {
        ArgumentNullException.ThrowIfNull(q);
        (up, due) = (0, 0);
        foreach (var active in q.ActiveEnchantments)
        {
            if (active.IsPermanent || active.Enchantment.Bucket == Lifestone.Net.Messages.EnchantmentBucket.Vitae)
            {
                continue;
            }

            up++;
            if (active.ExpirySeconds - now < margin)
            {
                due++;
            }
        }
    }

    /// <summary>A sentence about the character, in the words for its gender (<see cref="AutopilotVoice"/>).</summary>
    private static void WriteSentence(Utf8JsonWriter w, GameState state, string name, string? sentence) => w.WriteString(name, AutopilotVoice.Of(sentence, state.Self.Qualities.Gender));

    private static void WriteNullable(Utf8JsonWriter w, string name, long? value)
    {
        if (value is { } v)
        {
            w.WriteNumber(name, v);
        }
        else
        {
            w.WriteNull(name);
        }
    }

    private static void WriteVital(Utf8JsonWriter w, string name, PlayerQualities q, uint maxId)
    {
        if (q.TryGetVitalLevels(maxId, out var current, out var max))
        {
            w.WriteStartArray(name);
            w.WriteNumberValue(current);
            w.WriteNumberValue(max);
            w.WriteEndArray();
        }
        else
        {
            w.WriteNull(name);
        }
    }

    /// <summary>
    /// The stock lines as the trip trigger judged them, from the trip desk's reading twin (<see cref="AutopilotHostLogic.StockReader"/>, the HUD's read): the count it holds, the count a short is judged against, the stop line,
    /// the keep, the rule and the call. Empty until her pack is counted.
    /// </summary>
    private static void WriteStock(Utf8JsonWriter w, IGameSessionView session, AutopilotHostLogic logic)
    {
        w.WriteStartArray("stock");
        if (logic.StockReader(session) is { OutlookCounted: true } counters)
        {
            for (var i = 0; i < counters.LineCount; i++)
            {
                var o = counters.OutlookOf(i);
                w.WriteStartObject();
                w.WriteString("name", o.Line.Name);
                w.WriteNumber("held", o.Held);
                w.WriteNumber("trip_under", o.Under);
                w.WriteNumber("stop_under", counters.StopUnderOf(i));
                w.WriteNumber("keep", o.Keep);
                w.WriteString("rule", RuleWord(o.Rule));
                w.WriteString("call", CallWord(o.Call));
                w.WriteEndObject();
            }
        }

        w.WriteEndArray();
    }

    /// <summary>A stock rule's word in status.json's <c>stock[].rule</c>.</summary>
    /// <param name="rule">The rule.</param>
    public static string RuleWord(StockRule rule) => rule switch
    {
        StockRule.Fills => "fills",
        StockRule.Carried => "carried",
        StockRule.FloorOnly => "floor-only",
        StockRule.DrinksCovered => "drinks-covered",
        StockRule.PotionsOut => "potions-out",
        StockRule.AccountOnly => "account-only",
        StockRule.SkipOnly => "skip-only",
        StockRule.NotCast => "not-cast",
        _ => "normal",
    };

    /// <summary>A stock call's word in status.json's <c>stock[].call</c>.</summary>
    /// <param name="call">The call.</param>
    public static string CallWord(StockCall call) => call switch
    {
        StockCall.Due => "due",
        StockCall.HeldBack => "held-back",
        StockCall.WaitsForTrip => "waits-for-trip",
        StockCall.AtFloor => "at-floor",
        _ => "none",
    };

    private static void WriteSkills(Utf8JsonWriter w, IGameSessionView session)
    {
        var q = session.State.Self.Qualities;
        var table = session.SkillTable;
        w.WriteStartArray("skills");
        foreach (var skill in q.Skills.Values.OrderBy(s => s.Id))
        {
            w.WriteStartObject();
            w.WriteNumber("id", skill.Id);
            var entry = table?.Skills.FirstOrDefault(s => s.Id == skill.Id);
            w.WriteString("name", entry?.Name);
            w.WriteNumber("class", skill.AdvancementClass);
            w.WriteNumber("ranks", skill.Ranks);
            w.WriteNumber("xp", skill.Experience);
            if (entry is not null && SkillRules.TryBase(q, skill.Id, entry.Formula, entry.MinLevel, out var at))
            {
                w.WriteNumber("base", at);
            }
            else
            {
                w.WriteNull("base");
            }

            if (entry is not null && SkillRules.TryCurrent(q, skill.Id, entry.Formula, entry.MinLevel, out var now))
            {
                w.WriteNumber("current", now);
            }
            else
            {
                w.WriteNull("current");
            }

            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteNumber("credits", q.AvailableSkillCredits);
    }

    private static void WriteAttributes(Utf8JsonWriter w, PlayerQualities q)
    {
        w.WriteStartArray("attributes");
        foreach (var a in q.Attributes.Values.OrderBy(a => a.Id))
        {
            w.WriteStartObject();
            w.WriteNumber("id", a.Id);
            w.WriteNumber("start", a.Start);
            w.WriteNumber("ranks", a.Ranks);
            w.WriteNumber("xp", a.Experience);
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteStartArray("vitals");
        foreach (var v in q.Vitals.Values.OrderBy(v => v.Id))
        {
            w.WriteStartObject();
            w.WriteNumber("id", v.Id);
            w.WriteNumber("start", v.Start);
            w.WriteNumber("ranks", v.Ranks);
            w.WriteNumber("xp", v.Experience);
            w.WriteNumber("current", v.Current);
            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    private static void WriteSpells(Utf8JsonWriter w, IGameSessionView session)
    {
        w.WriteBoolean("table_ready", session.SpellTableReady);
        w.WriteStartArray("spells");
        foreach (var id in session.State.Self.Spellbook.Spells.Keys.OrderBy(k => k))
        {
            var spell = session.Spell(id);
            w.WriteStartObject();
            w.WriteNumber("id", id);
            w.WriteString("name", spell?.Name);
            w.WriteString("school", spell?.School.ToString());
            if (spell is not null)
            {
                w.WriteNumber("power", spell.Power);
                w.WriteNumber("mana", spell.BaseMana);
            }

            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    private static void WriteBuffs(Utf8JsonWriter w, IGameSessionView session)
    {
        var now = session.Clock.Now;
        w.WriteStartArray("buffs");
        foreach (var active in session.State.Self.Qualities.ActiveEnchantments.OrderBy(a => a.ExpirySeconds))
        {
            w.WriteStartObject();
            w.WriteNumber("spell", active.SpellId);
            w.WriteString("name", session.Spell(active.SpellId)?.Name);
            w.WriteNumber("layer", active.Layer);
            w.WriteString("bucket", active.Enchantment.Bucket.ToString());
            w.WriteNumber("power", active.Enchantment.PowerLevel);
            if (active.IsPermanent)
            {
                w.WriteNull("remaining_s");
            }
            else
            {
                w.WriteNumber("remaining_s", Math.Round(active.ExpirySeconds - now, 1));
            }

            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    private static void WriteInventory(Utf8JsonWriter w, GameState state)
    {
        var inventory = state.Self.Inventory;
        w.WriteBoolean("lists_complete", inventory.ListsComplete);
        w.WriteStartArray("pack");
        foreach (var entry in inventory.Pack)
        {
            WriteItem(w, state, entry.Guid, inventory.Owner);
        }

        w.WriteEndArray();
        w.WriteStartArray("side_packs");
        foreach (var pack in inventory.SidePacks)
        {
            w.WriteStartObject();
            w.WriteString("guid", SteerJson.Guid(pack.Guid));
            w.WriteString("name", state.Objects.TryGet(pack.Guid, out var named) ? named.Name : null);
            w.WriteStartArray("items");
            foreach (var entry in inventory.ItemsIn(pack.Guid))
            {
                WriteItem(w, state, entry.Guid, pack.Guid);
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    private static void WriteItem(Utf8JsonWriter w, GameState state, uint guid, uint container)
    {
        w.WriteStartObject();
        w.WriteString("guid", SteerJson.Guid(guid));
        w.WriteString("container", SteerJson.Guid(container));
        if (state.Objects.TryGet(guid, out var item))
        {
            w.WriteString("name", item.Name);
            w.WriteNumber("wcid", item.Weenie.WeenieClassId);
            WriteNullable(w, "stack_size", item.Weenie.StackSize); // the object's own description (null: it does not stack); "stack" below is the server's later update
            WriteNullable(w, "max_stack", item.Weenie.MaxStackSize);
        }
        else
        {
            w.WriteNull("name");
            w.WriteNull("wcid");
            w.WriteNull("stack_size");
            w.WriteNull("max_stack");
        }

        if (state.Self.Inventory.TryGetStack(guid, out var stack, out var value))
        {
            w.WriteNumber("stack", stack);
            w.WriteNumber("value", value);
        }

        w.WriteEndObject();
    }

    private static void WriteEquipped(Utf8JsonWriter w, GameState state)
    {
        w.WriteStartArray("equipped");
        foreach (var worn in state.Self.Inventory.Equipped)
        {
            w.WriteStartObject();
            w.WriteString("guid", SteerJson.Guid(worn.Guid));
            w.WriteNumber("location", worn.Location);
            w.WriteNumber("priority", worn.Priority);
            if (state.Objects.TryGet(worn.Guid, out var item))
            {
                w.WriteString("name", item.Name);
                w.WriteNumber("wcid", item.Weenie.WeenieClassId);
            }
            else
            {
                w.WriteNull("name");
                w.WriteNull("wcid");
            }

            w.WriteEndObject();
        }

        w.WriteEndArray();
    }
}
