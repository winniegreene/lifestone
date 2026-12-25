using System.Collections.ObjectModel;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Session.Fighter;

/// <summary>
/// The hands a <see cref="CasterSwap"/> empties for a cast and fills again: the caster that goes in, and what the hands are to hold where no swap of this session took a piece out of them (docs/hazzard.md, "His own buffs").
/// It keeps nothing: each call reads the state.
/// </summary>
public abstract class SwapHands
{
    /// <summary>The hands of a role that swings: a caster of its packs, and the weapon and shield of <see cref="RoleHands.Pick"/>.</summary>
    public static SwapHands OfRole { get; } = new RoleSwap();

    /// <summary>The hands of a gate fighter, whose kit names its caster, its weapon or launcher and its ammunition.</summary>
    /// <param name="kit">The kit, with a caster in it.</param>
    public static SwapHands Of(FighterKit kit)
    {
        ArgumentNullException.ThrowIfNull(kit);
        return kit.HasCaster ? new KitSwap(kit) : throw new ArgumentException("the kit holds no caster: the template cannot swap (the Hunter has no magic; the mage wields its wand)", nameof(kit));
    }

    /// <summary>The hands the character of <paramref name="state"/> swaps, or null when it swaps none: a role that swings has the role's, a gate fighter its kit's, and a mage holds its caster.</summary>
    /// <param name="state">The read model.</param>
    /// <param name="template">The gate fighter the character is, or null.</param>
    public static SwapHands? For(GameState state, FighterTemplate? template)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Policy.Role.Attack == RoleAttack.Swing ? OfRole : template is { Kit.HasCaster: true } ? Of(template.Kit) : null;
    }

    /// <summary>The caster of the cast, the one in the hand first; false with the reason when none is held.</summary>
    internal abstract bool FindCaster(GameState state, out uint guid, out bool wielded, out string why);

    /// <summary>True when <paramref name="item"/> is a caster these hands cast with.</summary>
    internal abstract bool IsCaster(WorldObject item);

    /// <summary>What the hands are to hold, in the order it is put on.</summary>
    internal abstract IReadOnlyList<(uint Guid, EquipMask Location)> Fill(GameState state);

    /// <summary>Why the hands, with their caster put away, do not hold what they fight with; null when they do.</summary>
    internal abstract string? Lacks(GameState state);

    private sealed class KitSwap(FighterKit kit) : SwapHands
    {
        private readonly List<uint> _scratch = [];

        internal override bool FindCaster(GameState state, out uint guid, out bool wielded, out string why)
        {
            why = "the kit's caster (weenie " + kit.CasterWcid.ToString(System.Globalization.CultureInfo.InvariantCulture) + ") is not in the pack or the hand (run --scenario=fighter-build first)";
            return FighterItems.Find(state, _scratch, kit.CasterWcid, out guid, out wielded);
        }

        internal override bool IsCaster(WorldObject item) => item.Weenie.WeenieClassId == kit.CasterWcid;

        internal override IReadOnlyList<(uint Guid, EquipMask Location)> Fill(GameState state)
        {
            var fill = new List<(uint, EquipMask)>();
            foreach (var line in kit.Items)
            {
                var location = line.Role switch
                {
                    FighterRole.Weapon => EquipMask.MeleeWeapon,
                    FighterRole.Bow => EquipMask.MissileWeapon,
                    FighterRole.Ammo => EquipMask.MissileAmmo,
                    _ => EquipMask.None,
                };
                if (location != EquipMask.None && FighterItems.Find(state, _scratch, line.Wcid, out var guid, out _))
                {
                    fill.Add((guid, location));
                }
            }

            return fill; // the kit's lines in grant order: the Mace alone, or the launcher then its ammunition
        }

        internal override string? Lacks(GameState state) => null;
    }

    private sealed class RoleSwap : SwapHands
    {
        internal override bool FindCaster(GameState state, out uint guid, out bool wielded, out string why)
        {
            why = string.Empty;
            foreach (var worn in state.Self.Inventory.Equipped)
            {
                if ((worn.Location & (uint)EquipMask.Held) != 0 && state.Objects.TryGet(worn.Guid, out var held) && IsCaster(held))
                {
                    (guid, wielded) = (worn.Guid, true);
                    return true;
                }
            }

            wielded = false;
            guid = HeldCaster.Rearm(state, Wardrobe.For(state).RearmJudge(), out why)?.Guid ?? 0;
            return guid != 0;
        }

        internal override bool IsCaster(WorldObject item) => (item.ItemType & SelfEquipJudge.CasterType) != 0;

        internal override IReadOnlyList<(uint Guid, EquipMask Location)> Fill(GameState state)
        {
            var pick = RoleHands.Pick(state, ReadOnlyDictionary<uint, string>.Empty);
            var fill = new List<(uint, EquipMask)>();
            if (pick.Weapon is { } weapon)
            {
                fill.Add((weapon.Guid, EquipMask.MeleeWeapon));
            }

            if (pick.Shield is { } shield)
            {
                fill.Add((shield.Guid, EquipMask.Shield));
            }

            return fill;
        }

        internal override string? Lacks(GameState state) =>
            RoleHands.Armed(state) ? null : "the hands hold " + RoleHands.Names(state) + ": " + RoleHands.Pick(state, ReadOnlyDictionary<uint, string>.Empty).WeaponWhy;
    }
}
