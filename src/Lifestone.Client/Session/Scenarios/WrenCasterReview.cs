using System.Collections.Immutable;
using System.Text.Json;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>Wren sees the actual spare and bags. Only Qwinnie can judge it against her equipment.</summary>
internal sealed record WrenCasterReview(Guid Review, Guid Ticket, uint Wcid, IdentifyResponseMsg Face,
    int Skill, int Green, int Opal, double Survival, uint[] Alternatives)
{
    internal const string Proposal = "caster-preview", Approval = "caster-approval";

    internal static WrenCasterReview Create(WrenFollowups.Casting casting, WrenCasters.Candidate candidate,
        Appraisal face, int skill, IEnumerable<WrenStorage.Bag> available, uint[] alternatives)
    {
        // Start at slot two, conditional on a successful imbue. Use the same optimum and
        // cumulative risk budget as Follow. Never count hoped-for salvage or a future skill buff.
        var plan = WrenFollowups.Choose(available, skill, candidate.Work, 1, 1, null,
            WrenGreen.Bonus(face, CasterFold.None), WrenFollowups.ManaBonus(face), casting);
        var message = new IdentifyResponseMsg(face.Guid, face.Flags, face.Success, face.Ints.ToImmutableDictionary(),
            face.Int64s.ToImmutableDictionary(), face.Bools.ToImmutableDictionary(), face.Floats.ToImmutableDictionary(),
            face.Strings.ToImmutableDictionary(), face.DataIds.ToImmutableDictionary(), face.SpellBook,
            face.Armor, face.Creature, face.Weapon, face.Hook, face.ArmorEnchantments, face.WeaponEnchantments,
            face.ResistEnchantments, face.ArmorLevels);
        return new(casting.Review, Guid.NewGuid(), candidate.Wcid, message, skill, plan?.Primary ?? 0,
            plan == null ? 0 : plan.Count - plan.Primary, plan?.Survival ?? 1, alternatives);
    }

    internal static WrenCasterReview? Read(Guid review, uint item)
    {
        if (review == Guid.Empty || WrenOffice.Read(Proposal) is not { Length: > 0 } json) return null;
        try
        {
            var p = JsonSerializer.Deserialize<WrenCasterReview>(json);
            return p?.Review == review && p.Ticket != Guid.Empty && p.Face?.Guid == item &&
                p.Face.IntProperties != null && p.Face.FloatProperties != null && p.Face.DataIdProperties != null &&
                p.Alternatives != null && p.Green is >= 0 and < WrenFollowups.Limit && p.Opal is 0 or 1 &&
                p.Green + p.Opal < WrenFollowups.Limit && p.Survival is >= WrenFollowups.SurvivalFloor and <= 1 ? p : null;
        }
        catch (JsonException) { return null; }
    }

    internal Appraisal Project(uint element)
    {
        var ints = Face.IntProperties.SetItem(179, WarFactor.RendingBit(element)).SetItem(171, 1 + Green + Opal);
        var floats = Face.FloatProperties;
        if (Green > 0) floats = floats.SetItem(AppraisalIds.ElementalDamageMod,
            floats.GetValueOrDefault(AppraisalIds.ElementalDamageMod, 1.0) + Green / 100.0);
        if (Opal > 0) floats = floats.SetItem(SelfEquipJudge.ManaConversionModFloat,
            floats.GetValueOrDefault(SelfEquipJudge.ManaConversionModFloat) + Opal / 100.0);
        return new(Face with { IntProperties = ints, FloatProperties = floats }, 0, 0);
    }

    internal bool Approve(GameState state, WrenCasters.Candidate spare, HuntingGround? ground, out string reason)
    {
        reason = "spare or usable backup unavailable";
        var face = new Appraisal(Face, 0, 0);
        var element = spare.Element;
        if (Face.Guid != spare.Id || Wcid != spare.Wcid || face.Workmanship != spare.Work ||
            !WrenCasters.Matches(spare, element, face) || !WrenCasters.Untouched(face) ||
            !WrenCasters.HasUsable(state, spare.Id, element)) return false;
        if (!WrenCasters.HasUsable(state, spare.Id, element, requireRend: true))
        {
            reason = "first usable rend for this element";
            return true;
        }

        var wardrobe = Wardrobe.For(state);
        ground ??= wardrobe.JobGround;
        reason = "no current ground for the caster comparison";
        if (ground == null) return false;
        var judge = wardrobe.KeepJudges(ground, SaleDesk.For(state).Spells)(element);
        var worn = SelfEquipJudge.Worn(state);
        var skills = new QualitiesSkills(state.Self.Qualities);
        var projected = Project(element);
        var candidate = new GearCandidate(spare.Id, "projected caster", SelfEquipJudge.CasterType,
            SelfEquipJudge.Held, 0, 0, projected);
        // Respect the live wield requirements, held-back items, pins and the current hand.
        if (judge.BestCaster([candidate], worn, skills, out reason)?.Guid != spare.Id) return false;

        // She may be using a different element right now. Require a real swap over the
        // best usable alternative for this element even when it is in a side pack.
        var context = judge.Context(skills, worn);
        var score = GearScore.Caster(spare.Id, candidate.Name, projected, context);
        var ids = new List<uint>();
        GearInventory.Collect(state, ids);
        GearScoreResult? best = null;
        uint incumbent = 0;
        foreach (var id in ids)
        {
            if (id == spare.Id || !state.Objects.TryGet(id, out var obj) ||
                (obj.ItemType & SelfEquipJudge.CasterType) == 0 || judge.HeldBack.IsHeldBack(id, out _) ||
                !state.Appraisals.TryGet(id, out var a) || !a.Success || SelfEquipJudge.WieldUnmet(a, skills) != null) continue;
            var other = GearScore.Caster(id, obj.Name ?? "", a, context);
            if (best == null || GearScore.CasterBeats(other, best)) (best, incumbent) = (other, id);
        }
        var margin = judge.Caster.Weights.SwapMargin;
        reason = FormattableString.Invariant($"projected {score.CasterScore:0.##} vs 0x{incumbent:X8} at {best?.CasterScore:0.##}, swap margin {margin:0.##}");
        return best != null && GearScore.CasterBeats(score, best, margin);
    }
}
