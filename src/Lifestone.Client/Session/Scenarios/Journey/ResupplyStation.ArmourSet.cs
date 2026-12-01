using Lifestone.Client.Session.Contracts;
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

    private IEnumerable<ActionHandle?> ArmourSetPass(SelfEquipJudge judge)
    {
        if (_options.Kit is not null)
        {
            yield break;
        }

        var skills = new QualitiesSkills(S.State.Self.Qualities);
        var worn = SelfEquipJudge.Worn(S.State);
        var context = judge.Context(skills, worn);
        var view = ArmourStore.View(S.State, context.SpellName, out var unread, fillers: true);
        var q = S.State.Self.Qualities;
        var ceiling = ArmourSetRule.LoreCeiling(q, S.XpTable, StandingLore.OwnOf(q, S.State.Self.Spellbook.Knows, out _), out var ceilingWhy);
        var plan = ArmourSetRule.Plan(view, worn, context, judge.Wear ?? WearTerms.Default, ceiling);
        var memory = ArmourSetMemory.For(S.State);
        memory.Plan = plan;
        ArmourSet = plan.Token;
        Log(Text($"{plan}{(unread == 0 ? string.Empty : $"; {unread} unworn armour piece(s) in her packs not appraised yet, not counted")}; the most Arcane Lore she can reach: {(ceiling is null ? "TODO(m6-armour-lore-ceiling): not read: " : string.Empty)}{ceilingWhy}{VillaUnread()}"));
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
}
