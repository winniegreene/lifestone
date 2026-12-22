using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Session.Scenarios.Journey;

public sealed partial class ResupplyRun
{
    // This run does not step the station, change mode, appraise, buff or touch the town keep
    // while the hunt is running. Only the frozen search crosses to the gear worker.
    private sealed record FieldResult(OutfitSearchResult Outfit, IReadOnlySet<uint>? Releases);

    private sealed record FieldPlan(Task<FieldResult> Job, Func<bool> Current,
        Func<IGameSessionView, double, string?> Unquiet, double Started);

    private FieldPlan? _fieldPlan;

    internal bool PrepareField(IGameSessionView session, Func<IGameSessionView, double, string?> unquiet)
    {
        var state = session.State;
        var desk = OutfitScoreDesk.For(state);
        var ground = Context.Dungeon;
        if (desk.FieldMode != GearJudgeMode.On || desk.Rating is null || (desk.AllAroundFor(ground) && desk.OutdoorMode != GearJudgeMode.On)
            || desk.SearchTerms(ground) is not { } terms)
        {
            return false;
        }

        var worn = SelfEquipJudge.Worn(state);
        if (worn.Any(w => (w.ItemType & SelfEquipJudge.CasterType) == 0 && w.Appraisal is not { IsNotFound: false }))
        {
            return false;
        }

        var owned = Carried();
        var q = state.Self.Qualities;
        var level = q.Level;
        var buffs = q.Enchantments;
        var projection = OutfitBuffs(session);
        var skills = new QualitiesSkills(projection.Qualities);
        var lore = new QualitiesSkills(q).Current(MageTemplate.ArcaneLore);
        var judge = Wardrobe.For(state).JudgeWithTerms(ground, Context.Spells, out _);
        // Anything taken off stays in her pack in the field. Never call into the live sale book on a worker.
        var wear = (judge.Wear ?? WearTerms.Default) with { StaysInPack = static _ => true };
        var context = judge.Context(skills, worn);
        var profiles = new List<OutfitProfile> { new("now", ground.Key, ground.Name, terms, null) };
        var review = FieldSalvageReview(session, owned, worn, context, profiles);
        var search = OutfitSearch.Begin(owned, worn, context, wear, profiles,
            desk.Freeze(owned.Select(p => p.Guid)).WithBuffs(state, projection), session.Clock.Time, desk.ArmourMode, OutfitWeighing.For(state));
        _fieldPlan = new FieldPlan(desk.Plan(search, report: false, result => new FieldResult(result, review?.Invoke(result))), Current, unquiet, session.Clock.Now);
        return true;

        List<OwnedArmour> Carried() => ArmourStore.ViewAll(state, [], new VillaArmourBook(), out _);

        bool Current() => q.Level == level && q.Enchantments == buffs && new QualitiesSkills(q).Current(MageTemplate.ArcaneLore) == lore
            && worn.SequenceEqual(SelfEquipJudge.Worn(state)) && owned.SequenceEqual(Carried());
    }

    // Only the local wear decision is used in the field. The other profiles and the keep
    // are evidence for this hunt's salvage press, never a replacement for the town ledger.
    private Func<OutfitSearchResult, IReadOnlySet<uint>?>? FieldSalvageReview(IGameSessionView session, List<OwnedArmour> owned,
        IReadOnlyList<WornPiece> worn, GearContext context, List<OutfitProfile> profiles)
    {
        var state = session.State;
        var goals = SalvageGoals.For(state);
        var desk = OutfitScoreDesk.For(state);
        if (!goals.Acting || desk.KeepMode != GearJudgeMode.On || _options.Kit is not null
            || !owned.Any(p => p.Place == ArmourPlace.Pack && state.Objects.TryGet(p.Guid, out var item) && item is not null && goals.TakesHeld(state, item))
            || GearKeepMemory.For(state).Jobs?.Invoke() is not { } jobs)
        {
            return null;
        }

        var reach = AddFutureProfiles(session, Context.Dungeon, context.Skills, profiles, out var missing, out _);
        if (reach is null || missing.Count > 0)
        {
            return null;
        }

        // Freeze the callbacks that read the session before handing the keep to the gear worker.
        var holds = owned.ToDictionary(p => p.Guid, GearHolds(state));
        var spares = SpareTerms(session, context);
        if (spares is not null)
        {
            var storable = owned.Where(spares.Storable).Select(p => p.Guid).ToHashSet();
            spares = spares with { Storable = p => storable.Contains(p.Guid) };
        }

        return result =>
        {
            var plan = GearKeep.Build(result, owned, worn, context, p => holds[p.Guid], jobs, report: false, spares);
            return plan?.SalvageReleases(result, reach.Value);
        };
    }

    internal bool FieldReady => _fieldPlan?.Job.IsCompleted == true;

    internal bool FieldCurrent => _fieldPlan?.Current() == true;

    internal IReadOnlySet<uint>? FieldReleases => _fieldPlan?.Job is { IsCompletedSuccessfully: true } job ? job.Result.Releases : null;

    internal double? FieldRefreshAt { get; private set; }

    internal bool FieldInterrupted { get; private set; }

    private IEnumerable<ActionHandle?> WearFieldPlan(FieldPlan field)
    {
        // Never turn a slow or failed search into a wait in the fight's action phase.
        if (!field.Job.IsCompletedSuccessfully)
        {
            Log($"outfit field: no answer, keeping what she wears: {field.Job.Exception?.GetBaseException().Message ?? field.Job.Status.ToString()}");
            yield break;
        }

        _outfit = OutfitPayback.Check(field.Job.Result.Outfit, ArmourBuffLedger.For(S.State), Now, ArmourBanes.FieldMask(Context.Dungeon), Log, out var retryAt);
        FieldRefreshAt = retryAt;
        var plan = _outfit.Plan;
        Log(Text($"outfit field: search overlapped the hunt for {Now - field.Started:0.0} s, no wait at equip: {plan}"));
        if (!_outfit.Made || plan.Kind != ArmourSetKind.Wear)
        {
            yield break;
        }

        _wornAtOutfit = [.. SelfEquipJudge.Worn(S.State).Select(w => w.Guid)];
        if (InCombatMode())
        {
            foreach (var h in EnterPeaceForSwap("the field outfit")) { yield return h; }
        }

        if (InCombatMode() || !field.Current() || field.Unquiet(S, Now) is not null)
        {
            FieldInterrupted = !InCombatMode();
            Log("outfit field: the moment or outfit changed before the first swap, keeping what she wears");
            yield break;
        }

        // Let the checked replacement finish once started, but never begin another under attack.
        var judge = Wardrobe.For(S.State).JudgeWithTerms(Context.Dungeon, Context.Spells, out _).WithOutfitNamed(_outfit.Names);
        foreach (var jewel in plan.Jewellery)
        {
            if (field.Unquiet(S, Now) is not null)
            {
                FieldInterrupted = true;
                yield break;
            }

            if (_wornAtOutfit.Contains(jewel.Guid) || !S.State.Objects.TryGet(jewel.Guid, out var item)
                || S.State.Self.Inventory.Find(jewel.Guid).Kind == InventoryPlaceKind.Equipped)
            {
                continue;
            }

            var candidate = SelfEquipJudge.CandidateOf(S.State, item);
            var worn = SelfEquipJudge.Worn(S.State);
            var choice = judge.Judge(candidate, worn, OutfitSkills());
            if (choice.Kind == SelfEquipKind.Wear)
            {
                foreach (var h in WearChecked(choice)) { yield return h; }
            }
            else if (choice.Kind == SelfEquipKind.Replace)
            {
                foreach (var h in ReplaceChecked(choice, worn, candidate)) { yield return h; }
            }
        }

        if (field.Unquiet(S, Now) is null)
        {
            foreach (var h in OutfitActs(Context.Dungeon, _outfit, ArmourSetMemory.For(S.State))) { yield return h; }
        }
        else
        {
            FieldInterrupted = true;
        }

        EquipLine = Text($"field equip: worn={EquipWorn} replaced={EquipReplaced} refused={_equipRefused.Count}");
    }
}
