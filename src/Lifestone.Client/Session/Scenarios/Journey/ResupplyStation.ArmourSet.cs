using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The town visit's part of the owner's armour rule (docs/session.md section 65, "The cantrip set"): after the single-piece wear pick, the whole-set search over everything she owns (<see cref="ArmourSetRule"/> over
/// <see cref="ArmourStore"/>'s merged view) with this visit's wear terms. The plan is kept for the trip's later stops (<see cref="ArmourSetMemory"/>): the bot's bank asks its pieces back and the villa's storage trip takes
/// its chest pieces. A set whose pieces are all on her or in her packs is put on here (<see cref="ArmourSetSwap"/>).
/// </summary>
public sealed partial class ResupplyRun
{
    /// <summary>The trip's word on the armour set: the plan's token (<c>n/a</c> on a kit trip), then <c>worn</c> or <c>failed</c> after a swap.</summary>
    public string ArmourSet { get; private set; } = "n/a";

    /// <summary>
    /// A loud note when she owns a house this file knows and a chest of it is unread this session: its armour is not in the view until a storage trip opens it (the villa's armour book does not cross a restart).
    /// </summary>
    private string VillaUnread()
    {
        if (S.State.HouseStatus != HouseOwnership.Owned || S.State.House is not { } owned || VillaFacts.HouseAt(owned.Position.CellId >> 16) is not { } house)
        {
            return string.Empty;
        }

        var unread = house.Chests.Count(ch => !VillaChestMemory.For(S.State).Read(ch.Guid));
        return unread == 0 ? string.Empty : Text($"; WARNING: TODO(m6-armour-villa-unread): {unread} of the villa's {house.Chests.Count} chests are unread this session, so their armour is not counted until a storage trip opens them");
    }

    /// <summary>
    /// The outfit score's readiness for the visit's wear judges (<c>--outfit-score</c>): the work its terms still owe for <paramref name="ground"/> is begun (and for the next grounds the outfit search plans for), then the visit
    /// waits for them up to <see cref="OutfitScoreDesk.WaitSeconds"/>. Past the wait the judges of before decide, each judgment naming why (<see cref="Mage.GearContext.OutfitAbsent"/>), and one line names the ground and the wait.
    /// No retry. Nothing with the option off.
    /// </summary>
    private IEnumerable<ActionHandle?> OutfitScoreReady(HuntingGround ground, string where)
    {
        var desk = OutfitScoreDesk.For(S.State);
        if (desk.Mode == GearJudgeMode.Off)
        {
            yield break;
        }

        if (desk.SearchMode != GearJudgeMode.Off)
        {
            foreach (var next in desk.NextGrounds?.Invoke(ground) ?? [])
            {
                desk.Settle(next);
            }
        }

        if (desk.Settle(ground))
        {
            yield break;
        }

        var from = S.Clock.Now;
        foreach (var h in Until(() => desk.Settle(ground), OutfitScoreDesk.WaitSeconds)) { yield return h; }

        Log(desk.Settle(ground)
            ? Text($"outfit: the outfit score's terms for {ground.Key} were ready after {S.Clock.Now - from:0.0} s of the visit's wait ({where})")
            : Text($"WARNING: outfit: {OutfitScoreDesk.LateTodo}: {ground.Key} after {OutfitScoreDesk.WaitSeconds:0} s ({where}); the wear judges of before decide this visit"));
    }

    /// <summary>This visit's outfit search (<c>--outfit-search</c>), or null: off, or its terms not at hand yet (the set rule decides then).</summary>
    private OutfitSearchResult? _outfit;

    /// <summary>The outfit search's plan of this run for a log line: its token and the pieces it names, or why there is none.</summary>
    public string OutfitPlanned => _outfit is not { } o
        ? "no plan of the outfit search (off, or its terms not at hand: the set rule's judges decided)"
        : Text($"{o.Plan.Token}{(o.Made ? string.Empty : " (not made)")}: [{string.Join(", ", o.Plan.Pieces.Concat(o.Plan.Jewellery).Select(p => Text($"'{p.Piece.Name}' 0x{p.Guid:X8}")))}]");

    /// <summary>True when this run's outfit search plan names the piece of <paramref name="guid"/> (<see cref="OutfitSearchResult.Names"/>).</summary>
    /// <param name="guid">A piece she holds.</param>
    public bool OutfitNames(uint guid) =>
        _outfit is { } o && S.State.Objects.TryGet(guid, out var item) && item is not null && o.Names(SelfEquipJudge.CandidateOf(S.State, item));

    /// <summary>The guids she wore when the outfit search planned: the pieces it put on are counted against them.</summary>
    private HashSet<uint> _wornAtOutfit = [];

    /// <summary>True while the outfit search's exact scores are on the thinking thread and the run waits for them: nothing has been worn for its plan yet, so a field re-check may be cut here and run again.</summary>
    public bool OutfitThinking { get; private set; }

    /// <summary>The outfit search's mode for this session: off unless <c>--outfit-score</c> is on or in report.</summary>
    private GearJudgeMode OutfitSearchMode => _options.Kit is null ? OutfitScoreDesk.For(S.State).SearchMode : GearJudgeMode.Off;

    /// <summary>The outfit search's mode on <paramref name="ground"/>: on an outdoor ground whose outfit is the all-around one, no higher than <c>--outfit-outdoor</c>'s.</summary>
    private GearJudgeMode OutfitSearchModeOn(HuntingGround ground)
    {
        var desk = OutfitScoreDesk.For(S.State);
        return desk.AllAroundFor(ground) ? (GearJudgeMode)Math.Min((int)OutfitSearchMode, (int)desk.OutdoorMode) : OutfitSearchMode;
    }

    /// <summary>
    /// The outfit search for <paramref name="ground"/> (docs/rating.md, "The outfit search"): begun (<see cref="OutfitBegin"/>), then waited for at once (<see cref="OutfitAwait"/>) at <paramref name="where"/>. Sets
    /// <see cref="_outfit"/>.
    /// </summary>
    private IEnumerable<ActionHandle?> OutfitPlanPass(HuntingGround ground, SelfEquipJudge judge, bool report, string where)
    {
        foreach (var h in LinesUpForOutfit(where)) { yield return h; }

        if (OutfitBegin(ground, judge, report) is not { } started)
        {
            yield break;
        }

        foreach (var h in OutfitAwait(started, where)) { yield return h; }
    }

    /// <summary>True once this run has made her own pass for the outfit's sheet: the one recovery of lines found down (<see cref="LinesUpForOutfit"/>).</summary>
    private bool _outfitPassTried;

    /// <summary>The pieces the last outfit search of this run had: its answer stands until she owns a piece it did not have (<see cref="OutfitStands"/>).</summary>
    private HashSet<uint>? _outfitPool;

    /// <summary>
    /// Why her outfit cannot be judged on the sheet she hunts with now: the lines of her own pass that are down, by name, or that they cannot be read (no pass of this session has read them yet, as after a login). Null when
    /// every line is up, or the run has no owner of her pass.
    /// </summary>
    private string? OutfitLinesDown(IGameSessionView? session = null) => Context.Facts.BotStopOwner?.ReadOwnLines(session ?? S) switch
    {
        { Unread: true } => "her lines cannot be read",
        { Down.Count: > 0 } read => "down: " + string.Join(", ", read.Down),
        _ => null,
    };

    /// <summary>
    /// Her buffs up before her outfit is judged (docs/rating.md, "The outfit search", "Her buffs up"): the search reads her sheet as it stands, so with a line of her own pass down it would pick, and the keep would sell, for a
    /// sheet she does not hunt with. Check before: her lines read. With one down, or the lines not readable yet, her whole pass here, once a run. Check after: the lines read again; one still down or unread, and
    /// <see cref="OutfitBegin"/> judges nothing.
    /// </summary>
    private IEnumerable<ActionHandle?> LinesUpForOutfit(string where)
    {
        if (_outfitPassTried || Context.Facts.BotStopOwner is not { } owner)
        {
            yield break;
        }

        var read = owner.ReadOwnLines(S);
        if (!read.Unread && read.Down.Count == 0)
        {
            yield break;
        }

        _outfitPassTried = true;
        Log(Text($"outfit: her buffs before the outfit is judged ({where}): check before: {(read.Unread ? "her lines cannot be read yet (no pass of this session has read them)" : Text($"{read.Up.Count} of her {read.Hers} line(s) are up; down: {string.Join(", ", read.Down)}"))}: her own pass first, so the outfit is judged on the sheet she hunts with"));
        ArmourSetMemory.For(S.State).Say(AutopilotPlain.BuffsBeforeOutfit(read.Unread ? null : read.Down.Count));
        if (owner.OwnPassBeforeOutfit(S) is { } run)
        {
            var started = S.Clock.Now;
            var status = run.Step(S, S.Clock.Now);
            while (status == ScenarioStatus.Running && S.Clock.Now - started < owner.LimitSeconds)
            {
                yield return null;
                status = run.Step(S, S.Clock.Now);
            }

            var fields = run.VerdictFields();
            (run as IDisposable)?.Dispose();
            Log(status == ScenarioStatus.Running
                ? Text($"WARNING: outfit: her own pass before the outfit is judged did not end within {owner.LimitSeconds:0} s ({fields}): it is cut here")
                : Text($"outfit: her own pass before the outfit is judged ended {status} ok={(run.Ok ? "yes" : "no")}: {fields}"));
        }

        var after = owner.ReadOwnLines(S);
        Log(Text($"outfit: her buffs before the outfit is judged: check after: {(after.Unread ? "her lines could not be read" : Text($"{after.Up.Count} of her {after.Hers} line(s) are up; down: {(after.Down.Count == 0 ? "none" : string.Join(", ", after.Down))}"))}"));
    }

    /// <summary>
    /// True while this run's outfit answer stands: one was made and she owns no piece its search did not have. A visit's armour math is run once; a piece gained since (a floor buy, a piece back from the bot under its own id) is
    /// named, and the math runs again for it.
    /// </summary>
    private bool OutfitStands(out string why)
    {
        if (_outfit is null || _outfitPool is not { } pool)
        {
            why = "no outfit has been planned on this run";
            return false;
        }

        var gained = ArmourStore.ViewAll(S.State, out _).Where(p => p.Place != ArmourPlace.Koji && !pool.Contains(p.Guid)).ToList(); // a piece she left with the bot is listed under his number, and is no gain
        why = gained.Count == 0
            ? "she owns no piece the visit's outfit search did not have"
            : Text($"{gained.Count} piece(s) gained since the visit's outfit search ({string.Join(", ", gained.Take(6).Select(p => $"'{p.Piece.Name}' 0x{p.Guid:X8}"))}{(gained.Count > 6 ? ", ..." : string.Empty)})");
        return gained.Count == 0;
    }

    /// <summary>An outfit search begun and not yet waited for: what <see cref="OutfitAwait"/> reads, and when it began on the visit's clock (seconds).</summary>
    private sealed record OutfitStarted(HuntingGround Ground, OutfitSearchStart Search, Task<OutfitSearchResult> Task, IReadOnlyList<OwnedArmour> Owned, IReadOnlyList<WornPiece> Worn, GearContext Context, bool AllAround, double At);

    /// <summary>
    /// The outfit search's first half, on the game thread: the profiles' terms and her state frozen, then the search and its exact scores handed to the thinking thread as one job (run here when there is no thinking thread). Null,
    /// logged, when the terms are not at hand. <see cref="_outfit"/> is cleared: the visit has no plan until <see cref="OutfitAwait"/>.
    /// </summary>
    private OutfitStarted? OutfitBegin(HuntingGround ground, SelfEquipJudge judge, bool report)
    {
        if (OutfitLinesDown() is { } down)
        {
            Log(Text($"outfit: not judged now: her own buffs are not all up ({down}){(_outfitPassTried ? " after her pass" : string.Empty)}: the outfit and the gear keep are judged only on the sheet she hunts with; {(_outfit is null ? "this visit has no answer, so the last keep stands and the sale holds what no search has weighed" : "this visit's earlier answer stands")}"));
            return null;
        }

        _outfit = null;
        _outfitPool = null;
        var desk = OutfitScoreDesk.For(S.State);
        if (desk.SearchTerms(ground) is not { } nowTerms)
        {
            Log(Text($"outfit: the outfit score's terms for {ground.Key} are not at hand yet (the rating's tables, or the ground's reference pack, are being made): the set rule plans this visit"));
            return null;
        }

        var q = S.State.Self.Qualities;
        var skills = new QualitiesSkills(q);
        var worn = SelfEquipJudge.Worn(S.State);
        if (worn.Any(w => (w.ItemType & SelfEquipJudge.CasterType) == 0 && w.Appraisal is not { IsNotFound: false }))
        {
            Log("outfit: waiting for worn gear appraisals before planning a swap or sale");
            return null;
        }

        _wornAtOutfit = [.. worn.Select(w => w.Guid)];
        var standing = StandingLore.OwnOf(q, S.State.Self.Spellbook.Spells.Keys, out _);
        var ceiling = ArmourSetRule.LoreCeiling(q, S.XpTable, standing, out _);
        var reach = OutfitSearch.ReachLore(q, S.XpTable, standing, ceiling, out var reachWhy);
        var allAround = desk.AllAroundFor(ground);
        var nowName = allAround ? Text($"hunting outdoors at {ground.Name}") : ground.Name; // the player's sentences: an outdoor ground's outfit is the all-around one (docs/rating.md, "Outdoors: the all-around outfit")
        var profiles = new List<OutfitProfile> { new("now", ground.Key, nowName, nowTerms, null) };
        var notReady = new List<string>();
        var nexts = desk.NextGrounds?.Invoke(ground) ?? [];
        for (var i = 0; i < nexts.Count; i++)
        {
            if (desk.SearchTerms(nexts[i]) is { } next)
            {
                profiles.Add(new OutfitProfile(Text($"next {i + 1}"), nexts[i].Key, nexts[i].Name, next, null));
            }
            else
            {
                notReady.Add(nexts[i].Key);
            }
        }

        if (reach is { } lore && lore > (skills.Current(MageTemplate.ArcaneLore) ?? 0))
        {
            profiles.Add(new OutfitProfile("reach", ground.Key, nowName, nowTerms, lore));
        }

        var owned = ArmourStore.ViewAll(S.State, out var unread);
        var context = judge.Context(skills, worn);
        var search = OutfitSearch.Begin(owned, worn, context, judge.Wear ?? WearTerms.Default, profiles, desk.Freeze(owned.Select(p => p.Guid)), S.Clock.Time, desk.ArmourMode, OutfitWeighing.For(S.State));
        Log(Text($"outfit: {profiles.Count} profile(s) ({string.Join(", ", profiles.Select(p => p.Name + " " + p.Ground))}){(notReady.Count == 0 ? string.Empty : $"; next ground(s) {string.Join(", ", notReady)} not ready (their reference pack is being made)")}; {owned.Count} piece(s) owned{(unread == 0 ? string.Empty : $", {unread} unread in her packs not counted")}; reach lore: {reachWhy}{(allAround ? $"; {ground.Key} has no map, so now is the all-around outfit: {nowTerms.Ground}, survival on each and the geometric mean of the rates (--outfit-outdoor={desk.OutdoorMode.ToString().ToLowerInvariant()})" : string.Empty)}; the search goes to the thinking thread ({search.BeginMilliseconds:0.#} ms here to freeze her state)"));
        var task = desk.Plan(search, report);
        return new OutfitStarted(ground, search, task, owned, worn, context, allAround, S.Clock.Now);
    }

    /// <summary>
    /// The outfit search's second half, at the step that needs its answer (<paramref name="where"/>): the job waited for up to <see cref="OutfitSearch.WaitSeconds"/>, counted from this wait. Past the wait she keeps what she wears
    /// (<see cref="OutfitSearch.LateTodo"/>); a job that throws is named and does the same. No retry. The overlap is logged: how long the visit went on after the job began, whether the job was done by then, its own time on the
    /// thinking thread and the wait here, in ms. A piece she came to own, or no longer owns, after the snapshot is named: the plan stands as made, with no rerun. Sets <see cref="_outfit"/>.
    /// </summary>
    private IEnumerable<ActionHandle?> OutfitAwait(OutfitStarted started, string where)
    {
        var task = started.Task;
        var from = S.Clock.Now;
        var doneOnArrival = task.IsCompleted;
        if (!doneOnArrival)
        {
            OutfitThinking = true;
            foreach (var h in Until(() => task.IsCompleted, OutfitSearch.WaitSeconds)) { yield return h; }

            OutfitThinking = false;
        }

        var job = task.IsCompletedSuccessfully ? started.Search.Job : null;
        var ran = job is null ? "not finished" : Text($"{job.PrepareMilliseconds + job.ExactMilliseconds:0} ms");
        OutfitWaitMilliseconds = (S.Clock.Now - from) * 1000;
        Log(Text($"outfit: overlap at {where}: the job began {(from - started.At) * 1000:0} ms before this step and {(doneOnArrival ? "was done when she reached it" : "was still on the thinking thread")}; its run on the thinking thread {ran}; the wait here {OutfitWaitMilliseconds:0} ms (bound {OutfitSearch.WaitSeconds:0} s from this wait)"));
        if (job is null)
        {
            var why = task is { IsFaulted: true } ? Text($"TODO(outfit-search-failed): the search's job threw {task.Exception?.GetBaseException().GetType().Name}: {task.Exception?.GetBaseException().Message}; she keeps what she wears this visit (no retry)") : OutfitSearch.LateTodo;
            Log("WARNING: outfit: " + why);
            _outfit = new OutfitSearchResult(new ArmourSetPlan(ArmourSetKind.Keep, [], [], 0, why) { Ground = started.Ground.Name }, [], [why]) { Made = false };
            yield break;
        }

        _outfit = task.Result; // completed successfully above, including the final pick
        _outfitPool = [.. started.Owned.Select(piece => piece.Guid)];
        GearKeepMemory.For(S.State).RecordSearch(_outfit, _outfitPool, OutfitField.For(S.State));
        foreach (var line in _outfit.Lines)
        {
            Log(line);
        }

        OutfitPiecesSince(started);
        KeepPass(_outfit, started.Owned, started.Worn, started.Context, started.AllAround ? OutfitScoreDesk.For(S.State).OutdoorMode : GearJudgeMode.On);
        if (OutfitSearchModeOn(started.Ground) == GearJudgeMode.On)
        {
            var proposed = _outfit.Plan;
            _outfit = OutfitPayback.Check(_outfit, ArmourBuffLedger.For(S.State), S.Clock.Now, null, Log, out var retry);
            if (retry is { } at && proposed.Kind == ArmourSetKind.Wear && OutfitScoreDesk.For(S.State).FieldMode == GearJudgeMode.On)
            {
                // Re-score from current inventory and buffs before the refresh. A newer find wakes the check earlier.
                var mark = OutfitField.For(S.State);
                var pending = mark.Due.Count != 0;
                foreach (var part in proposed.Pieces.Where(p => p.Place == ArmourPlace.Pack))
                {
                    mark.Mark(part.Guid, part.Piece.Name);
                }

                if (!pending)
                {
                    mark.RecheckAt = at;
                }
            }
        }
    }

    /// <summary>The wait of the last <see cref="OutfitAwait"/> for the job, in ms (0 when the job was done before it).</summary>
    public double OutfitWaitMilliseconds { get; private set; }

    /// <summary>Check after the wait: each piece she owns now that the snapshot did not hold, and each it held that she no longer owns, named; the plan stands as made over the snapshot (no rerun).</summary>
    private void OutfitPiecesSince(OutfitStarted started)
    {
        var then = started.Owned.Select(p => p.Guid).ToHashSet();
        var now = ArmourStore.ViewAll(S.State, out _);
        var nowGuids = now.Select(p => p.Guid).ToHashSet();
        var came = now.Where(p => !then.Contains(p.Guid)).ToList();
        var gone = started.Owned.Where(p => !nowGuids.Contains(p.Guid)).ToList();
        if (came.Count == 0 && gone.Count == 0)
        {
            return;
        }

        Log(Text($"WARNING: outfit: the pieces she owns changed after the search's snapshot{(came.Count == 0 ? string.Empty : "; new: " + Named(came))}{(gone.Count == 0 ? string.Empty : "; gone: " + Named(gone))}: the plan stands as made over the snapshot, with no rerun; the next visit weighs them"));
        static string Named(IEnumerable<OwnedArmour> pieces) => string.Join(", ", pieces.Select(p => Text($"'{p.Piece.Name}' 0x{p.Guid:X8}")));
    }

    /// <summary>
    /// The gear keep of this visit (<c>--gear-keep</c>; docs/rating.md, "The gear keep"), from the outfit search's profiles: kept for the trip's sale, the bot's bank and the villa (<see cref="GearKeepMemory"/>), its lines logged
    /// (with "would" in report). A search that did not finish makes no keep: the visit keeps the last one, said by name.
    /// </summary>
    private void KeepPass(OutfitSearchResult outfit, IReadOnlyList<OwnedArmour> owned, IReadOnlyList<WornPiece> worn, GearContext context, GearJudgeMode cap)
    {
        var mode = _options.Kit is null ? (GearJudgeMode)Math.Min((int)OutfitScoreDesk.For(S.State).KeepMode, (int)cap) : GearJudgeMode.Off;
        if (mode == GearJudgeMode.Off)
        {
            return;
        }

        var memory = GearKeepMemory.For(S.State);
        var pins = Wardrobe.For(S.State);
        var keeps = OrderKeeps.For(S.State);
        var quest = QuestUseHolds.For(S.State).Over(QuestItemWcids);
        string? HeldBack(OwnedArmour p)
        {
            var wcid = p.Place == ArmourPlace.Koji ? BankBook.Shared.Find(p.BankNumber)?.Wcid : S.State.Objects.TryGet(p.Guid, out var o) && o is not null ? o.Weenie.WeenieClassId : null;
            return pins.IsPinned(p.Guid) ? Text($"pin 0x{p.Guid:X8}")
                : wcid is { } w && keeps.ReasonOf(w) is { } keep ? "kept by an order (" + keep + ")"
                : wcid is { } q && quest.Contains(q) ? "a quest uses it"
                : null;
        }

        var plan = GearKeep.Build(outfit, owned, worn, context, HeldBack, memory.Jobs?.Invoke(), mode == GearJudgeMode.Report, SpareTerms(context));
        if (plan is null)
        {
            Log(memory.Plan is null
                ? "gear-keep: no keep this visit: the outfit search did not finish; the bank, the villa and the sale keep gear as before until a visit makes one"
                : "gear-keep: no new keep this visit: the outfit search did not finish; the last visit's keep stands");
            return;
        }

        memory.Plan = plan;
        var ledger = GearDiscardStore.WriteLedger(GearLedger.Json(plan, context.SpellName, S.Clock.Time.GetUtcNow(), BankBook.Shared.Find));
        Log(ledger is null
            ? "gear-keep: the full record of her pieces is not written: this host keeps no log folder"
            : Text($"gear-keep: the full record of the {plan.Pieces.Count} pieces she owns (everything the server said of each, the keep's answer and its fight score) is in {ledger}"));
        var partial = BankBook.Shared.Pieces.Count(b => b.ReadAgain);
        if (partial > 0)
        {
            Log(Text($"gear-keep: {partial} armour piece(s) with the bot were weighed with no protections (her record of them was made before the book kept the whole appraisal): they come back to be read again"));
        }

        foreach (var line in plan.Lines)
        {
            Log(line);
        }
    }

    /// <summary>What the keep's spare rule reads of her now (<c>--gear-spares</c>): the lore she reaches within the horizon, the swap margin and which pieces the store may take. Null with the rule off.</summary>
    private GearSpareTerms? SpareTerms(GearContext context)
    {
        var mode = OutfitScoreDesk.For(S.State).SparesMode;
        if (mode == GearJudgeMode.Off)
        {
            return null;
        }

        var q = S.State.Self.Qualities;
        var standing = StandingLore.OwnOf(q, S.State.Self.Spellbook.Spells.Keys, out _);
        var horizon = GearKeep.HorizonLore(q, S.XpTable, standing, ArmourSetRule.LoreCeiling(q, S.XpTable, standing, out _), out var why);
        return new GearSpareTerms(
            horizon,
            why,
            (context.Wear ?? WearTerms.Default).Weights.SwapMargin,
            p => p.Piece.Appraisal is { } a && CantripRoom.IsUsefulGreatPiece(S.State, p.Guid, a, context.SpellName),
            mode == GearJudgeMode.Report);
    }

    private IEnumerable<ActionHandle?> ArmourSetPass(HuntingGround ground, SelfEquipJudge judge)
    {
        if (_options.Kit is not null)
        {
            yield break;
        }

        var memory = ArmourSetMemory.For(S.State);
        if (OutfitSearchModeOn(ground) == GearJudgeMode.On && _outfit is { } outfit)
        {
            foreach (var h in OutfitActs(ground, outfit, memory)) { yield return h; }

            yield break;
        }

        var skills = new QualitiesSkills(S.State.Self.Qualities);
        var worn = SelfEquipJudge.Worn(S.State);
        var context = judge.Context(skills, worn);
        var view = ArmourStore.View(S.State, context.SpellName, out var unread, fillers: true);
        var q = S.State.Self.Qualities;
        var ceiling = ArmourSetRule.LoreCeiling(q, S.XpTable, StandingLore.OwnOf(q, S.State.Self.Spellbook.Spells.Keys, out _), out var ceilingWhy);
        var plan = ArmourSetRule.Plan(view, worn, context, judge.Wear ?? WearTerms.Default, ceiling);
        memory.Plan = plan;
        ArmourSet = plan.Token;
        Log(Text($"{plan}{(unread == 0 ? string.Empty : $"; {unread} unworn armour piece(s) in her packs not appraised yet, not counted")}; the most Arcane Lore she can reach: {(ceiling is null ? "TODO(m6-armour-lore-ceiling): not read: " : string.Empty)}{ceilingWhy}{VillaUnread()}"));
        if (OutfitSearchModeOn(ground) == GearJudgeMode.Report)
        {
            foreach (var h in OutfitPlanPass(ground, judge, report: true, "the set rule's report")) { yield return h; }

            if (_outfit is { } would)
            {
                Log(Text($"outfit search (report): would plan {would.Plan.Token}: {would.Plan.Why}; the set rule's plan {plan.Token} is acted on"));
            }
        }

        if (plan.Kind != ArmourSetKind.Wear)
        {
            yield break;
        }

        var result = new ArmourSwapResult();
        foreach (var h in ArmourSetSwap.Run(S, plan, Log, Describe, result)) { yield return h; }

        ArmourSet = result.Worn ? "worn" : "failed";
        if (result.Worn)
        {
            EquipWorn += result.Put;
            SelfEquips += result.Put;
            memory.Note(ArmourStoreEventKind.SetWorn, plan.Pieces.Count, plan.Dark.Count);
            memory.Plan = ArmourSetPlan.None;
        }
        else
        {
            _equipRefused.Add(Text($"armour set ({result.Why})"));
            memory.Note(ArmourStoreEventKind.SwapFailed, result.Tried ? 1 : 0);
        }
    }

    /// <summary>
    /// The outfit search's plan acted on (<c>--outfit-search=on</c>): kept for the trip's later stops (the bank asks its pieces back, the villa's trip takes its chest pieces), its armour put on by the set swap when every piece is on
    /// her or in her packs (its jewellery went on by the single-piece pass before). The pieces it put on since it planned are told on the HUD, a ward with its damage, a lore plan with the lore it waits on.
    /// </summary>
    private IEnumerable<ActionHandle?> OutfitActs(HuntingGround ground, OutfitSearchResult outfit, ArmourSetMemory memory)
    {
        var plan = outfit.Plan;
        memory.Plan = plan;
        ArmourSet = "outfit " + plan.Token;
        Log(Text($"outfit search: {plan}"));
        var armourChanges = plan.Pieces.Any(p => !_wornAtOutfit.Contains(p.Guid)) || plan.TakeOff.Count > 0;
        var failed = false;
        if (plan.Kind == ArmourSetKind.Wear && armourChanges)
        {
            var result = new ArmourSwapResult();
            foreach (var h in ArmourSetSwap.Run(S, plan, Log, Describe, result)) { yield return h; }

            ArmourSet = result.Worn ? "outfit worn" : "outfit failed";
            EquipWorn += result.Put;
            SelfEquips += result.Put;
            failed = !result.Worn;
            if (failed)
            {
                _equipRefused.Add(Text($"outfit ({result.Why})"));
                memory.Note(ArmourStoreEventKind.SwapFailed, result.Tried ? 1 : 0);
            }
        }

        var nowWorn = SelfEquipJudge.Worn(S.State).Select(w => w.Guid).ToHashSet();
        var put = plan.Pieces.Concat(plan.Jewellery).Where(p => nowWorn.Contains(p.Guid) && !_wornAtOutfit.Contains(p.Guid)).ToList();
        memory.Note(ArmourStoreEventKind.SetWorn, put.Count);
        foreach (var p in put)
        {
            foreach (var id in p.Piece.Appraisal?.Spells ?? [])
            {
                if (Lifestone.Data.Magic.AceCantripStatMods.Of(id) is { } m && (m.Type & EnchantmentRules.Multiplicative) != 0 && AutopilotPlain.DamageOfWard(m.Key) is { } damage)
                {
                    memory.Say(AutopilotPlain.WardWorn(ground.Name, damage, p.Piece.Name));
                }
            }
        }

        if (plan.Kind == ArmourSetKind.Lore && plan.Dark.Count > 0)
        {
            var piece = plan.Dark.MaxBy(d => d.Piece.Appraisal?.Int(AppraisalIds.ArcaneLore) ?? 0)!;
            memory.Say(AutopilotPlain.KeepsUntilLore(piece.Piece.Name, plan.LoreWanted, new QualitiesSkills(S.State.Self.Qualities).Current(MageTemplate.ArcaneLore) ?? 0));
        }

        if (plan.Kind == ArmourSetKind.Keep || (plan.Kind == ArmourSetKind.Wear && !failed))
        {
            memory.Plan = ArmourSetPlan.None; // a failed swap's plan stays, as the set rule's does, so the bank and the villa hold its pieces
        }
    }
}
