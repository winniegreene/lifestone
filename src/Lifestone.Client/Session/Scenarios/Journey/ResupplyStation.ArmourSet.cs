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
    /// The outfit search for <paramref name="ground"/> (docs/rating.md, "The outfit search"): the profiles' terms, the game-thread part, then the exact scores as one job on the thinking thread, waited for up to
    /// <see cref="OutfitSearch.WaitSeconds"/>. Past the wait she keeps what she wears (<see cref="OutfitSearch.LateTodo"/>); a job that throws is named and does the same. No retry. Sets <see cref="_outfit"/>.
    /// </summary>
    private IEnumerable<ActionHandle?> OutfitPlanPass(HuntingGround ground, SelfEquipJudge judge, bool report)
    {
        _outfit = null;
        GearKeepMemory.For(S.State).Weighed.UnionWith(ArmourStore.ViewAll(S.State, out _).Select(p => p.Guid)); // this visit's search has its turn at them, finished or not: the sale holds an unweighed piece for one search at most (GearKeepMemory.Unweighed)
        var desk = OutfitScoreDesk.For(S.State);
        if (desk.SearchTerms(ground) is not { } nowTerms)
        {
            Log(Text($"outfit: the outfit score's terms for {ground.Key} are not at hand yet (the rating's tables, or the ground's reference pack, are being made): the set rule plans this visit"));
            yield break;
        }

        var q = S.State.Self.Qualities;
        var skills = new QualitiesSkills(q);
        var worn = SelfEquipJudge.Worn(S.State);
        _wornAtOutfit = [.. worn.Select(w => w.Guid)];
        var standing = StandingLore.OwnOf(q, S.State.Self.Spellbook.Knows, out _);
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
        var job = OutfitSearch.Prepare(owned, worn, judge.Context(skills, worn), judge.Wear ?? WearTerms.Default, profiles, S.Clock.Time, desk.ArmourMode);
        Log(Text($"outfit: {profiles.Count} profile(s) ({string.Join(", ", profiles.Select(p => p.Name + " " + p.Ground))}){(notReady.Count == 0 ? string.Empty : $"; next ground(s) {string.Join(", ", notReady)} not ready (their reference pack is being made)")}; {owned.Count} piece(s) owned{(unread == 0 ? string.Empty : $", {unread} unread in her packs not counted")}; reach lore: {reachWhy}{(allAround ? $"; {ground.Key} has no map, so now is the all-around outfit: {nowTerms.Ground}, survival on each and the geometric mean of the rates (--outfit-outdoor={desk.OutdoorMode.ToString().ToLowerInvariant()})" : string.Empty)}; the exact scores go to the thinking thread"));
        var task = desk.Think(job);
        if (task is null)
        {
            job.RunExact();
        }
        else
        {
            OutfitThinking = true;
            foreach (var h in Until(() => task.IsCompleted, OutfitSearch.WaitSeconds)) { yield return h; }

            OutfitThinking = false;
        }

        if (task is { IsCompleted: false } || task is { IsFaulted: true })
        {
            var why = task.IsFaulted ? Text($"TODO(outfit-search-failed): the exact scores' job threw {task.Exception?.GetBaseException().GetType().Name}: {task.Exception?.GetBaseException().Message}; she keeps what she wears this visit (no retry)") : OutfitSearch.LateTodo;
            Log("WARNING: outfit: " + why);
            _outfit = new OutfitSearchResult(new ArmourSetPlan(ArmourSetKind.Keep, [], [], 0, why) { Ground = ground.Name }, job.Runs, [why]) { Made = false };
            yield break;
        }

        _outfit = job.Finish(report);
        OutfitField.For(S.State).Clear(); // a plan over everything she owns: a looted piece's field re-check is spent (docs/session.md section 65, "The re-check in the field")
        foreach (var line in _outfit.Lines)
        {
            Log(line);
        }

        KeepPass(_outfit, owned, worn, judge.Context(skills, worn), allAround ? desk.OutdoorMode : GearJudgeMode.On);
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

        var plan = GearKeep.Build(outfit, owned, worn, context, HeldBack, memory.Jobs?.Invoke(), mode == GearJudgeMode.Report);
        if (plan is null)
        {
            Log(memory.Plan is null
                ? "gear-keep: no keep this visit: the outfit search did not finish; the bank, the villa and the sale keep gear as before until a visit makes one"
                : "gear-keep: no new keep this visit: the outfit search did not finish; the last visit's keep stands");
            return;
        }

        memory.Plan = plan;
        foreach (var line in plan.Lines)
        {
            Log(line);
        }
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
        var ceiling = ArmourSetRule.LoreCeiling(q, S.XpTable, StandingLore.OwnOf(q, S.State.Self.Spellbook.Knows, out _), out var ceilingWhy);
        var plan = ArmourSetRule.Plan(view, worn, context, judge.Wear ?? WearTerms.Default, ceiling);
        memory.Plan = plan;
        ArmourSet = plan.Token;
        Log(Text($"{plan}{(unread == 0 ? string.Empty : $"; {unread} unworn armour piece(s) in her packs not appraised yet, not counted")}; the most Arcane Lore she can reach: {(ceiling is null ? "TODO(m6-armour-lore-ceiling): not read: " : string.Empty)}{ceilingWhy}{VillaUnread()}"));
        if (OutfitSearchModeOn(ground) == GearJudgeMode.Report)
        {
            foreach (var h in OutfitPlanPass(ground, judge, report: true)) { yield return h; }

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
