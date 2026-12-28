using System.Globalization;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// The caster of a role that casts only on itself, with its weapon put away for it (docs/hazzard.md, "What his hands hold"). The gear floor, the start's audit, the sale, the field's make-room rule and the caster swap all ask it here.
/// </summary>
internal static class RoleCaster
{
    /// <summary>True for a role whose caster is judged by this rule: it swings, so the caster goes in its hand only for its own lines.</summary>
    internal static bool Rules(GameState state) => state.Policy.Role.Attack == RoleAttack.Swing;

    /// <summary>
    /// True when the role can cast with <paramref name="item"/>: it is in the hand, it may be wielded, or it is not read yet. A skill its spells ask leaves only those spells off (<see cref="SelfEquipJudge.ActivationUnmet"/>).
    /// </summary>
    internal static bool Counts(GameState state, WorldObject item, out bool unread)
    {
        unread = false;
        if ((item.ItemType & SelfEquipJudge.CasterType) == 0)
        {
            return false;
        }

        if (state.Self.Inventory.Find(item.Guid) is { Held: true, Kind: InventoryPlaceKind.Equipped })
        {
            return true;
        }

        if (!state.Appraisals.TryGet(item.Guid, out var read) || read.IsNotFound)
        {
            return unread = true;
        }

        return SelfEquipJudge.WieldUnmet(read, new QualitiesSkills(state.Self.Qualities)) is null;
    }

    /// <summary>The caster its Academy gave it, before the oil or after (<see cref="CharacterRole.OilCrafts"/>).</summary>
    internal static bool IsItsOwn(GameState state, WorldObject item) => (item.ItemType & SelfEquipJudge.CasterType) != 0
        && state.Policy.Role.OilCrafts.Any(craft => item.Weenie.WeenieClassId == craft.Target || item.Weenie.WeenieClassId == craft.Made);

    /// <summary>
    /// The caster it casts with: its own, unless another it can wield converts more of its mana. ACE reads a caster's mana conversion only for a wielder who trained the skill (Creature_Magic.cs 41-44 @95ef426d), so with it untrained
    /// no other caster is worth a slot.
    /// </summary>
    /// <param name="state">The read model.</param>
    /// <param name="why">The choice, or why there is none.</param>
    internal static GearCandidate? Pick(GameState state, out string why)
    {
        var held = new List<(GearCandidate Item, bool Own, bool Read, bool Hand)>();
        var guids = new List<uint>();
        GearInventory.Collect(state, guids);
        foreach (var guid in guids)
        {
            if (state.Objects.TryGet(guid, out var o) && Counts(state, o, out var unread))
            {
                held.Add((SelfEquipJudge.CandidateOf(state, o), IsItsOwn(state, o), !unread, state.Self.Inventory.Find(guid).Kind == InventoryPlaceKind.Equipped));
            }
        }

        if (held.Count == 0)
        {
            why = "the packs hold no caster it can wield";
            return null;
        }

        var converts = state.Self.Qualities.TryGetSkill(MageTemplate.ManaConversion, out var skill) && skill.AdvancementClass >= SkillRules.TrainedClass;
        var best = held.OrderByDescending(h => converts ? SelfEquipJudge.ManaConversion(h.Item.Appraisal) : 0).ThenByDescending(h => h.Own).ThenByDescending(h => h.Read).ThenByDescending(h => h.Hand).ThenBy(h => h.Item.Guid).First();
        why = string.Create(CultureInfo.InvariantCulture, $"'{best.Item.Name}' 0x{best.Item.Guid:X8}, {(best.Own ? "its own" : best.Read ? "one it can wield" : "one not read yet")}{(converts ? string.Create(CultureInfo.InvariantCulture, $", mana conversion +{SelfEquipJudge.ManaConversion(best.Item.Appraisal) * 100:0.#}%") : "; with Mana Conversion untrained no caster saves mana")}, of {held.Count}");
        return best.Item;
    }

    /// <summary>The verdict of every caster held: its own is kept for good, the one it casts with, and one not read yet; the rest is loot.</summary>
    internal static List<CasterKeepVerdict> Verdicts(GameState state, IReadOnlyList<HeldCasterFacts> casters)
    {
        var pick = Pick(state, out var pickWhy)?.Guid;
        var verdicts = new List<CasterKeepVerdict>(casters.Count);
        foreach (var x in casters)
        {
            var own = state.Objects.TryGet(x.Guid, out var o) && IsItsOwn(state, o); // the oiled one is bonded: PropertyInt 33 is 1 on weenie 12759 (ace_world.weenie_properties_int)
            var kept = x.Wielded ? "in the hand" : own ? "its own caster, kept for good" : !x.Read ? "not appraised: never sold blind" : x.Guid == pick ? "the caster it casts its own lines with" : null;
            verdicts.Add(new CasterKeepVerdict(x.Guid, x.Name, kept, string.Create(CultureInfo.InvariantCulture, $"'{x.Name}' 0x{x.Guid:X8}: {(kept is null ? "sell loot" : "kept: " + kept)} (it casts only on itself; {pickWhy})")));
        }

        return verdicts;
    }
}
