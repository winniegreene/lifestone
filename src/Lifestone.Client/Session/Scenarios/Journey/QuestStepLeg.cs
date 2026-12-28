using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Threat;
using Lifestone.Client.World;
using Lifestone.Data.World;
using DatReaderWriter.Enums;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// M6 item 5 (D56, one runner, not two): the step runners a quest file's stations share, moved whole from the Academy's run (M6 item 0 a3b, <see cref="AcademyRun"/>) so the Academy and the quest station (<see cref="QuestRun"/>) run the same
/// code: the talk (Use, the reply, the stamp, the gift), the give, the floor pick-up, the single-target kill and its loot, the fight-back (M5 D88), the caster and the magic mode, peace, the walk to an object (<see cref="WalkTo"/>, the use reach,
/// M6 0 F4) with its one named recovery (<see cref="WalkWithRecovery"/>, <c>recovery=step-away</c>), the stamp check and the wear (<see cref="PathwardenWear"/>), with the reads and the PROBLEM line. Every log line and recovery name is the
/// Academy's, unchanged (<c>AcademyChestLiveTests</c> reads them). The parts that are one station's are virtual: <see cref="Cell"/> (the Academy rebases a quest file's cell to the instance it stands in), <see cref="OwnPieces"/> (the
/// pieces the wear plan keeps on) and <see cref="GiftArrived"/> (the Academy reads a gift as held; the quest station as arrived, item 5's contract).
/// </summary>
public abstract partial class QuestStepLeg : StationLeg, IDisposable
{
    /// <summary>How close the player stands to an NPC, an item or a corpse for a Use, a Give or a PickUp, in metres (the Pathwarden station's <see cref="PathwardenRun.UseRange"/>; ACE's MoveTo walks the rest).</summary>
    public const double UseRange = PathwardenRun.UseRange;

    /// <summary>The seconds a reply, a stamp or an item has to show after an act.</summary>
    public const double AfterSeconds = PathwardenRun.AfterSeconds;

    /// <summary>The range the war spell is cast from, in metres (Lifestone's own: inside a bolt's reach, and short enough for a clear line in the Academy's rooms).</summary>
    public const double CastRange = 15;

    /// <summary>How far from the go step's point the station looks for the step's creature, in metres (Lifestone's own: the room and its neighbours).</summary>
    public const double SearchMetres = 40;

    /// <summary>The seconds one kill may take, the walks to the creature included (Lifestone's own).</summary>
    public const double KillSeconds = 180;

    /// <summary>The seconds the station waits for a killed creature's kind to come back (the golem's generator is 10 s, cache/m6/0/sel-academy-8602.tsv; the olthoi's is not established).</summary>
    public const double RespawnSeconds = 60;

    /// <summary>The seconds a corpse has to show after a kill.</summary>
    public const double CorpseSeconds = 10;

    /// <summary>The seconds a portal has to teleport the player after its Use.</summary>
    public const double PortalSeconds = 30;

    /// <summary>The seconds the station rests for the next cast's mana.</summary>
    public const double RestSeconds = 90;

    /// <summary>The seconds after which an attacker that has not attacked again is forgotten (Lifestone's own, the fight's default).</summary>
    public const double ForgetSeconds = 30;

    /// <summary>The most kills for one looted item: the kill and one named recovery (<c>recovery=kill-another</c>) when the corpse does not hold it.</summary>
    public const int MaxKillsForItem = 2;

    /// <summary>After a walk to a portal and a teleport the client saw (M6 0 F6), a player this far from the portal's point was moved by the portal on touch (Lifestone's own, in metres: the walk ends within 1.5 m of it).</summary>
    public const double TouchTeleportMetres = 10;

    /// <summary>The seconds the station waits, after a walk that arrived beside a portal the next step uses, for the touch's teleport (Lifestone's own: the F751 follows the touch by a moment; none, and the next step Uses the portal).</summary>
    public const double TouchSeconds = 3;

    /// <summary>The walker's failure name for a door that stayed shut after its two Uses (<c>NavRunner.StepDoors</c>), which the station reads as a closed door for the rest of the walk (M6 0 F6).</summary>
    public const string DoorShutFailure = "door-closed-timeout";

    /// <summary>
    /// How near an object may be for the station to send its Use, PickUp or Open without walking first, in metres (M6 0 F4): the station's use range plus a margin of 3.5 m (Lifestone's own, a straight stretch of a few steps). Beyond the range the server's own move-to
    /// walks the rest (Player_Use.cs:184-206 and Player_Move.cs:37-96 @95ef426d, the pattern of the fight's loot and the Pathwarden station), so a refused wayfinder walk of a few metres cannot end the station. Round 4: a corpse 1.79 m away, the walk refused at segment 0.
    /// </summary>
    public const double UseReachMetres = UseRange + 3.5;

    /// <summary>The nearest a point probed walkable may be for the step-away recovery to walk to it, in metres (Lifestone's own: nearer than this the player stands on it).</summary>
    public const double StepAwayMinMetres = 1.0;

    private const uint CreatureItemType = ItemTypeIds.Creature;

    private static readonly HashSet<uint> NoPieces = [];
    private readonly Dictionary<string, (double When, double Reach)> _attackers = new(StringComparer.Ordinal);
    private ShotLedger? _shotLedger;
    private readonly HashSet<string> _heard = new(StringComparer.Ordinal); // M6 8 G: the names heard within the walk's window, refilled by each read
    private IDisposable? _combatSub;
    private IDisposable? _chatSub;
    private IDisposable? _teleportSub;
    private int _killing; // M6 8 G: inside a kill: its own target order answers an attacker, so its walks are not stopped (and a defence's chase never re-enters itself)
    private (uint Cell, Vector3 At)? _walkable; // M6 0 F4: where the wayfinder last confirmed a route's end (a probed walkable point, the step-away recovery's target)
    private int _usedReach;
    private int _walkedReach;

    /// <summary>Creates the leg.</summary>
    /// <param name="name">The leg's name (the log's <c>[live name]</c>).</param>
    /// <param name="context">The journey's context.</param>
    protected QuestStepLeg(string name, JourneyContext context)
        : base(name, context)
    {
    }

    private ShotLedger _shots => _shotLedger ??= new ShotLedger(Log);

    /// <summary>The floor pieces worn.</summary>
    public int WornCount { get; protected set; }

    /// <summary>The kills.</summary>
    public int Kills { get; protected set; }

    /// <summary>The war casts sent.</summary>
    public int Casts { get; protected set; }

    /// <summary>The named recoveries taken.</summary>
    protected int Recoveries { get; set; }

    /// <summary>M6 0 F6: the accepted F751 PlayerTeleports since <see cref="Watch"/> (the server moved the player: a portal, on touch or used).</summary>
    protected int Teleports { get; private set; }

    /// <summary>The last go step's place (the room the next acts look in), or null.</summary>
    protected QuestPlace? LastPlace { get; set; }

    /// <summary>The cell of a quest file's <paramref name="fileCell"/> where the run stands: the file's own by default (the Academy rebases it to its instance).</summary>
    /// <param name="fileCell">The quest file's cell.</param>
    protected virtual uint Cell(uint fileCell) => fileCell;

    /// <summary>The quest's own pieces the wear plan keeps on (<see cref="PathwardenWear.Plan"/>'s quest pieces): none by default (the Academy's floor pieces).</summary>
    protected virtual ISet<uint> OwnPieces => NoPieces;

    /// <summary>True when the NPC's gift <paramref name="wcid"/> shows after a talk: held by default (the Academy's read, M6 0 F7); the quest station reads it as arrived (the count above <paramref name="before"/>).</summary>
    /// <param name="wcid">The gift's weenie class id.</param>
    /// <param name="before">The count held before the act (<see cref="CountHeld"/>).</param>
    protected virtual bool GiftArrived(uint wcid, int before) => InPack(wcid).Count > 0;

    /// <summary>
    /// M6 8 G (<c>m6-quest-go-fight-back</c>): true when this station's walks stop for an attacker (<see cref="TravelFightingBack"/>): false by default (the Academy's rooms, its fight-back before each step as it was); the quest station says true.
    /// </summary>
    protected virtual bool WalksFightBack => false;

    /// <summary>A cleared interruption can leave the player hurt before the next group on the same leg.</summary>
    protected virtual IEnumerable<ActionHandle?> AfterWalkFight() => [];

    /// <summary>A move's sentence for the HUD's story (<see cref="IStationSays"/>): nothing by default; the quest station tells it.</summary>
    /// <param name="sentence">The sentence, in a player's words (<c>AutopilotPlain</c>).</param>
    protected virtual void Say(string sentence)
    {
    }

    /// <summary>M6 8 G: the fight-backs this station's walks made (report-only; a go's <c>fought_back=</c>).</summary>
    protected int WalkFightBacks { get; private set; }

    /// <summary>The count of <paramref name="wcid"/> in the main pack, stacks counted by their size (item 5: an expected item "arrives" when this rises).</summary>
    /// <param name="wcid">The weenie class id.</param>
    /// <summary>
    /// M6 8 (live 2026-11-11 10:30 UTC, m6-quest-item-side-pack): a quest's item is looked for in the main pack and the side packs. The loot rule put the Female Tusker Tusk in a side pack (worth a look), the
    /// turn-in's hunt-until counted 0 held in the main pack and failed, with the tusk in her hands. A give takes an item from any pack (ACE's give reads the player's whole inventory).
    /// </summary>
    protected override List<uint> InPack(uint wcid)
    {
        var all = new List<uint>();
        Mage.GearInventory.Collect(S.State, all);
        all.RemoveAll(g => !S.State.Objects.TryGet(g, out var o) || o.Weenie.WeenieClassId != wcid);
        return all;
    }

    protected int CountHeld(uint wcid) => InPack(wcid).Sum(g => Math.Max(1, StackOf(g)));

    /// <summary>Subscribes the fight-back's attackers (M5 D88) and the teleports; called once at the script's start.</summary>
    protected void Watch()
    {
        _combatSub ??= S.Events.Subscribe<CombatEvent>(OnCombat);
        _chatSub ??= S.Events.Subscribe<ChatReceived>(OnChat);
        _teleportSub ??= S.Events.Subscribe<PlayerTeleportAnnounced>(OnTeleport);
        BeginThreatShadow(); // M6 16 E2b: the threat board hears from the leg's watch at the latest (report-only)
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Ends the subscriptions.</summary>
    /// <param name="disposing">True from <see cref="Dispose()"/>.</param>
    protected virtual void Dispose(bool disposing)
    {
        EndThreatShadow(); // M6 16 E2b: the leg's line of its shadow's asks, report-only
        _combatSub?.Dispose();
        _combatSub = null;
        _chatSub?.Dispose();
        _chatSub = null;
        _teleportSub?.Dispose();
        _teleportSub = null;
    }

    /// <param name="step">The talk step.</param>
    /// <param name="alsoEnds">M6 14 guard task: a reply other than the step's own that ends the talk well (a kill task's arming talk whose counter was already complete is the turn-in: the quest's done reply), read since the Use's mark; null: none.</param>
    protected IEnumerable<ActionHandle?> Talk(QuestStep step, Func<long, bool>? alsoEnds = null)
    {
        var wcid = step.Target!.Wcid!.Value;
        uint npc = 0;
        foreach (var h in Approach(wcid, step.Target.Name, g => npc = g)) { yield return h; }

        var giftBefore = step.Expect.Item?.Wcid is { } expected ? CountHeld(expected) : 0; // M6 5 Q3: the quest station reads the gift as arrived (GiftArrived)
        for (var attempt = 0; attempt < 2; attempt++)
        {
            if (attempt == 1)
            {
                Recoveries++;
                Log($"recovery=talk-again: no expected reply from {step.Target.Name} before the conversation timed out; walking up again and using once more");
                foreach (var h in Approach(wcid, step.Target.Name, g => npc = g)) { yield return h; }
            }

            var mark = S.State.Chat.Total;
            var use = S.Actions.Use(npc, ActionSource.Host);
            yield return use;
            Log($"talk: Use {step.Target.Name} (0x{npc:X8}): {Describe(use)}");
            bool Armed() => step.ArmedReply is not null && QuestReads.Replied(S.State.Chat, mark, step.ArmedReply);
            bool OnTimer() => step.WaitReply is not null && QuestReads.Replied(S.State.Chat, mark, step.WaitReply);
            bool Ends() => alsoEnds?.Invoke(mark) == true;
            bool Answered() => Replied(step.Expect, mark) || Armed() || OnTimer() || Ends();
            var started = S.Clock.Now;
            var wait = AfterSeconds;
            while (wait > 0 && !Answered())
            {
                foreach (var h in Until(Answered, wait)) { yield return h; }

                if (Answered()) break;
                wait = QuestReads.TalkWaitLeft(S.State.Chat, mark, npc, step.Target.Name, started, S.Clock.Now, AfterSeconds);
            }

            if (Ends() && !Replied(step.Expect, mark) && !Armed())
            {
                Log($"talk: {step.Target.Name} answered with the reply that ends the talk another way{Said(mark)}");
                yield break;
            }

            if (OnTimer() && !Replied(step.Expect, mark))
            {
                // M6 5 F1 (review 5-R7): the task is on its 20 h wait; a named refusal, never a retry.
                Log($"talk: {step.Target.Name} says the task is on its timer{Said(mark)}");
                Require(Verify(false, $"talk: {step.Target.Name} says the task is on its timer (wait reply '{step.WaitReply}')", npc, mark), "talk: on-timer");
            }

            if (Armed() && !Replied(step.Expect, mark))
            {
                Log($"talk: {step.Target.Name} says the task is already armed (armed reply '{step.ArmedReply}'): accepted as the arm{Said(mark)}");
                yield break;
            }

            if (Replied(step.Expect, mark))
            {
                Log($"talk: {step.Target.Name} replied{Said(mark)}");
                foreach (var h in StampCheck(step)) { yield return h; }

                if (step.Expect.Item?.Wcid is { } gift)
                {
                    // M6 0 F7: the NPC's gift (Jonathan's Exit Token) is checked in the pack.
                    foreach (var h in Until(() => GiftArrived(gift, giftBefore), AfterSeconds)) { yield return h; }

                    Require(Verify(GiftArrived(gift, giftBefore), $"talk: {step.Target.Name} gave no {step.Expect.Item.Name} ({gift}) after the reply", npc, mark), "talk: no gift");
                    Log($"talk: {step.Expect.Item.Name} ({gift}) in the pack: yes");
                }

                yield break;
            }

            Warn(Stage, $"talk: no reply '{step.Expect.Reply}' from {step.Target.Name} after the Use (attempt {attempt + 1})", npc, mark);
        }

        Require(Verify(false, $"talk: {step.Target.Name} never replied '{step.Expect.Reply}'"), "talk: no reply");
    }

    protected IEnumerable<ActionHandle?> Give(QuestStep step)
    {
        var wcid = step.Target!.Wcid!.Value;
        var item = step.Item!.Wcid!.Value;
        var itemGuid = InPack(item).FirstOrDefault();
        Require(Verify(itemGuid != 0, $"give: the pack holds no {step.Item.Name} ({item})"), "give: no item");
        uint npc = 0;
        foreach (var h in Approach(wcid, step.Target.Name, g => npc = g)) { yield return h; }

        var levelBefore = S.State.Self.Qualities.Level;
        var xpBefore = S.State.Self.Qualities.TotalExperience;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            if (attempt == 1)
            {
                Recoveries++;
                Log($"recovery=give-again: {step.Item.Name} is still in the pack and no reply came {AfterSeconds:0} s after the Give; walking up again and giving once more");
                foreach (var h in Approach(wcid, step.Target.Name, g => npc = g)) { yield return h; }
            }

            var mark = S.State.Chat.Total;
            var give = S.Actions.Give(npc, itemGuid, 1, ActionSource.Host);
            yield return give;
            Log($"give: {step.Item.Name} (0x{itemGuid:X8}) to {step.Target.Name} (0x{npc:X8}): {Describe(give)}");
            foreach (var h in Until(() => Replied(step.Expect, mark) || !InPack(item).Contains(itemGuid), AfterSeconds)) { yield return h; }

            var replied = Replied(step.Expect, mark);
            var taken = !InPack(item).Contains(itemGuid);
            Log($"give: taken={Yes(taken)} replied={Yes(replied)}{Said(mark)}");
            if (taken || replied)
            {
                if (step.Expect.Reply is not null && !replied)
                {
                    foreach (var h in Until(() => Replied(step.Expect, mark), AfterSeconds)) { yield return h; }

                    Verify(Replied(step.Expect, mark), $"give: {step.Target.Name} took {step.Item.Name} but did not reply '{step.Expect.Reply}'", itemGuid, mark);
                }

                foreach (var h in StampCheck(step)) { yield return h; }

                foreach (var h in Pause(1)) { yield return h; } // the award follows the Tell (the emote set's order)

                if (step.Expect.Item?.Wcid is { } gift)
                {
                    // M6 0 F6: the NPC's gift (the Academy Blacksmith's Academy Library Key for the Bellows) is checked in the pack.
                    foreach (var h in Until(() => InPack(gift).Count > 0, AfterSeconds)) { yield return h; }

                    Verify(InPack(gift).Count > 0, $"give: {step.Target.Name} gave no {step.Expect.Item.Name} ({gift}) after {step.Item.Name}", 0, mark);
                    Log($"give: {step.Expect.Item.Name} ({gift}) in the pack: {Yes(InPack(gift).Count > 0)}");
                }

                Log(string.Create(CultureInfo.InvariantCulture, $"give: experience {xpBefore} -> {S.State.Self.Qualities.TotalExperience} (+{S.State.Self.Qualities.TotalExperience - xpBefore}), level {levelBefore} -> {S.State.Self.Qualities.Level}"));
                yield break;
            }
        }

        Require(Verify(false, $"give: {step.Target.Name} took nothing and said nothing after the Give and the recovery", itemGuid), "give: refused");
    }

    /// <summary>M6 8 B2a: after a floor PickUp that did not arrive, before its one more try: a station that names a server refusal stops here (the quest station's <c>pick-up:too-recent</c>).</summary>
    /// <param name="step">The pick-up step.</param>
    /// <param name="mark">The chat's total before the PickUp.</param>
    protected virtual void PickUpRefusedCheck(QuestStep step, long mark)
    {
    }

    /// <summary>
    /// True when the step's item <paramref name="wcid"/> held now is enough, so its floor pick-up (and a go to it) is not made: one in a pack or worn, by default (the Academy's floor pieces; the Atlan wand's stone, M6 14). The quest
    /// station says no for the quest's own done item (<c>m6-villa-held-stone</c>, docs/session.md section 148): the run fetches one more of it.
    /// </summary>
    /// <param name="wcid">The item's weenie class.</param>
    protected virtual bool HeldEnough(uint wcid) => InPack(wcid).Count > 0 || WornWcid(wcid);

    /// <summary>WeenieError 0x36 ActionCancelled (ACE <c>WeenieError.cs</c>): the answer to a PickUp whose server walk was ended before it arrived.</summary>
    private const uint CancelledCode = 0x36;

    /// <summary>How near the object her own walk brings her after a cancelled pick-up walk, in metres: ACE's default use radius of an item (<c>Player_Move.cs</c> <c>CreateMoveToChain</c>: <c>target.UseRadius ?? 0.6f</c>).</summary>
    public const double PickUpCloseMetres = 0.6;

    /// <summary>
    /// The recovery of a pick-up whose walk was cancelled short (live 2026-12-10 19:06:18 UTC: the Perfect Cove Apple, 0.83 m off with 0.60 m wanted, the body held by the environment, the controller's no-progress rule ended the server's move-to): her
    /// own walker goes to within <see cref="PickUpCloseMetres"/> of the object, not the use reach's shortcut. A refused walk is said, and the PickUp that follows is the check.
    /// </summary>
    private IEnumerable<ActionHandle?> WalkUpClose(uint guid, string what)
    {
        if (!S.State.Objects.TryGet(guid, out var o) || S.Live.PlaceOf(o) is not { } p)
        {
            yield break;
        }

        Log(string.Create(CultureInfo.InvariantCulture, $"reach=walk: {what} (0x{guid:X8}) is {Distance(guid):0.0} m away after the cancelled walk: her own walk to within {PickUpCloseMetres:0.0} m"));
        foreach (var h in TravelFightingBack(new TravelRequest(Destination(what, p.CellId, p.Origin), TravelPurpose.Cell, guid, PickUpCloseMetres), what, optional: true)) { yield return h; }

        if (LastTravelFailure is { } refused)
        {
            Log($"pick-up: the walk up to {what} was refused ({refused}); the PickUp is sent from where she stands");
        }
    }

    protected IEnumerable<ActionHandle?> PickUpFloor(QuestStep step)
    {
        var item = step.Item!.Wcid!.Value;
        var before = CountHeld(item); // M6 sprint (m6-villa-held-stone): the pick-up is checked by the count held, so one more arrives even with one held
        bool Arrived() => CountHeld(item) > before || (before == 0 && WornWcid(item));
        if (HeldEnough(item))
        {
            Log($"pick-up: {step.Item.Name} ({item}) is held already");
        }
        else
        {
            if (before > 0)
            {
                Log(string.Create(CultureInfo.InvariantCulture, $"pick-up: check before: {before} {step.Item.Name} ({item}) held; the step picks up one more (m6-villa-held-stone)"));
            }

            var cancelled = false;
            for (var attempt = 0; attempt < 2 && !Arrived(); attempt++)
            {
                if (attempt == 1)
                {
                    Recoveries++;
                    Log($"recovery=pick-up-again: {step.Item.Name} is not in the pack {AfterSeconds:0} s after the PickUp{(cancelled ? $" (its walk was cancelled, 0x{CancelledCode:X2}: the server's move-to stopped short of the use radius)" : string.Empty)}; walking up again and picking it up once more");
                }

                var floor = NearestFloor(item);
                Require(Verify(floor != 0, $"pick-up: no {step.Item.Name} ({item}) lies in view (the go step's room {LastPlace})"), "pick-up: not in view");
                if (attempt == 1 && cancelled)
                {
                    foreach (var h in WalkUpClose(floor, step.Item.Name)) { yield return h; }
                }
                else
                {
                    foreach (var h in WalkTo(floor, step.Item.Name, UseRange)) { yield return h; }
                }

                var mark = S.State.Chat.Total;
                var take = S.Actions.PickUp(floor, 0, 0, ActionSource.Host);
                yield return take;
                Log($"pick-up: {step.Item.Name} (0x{floor:X8}): {Describe(take)}");
                foreach (var h in Until(Arrived, AfterSeconds)) { yield return h; }

                if (!Arrived())
                {
                    cancelled = take.Outcome is { Kind: ActionOutcomeKind.ServerError, Code: CancelledCode };
                    PickUpRefusedCheck(step, mark);
                    Warn(Stage, $"pick-up: {step.Item.Name} is not in the pack after the PickUp ({Describe(take)})", floor, mark);
                    foreach (var h in FreeRoomForPickUp(step.Item.Name, floor, mark, take)) { yield return h; }
                }
            }

            Require(Verify(Arrived(), $"pick-up: {step.Item.Name} ({item}) is not in the pack after the recovery"), "pick-up: not taken");
            if (before > 0)
            {
                Log(string.Create(CultureInfo.InvariantCulture, $"pick-up: check after: {step.Item.Name} arrived: held {before} -> {CountHeld(item)}"));
            }
        }

        foreach (var h in Wear(step.Item)) { yield return h; }
    }

    protected IEnumerable<ActionHandle?> KillAndLoot(QuestStep step)
    {
        var creature = step.Target!.Wcid!.Value;
        var item = step.Item!.Wcid!.Value;
        if (InPack(item).Count > 0)
        {
            Log($"kill: {step.Item.Name} ({item}) is in the pack already: no kill");
            yield break;
        }

        var near = LastPlace is { Point: { } point } p ? (Cell(p.Cell), point) : (S.State.Self.Position!.Value.CellId, S.State.Self.Position!.Value.Origin);
        for (var kill = 0; kill < MaxKillsForItem && InPack(item).Count == 0; kill++)
        {
            if (kill == 1)
            {
                Recoveries++;
                Log($"recovery=kill-another: the corpse did not give {step.Item.Name}; one more {step.Target.Name}");
            }

            var victim = new Victim();
            foreach (var h in KillOne(creature, step.Target.Name, near.Item1, near.Item2, victim)) { yield return h; }

            if (InPack(item).Count == 0) // the rule's take of the corpse (KillOne) may have taken the wanted item already
            {
                foreach (var h in Loot(victim, step.Item)) { yield return h; }
            }
        }

        Verify(InPack(item).Count > 0, $"kill: {step.Item.Name} ({item}) is not in the pack after {MaxKillsForItem} kill(s) of {step.Target.Name}");
        foreach (var h in PeaceMode()) { yield return h; }
    }

    // ---------------------------------------------------------------------------------------------- the fight

    /// <summary>M6 6 FXD2 (6-D7): the first WeenieError code the chat carried since <paramref name="mark"/> (<c>S.State.Chat.Total</c> before the cast), or 0: a 0x0400 that arrives only as chat is a component refusal too, as the run leg reads it (<c>RefusalSince</c>).</summary>
    protected uint ChatRefusalSince(long mark)
    {
        var chat = S.State.Chat;
        var fresh = (int)Math.Min(chat.Count, chat.Total - mark);
        for (var i = chat.Count - fresh; i < chat.Count; i++)
        {
            if (chat[i].Kind == ChatKind.WeenieError)
            {
                return chat[i].ChatType;
            }
        }

        return 0;
    }


    /// <summary>The creature being killed: its guid, name and where it was last seen alive.</summary>
    protected sealed class Victim
    {
        public uint Guid { get; set; }

        public string Name { get; set; } = string.Empty;

        public CellFrame? LastSeen { get; set; }

        public double? KilledAt { get; set; }

        public CellFrame? ReportedPosition { get; set; }

        public uint Corpse { get; set; }
    }

    /// <summary>
    /// Kills one creature of <paramref name="wcid"/> near the go step's point, or (wcid 0) the attackers only: each cast is check (the target alive, in range, the mana for the spell), act (the targeted cast), check (the outcome, then the target's death within 2 s). An attacker is the target first
    /// (M5 D88). A fizzle is cast again; a busy answer waits a second; a components refusal fails the station by name. With <paramref name="waits"/> false the step waits for its creature itself: with none standing the kill is over.
    /// </summary>
    protected IEnumerable<ActionHandle?> KillOne(uint wcid, string name, uint cell, Vector3 near, Victim victim, double seconds = KillSeconds, bool lootSlain = true, bool waits = true)
    {
        _killing++;
        try
        {
            // M6 16 Q8: the casting and the staying alive are the skirmish's (QuestStepLeg.Skirmish.cs)
            foreach (var h in KillBySkirmish(wcid, name, cell, near, victim, seconds, waits)) { yield return h; }
        }
        finally
        {
            _killing--;
        }

        if (lootSlain)
            foreach (var h in LootSlain()) { yield return h; }
    }

    /// <summary>The corpse of <paramref name="victim"/>: check (it shows near where the creature died), act (walk up, open it, pick the item up), check (the item is in the pack), with one recovery (another PickUp).</summary>
    protected IEnumerable<ActionHandle?> Loot(Victim victim, QuestThing item, int before = 0, Func<long, bool>? refused = null)
    {
        var killedAt = victim.KilledAt ?? S.Clock.Now;
        var corpse = victim.Corpse;
        while (corpse == 0)
        {
            corpse = CorpseSearch.Find(S.State, victim.Name, victim.LastSeen, killedAt, CorpseSeconds, 10, _claimedCorpses.Contains, victim.ReportedPosition);
            if (corpse != 0 || !CorpseSearch.Waiting(S.Clock.Now, killedAt, CorpseSeconds))
            {
                break;
            }

            yield return null;
        }

        if (!Verify(corpse != 0, $"loot: no '{MageLootRules.CorpseNameOf(victim.Name)}' within 10 m of where 0x{victim.Guid:X8} died"))
        {
            yield break;
        }

        foreach (var h in TakeFrom(corpse, item, before: before, refused: refused)) { yield return h; }
    }

    /// <summary>
    /// Walks up to <paramref name="corpse"/>, opens it and takes <paramref name="item"/>. A corpse names no weenie class: with <paramref name="sought"/> it may be another creature's of the same name, so one that is out of reach or holds no
    /// such item is said and left, and no check fails.
    /// </summary>
    private protected IEnumerable<ActionHandle?> TakeFrom(uint corpse, QuestThing item, bool sought = false, int before = 0, Func<long, bool>? refused = null)
    {
        var wcid = item.Wcid!.Value;
        _claimedCorpses.Add(corpse);
        var corpseName = NameOf(corpse);
        if (sought && Distance(corpse) > UseReachMetres && S.State.Objects.TryGet(corpse, out var lying) && S.Live.PlaceOf(lying) is { } p)
        {
            foreach (var h in TravelFightingBack(new TravelRequest(Destination(corpseName, p.CellId, p.Origin), TravelPurpose.Cell, corpse, UseRange, UseReach: UseReachMetres), corpseName, optional: true)) { yield return h; }

            if (LastTravelFailure is { } failure)
            {
                Log($"loot: the walk to {corpseName} (0x{corpse:X8}) was refused ({failure}): it is left");
                yield break;
            }
        }

        foreach (var h in WalkTo(corpse, corpseName, UseRange)) { yield return h; }

        bool Lacks() => sought && Shown(corpse) && InContainer(wcid, corpse) == 0;
        for (var attempt = 0; attempt < 2 && InContainer(wcid, corpse) == 0 && !Lacks(); attempt++)
        {
            if (attempt == 1)
            {
                Recoveries++;
                Log($"recovery=open-again: {corpseName} shows no {item.Name} {AfterSeconds:0} s after the Open ({Distance(corpse):0.0} m away); one more Open (the server's move-to walks the rest)");
            }

            var open = S.Actions.OpenContainer(corpse, ActionSource.Host);
            yield return open;
            Log($"loot: OpenContainer {corpseName} (0x{corpse:X8}) from {Distance(corpse):0.0} m: {Describe(open)}");
            foreach (var h in Until(() => InContainer(wcid, corpse) != 0 || Lacks(), AfterSeconds)) { yield return h; }
        }

        NoteWants(corpse);
        var inside = InContainer(wcid, corpse);
        if (sought && inside == 0)
        {
            Log($"loot: {corpseName} (0x{corpse:X8}) does not hold {item.Name} ({wcid}); it holds {Contents(corpse)}");
        }
        else if (Verify(inside != 0, $"loot: {corpseName} does not hold {item.Name} ({wcid}); it holds {Contents(corpse)}"))
        {
            for (var attempt = 0; attempt < 2 && CountHeld(wcid) <= before; attempt++)
            {
                if (attempt == 1)
                {
                    Recoveries++;
                    Log($"recovery=loot-again: {item.Name} is not in the pack {AfterSeconds:0} s after the PickUp; one more PickUp");
                }

                var mark = S.State.Chat.Total;
                var take = S.Actions.PickUp(inside, 0, 0, ActionSource.Host);
                yield return take;
                Log($"loot: PickUp {item.Name} (0x{inside:X8}) from {corpseName}: {Describe(take)}");
                foreach (var h in Until(() => CountHeld(wcid) > before, AfterSeconds)) { yield return h; }

                if (CountHeld(wcid) <= before)
                {
                    if (refused?.Invoke(mark) == true) break;
                    Warn(Stage, $"loot: {item.Name} is not in the pack after the PickUp ({Describe(take)})", inside, mark);
                    foreach (var h in FreeRoomForPickUp(item.Name, inside, mark, take)) { yield return h; }
                }
            }
        }

        if (S.State.Containers.ViewedGuid == corpse)
        {
            var close = S.Actions.CloseContainer(corpse, ActionSource.Host);
            yield return close;
            Log($"loot: CloseContainer {corpseName}: {Describe(close)}");
        }
    }

    // The hold, stance change and each new skirmish turn use the same priority.
    // A named step supplies its own target if there is no attacker.
    private protected (uint Target, bool InSight) DefenceTarget(bool allowHunt = true)
    {
        var attacker = LiveAttacker();
        return attacker != 0 || !allowHunt ? (attacker, false) : (SeenTarget(), true);
    }

    /// <summary>Fights the current threat or hunt target, then returns to peace.</summary>
    protected IEnumerable<ActionHandle?> DefendIfAttacked()
    {
        var (target, inSight) = DefenceTarget();
        if (target == 0)
        {
            yield break;
        }

        if (inSight)
        {
            Log($"defend: {NameOf(target)} (0x{target:X8}) is in reach {SeenLine()}: she hunts what she passes in this dungeon (the quest's hunt)");
        }
        else
        {
            LastSightAt = S.Clock.Now;
            Log($"defend: attacked by {string.Join(", ", _attackers.Keys)} (M5 D88: the character fights back)");
        }

        var nobody = new Victim();
        var here = S.State.Self.Position!.Value;
        foreach (var h in KillOne(0, "the attackers", here.CellId, here.Origin, nobody)) { yield return h; }

        foreach (var h in PeaceMode()) { yield return h; }
    }

    /// <summary>
    /// Hands and stance for a fight, by the role (<see cref="RoleHands"/>): the caster and the magic mode (<see cref="ReadyMagic"/>), or the weapon and the shield it holds and the melee stance. Bare hands are no obstacle when it holds no
    /// weapon.
    /// </summary>
    private protected IEnumerable<ActionHandle?> ReadyToFight()
    {
        var stance = RoleHands.FightMode(S.State.Policy.Role);
        if (stance == CombatMode.Magic)
        {
            foreach (var h in ReadyMagic()) { yield return h; }

            yield break;
        }

        foreach (var h in TakeUpFound()) { yield return h; }

        if (!RoleHands.Settled(S.State))
        {
            var hands = new HandsRun(); // bounds itself (HandsRun.MaxSeconds)
            while (hands.Step(S, S.Clock.Now) == HandsStatus.Running) { yield return null; }

            Log($"hands: {hands.Why}; they hold {RoleHands.Names(S.State)}");
            Require(Verify(RoleHands.Settled(S.State), $"hands: {RoleHands.NoWeaponHeld}: {hands.Why}"), "hands: " + RoleHands.NoWeaponHeld);
        }

        if (S.State.Self.Qualities.CombatMode != (int)stance)
        {
            var mode = S.Actions.SetCombatMode(stance, ActionSource.Host);
            yield return mode;
            foreach (var h in Until(() => S.State.Self.Qualities.CombatMode == (int)stance, AfterSeconds)) { yield return h; }

            Require(Verify(S.State.Self.Qualities.CombatMode == (int)stance, $"stance: the combat mode is {S.State.Self.Qualities.CombatMode} after asking for {stance} ({Describe(mode)})"), "stance: no " + stance);
        }
    }

    /// <summary>
    /// A weapon or a shield a step has just put into the packs of a role that swings: with nothing attacking, the exchange reads it and gives the hands the best they may hold (<see cref="HandsRun"/>, which bounds itself). What it
    /// replaces goes to the packs, and from there by the keep rule (<see cref="RoleHands.Keeps"/>). Nothing for any other thing or role.
    /// </summary>
    private protected IEnumerable<ActionHandle?> HandsFor(QuestThing thing)
    {
        if (S.State.Policy.Role.Attack != RoleAttack.Swing || !InPack(thing.Wcid!.Value).Any(g => !RoleHands.InHand(S.State, g) && RoleHands.Candidates(S.State).Any(c => c.Guid == g)))
        {
            yield break;
        }

        foreach (var h in DefendIfAttacked()) { yield return h; }

        Log($"hands: {thing.Name} is for them; they hold {RoleHands.Names(S.State)}");
        var hands = new HandsRun(); // bounds itself (HandsRun.MaxSeconds)
        while (hands.Step(S, S.Clock.Now) == HandsStatus.Running) { yield return null; }

        Log($"hands: {hands.Why}; they hold {RoleHands.Names(S.State)}");
        if (InPack(thing.Wcid.Value).Any(g => RoleHands.InHand(S.State, g)))
        {
            Say(AutopilotPlain.QuestGearTaken(thing.Name));
        }
    }

    /// <summary>A caster in the hands and the magic combat mode: check (a caster held, the mode), act (wield the pack's caster, at the held slot as the recovery table does; set the mode), check, with one recovery (unwield what the hands hold, then wield again).</summary>
    protected IEnumerable<ActionHandle?> ReadyMagic()
    {
        if (!HeldCaster.Held(S.State))
        {
            var caster = HeldCaster.Rearm(S.State, Quartermaster.Wardrobe.For(S.State).RearmJudge(), out var why);
            Require(Verify(caster is not null, $"magic: no caster in the packs to wield ({why}); TODO(m6-academy-no-caster)"), "magic: no caster");
            for (var attempt = 0; attempt < 2 && !HeldCaster.Held(S.State); attempt++)
            {
                if (attempt == 1)
                {
                    Recoveries++;
                    var other = CombatModeGuard.Read(S.State).Other;
                    Log($"recovery=unwield-then-wield: the caster is not held after the Wield; unwielding {other?.Name ?? "nothing"} first");
                    if (other is not null && Quartermaster.Wardrobe.For(S.State).IsPinned(other.Guid))
                    {
                        // a reflex: her hands must hold a caster to fight, so it acts; the pin stays (docs/instructions.md section 4, "Pins and keeps"; owner ruling 5 keeps her reflexes on)
                        Warn(Stage, $"gear: '{other.Name}' 0x{other.Guid:X8} is pinned, but the caster recovery takes it off: her reflexes stay on (owner ruling 5); the pin stays", other.Guid);
                    }

                    if (other is not null)
                    {
                        var off = Quartermaster.Wardrobe.SendTakeOff(S, new Quartermaster.WieldBlocker(other.Guid, other.Name) { Source = ActionSource.Host }); // M6 16 E5e1: the wear service's take-off
                        yield return off;
                        Log($"magic: Unwield {other.Name} (0x{other.Guid:X8}): {Describe(off)}");
                    }
                }

                // M6 16 E5e1: the one wield routine: the wield at the held slot, its answer logged, then the wait for a caster in the hands
                var mark = S.State.Chat.Total;
                var wield = new Quartermaster.WieldResult();
                var host = new Quartermaster.WieldHost(Until)
                {
                    Sending = _ => mark = S.State.Chat.Total,
                    Answered = r => Log($"magic: Wield {caster!.Name} (0x{caster.Guid:X8}, {why}): {r.Outcome(Describe)}"),
                };
                foreach (var h in Quartermaster.Wardrobe.PutOn(S, new Quartermaster.WieldRequest(caster!.Guid) { Name = caster.Name, Location = SelfEquipJudge.Held, Source = ActionSource.Host, WornSeconds = AfterSeconds, Worn = () => HeldCaster.Held(S.State) }, wield, host)) { yield return h; }

                if (!HeldCaster.Held(S.State))
                {
                    Warn(Stage, $"magic: {caster.Name} is not held after the Wield ({wield.Outcome(Describe)})", caster.Guid, mark);
                }
            }

            Require(Verify(HeldCaster.Held(S.State), "magic: no caster held after the recovery"), "magic: no caster held");
        }

        if (S.State.Self.Qualities.CombatMode != CombatModes.Magic)
        {
            var mode = S.Actions.SetCombatMode(CombatMode.Magic, ActionSource.Host);
            yield return mode;
            Log($"magic: SetCombatMode Magic: {Describe(mode)}");
            foreach (var h in Until(() => S.State.Self.Qualities.CombatMode == CombatModes.Magic, AfterSeconds)) { yield return h; }

            Require(Verify(S.State.Self.Qualities.CombatMode == CombatModes.Magic, $"magic: the combat mode is {S.State.Self.Qualities.CombatMode} after asking for magic ({Describe(mode)})"), "magic: no magic mode");
        }
    }

    /// <summary>
    /// Peace, check, act, check: before, the mode; the act, one SetCombatMode NonCombat; after, the mode NonCombat within <see cref="AfterSeconds"/>. M6 sprint (<c>m6-peace-asked-again</c>, docs/session.md section 148; run 8
    /// 2026-11-20 18:46:50: the peace was confirmed 8 -> 1 at 50.247, the vitals guard entered the magic mode for Heal Self at 50.814, and the check failed the errand at 18:47:02.015): when the check after finds another mode
    /// and another's SetCombatMode came after this one (<see cref="StanceChangedSince"/>: a guard's), the wait ends at once, the lanes are let go (<see cref="IActionApi.ActionBusyReason"/>), and peace is asked once more by
    /// name (<c>recovery=peace-again</c>); only a mode no one else changed, or a second ask that fails, is the failed check.
    /// </summary>
    protected IEnumerable<ActionHandle?> PeaceMode()
    {
        if (S.State.Self.Qualities.CombatMode == CombatModes.NonCombat)
        {
            yield break;
        }

        ActionHandle mode = null!;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            mode = S.Actions.SetCombatMode(CombatMode.NonCombat, ActionSource.Host);
            yield return mode;
            var ours = mode;
            foreach (var h in Until(() => S.State.Self.Qualities.CombatMode == CombatModes.NonCombat || StanceChangedSince(ours) is not null, AfterSeconds)) { yield return h; }

            if (S.State.Self.Qualities.CombatMode == CombatModes.NonCombat || attempt == 1 || StanceChangedSince(ours) is not { } other)
            {
                break;
            }

            Recoveries++;
            Log($"peace: recovery=peace-again: peace was asked ({Describe(ours)}) and then {other} changed the stance: the combat mode is {S.State.Self.Qualities.CombatMode}; once its action ends, peace is asked once more (m6-peace-asked-again)");
            foreach (var h in Until(() => S.Actions.ActionBusyReason is null, AfterSeconds)) { yield return h; }
        }

        Verify(S.State.Self.Qualities.CombatMode == CombatModes.NonCombat, $"peace: the combat mode is {S.State.Self.Qualities.CombatMode} after asking for peace ({Describe(mode)})");
    }

    /// <summary>
    /// M6 sprint (<c>m6-peace-asked-again</c>): the latest confirmed SetCombatMode in the action log asked after <paramref name="ours"/> (another's: the vitals guard's magic mode for a heal), in words, or null. The log holds
    /// the completed actions in the order they ended, and the ids rise in the order they were asked, so the newest entries are read back to this leg's own.
    /// </summary>
    /// <param name="ours">This leg's own SetCombatMode.</param>
    private string? StanceChangedSince(ActionHandle ours)
    {
        var log = S.ActionLog;
        for (var i = log.Count - 1; i >= 0; i--)
        {
            var e = log[i];
            if (e.Id == ours.Id)
            {
                break;
            }

            if (e.Id > ours.Id && e.Kind == ActionKind.SetCombatMode && e.Outcome.Kind == ActionOutcomeKind.Confirmed)
            {
                return string.Create(CultureInfo.InvariantCulture, $"action #{e.Id} SetCombatMode ({e.Source}: {e.Outcome.Detail ?? e.Summary})");
            }
        }

        return null;
    }

    /// <summary>M6 8 L: the casts this leg wasted and the shots it held back, the fields a round reads.</summary>
    protected string ShotFields => _shots.Fields;

    private void OnTeleport(in PlayerTeleportAnnounced e) => Teleports++;

    private void OnCombat(in CombatEvent e)
    {
        if (e.Kind is CombatEventKind.DefenseHit or CombatEventKind.DefenseEvaded && !string.IsNullOrEmpty(e.Who) && S is not null)
        {
            var first = !_attackers.ContainsKey(e.Who);
            _attackers[e.Who] = (S.Clock.Now, CastRange);
            if (first)
            {
                Log($"attacked by {e.Who} ({e.Kind}): it is fought before the next act (M5 D88)");
            }
        }
    }

    /// <summary>M6 8 G: a hostile spell line names its caster an attacker too, the run leg's and the hunt's reading (<see cref="AttackWatch"/>): a bolt from afar must stop a walk as a bite does.</summary>
    private void OnChat(in ChatReceived e)
    {
        if (S is not null && e.Line.ChatType == FightTally.MagicChatType && e.Line.Kind == ChatKind.System && FightScenario.HostileSpellSource(e.Line.Text, out var source, out var how))
        {
            var first = !_attackers.ContainsKey(source);
            _attackers[source] = (S.Clock.Now, HostileReach.DefaultMetres);
            if (first)
            {
                Log($"attacked by {source} ({how}): it is fought before the next act (M5 D88)");
            }
        }
    }

    /// <summary>
    /// The attacker the steps fight now, or 0: the nearest living creature of a name heard attacking her within <see cref="ForgetSeconds"/> (<see cref="NearestAttacker"/>), else any living hostile in melee reach of her,
    /// whatever its name and whether or not it was heard (<see cref="InMeleeReach"/>). The notices name no guid, so a kill forgets its name, and the bodies at her carry the rest of a pack of one name.
    /// </summary>
    private uint LiveAttackerOwn()
    {
        if (S.State.Self.Position is not { } here)
        {
            return 0;
        }

        foreach (var (who, heard) in _attackers.ToList())
        {
            if (S.Clock.Now - heard.When > ForgetSeconds)
            {
                _attackers.Remove(who);
                continue;
            }

            if (NearestAttacker(who, in here, heard.Reach) is var guid and not 0)
            {
                return guid;
            }
        }

        return InMeleeReach();
    }

    private Func<uint, bool>? _setAside;
    private Func<uint, bool>? _skipNearby;

    /// <summary>
    /// The nearest living hostile within <see cref="Vitals.RunPast.MeleeReachMetres"/> of her, or 0: the threat board's "any creature that may be attacked" (<see cref="ThreatQuery.AwakeNear"/>), the ones she runs past, the skirmish
    /// left and the shot rule dropped set aside (<see cref="SetAside"/>: a drop stands here, so a blocked creature at her is not taken again and again). The reach is the client's own melee reach; ACE's own melee range is 0.75 m between the two bodies' edges (<c>Monster_Navigation.cs:28</c>, <c>MaxMeleeRange</c>).
    /// Live 2026-12-09 15:42:58-15:44:05 UTC: in a room of Sewer Rats each fight-back ended after one kill while the rest bit on.
    /// </summary>
    private uint InMeleeReach()
    {
        var query = ThreatQuery.AwakeNear(Vitals.RunPast.MeleeReachMetres) with { Skip = _skipNearby ??= SkipNearby };
        var answer = ThreatBoard.For(S).Ask(S, in query, S.Clock.Now);
        return answer.Kind == ThreatAnswerKind.Standing ? answer.Guid : 0;
    }

    /// <summary>True for a creature the shot rule dropped (its drop still standing, wherever it stands) or that she ran past or the skirmish left.</summary>
    private bool SetAside(uint guid) => _shots.IsDropped(guid, S.Clock.Now) || PassedBy(guid);

    /// <summary>
    /// M6 8 L: the living creature called <paramref name="name"/> nearest the player within <paramref name="reach"/> metres and not dropped by the shot rule, or 0. The list holds names and the notices name no guid, so the reach keeps a fought attacker to what could have attacked: <see cref="CastRange"/> for a
    /// bite or a blow (she answers it from where she stands, with no walk), <see cref="HostileReach.DefaultMetres"/> for a spell line (the walks' own reach).
    /// M6 16 E2b (the one world picture): each creature is measured where the session's <see cref="IGameSessionView.Live"/> says it stands (the body the client draws when it draws one and the body can be trusted, else the
    /// server's last report), as <see cref="AttackerStopsWalk"/> and <see cref="DroppedAndFar"/> beside it read it; a session that draws no bodies answers from the report, as before.
    /// </summary>
    private uint NearestAttacker(string name, in CellFrame here, double reach)
    {
        uint best = 0;
        var bestDistance = double.MaxValue;
        var origin = here.ToGlobal();
        var live = S.Live;
        foreach (var o in S.State.Objects.All)
        {
            if (o.Guid == S.State.Self.Guid || o.Position is null || !string.Equals(o.Name, name, StringComparison.Ordinal) || (o.ItemType & CreatureItemType) == 0 || !Alive(o.Guid) || live.At(o) is not { } p)
            {
                continue;
            }

            var d = p.ToGlobal().DistanceTo(origin);
            if (d <= reach && d < bestDistance && !_shots.IsDropped(o.Guid, S.Clock.Now, d) && !PassedBy(o.Guid))
            {
                (best, bestDistance) = (o.Guid, d);
            }
        }

        return best;
    }

    protected void ForgetAttacker(string name) => _attackers.Remove(name);

    /// <summary>
    /// Finds the NPC or object of <paramref name="wcid"/> nearest the player in its landblock (the go step before brought it in view) and walks up to it when it is out of reach. When she still stands where the go step before
    /// it arrived (<see cref="AtLastPlace"/>), no walk is planned: the act that follows is walked by the server's own move-to (ACE <c>Player.CreateMoveToChain</c>, Player_Move.cs:37, run by the give at Player_Inventory.cs:3238 and
    /// by the use, a talk's too, at Player_Use.cs:205), so a gap the go step's point left is not the client planner's to close (a roof the outdoor tile has no layer for).
    /// </summary>
    /// <param name="wcid">The weenie class.</param>
    /// <param name="what">Its name, for the log.</param>
    /// <param name="found">Given the guid found.</param>
    /// <param name="serverWalks">False for a go step's own walk to an object, which is the walk itself.</param>
    protected IEnumerable<ActionHandle?> Approach(uint wcid, string what, Action<uint> found, bool serverWalks = true)
    {
        foreach (var h in Until(() => NearestOfWcid(wcid) != 0, NpcSeconds)) { yield return h; }

        var guid = NearestOfWcid(wcid);
        Require(Verify(guid != 0, $"{what} ({wcid}) is not in the object table (the go step's room {LastPlace})"), $"{what} not in view");
        if (Distance(guid) > UseRange + 1)
        {
            if (serverWalks && AtLastPlace() is { } off)
            {
                _usedReach++;
                Log(string.Create(CultureInfo.InvariantCulture, $"reach=server: {what} (0x{guid:X8}) is {Distance(guid):0.0} m away and she stands {off:0.00} m from the point the go step to {LastPlace} arrived at: no walk; the act that follows lets the server's move-to walk the rest"));
            }
            else
            {
                foreach (var h in WalkTo(guid, what, UseRange)) { yield return h; }
            }
        }

        found(guid);
    }

    /// <summary>
    /// How far she stands from the point of the go step that ran before (<see cref="LastPlace"/>), in metres across the ground, when that is within the go's own stop tolerance (<see cref="Lifestone.Client.Movement.Wayfinding.NavGoal.DefaultStopTolerance"/>: the go walks
    /// to a point goal with no range) in its landblock; null when no go step ran, its place has no point, or she has moved off it.
    /// </summary>
    protected double? AtLastPlace()
    {
        if (LastPlace is not { Point: { } point } place || S.State.Self.Position is not { } here || here.CellId >> 16 != place.Cell >> 16)
        {
            return null;
        }

        var off = Vector2.Distance(new Vector2(here.Origin.X, here.Origin.Y), new Vector2(point.X, point.Y));
        return off <= Lifestone.Client.Movement.Wayfinding.NavGoal.DefaultStopTolerance ? off : null;
    }

    /// <summary>
    /// Finds <paramref name="thing"/> and walks up to it when it is out of reach: the placed object its <see cref="QuestThing.Guid"/> names (two levers of one class stand 1.24 m apart in Aerfalle Keep), checked to be of its
    /// weenie class, or with no guid the nearest of its class (<see cref="Approach(uint, string, Action{uint}, bool)"/>). Not in view, or of another class, stops by name.
    /// </summary>
    protected IEnumerable<ActionHandle?> Approach(QuestThing thing, Action<uint> found)
    {
        ArgumentNullException.ThrowIfNull(thing);
        if (thing.Guid is not { } placed)
        {
            foreach (var h in Approach(thing.Wcid!.Value, thing.Name, found)) { yield return h; }

            yield break;
        }

        foreach (var h in Until(() => S.State.Objects.TryGet(placed, out _), NpcSeconds)) { yield return h; }

        var seen = S.State.Objects.TryGet(placed, out var o);
        Require(Verify(seen, $"{thing.Name} 0x{placed:X8} is not in the object table {NpcSeconds:0} s after the go step to {LastPlace}"), $"{thing.Name} not in view");
        Require(Verify(o!.Weenie.WeenieClassId == thing.Wcid, $"0x{placed:X8} is weenie {o.Weenie.WeenieClassId} ({o.Name}), not {thing}"), $"{thing.Name}: another object");
        Log(string.Create(CultureInfo.InvariantCulture, $"approach: {thing} by its placed guid 0x{placed:X8}, {Distance(placed):0.0} m away"));
        if (Distance(placed) > UseRange + 1)
        {
            foreach (var h in WalkTo(placed, thing.Name, UseRange)) { yield return h; }
        }

        found(placed);
    }

    /// <summary>
    /// Brings the player to the object <paramref name="guid"/> for the Use, PickUp or Open the caller sends next (never a place). M6 0 F4, check, act, check: within <paramref name="range"/> nothing is done; within <see cref="UseReachMetres"/> the walk is skipped and the
    /// caller's act lets the server's move-to walk the rest (<c>reach=use</c>); beyond it the journey's runner walks (<c>reach=walk</c>) with one named recovery (<see cref="WalkWithRecovery"/>). Each choice is logged with the distance.
    /// </summary>
    protected IEnumerable<ActionHandle?> WalkTo(uint guid, string what, double range)
    {
        var d = Distance(guid);
        if (ReachOf(d, range) == AcademyReach.InRange || !S.State.Objects.TryGet(guid, out var o) || S.Live.PlaceOf(o) is not { } p)
        {
            yield break;
        }

        if (ReachOf(d, range) == AcademyReach.Use)
        {
            _usedReach++;
            Log(string.Create(CultureInfo.InvariantCulture, $"reach=use: {what} (0x{guid:X8}) is {d:0.0} m away, within the use reach {UseReachMetres:0.0} m (range {range:0.0} m): no walk; the act that follows lets the server's move-to walk the rest"));
            yield break;
        }

        _walkedReach++;
        Log(string.Create(CultureInfo.InvariantCulture, $"reach=walk: {what} (0x{guid:X8}) is {d:0.0} m away, beyond the use reach {UseReachMetres:0.0} m: walking to within {range:0.0} m"));
        var walk = new TravelRequest(Destination(what, p.CellId, p.Origin), TravelPurpose.Cell, guid, range, UseReach: range <= UseRange ? UseReachMetres : 0)
        {
            InteractionTarget = (o.Weenie.WeenieClassId, guid)
        };
        foreach (var h in WalkWithRecovery(walk, what)) { yield return h; }

        if (S.State.Objects.TryGet(guid, out var after) && Distance(guid) <= UseReachMetres && S.Live.PlaceOf(after) is not null)
        {
            Log(string.Create(CultureInfo.InvariantCulture, $"reach=use: {what} is {Distance(guid):0.0} m away after the walk, within the use reach: the act that follows lets the server's move-to walk the rest"));
        }
    }

    /// <summary>
    /// The station's walk with one named recovery per step (M6 0 F4): the travel runs optional; when the wayfinder refuses it (the physics pre-check at segment 0, a block) the station logs <c>recovery=step-away</c>, takes a short step back to the last point the
    /// wayfinder confirmed walkable (<see cref="_walkable"/>; none, or under <see cref="StepAwayMinMetres"/> away, is said and skipped) and plans the walk again, which, refused again, fails the step by name (the shared TravelTo throws after its CHECK FAILED line). Never a place.
    /// </summary>
    /// <param name="request">The walk.</param>
    /// <param name="what">The step's words for the log.</param>
    /// <param name="targetMetres">How far the step's person stands from her now, null when unseen or when the step has none. Long round 4: the go to Worcer aimed at his own standing point, and his body stopped her 2.1 m short, three plans running:
    /// a refused walk that left her within <see cref="UseReachMetres"/> of the person is in reach (the give that follows lets the server's move-to walk the rest), not a failed step.</param>
    /// <param name="portalArrived">For an approach to a portal, checks the expected landing after a server move.</param>
    /// <param name="via">An intermediate bend only. If its exact point is unsafe, plan the next leg from here.</param>
    protected IEnumerable<ActionHandle?> WalkWithRecovery(TravelRequest request, string what, Func<double?>? targetMetres = null, Func<bool>? portalArrived = null, bool via = false)
    {
        var skipped = false;
        foreach (var h in TravelFightingBack(request, what, optional: true, onScarredBend: via ? () => skipped = true : null, portalArrived: portalArrived)) { yield return h; }
        if (skipped) yield break;

        if (LastTravelFailure is { } firstFailure && LandingPending(firstFailure))
        {
            foreach (var h in ConfirmLanding()) yield return h;
            yield break;
        }

        if (LastTravelFailure is null)
        {
            RememberWalkable();
            yield break;
        }

        RequireNoShutDoor(what, LastTravelFailure);
        if (targetMetres?.Invoke() is { } near && near <= UseReachMetres)
        {
            _usedReach++;
            Log(string.Create(CultureInfo.InvariantCulture, $"reach=use: the walk to {what} was refused ({LastTravelFailure}), but its person stands {near:0.0} m away, within the use reach {UseReachMetres:0.0} m: in reach; the act that follows lets the server's move-to walk the rest"));
            yield break;
        }

        Recoveries++;
        var refused = LastTravelFailure;
        var here = S.State.Self.Position;
        if (_walkable is { } back && here is { } now && StepAwayWorthIt(now.CellId, now.Origin, back.Cell, back.At))
        {
            Log(string.Create(CultureInfo.InvariantCulture, $"recovery=step-away: the walk to {what} was refused ({refused}); stepping back {Vector3.Distance(now.Origin, back.At):0.0} m to the last walkable point ({back.At.X:0.00}, {back.At.Y:0.00}, {back.At.Z:0.00}) in cell 0x{back.Cell:X8}, then planning again"));
            foreach (var h in TravelFightingBack(new TravelRequest(Destination("the last walkable point", back.Cell, back.At), TravelPurpose.Cell), "the last walkable point", optional: true)) { yield return h; }

            if (LastTravelFailure is not null)
            {
                Log($"recovery=step-away: the step back failed too ({LastTravelFailure}); planning the walk again from where the player stands");
            }
        }
        else
        {
            Log($"recovery=step-away: the walk to {what} was refused ({refused}); no probed walkable point 1.0 m or more away on record: planning again from where the player stands");
        }

        foreach (var h in TravelFightingBack(request, what, optional: portalArrived is not null, portalArrived: portalArrived)) { yield return h; }
        if (portalArrived is not null && LastTravelFailure is { } failure)
        {
            if (!LandingPending(failure))
                Require(Verify(false, $"travel to {what}: {failure}"), $"travel to {what}");
            foreach (var h in ConfirmLanding()) yield return h;
            yield break;
        }

        RememberWalkable();

        // Contact can start a teleport before the walk reaches its stopping radius. The destination
        // arrives several seconds later. Never plan a walk back to the entrance from the far side.
        bool LandingPending(string failure) => portalArrived is not null &&
            (portalArrived() || failure.StartsWith("travel:run:moved", StringComparison.Ordinal));

        IEnumerable<ActionHandle?> ConfirmLanding()
        {
            foreach (var h in Until(portalArrived!, PortalSeconds)) yield return h;
            Require(Verify(portalArrived!(), $"travel to {what}: portal landing during approach"), $"travel to {what}: unexpected landing");
            RememberWalkable();
        }
    }

    /// <summary>A go step's words as the walk's name: the travel lines say "to" themselves, so a step written "to the Minor Sparking Stone" is not logged "travel to to the ...".</summary>
    internal static string WalkName(string what) => what.StartsWith("to ", StringComparison.Ordinal) ? what[3..] : what;

    /// <summary>
    /// M6 8 G (<c>m6-quest-go-fight-back</c>; M5 D88: she always fights back an attacker): the walk of <see cref="StationLeg.TravelTo"/>, stopped when she is attacked (<see cref="AttackerStopsWalk"/>), the attackers fought (<see cref="DefendIfAttacked"/>, the station's one fight-back), then the same walk to the same
    /// place walked again, one line at each side and the check after. A walk cut this way is not a failed walk. A walk the walker refuses after the fight falls to the caller's recovery (<see cref="WalkWithRecovery"/>'s step-away, then its plan again, which fails by name).
    /// <para>
    /// The fight's own answer stands. <b>An attacker the bolts cannot hurt</b> (a fire-immune creature, a mage with only a fire bolt): <see cref="KillOne"/> casts at it to <see cref="KillSeconds"/> and ends the step by name (<c>kill: timeout</c>); she does not run past it. A step cannot rest forever: no mana is
    /// <c>kill: no mana</c>, no bolt <c>kill: no war spell</c>. A walk that stops gaining on its goal, or whose fight-backs kill nothing, ends by name (<see cref="Vitals.WalkStops"/>; <see cref="Skirmish.MaxWalkFightBacks"/> when the distance is not read).
    /// </para>
    /// <para>
    /// <b>Where it stands down</b>, by design: a kill (<c>_killing</c>: the kill's own order fights attackers first); a body not present or at health 0 (<see cref="AttackerStopsWalk"/>: a portal hop in flight, a teleport under way, a death not yet handled); a fight during which the server moved the body (a death's respawn,
    /// a portal: the walk ends by name, never resumed from the wrong place). The urgent recall is a cast of the autopilot's own state: no walk of this station runs there.
    /// </para>
    /// </summary>
    /// <param name="request">The walk.</param>
    /// <param name="what">The walk in words (logged).</param>
    /// <param name="optional">As <see cref="StationLeg.TravelTo"/>.</param>
    /// <param name="finished">Only for detours. A live attacker still gets the walk's defence first.</param>
    /// <param name="onScarredBend">Let a route bypass a covered intermediate point without entering its exclusion zone.</param>
    /// <param name="portalArrived">The expected landing for a walk to a portal, including contact during loot after combat.</param>
    protected IEnumerable<ActionHandle?> TravelFightingBack(TravelRequest request, string what, bool optional = false, Func<bool>? finished = null, Action? onScarredBend = null, Func<bool>? portalArrived = null)
    {
        if (!WalksFightBack)
        {
            foreach (var h in TravelTo(request, what, optional, finished: finished)) { yield return h; }

            yield break;
        }

        var ended = false;
        Func<bool>? done = finished is null ? null : () => ended = finished() && LiveAttacker() == 0;
        Wake.Begin($"the quest walk to {what}"); // the walk is one leg of the wake rule (QuestStepLeg.WakeReach.cs)
        BeginPortalRun(request); // a walk up to a use that moves her ends at a portal (QuestStepLeg.PortalRun.cs)
        try
        {
            var fights = 0;
            var lane = 0;
            var stops = new List<Vitals.WalkStop>();
            var goal = request.Destination.Location.Global;
            // Disposing a stopped travel leg clears its published path. Keep
            // the last complete plan for this walk only, including an immediate
            // second attack before the next planner result arrives.
            Movement.Wayfinding.NavPath? rooms = null;
            var destination = request.Destination.Location.Position;
            string? StopOnAttacker()
            {
                var stop = AttackerStopsWalk();
                if (stop is not null && !LandDefs.IsOutdoorCell(destination.CellId)
                    && S.State.Objects.WalkAwareness.Route is { Status: Movement.Wayfinding.NavPathStatus.Found } path)
                    rooms = path;
                return stop;
            }
            _laneFought.Clear();
            S.State.Objects.WalkAwareness.ClearRunPast();
            while (true)
            {
                if (fights > 0 && finished is null)
                    foreach (var h in AfterWalkFight()) yield return h;
                var blocker = 0u;
                foreach (var h in TravelTo(request, what, optional: true, StopOnAttacker, recovers: failure => lane < Skirmish.FightBackCap(S.State.OwnerFigures, station: false) && (blocker = HostileInLane(failure)) != 0, finished: done)) { yield return h; } // optional here: a hostile in the lane is fought before the walk is failed (QuestStepLeg.Lane.cs)

                if (ended)
                {
                    yield break;
                }

                if (TravelInterrupted is null && blocker != 0)
                {
                    foreach (var h in FightInLane(blocker, what, fights)) { yield return h; }

                    fights++;
                    lane++;
                    continue;
                }

                // A roaming creature can cover the exact bend even when the next destination
                // has a safe approach. The next leg still plans against all live creature walls.
                if (onScarredBend is not null && TravelInterrupted is null &&
                    LastTravelFailure?.Contains("no path: goal-scarred", StringComparison.Ordinal) == true && LiveAttacker() == 0)
                {
                    Log($"travel to {what}: the bend is covered, planning to the next destination from here");
                    onScarredBend();
                    yield break;
                }

                if (TravelInterrupted is null && LastTravelFailure is { } walledIn && Wake.DeadlyNoWay(walledIn, $"the quest walk to {what}") is { } walled)
                {
                    // no plan keeps out of the walls of the creatures she cannot beat: the walk ends by name, never walks in
                    Require(Verify(false, $"walk: {WakeReachWalk.DeadlyOnRoute}: {walled}"), "walk: " + WakeReachWalk.DeadlyOnRoute);
                }

                if (TravelInterrupted is null && LastTravelFailure is { } noPlan && Wake.NoWayRound(noPlan, $"the quest walk to {what}") is { } noWay)
                {
                    // --walk-losing-group=wall: the plan round a group she does not take at once found no way: the walk ends by name, never runs past it
                    Require(Verify(false, $"walk: no-way-round: {noWay}"), "walk: no way round");
                }

                if (TravelInterrupted is null && LastTravelFailure is { } refused && !optional)
                {
                    Check(false, $"travel to {what}: {refused}");
                    throw new InvalidOperationException(refused);
                }

                if (TravelInterrupted is not { } stopped)
                {
                    if (fights > 0)
                    {
                        Log(string.Create(CultureInfo.InvariantCulture, $"walk fight-back: check after: the walk to {what} went on after {fights} fight-back(s): {(LastTravelFailure is null ? "it arrived" : "the walker refused it: " + LastTravelFailure)}, cell 0x{S.State.Self.Position?.CellId ?? 0:X8}"));
                    }

                    yield break;
                }

                if (_ownStopped)
                {
                    // a stop the subclass names (the quest's trap plates): taken where she stands, then the same walk goes on, not counted as a fight
                    _ownStopped = false;
                    foreach (var h in TakeOwnWalkStop(stopped, what)) { yield return h; }

                    continue;
                }

                var interruption = Wake.TakeStop(stopped);
                if (interruption == WakeStop.Reroute)
                {
                    // another way round a group she does not take at once: the same walk again, no fight, not counted toward the cap
                    Log(string.Create(CultureInfo.InvariantCulture, $"aggro: reroute: the walk to {what} is walked again from cell 0x{S.State.Self.Position?.CellId ?? 0:X8} with the group's discs avoided harder (M6 aggro reach)"));
                    continue;
                }

                if (interruption == WakeStop.Leave)
                {
                    // --walk-losing-group=wall: the route still meets a group she does not take at once and no way goes round it: the walk ends by name, never runs past it
                    Require(Verify(false, $"walk: no-way-round: {stopped}"), "walk: no way round");
                }

                if (interruption == WakeStop.Deadly)
                {
                    // a creature she cannot beat whose disc the route still enters: the walk ends by name before the disc, no fight (docs/session.md section 200.6)
                    Require(Verify(false, $"walk: {WakeReachWalk.DeadlyOnRoute}: {stopped}"), "walk: " + WakeReachWalk.DeadlyOnRoute);
                }

                // a walk's stops by attackers and pulls are judged by progress and by the fight, not by their count (live 2026-11-30 00:13:23-00:16:25 UTC: the walk to the Minor Smoldering Stone ended at its 9th stop,
                // 7 of them her own pulls, every one ended in kills, her health never under 246 of 263, the walk four landblocks on)
                var metres = S.State.Self.Position is { } stopAt ? Planar(stopAt.ToGlobal(), goal) : (double?)null;
                var routeLeft = S.State.Self.Position is { } herAt && metres is not null
                    ? RoomRouteLeft(rooms, herAt, destination) ?? RouteLeft(herAt, request.Destination.Location) : null;
                var verdict = Skirmish.OnWalk(S.State.OwnerFigures, stops, metres, routeLeft, fights);
                Log($"walk stops: the walk to {what}, stop {stops.Count + 1}: {verdict.Why} (progress and the fight, not a count; the safety lines stand)");
                Require(Verify(!verdict.Retreat, $"walk: fight-back-cap: the walk to {what} was stopped {stops.Count + 1} times: {verdict.Why}: {stopped}"), "walk: fight-back cap");

                var (castsBefore, killsBefore) = (Casts, Kills);
                WalkFightBacks++;
                var teleportsBefore = Teleports;
                Log(string.Create(CultureInfo.InvariantCulture, $"walk fight-back {fights + 1}: check before: the walk to {what} is stopped: {stopped}; health {(S.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var hp, out var hpMax) ? $"{hp}/{hpMax}" : "?")}, mana {Mana()}, cell 0x{S.State.Self.Position?.CellId ?? 0:X8}"));
                var pulling = Wake.Pulling is not null; // a stop at a group's spot is a pull: the walk's fight is the pull's
                foreach (var h in AsWalkFailure(pulling ? PullFight() : DefendIfAttacked())) { yield return h; } // M6 14 the quest kill: a fight-back that fails is a failed walk (go:walk-fight:...), the errand's walk rule

                if (metres is { } stoppedAt)
                {
                    stops.Add(new Vitals.WalkStop(stoppedAt, Casts - castsBefore, Kills - killsBefore, routeLeft));
                }

                if (Teleports != teleportsBefore && portalArrived is not null)
                {
                    // A corpse at the entrance can pull her through on contact.
                    // Wait for placement and verify the expected destination.
                    foreach (var h in Until(() => S.State.Self.Travel == SelfTravel.Present, PortalSeconds)) yield return h;
                    if (portalArrived())
                    {
                        Log($"travel to {what}: confirmed portal landing during fight-back");
                        yield break;
                    }
                }
                Require(Verify(Teleports == teleportsBefore, $"walk: moved-in-fight: the server moved the player during the fight-back on the walk to {what} (a death's respawn or a portal): the walk is not resumed from there"), "walk: moved in the fight");
                Log(string.Create(CultureInfo.InvariantCulture, $"walk fight-back {fights + 1}: {(pulling ? "the pull is over" : "no attacker left")}; {(finished is null ? $"the same walk to {what} goes on" : $"rechecking the walk to {what}")} from cell 0x{S.State.Self.Position?.CellId ?? 0:X8}"));
                fights++;
            }
        }
        finally
        {
            _wake?.End();
            _portalRun.End();
        }
    }

    private static double Planar(GlobalPosition a, GlobalPosition b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));

    // The land graph has no indoor routes. In Desert March a westbound
    // corridor adds 56 m as the crow flies while advancing toward the portal.
    // Project in 3D so a landing above the current floor is not a shortcut.
    internal static double? RoomRouteLeft(Movement.Wayfinding.NavPath? path, CellFrame here, CellPosition goal)
    {
        if (path is not { Status: Movement.Wayfinding.NavPathStatus.Found, Waypoints.Count: >= 2 }
            || LandDefs.IsOutdoorCell(here.CellId) || LandDefs.IsOutdoorCell(goal.CellId)
            || here.CellId >> 16 != goal.CellId >> 16) return null;
        var points = path.Waypoints;
        var end = points[^1].At;
        if (end.CellId != goal.CellId || Vector3.Distance(end.Origin, goal.Local) > PortalRun.RouteEndMetres) return null;
        var nearest = float.PositiveInfinity;
        double after = 0, left = 0;
        for (var i = points.Count - 1; i > 0; i--)
        {
            var a = points[i - 1].At;
            if (a.CellId >> 16 != here.CellId >> 16 || LandDefs.IsOutdoorCell(a.CellId)) return null;
            var b = points[i].At.Origin;
            var segment = b - a.Origin;
            var length = segment.Length();
            if (length == 0) continue;
            var t = Math.Clamp(Vector3.Dot(here.Origin - a.Origin, segment) / segment.LengthSquared(), 0, 1);
            var distance = Vector3.Distance(here.Origin, a.Origin + t * segment);
            if (distance <= nearest)
            {
                nearest = distance;
                left = distance + after + (1 - t) * length;
            }
            after += length;
        }
        return nearest <= Movement.Wayfinding.NavRunner.OffRouteMetres ? left : null;
    }

    private static double? RouteLeft(CellFrame her, WorldLocation goal)
    {
        var (h, g) = (her.ToGlobal(), goal.Global);
        return Vitals.WalkStops.RouteLeft(Movement.Wayfinding.LandGraph.Routes, her.CellId, new System.Numerics.Vector2((float)h.X, (float)h.Y), goal.Position.CellId, new System.Numerics.Vector2((float)g.X, (float)g.Y));
    }

    /// <summary>
    /// M6 8 G, what "attacked" means on a walk (the run leg's rule, <c>TravelLegSafety</c>; M5 7 P7u's reach): a creature heard attacking her (a damage or evasion notice, or a hostile spell line) within <see cref="HuntScenario.DefendHeardSeconds"/>, alive, a creature that may be attacked, within
    /// <see cref="HostileReach.DefaultMetres"/>. Null: nothing stops the walk (and always null inside a kill, with no body present, or at health 0).
    /// </summary>
    private string? AttackerStopsWalk()
    {
        if (_killing > 0 || S.State.Self.Travel != SelfTravel.Present || (S.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out _) && health == 0))
        {
            return null;
        }

        // with no attacker to stop for, a creature she sees in the quest's hunt (QuestStepLeg.Hunt.cs); else a group the route cannot keep out of is pulled on purpose at its spot, or walked round (QuestStepLeg.WakeReach.cs)
        // the attacker rule yields to the walk's portal when it ends the chase (RunsIntoPortal)
        return AttackerOnTheWalk(out var guid) is { } stop && !RunsIntoPortal("attack", stop, guid) ? stop : SeenStopsWalk() ?? WakeStops() ?? OwnStopNow();
    }

    private bool _ownStopped;

    private string? OwnStopNow()
    {
        var why = OwnWalkStop();
        _ownStopped = why is not null;
        return why;
    }

    /// <summary>A stop the walk makes for the subclass's own reason (the quest's trap plates, <c>QuestRun.Traps.cs</c>), read each frame of a walk after the attackers: its reason, or null.</summary>
    protected virtual string? OwnWalkStop() => null;

    /// <summary>The subclass's stop, taken where the walk stopped (<see cref="OwnWalkStop"/>); the same walk goes on after it.</summary>
    /// <param name="why">The stop's reason.</param>
    /// <param name="what">The walk's words.</param>
    protected virtual IEnumerable<ActionHandle?> TakeOwnWalkStop(string why, string what)
    {
        yield break;
    }

    /// <summary>The walk's own attacker rule (see <see cref="AttackerStopsWalk"/>): the stop's words for an attacker the fight-back would take (the nearest in <paramref name="guid"/>), or null.</summary>
    private string? AttackerOnTheWalk(out uint guid)
    {
        guid = 0;
        if (_attackers.Count == 0)
        {
            return null;
        }

        ReleaseSwingable();
        _heard.Clear();
        foreach (var (who, (when, _)) in _attackers)
        {
            if (S.Clock.Now - when <= HuntScenario.DefendHeardSeconds)
            {
                _heard.Add(who);
            }
        }

        // M6 8 (the long round): a walk stops only for an attacker the fight-back would take, or the two go round until the cap ends the errand.
        return HostileReach.TryNearest(S, HostileReach.DefaultMetres, _heard, out guid, out var name, out var metres, DroppedAndFar) && LiveAttacker() != 0
            ? string.Create(CultureInfo.InvariantCulture, $"'{name}' 0x{guid:X8} attacked the player and stands {metres:0.0} m away (within {HostileReach.DefaultMetres:0} m): fight back (M5 D88)")
            : null;
    }

    /// <summary>True for a creature the shot rule still leaves alone from where she stands.</summary>
    private bool DroppedAndFar(uint guid) =>
        PassedBy(guid) || S.State.Self.Position is { } here && S.State.Objects.TryGet(guid, out var o) && S.Live.At(o) is { } at && _shots.IsDropped(guid, S.Clock.Now, at.ToGlobal().DistanceTo(here.ToGlobal()));

    /// <summary>
    /// True when a walk that aimed at <paramref name="goalCell"/> at <paramref name="goalAt"/> was taken by the portal on touch: the client saw a teleport since the walk began (<paramref name="teleports"/>, accepted F751 PlayerTeleports) and the player is in another
    /// landblock or <see cref="TouchTeleportMetres"/> or more from the goal. A walk that ended short with no teleport is a walk failure (M6 0 F6, live round 7: a shut door 41.4 m from the portal was taken for a touch).
    /// </summary>
    /// <param name="teleports">The teleports the client saw since the walk began.</param>
    /// <param name="cell">The player's cell after the walk.</param>
    /// <param name="at">The player's position after the walk.</param>
    /// <param name="goalCell">The walk's goal cell.</param>
    /// <param name="goalAt">The walk's goal point.</param>
    public static bool TouchTeleported(int teleports, uint cell, Vector3 at, uint goalCell, Vector3 goalAt) => teleports > 0 && (cell >> 16 != goalCell >> 16 || Vector3.Distance(at, goalAt) >= TouchTeleportMetres);

    /// <summary>The door the walker's <paramref name="failure"/> names as shut after its two Uses (<see cref="DoorShutFailure"/>: <c>door-closed-timeout: door 0x7860204D did not open ...</c>), or 0 for any other failure (M6 0 F6).</summary>
    /// <param name="failure">The travel's failure text, or null.</param>
    public static uint ShutDoorIn(string? failure)
    {
        const string Marker = DoorShutFailure + ": door 0x";
        var at = failure?.IndexOf(Marker, StringComparison.Ordinal) ?? -1;
        if (at < 0 || failure!.Length < at + Marker.Length + 8)
        {
            return 0;
        }

        return uint.TryParse(failure.AsSpan(at + Marker.Length, 8), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var door) ? door : 0;
    }

    /// <summary>
    /// A door that stayed shut after the walker's two Uses is a closed door for the rest of this walk (M6 0 F6): the walker plans no way round it (<c>TODO(door-locked-replan)</c>, item 8), so the step-away recovery would plan the same route through the same door; the
    /// step fails by name instead, naming the door and whether the server said it is locked. No silent retry, never a teleport.
    /// </summary>
    protected void RequireNoShutDoor(string what, string? failure)
    {
        var door = ShutDoorIn(failure);
        if (door == 0)
        {
            return;
        }

        var name = S.State.Objects.TryGet(door, out var d) ? $"{d.Name} (wcid {d.Weenie.WeenieClassId})" : "not in the object table";
        Require(Verify(false, $"travel to {what}: door 0x{door:X8} ({name}, locked {LockedText(door)}) stayed shut after the walker's two Uses: a closed door for the rest of this walk, no other way planned (TODO(door-locked-replan)); {failure}", door), "travel: door shut");
    }

    protected bool Unlocked(uint door) => S.State.Objects.TryGet(door, out var d) && (d.Locked == false || (d.State & Lifestone.Net.Types.PhysicsState.Ethereal) != 0);

    protected string LockedText(uint door) => S.State.Objects.TryGet(door, out var d) && d.Locked is { } l ? (l ? "yes" : "no") + (d.LockedFrom is { } from ? " (" + from + ")" : string.Empty) : "unknown";

    /// <summary>What the station does about an object <paramref name="distance"/> metres away that its next act needs within <paramref name="range"/> (M6 0 F4): nothing, the act alone (the server walks the rest), or its own walk first.</summary>
    /// <param name="distance">The metres to the object.</param>
    /// <param name="range">The range the act is sent from.</param>
    public static AcademyReach ReachOf(double distance, double range) => distance <= range ? AcademyReach.InRange : distance <= UseReachMetres ? AcademyReach.Use : AcademyReach.Walk;

    /// <summary>True when the step-away recovery has somewhere to go: the last walkable point is in the same landblock as the player and <see cref="StepAwayMinMetres"/> or more away.</summary>
    /// <param name="cell">The player's cell.</param>
    /// <param name="at">The player's position.</param>
    /// <param name="walkableCell">The last walkable point's cell.</param>
    /// <param name="walkableAt">The last walkable point.</param>
    public static bool StepAwayWorthIt(uint cell, Vector3 at, uint walkableCell, Vector3 walkableAt) => cell >> 16 == walkableCell >> 16 && Vector3.Distance(at, walkableAt) >= StepAwayMinMetres;

    protected void RememberWalkable()
    {
        if (S.State.Self.Position is { } at)
        {
            _walkable = (at.CellId, at.Origin);
        }
    }

    protected IEnumerable<ActionHandle?> StampCheck(QuestStep step)
    {
        if (step.Expect.Stamp is not { } stamp)
        {
            yield break;
        }

        var held = false;
        for (var ask = 1; ask <= (int)AfterSeconds && !held; ask++)
        {
            var has = S.Tools.HasQuest(stamp, ActionSource.Host);
            yield return has;
            held = has.Result is { Held: true };
            Log($"{QuestStepKinds.Word(step.Kind)}: the quest stamp {stamp} asked (ask {ask}): held={Yes(held)}{(has.Outcome is { Kind: ActionOutcomeKind.Confirmed } ? string.Empty : " (" + Describe(has) + ")")}");
            if (!held)
            {
                foreach (var h in Pause(1)) { yield return h; }
            }
        }

        Verify(held, $"{QuestStepKinds.Word(step.Kind)}: the quest stamp {stamp} is not held {AfterSeconds:0} s after the act");
    }

    /// <summary>
    /// Wears <paramref name="piece"/>, check, act, check: worn already is done at once; else the first held copy of its weenie class (any pack, the worn set included), the pieces in its way taken off (<see cref="PathwardenWear.Plan"/>),
    /// then up to two wields (<c>recovery=wear-again</c>). A piece that is no piece to wear, or blocked by one of the station's own pieces, is left in the pack by name and the caller's check after stops.
    /// <para>With <paramref name="named"/> (an order's compiled step, <see cref="QuestStep.ItemGuid"/>) that copy is the one worn and the one read: worn already is that guid worn, and a named copy she no longer
    /// holds is named and nothing is sent (the quest station stops <c>wear:not-held</c> before it asks).</para>
    /// <para>A pinned piece in the way (docs/instructions.md section 4, "Pins and keeps") takes the blocker's road: the piece is left in the pack, named pinned. A person's own wear (<paramref name="personWear"/>) takes it off,
    /// and the pin stays.</para>
    /// </summary>
    /// <param name="piece">The piece (its weenie class).</param>
    /// <param name="named">The held copy to wear (an order's take named it), or 0: the first held copy of the class.</param>
    /// <param name="source">Who sends the take-offs and the wields: the host for a file quest; an order's compiled step sends them as the automation, so the kill switch and dry run stop them (<c>ActionApi.Accept</c>).</param>
    /// <param name="personWear">True for a person's own wear (<see cref="QuestStep.PersonWear"/>): a pinned piece in the way comes off.</param>
    protected IEnumerable<ActionHandle?> Wear(QuestThing piece, uint named = 0, ActionSource source = ActionSource.Host, bool personWear = false)
    {
        var wcid = piece.Wcid!.Value;
        bool On() => named != 0 ? WornGuid(named) : WornWcid(wcid);
        if (On())
        {
            WornCount++;
            yield break;
        }

        var guid = named != 0 ? (InPack(wcid).Contains(named) ? named : 0) : InPack(wcid).FirstOrDefault();
        if (named != 0 && guid == 0)
        {
            Log($"wear: {piece.Name} ({wcid}): the named copy 0x{named:X8} is not held: nothing is sent");
            yield break;
        }

        var valid = S.State.Objects.TryGet(guid, out var held) ? held.Weenie.ValidLocations ?? 0u : 0u;
        if (guid == 0 || valid == 0)
        {
            Log($"wear: {piece.Name} ({wcid}) is not a piece to wear (valid locations 0x{valid:X8})");
            yield break;
        }

        var plan = PathwardenWear.Plan(guid, WornNow(), PathwardenWear.CoverageOf(S.State, guid), valid, OwnPieces, Quartermaster.Wardrobe.For(S.State).IsPinned);
        if (personWear && plan.Pinned.Count > 0)
        {
            Warn("wear", $"{piece.Name} ({wcid}): a person's wear takes off the pinned {string.Join(", ", plan.Pinned.Select(p => $"{p.Name} (0x{p.Guid:X8})"))}; the pin stays", guid);
            plan = plan with { TakeOff = [.. plan.TakeOff.Concat(plan.Pinned)], Blocker = plan.Blocker is { } b && plan.Pinned.Contains(b) ? null : plan.Blocker, Pinned = [] };
        }

        if (plan.Blocker is { } blocker)
        {
            Warn("wear", plan.Pinned.Contains(blocker)
                ? $"{piece.Name} ({wcid}) is left in the pack: {blocker.Name} (0x{blocker.Guid:X8}) is pinned (policy): never taken off"
                : $"{piece.Name} ({wcid}) is left in the pack: {blocker.Name} (0x{blocker.Guid:X8}), one of the Academy's own pieces, covers its parts 0x{plan.Coverage:X}", guid);
            yield break;
        }

        foreach (var inTheWay in plan.TakeOff)
        {
            var off = Quartermaster.Wardrobe.SendTakeOff(S, new Quartermaster.WieldBlocker(inTheWay.Guid, inTheWay.Name) { Source = source }); // M6 16 E5e1: the wear service's take-off
            yield return off;
            Log($"wear: Unwield {inTheWay.Name} (0x{inTheWay.Guid:X8}, covers 0x{inTheWay.Coverage:X}) to free {piece.Name}: {Describe(off)}");
            foreach (var h in Until(() => !S.State.Self.Inventory.TryGetEquipped(inTheWay.Guid, out var e) || e.Location == 0, AfterSeconds)) { yield return h; }
        }

        for (var attempt = 0; attempt < 2 && !On(); attempt++)
        {
            if (attempt == 1)
            {
                Recoveries++;
                Log($"recovery=wear-again: {piece.Name} is not worn {AfterSeconds:0} s after the Wield; one more Wield after a short pause");
                foreach (var h in Pause(1)) { yield return h; }
            }

            // M6 16 E5e1: the one wield routine: the slot by its one rule, the wield, its answer logged, then the wait for the piece's class in the worn set
            var mark = S.State.Chat.Total;
            var wield = new Quartermaster.WieldResult();
            var host = new Quartermaster.WieldHost(Until)
            {
                Sending = _ => mark = S.State.Chat.Total,
                Answered = r => Log($"wear: Wield {piece.Name} (0x{guid:X8}) at 0x{r.Location:X8} of valid 0x{valid:X8}: {r.Outcome(Describe)}"),
            };
            foreach (var h in Quartermaster.Wardrobe.PutOn(S, new Quartermaster.WieldRequest(guid) { Name = piece.Name, Valid = valid, Source = source, WornSeconds = AfterSeconds, Worn = On }, wield, host)) { yield return h; }

            if (!On())
            {
                Warn("wear", $"{piece.Name} is not worn after the Wield (attempt {attempt + 1}, {wield.Outcome(Describe)})", guid, mark);
            }
        }

        if (Verify(On(), $"wear: {piece.Name} ({wcid}{(named != 0 ? $", the named copy 0x{named:X8}" : string.Empty)}) is not worn", guid))
        {
            WornCount++;
        }
    }

    protected List<PathwardenWear.WornPiece> WornNow() => PathwardenWear.WornOf(S.State);

    protected bool WornWcid(uint wcid) => HeldOf(wcid).Any(g => S.State.Self.Inventory.TryGetEquipped(g, out var e) && e.Location != 0);

    /// <summary>True when the copy <paramref name="guid"/> is worn (an equipped entry at a location), the "already" of a named wear.</summary>
    /// <param name="guid">The copy.</param>
    protected bool WornGuid(uint guid) => S.State.Self.Inventory.TryGetEquipped(guid, out var e) && e.Location != 0;

    protected bool IsCreature(uint guid) => S.State.Objects.TryGet(guid, out var o) && (o.ItemType & CreatureItemType) != 0;

    protected bool Alive(uint guid) =>
        guid != 0 && S.State.Objects.TryGet(guid, out var o) && o.Health is not <= 0f && o.Motion is not { Forward: WorldObjectTable.DeadMotionLowWord };

    protected string NameOf(uint guid) => S.State.Objects.TryGet(guid, out var o) ? o.Name ?? "?" : "?";

    protected uint WcidOf(uint guid) => S.State.Objects.TryGet(guid, out var o) ? o.Weenie.WeenieClassId : 0;

    protected string HealthOf(uint guid) => S.State.Objects.TryGet(guid, out var o) && o.Health is { } f ? f.ToString("0.00", CultureInfo.InvariantCulture) : "?";

    protected string Mana() => S.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var cur, out var max) ? $"{cur}/{max}" : "?";

    /// <summary>
    /// The metres from her to <paramref name="guid"/> in her landblock, or <see cref="double.MaxValue"/>. M6 16 E2b (the one world picture): a creature is measured where the session's <see cref="IGameSessionView.Live"/> says
    /// it stands (the body the client draws when it draws one and the body can be trusted, else the server's last report), so the kill's range test agrees with the pick of its attacker (<see cref="NearestAttacker"/>); an
    /// object that is no creature (a corpse, a door, an item on the floor) stands where the server put it, and a session that draws no bodies answers from the report, as before.
    /// </summary>
    protected double Distance(uint guid) =>
        S.State.Self.Position is { } here && S.State.Objects.TryGet(guid, out var o) && S.Live.PlaceOf(o) is { } p && p.CellId >> 16 == here.CellId >> 16 ? Vector3.Distance(p.Origin, here.Origin) : double.MaxValue;

    /// <summary>The world object (not in a container) of <paramref name="wcid"/> nearest <paramref name="at"/> in <paramref name="cell"/>'s landblock within <paramref name="metres"/>, or 0 (the stations' one lookup, <see cref="StationItems.WorldObjectNear"/>).</summary>
    protected uint WorldObjectNear(uint wcid, uint cell, Vector3 at, double metres) => StationItems.WorldObjectNear(S.State, wcid, cell, at, metres);

    protected uint NearestOfWcid(uint wcid) =>
        S.State.Self.Position is { } here ? WorldObjectNear(wcid, here.CellId, here.Origin, double.MaxValue - 1) : 0;

    protected uint NearestFloor(uint wcid) => NearestOfWcid(wcid);

    // A required guard can be left behind by travel combat. Only reopen a
    // range deferral at the objective. Never clear an immunity or timeout.
    protected bool ReadyRequiredTarget(uint guid)
    {
        if (_left.TryGetValue(guid, out var left) && left.ForRange)
        {
            _left.Remove(guid);
            Log($"kill: reconsider required guard 0x{guid:X8} at the objective ({left.Why})");
        }
        return !PassedBy(guid) && !_shots.IsDropped(guid, S.Clock.Now, Distance(guid));
    }

    protected uint NearestLiving(uint wcid, uint cell, Vector3 near, bool includeDeferred = false)
    {
        var live = S.Live;
        uint best = 0;
        var bestDistance = double.MaxValue;
        foreach (var o in S.State.Objects.All)
        {
            if (o.Weenie.WeenieClassId != wcid || live.PlaceOf(o) is not { } p || p.CellId >> 16 != cell >> 16 || !Alive(o.Guid) || (!includeDeferred && SetAside(o.Guid)))
            {
                continue;
            }

            var d = Vector3.Distance(p.Origin, near);
            if (d <= SearchMetres && d < bestDistance)
            {
                (best, bestDistance) = (o.Guid, d);
            }
        }

        return best;
    }

    protected uint InContainer(uint wcid, uint container)
    {
        foreach (var o in S.State.Objects.All)
        {
            if (o.Weenie.WeenieClassId == wcid && o.ContainerId == container)
            {
                return o.Guid;
            }
        }

        return 0;
    }

    protected string Contents(uint container)
    {
        var names = S.State.Objects.All.Where(o => o.ContainerId == container).Select(o => $"{o.Name} ({o.Weenie.WeenieClassId})").ToList();
        return names.Count == 0 ? "nothing the client has seen" : string.Join(", ", names);
    }

    /// <summary>True when the step's reply (when it names one) is in a chat line since <paramref name="mark"/>; true for a step with no reply (M6 5 Q1: <see cref="QuestReads.Replied"/>).</summary>
    protected bool Replied(QuestExpect expect, long mark) => QuestReads.Replied(S.State.Chat, mark, expect.Reply);

    /// <summary>What the server said since <paramref name="mark"/>: every chat line, as <c>; said: ...</c> (M6 5 Q1: <see cref="QuestReads.Said"/>).</summary>
    protected string Said(long mark) => QuestReads.Said(S.State.Chat, mark);

    protected bool Verify(bool ok, string what, uint guid = 0, long mark = -1)
    {
        if (!ok)
        {
            Warn(Stage, what, guid, mark);
        }

        return Check(ok, what);
    }

    /// <inheritdoc />
    protected override void RoomRecovery() => Recoveries++;

    /// <inheritdoc />
    protected override void RoomProblem(string what, uint guid, long mark) => Warn(Stage, what, guid, mark);

    protected void Warn(string step, string what, uint guid = 0, long mark = -1) =>
        Context.Log.Warn("station", $"[live {Name} t={S.Clock.Now:0.0}] PROBLEM step={step}: {what}; {ItemState(guid)}; cell 0x{S.State.Self.Position?.CellId ?? 0:X8}{(mark < 0 ? string.Empty : Said(mark))}");

    protected string ItemState(uint guid) =>
        guid == 0 ? "item=none"
        : !S.State.Objects.TryGet(guid, out var o) ? $"item=0x{guid:X8} not in the object table"
        : string.Create(CultureInfo.InvariantCulture, $"item=0x{guid:X8} wcid={o.Weenie.WeenieClassId} name={o.Name} container=0x{o.ContainerId ?? 0:X8} health={HealthOf(guid)} distance={Distance(guid):0.0}");
}
