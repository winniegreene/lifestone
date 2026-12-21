using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Session.Scenarios.Journey;

public sealed partial class ResupplyRun
{
    // This run does not step the station, change mode, appraise, buff or touch the town keep
    // while the hunt is running. Only the frozen search crosses to the gear worker.
    private sealed record FieldPlan(Task<OutfitSearchResult> Job, Func<bool> Current,
        Func<IGameSessionView, double, string?> Unquiet, double Started);

    private FieldPlan? _fieldPlan;

    internal bool PrepareField(IGameSessionView session, Func<IGameSessionView, double, string?> unquiet)
    {
        var state = session.State;
        var desk = OutfitScoreDesk.For(state);
        var ground = Context.Dungeon;
        if (desk.FieldMode != GearJudgeMode.On || desk.Rating is null || (desk.AllAroundFor(ground) && desk.OutdoorMode != GearJudgeMode.On)
            || OutfitLinesDown(session) is not null || desk.SearchTerms(ground) is not { } terms)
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
        var skills = new QualitiesSkills(q);
        var lore = skills.Current(MageTemplate.ArcaneLore);
        var judge = Wardrobe.For(state).JudgeWithTerms(ground, Context.Spells, out _);
        // Anything taken off stays in her pack in the field. Never call into the live sale book on a worker.
        var wear = (judge.Wear ?? WearTerms.Default) with { StaysInPack = static _ => true };
        var search = OutfitSearch.Begin(owned, worn, judge.Context(skills, worn), wear,
            [new OutfitProfile("now", ground.Key, ground.Name, terms, null)],
            desk.Freeze(owned.Select(p => p.Guid)), session.Clock.Time, desk.ArmourMode, OutfitWeighing.For(state));
        _fieldPlan = new FieldPlan(desk.Plan(search, report: false), Current, unquiet, session.Clock.Now);
        return true;

        List<OwnedArmour> Carried() => ArmourStore.ViewAll(state, [], new VillaArmourBook(), out _);

        bool Current() => q.Level == level && q.Enchantments == buffs && skills.Current(MageTemplate.ArcaneLore) == lore
            && OutfitLinesDown(session) is null && worn.SequenceEqual(SelfEquipJudge.Worn(state)) && owned.SequenceEqual(Carried());
    }

    internal bool FieldReady => _fieldPlan?.Job.IsCompleted == true;

    internal bool FieldCurrent => _fieldPlan?.Current() == true;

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

        _outfit = OutfitPayback.Check(field.Job.Result, ArmourBuffLedger.For(S.State), Now, ArmourBanes.FieldMask(Context.Dungeon), Log, out var retryAt);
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
        var skills = new QualitiesSkills(S.State.Self.Qualities);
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
            var choice = judge.Judge(candidate, worn, skills);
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
