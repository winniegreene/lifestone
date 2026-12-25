using System.Runtime.CompilerServices;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Dat;

namespace Lifestone.Client.Session.Fighter;

/// <summary>
/// How fast he fells the creatures of the ground he hunts with a weapon, in his hand, in a pack or still on a corpse: what his hands and his loot choose by (docs/hazzard.md, "What his hands hold"). One a session. Until the
/// ground and the dats are stated nothing is known, and <see cref="WeaponJudge"/> stands in.
/// </summary>
internal sealed class WeaponWorth
{
    private static readonly ConditionalWeakTable<GameState, WeaponWorth> PerSession = new();

    private readonly GameState _state;
    private uint[] _kinds = [];
    private SwingMotions? _motions;
    private SkillTableData? _skills;

    private WeaponWorth(GameState state) => _state = state;

    public static WeaponWorth For(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return PerSession.GetValue(state, static s => new WeaponWorth(s));
    }

    /// <summary>The ground whose targets count from here on. One the bestiary does not know in full counts for nothing.</summary>
    public void On(HuntingGround ground, DatSet? dats, SkillTableData? skills)
    {
        (_motions, _skills) = (SwingMotions.For(dats), skills);
        _kinds = [.. ground.TargetWcids().Where(wcid => !SwingTarget.Of(wcid, skills, []).IsBare)];
    }

    /// <summary>
    /// The seconds his best swing with <paramref name="weapon"/> takes to fell one of the ground's targets with stamina to spare, on average over their kinds; infinite when it can not fell one of them, null when it is not known.
    /// A spell the weapon casts on him in the hand is not counted.
    /// </summary>
    public double? SecondsAKill(GearCandidate weapon)
    {
        if (_motions is not { } motions || _kinds.Length == 0 || weapon.Appraisal is not { IsNotFound: false } shown)
        {
            return null;
        }

        var q = _state.Self.Qualities;
        var worn = SelfEquipJudge.Worn(_state).Where(p => (p.Location & RoleHands.MainHand) == 0)
            .Append(new WornPiece(weapon.Guid, weapon.Name, weapon.ItemType, (uint)EquipMask.MeleeWeapon, 0, shown)).ToList();
        var stance = worn.Exists(p => (p.Location & (uint)EquipMask.Shield) != 0) ? CombatStances.SwordShieldCombat : CombatStances.SwordCombat;
        var held = SwingSheetLive.Read(weapon.Name, shown, stance, weapon.Burden, q.Enchantments);
        return SwingSheetLive.Of(held, q, q.Enchantments, worn, _skills).Sheet is { } him
            ? _kinds.Average(SwingBook.For(him, _state.Policy.Swings.Margin, motions, _skills).SecondsAKill)
            : null;
    }
}
