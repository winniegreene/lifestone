using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Data.CharacterCreation;

namespace Lifestone.Client.Session.Mage;

/// <summary>What the hands of a role that swings are to hold (<see cref="RoleHands.Pick"/>).</summary>
/// <param name="Weapon">The weapon, or null when it holds none it can wield.</param>
/// <param name="WeaponWhy">The choice with its numbers, or why there is none.</param>
/// <param name="Shield">The shield, or null when it holds none it can wield.</param>
/// <param name="ShieldWhy">The choice with its numbers, or why there is none.</param>
public sealed record HandsPick(GearCandidate? Weapon, string WeaponWhy, GearCandidate? Shield, string ShieldWhy);

/// <summary>What a role that swings holds in its packs for a hand that is empty (<see cref="RoleHands.Missing"/>).</summary>
/// <param name="Weapon">The name of the weapon that lies there, or null when that hand is right.</param>
/// <param name="Shield">The name of the shield that lies there, or null when that hand is right.</param>
internal readonly record struct HandsMissing(string? Weapon, string? Shield)
{
    /// <summary>False when both hands are as they can be.</summary>
    public bool Any => Weapon is not null || Shield is not null;

    /// <summary>In a player's words, <c>the Academy Dirk and the Round Shield</c>.</summary>
    public string InWords => string.Join(" and ", new[] { Weapon, Shield }.OfType<string>().Select(n => "the " + n));
}

/// <summary>
/// What a character's hands hold when it does not cast, by its role (docs/hazzard.md, "What his hands hold"): a war mage's caster, a swordsman's weapon and shield. <see cref="HandsRun"/> puts them there.
/// </summary>
public static class RoleHands
{
    private const uint MeleeWeaponType = 0x1;
    private const uint OneHanded = (uint)EquipMask.MeleeWeapon, ShieldSlot = (uint)EquipMask.Shield;
    private const int Sword = 2; // ACE's WeaponType.Sword

    /// <summary>The slots of the main hand: one item holds one of them at a time (ACE Creature_Equipment.cs 166 <c>GetEquippedMainHand</c> @95ef426d).</summary>
    internal const uint MainHand = (uint)(EquipMask.MeleeWeapon | EquipMask.MissileWeapon | EquipMask.Held | EquipMask.TwoHanded);

    /// <summary>The slots of both hands: <see cref="MainHand"/> and the shield's.</summary>
    internal const uint BothHands = MainHand | ShieldSlot;

    /// <summary>The combat mode the role fights in.</summary>
    /// <param name="role">The role.</param>
    public static CombatMode FightMode(CharacterRole role)
    {
        ArgumentNullException.ThrowIfNull(role);
        return role.Attack == RoleAttack.Swing ? CombatMode.Melee : CombatMode.Magic;
    }

    /// <summary>True when the hands hold what <see cref="FightMode"/> needs: a caster (<see cref="HeldCaster.Held"/>), or a melee weapon and neither a caster nor a launcher.</summary>
    /// <param name="state">The read model.</param>
    public static bool Armed(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Policy.Role.Attack == RoleAttack.Swing
            ? CombatModeGuard.Read(state) is { Other: not null, Caster: null, Launcher: null, Unknown: 0 }
            : HeldCaster.Held(state);
    }

    /// <summary>False for a role that swings while its main hand holds no weapon though one is held, so a swap for a cast is open or was cut. An empty hand with nothing to fill it is what the character has.</summary>
    /// <param name="state">The read model.</param>
    public static bool Settled(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Policy.Role.Attack != RoleAttack.Swing || Armed(state) || !HoldsWeapon(state);
    }

    /// <summary>The words of a failure for an empty hand, by which <see cref="Autopilot.RecoveryTable.ReasonOf"/> knows it.</summary>
    internal const string NoWeaponHeld = "no weapon in the hand";

    private static readonly Dictionary<uint, string> NoneRefused = [];

    /// <summary>
    /// The weapon and the shield a role that swings could hold and does not: its hand is empty, or a caster's, and one lies in a pack. One it may not wield is not missing. One the server was never asked about may be, and
    /// <see cref="HandsRun"/> reads it.
    /// </summary>
    /// <param name="state">The read model.</param>
    internal static HandsMissing Missing(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Policy.Role.Attack != RoleAttack.Swing || CombatModeGuard.Read(state).Unknown != 0)
        {
            return default;
        }

        var (weapon, shield) = (!Armed(state), !state.Self.Inventory.Equipped.Any(e => (e.Location & ShieldSlot) != 0));
        if (!weapon && !shield)
        {
            return default;
        }

        var pick = Pick(state, NoneRefused);
        var unread = Candidates(state).Where(c => c.Appraisal is null).ToList();
        return new HandsMissing(weapon ? (pick.Weapon ?? unread.Find(IsWeapon))?.Name : null, shield ? (pick.Shield ?? unread.Find(IsShield))?.Name : null);
    }

    /// <summary>Why no fight may begin: the hand is without the weapon a pack holds. Null when one may, and with no weapon at all he fights with his fists.</summary>
    /// <param name="state">The read model.</param>
    internal static string? NoWeaponWhy(GameState state) => Missing(state).Weapon is { } weapon ? $"{NoWeaponHeld}: the hands hold {Names(state)}, and '{weapon}' lies in a pack" : null;

    /// <summary>
    /// The base of the skill <paramref name="asks"/> names while a role that swings has less of it than a thing of its hands needs, or null when it may wield it. What may not be wielded yet waits in the pack, and the hands take it by
    /// their own choice once the skill is there (<see cref="BetterInPack"/>). A caster's hands have no such wait.
    /// </summary>
    /// <param name="state">The read model.</param>
    /// <param name="asks">The wield rule of a thing a quest makes.</param>
    internal static int? ShortOf(GameState state, Quests.QuestWield asks)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(asks);
        return state.Policy.Role.Attack == RoleAttack.Swing && asks.Skill > 0 && new QualitiesSkills(state.Self.Qualities).Base(asks.Skill) is { } held && held < asks.Base ? held : null;
    }

    /// <summary>What the hands hold, for a log line: <c>'Academy Dirk' and 'Round Shield'</c>, or <c>nothing</c>.</summary>
    /// <param name="state">The read model.</param>
    public static string Names(GameState state)
    {
        var names = SelfEquipJudge.Worn(state).Where(p => (p.Location & (MainHand | ShieldSlot)) != 0).OrderBy(p => (p.Location & ShieldSlot) != 0).Select(p => $"'{p.Name}'").ToList();
        return names.Count == 0 ? "nothing" : string.Join(" and ", names);
    }

    /// <summary>The one-handed melee weapons and the shields a role that swings holds, in its packs and in its hands.</summary>
    /// <param name="state">The read model.</param>
    internal static List<GearCandidate> Candidates(GameState state)
    {
        var list = new List<GearCandidate>();
        foreach (var guid in PackLayout.Items(state).Select(i => i.Guid).Concat(state.Self.Inventory.Equipped.Select(e => e.Guid)))
        {
            if (state.Objects.TryGet(guid, out var o) && SelfEquipJudge.CandidateOf(state, o) is var c && (IsWeapon(c) || IsShield(c)))
            {
                list.Add(c);
            }
        }

        return list;
    }

    internal static bool IsWeapon(GearCandidate c) => (c.ItemType & MeleeWeaponType) != 0 && (c.ValidLocations & OneHanded) != 0;

    internal static bool IsShield(GearCandidate c) => (c.ValidLocations & ShieldSlot) != 0;

    internal static bool InHand(GameState state, uint guid) => state.Self.Inventory.Find(guid).Kind == InventoryPlaceKind.Equipped;

    /// <summary>True for a weapon or a shield of a role that swings: the hands alone judge it (<see cref="Keeps"/>), so what they do not need is loot to every other judge of gear, whatever it casts.</summary>
    internal static bool Judges(GameState state, GearCandidate c) => state.Policy.Role.Attack == RoleAttack.Swing && (IsWeapon(c) || IsShield(c));

    /// <summary>True when the hands or the packs hold a one-handed weapon of the role's skill, or one that is not read yet.</summary>
    /// <param name="state">The read model.</param>
    internal static bool HoldsWeapon(GameState state) => Candidates(state).Any(c => IsWeapon(c) && MayBeOf(c, state.Policy.Role.WeaponSkill));

    /// <summary>The weapons the hands may choose among now: those of the role's skill it has read and may wield, and of these only the ones it takes before any other when it holds one.</summary>
    /// <param name="state">The read model.</param>
    internal static List<GearCandidate> Wieldable(GameState state)
    {
        var skills = new QualitiesSkills(state.Self.Qualities);
        var may = Candidates(state).Where(c => IsWeapon(c) && c.Appraisal is { IsNotFound: false } a && MayBeOf(c, state.Policy.Role.WeaponSkill) && SelfEquipJudge.WieldUnmet(a, skills) is null).ToList();
        return may.Exists(c => ComesFirst(state, c)) ? [.. may.Where(c => ComesFirst(state, c))] : may;
    }

    private static bool MayBeOf(GearCandidate c, uint? skill) => c.Appraisal is not { IsNotFound: false } a || (uint?)a.WeaponSkill == skill;

    /// <summary>
    /// True for a weapon the role takes before any other of its skill (<see cref="CharacterRole.TakesSwords"/>): a sword, or what its Academy made it. The world's data gives the Atlan Swords no WeaponType, nor the Isparian staves
    /// that thrust and slash alike, so a weapon without one goes by its name.
    /// </summary>
    private static bool ComesFirst(GameState state, GearCandidate c)
    {
        if (!state.Policy.Role.TakesSwords || IsHisOwn(state, c))
        {
            return true;
        }

        return c.Appraisal?.Int(AppraisalIds.WeaponType) is { } kind ? kind == Sword : c.Name.Contains("Sword", StringComparison.Ordinal);
    }

    /// <summary>True for the weapon the role's Academy gave it, before the oil or after (<see cref="CharacterRole.OilCrafts"/>).</summary>
    private static bool IsHisOwn(GameState state, GearCandidate c) => IsWeapon(c) && state.Objects.TryGet(c.Guid, out var o)
        && state.Policy.Role.OilCrafts.Any(craft => o.Weenie.WeenieClassId == craft.Target || o.Weenie.WeenieClassId == craft.Made);

    /// <summary>
    /// The best weapon of the role's skill it may wield (<see cref="WeaponJudge"/>), a swordsman's a sword or his own dirk while he may wield one, and the best shield (<see cref="ShieldScale"/>, then the lighter). A pinned one in the
    /// hand stays. One with no appraisal is named and in no choice.
    /// ACE folds the wielder's auras into the weapon in the hand alone, so its appraisal must be read there (<see cref="HandsRun"/> does).
    /// </summary>
    /// <param name="state">The read model.</param>
    /// <param name="refused">The candidates the server refused, with its answer: in no choice.</param>
    /// <param name="against">The creature class the weapon is chosen for, or 0: the creatures of the ground.</param>
    internal static HandsPick Pick(GameState state, IReadOnlyDictionary<uint, string> refused, uint against = 0) => Choose(state, refused, pins: true, against);

    /// <summary>The weapon of the packs that <see cref="Pick"/> names over the one in the hand, else the shield it names over the one worn, or null: also while the hand holds no weapon, which another step fills.</summary>
    /// <param name="state">The read model.</param>
    /// <param name="tried">The pieces an exchange left in the packs: not named again.</param>
    internal static GearCandidate? BetterInPack(GameState state, IReadOnlySet<uint>? tried = null)
    {
        if (!TakesFound(state) || !Armed(state))
        {
            return null;
        }

        var pick = Pick(state, NoneRefused);
        return new[] { pick.Weapon, pick.Shield }.FirstOrDefault(c => c is not null && !InHand(state, c.Guid) && tried?.Contains(c.Guid) != true);
    }

    /// <summary>
    /// The weapon of the packs for a creature of class <paramref name="wcid"/> that nothing in the hand can hurt: the one that fells it soonest, or null when none there is known to. It is taken with the creature on him, for no quiet comes
    /// while it lives.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="wcid">The creature's class.</param>
    internal static GearCandidate? InPackAgainst(IGameSessionView session, uint wcid)
    {
        ArgumentNullException.ThrowIfNull(session);
        var state = session.State;
        if (!TakesFound(state) || !Armed(state))
        {
            return null;
        }

        var worth = WeaponWorth.For(state);
        worth.Read(session.Dats, session.SkillTable);
        return Pick(state, NoneRefused, wcid).Weapon is { } weapon && !InHand(state, weapon.Guid) && worth.SecondsAKill(weapon, wcid) is < double.PositiveInfinity ? weapon : null;
    }

    /// <summary>True when nothing in the hand hurts a creature of class <paramref name="wcid"/> and a weapon of the packs does (<see cref="InPackAgainst"/>).</summary>
    /// <param name="session">The session.</param>
    /// <param name="wcid">The creature's class.</param>
    internal static bool OnlyPackHurts(IGameSessionView session, uint wcid) =>
        InPackAgainst(session, wcid) is not null && Candidates(session.State).Find(c => IsWeapon(c) && InHand(session.State, c.Guid)) is { } held && WeaponWorth.For(session.State).SecondsAKill(held, wcid) is double.PositiveInfinity;

    private static bool TakesFound(GameState state) => state.Policy.Role.Attack == RoleAttack.Swing && state.Policy.Swings.TakesFoundWeapons;

    /// <summary>
    /// The weapon and the shield no sale and no drop may take from a role that swings, by guid with why: the best of each it may wield, in its hands or not, the weapon its Academy made it, the better one it may wield soon
    /// (<see cref="ForLater"/>), the one an errand's hunt needs (<see cref="ForHunts"/>), and every one that is not read yet. A refused wield or a pinned piece in the way changes nothing here: what the hands could not take today they need tomorrow. Empty for a role that casts.
    /// </summary>
    /// <param name="state">The read model.</param>
    internal static IReadOnlyDictionary<uint, string> Keeps(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var keeps = new Dictionary<uint, string>();
        if (state.Policy.Role.Attack != RoleAttack.Swing)
        {
            return keeps;
        }

        var candidates = Candidates(state);
        var skills = new QualitiesSkills(state.Self.Qualities);
        var judged = skills.CurrentAttribute(FighterTemplate.Quickness) is not null;
        foreach (var c in candidates)
        {
            if (!IsWeapon(c) || MayBeOf(c, state.Policy.Role.WeaponSkill))
            {
                if (!judged || c.Appraisal is not { IsNotFound: false })
                {
                    keeps[c.Guid] = "not judged yet: the hands may need it";
                }
            }
        }

        // how hard and fast a weapon hits chooses what he holds until the ground has judged them all, and sells none
        var usable = candidates.Where(c => IsWeapon(c) && c.Appraisal is { IsNotFound: false } a && MayBeOf(c, state.Policy.Role.WeaponSkill) && SelfEquipJudge.WieldUnmet(a, skills) is null).ToLookup(c => ComesFirst(state, c));
        var rivals = (usable[true].Any() ? usable[true] : usable[false]).ToList();
        if (WeaponWorth.For(state) is { Judges: true } here && rivals.Exists(c => here.SecondsAKill(c) is null))
        {
            foreach (var c in rivals)
            {
                keeps.TryAdd(c.Guid, "not judged on the ground yet: the hands may need it");
            }
        }

        var pick = Choose(state, NoneRefused, pins: false);
        if (pick.Weapon is { } weapon)
        {
            keeps[weapon.Guid] = "the best weapon it may wield";
        }

        if (pick.Shield is { } shield)
        {
            keeps[shield.Guid] = "the best shield it may wield";
        }

        if (ForLater(state, pick.Weapon, candidates) is { } later)
        {
            keeps.TryAdd(later.Item.Guid, later.Why);
        }

        foreach (var hunt in ForHunts(state, pick.Weapon, Wieldable(state)))
        {
            keeps.TryAdd(hunt.Item.Guid, hunt.Why);
        }

        if (candidates.Where(c => IsHisOwn(state, c)).MaxBy(c => c.Appraisal?.WeaponDamage ?? 0) is { } own)
        {
            keeps.TryAdd(own.Guid, "the weapon it falls back on: bonded, so no death takes it"); // ace_world.weenie_properties_int 33 of 12750
        }

        return keeps;
    }

    /// <summary>True for a one-handed melee weapon on a corpse that a role which swings must have read before it can say whether its hands want it.</summary>
    /// <param name="state">The read model.</param>
    /// <param name="item">The item on the corpse.</param>
    internal static bool ReadsFound(GameState state, WorldObject item) => TakesFound(state) && IsWeapon(SelfEquipJudge.CandidateOf(item, null));

    /// <summary>
    /// The one weapon worth a place in the pack until the role may wield it: one it takes before any other, whose level or skill it reaches within <see cref="OutfitSearch.ReachLevels"/> levels, and that beats
    /// <paramref name="now"/>, the best it may wield, when that is such a one too. Null for none.
    /// </summary>
    private static (GearCandidate Item, double Gain, string Why)? ForLater(GameState state, GearCandidate? now, IEnumerable<GearCandidate> weapons)
    {
        const int Levels = OutfitSearch.ReachLevels;
        now = now is { } hand && ComesFirst(state, hand) ? now : null;
        var skills = new QualitiesSkills(state.Self.Qualities);
        var later = new LaterSkills(skills, Levels, skill => WeaponWorth.For(state).PointsAhead(skill, Levels) ?? 0);
        var soon = weapons.Where(c => IsWeapon(c) && c.Appraisal is { IsNotFound: false } a && MayBeOf(c, state.Policy.Role.WeaponSkill) && ComesFirst(state, c)
            && SelfEquipJudge.WieldUnmet(a, skills) is not null && SelfEquipJudge.WieldUnmet(a, later) is null).ToList();
        if (soon.Count == 0 || skills.CurrentAttribute(FighterTemplate.Quickness) is not { } quickness)
        {
            return null;
        }

        var scale = new WeaponScale(state, now is null ? soon : [.. soon, now], quickness);
        if (soon.Where(c => scale.Of(c) is not null).OrderByDescending(c => scale.Of(c)!.Value.Score).ThenBy(c => c.Burden).ThenBy(c => c.Guid).FirstOrDefault() is not { } best)
        {
            return null;
        }

        var (then, held) = (scale.Of(best)!.Value, now is null ? null : scale.Of(now));
        return held is { } h && then.Score <= h.Score ? null
            : (best, held is { Score: > 0 } from ? 100 * ((then.Score / from.Score) - 1) : 100, string.Create(CultureInfo.InvariantCulture,
                $"kept to wield within {Levels} levels ({SelfEquipJudge.WieldUnmet(best.Appraisal!, skills)}): {then.Text}{(held is null ? string.Empty : $"; '{now!.Name}': {held.Value.Text}")}"));
    }

    /// <summary>
    /// For each creature whose item an errand hunts (<see cref="WeaponWorth.Quarry"/>), the one of <paramref name="weapons"/> that fells it soonest, unless that is <paramref name="best"/>, the best on the ground he is on: it waits in the
    /// pack until the hunt puts it in the hand.
    /// </summary>
    private static IEnumerable<(GearCandidate Item, double Gain, string Why)> ForHunts(GameState state, GearCandidate? best, IEnumerable<GearCandidate> weapons)
    {
        var worth = WeaponWorth.For(state);
        foreach (var (wcid, name) in worth.Quarry)
        {
            var fell = weapons.Select(w => (Item: w, Seconds: worth.SecondsAKill(w, wcid) ?? double.PositiveInfinity)).Where(w => double.IsFinite(w.Seconds))
                .OrderBy(w => w.Seconds).ThenByDescending(w => w.Item.Guid == best?.Guid).ThenBy(w => w.Item.Burden).ThenBy(w => w.Item.Guid).Take(2).ToList();
            if (fell.Count > 0 && fell[0].Item.Guid != best?.Guid)
            {
                yield return (fell[0].Item, fell.Count == 1 ? 100 : 100 * ((fell[1].Seconds / fell[0].Seconds) - 1), string.Create(CultureInfo.InvariantCulture, $"kept for the hunt of the {name}: a kill of it in {fell[0].Seconds:0.0} s"));
            }
        }
    }

    /// <summary>
    /// What the hands say to a weapon or a shield found on a corpse, whatever it sells for: <see cref="SelfEquipKind.Swap"/> when they want it, <see cref="SelfEquipKind.Review"/> with a gain when it is worth keeping until the role may
    /// wield it (<see cref="ForLater"/>) or for an errand's hunt (<see cref="ForHunts"/>), <see cref="SelfEquipKind.None"/> with why when not, null for anything they do not judge. They want a weapon the role takes before any other (<see cref="CharacterRole.TakesSwords"/>) and may wield
    /// now: the first one whatever it does while it holds none such, and after that one that fells the creatures of the ground faster. A shield goes only for a better one.
    /// </summary>
    /// <param name="state">The read model.</param>
    /// <param name="item">The item on the corpse.</param>
    /// <param name="appraisal">Its appraisal, or null.</param>
    internal static SelfEquipChoice? JudgeFound(GameState state, WorldObject item, Appraisal? appraisal)
    {
        if (appraisal is not { IsNotFound: false } || !TakesFound(state) || SelfEquipJudge.CandidateOf(item, appraisal) is var find && !IsShield(find) && !(IsWeapon(find) && MayBeOf(find, state.Policy.Role.WeaponSkill)))
        {
            return null;
        }

        var skills = new QualitiesSkills(state.Self.Qualities);
        if (IsShield(find))
        {
            return ShieldFound();
        }

        if (!ComesFirst(state, find))
        {
            return Say(SelfEquipKind.None, "no sword");
        }

        if (SelfEquipJudge.WieldUnmet(appraisal, skills) is { } unmet)
        {
            return ForLater(state, Choose(state, NoneRefused, pins: false).Weapon, Candidates(state).Append(find)) is { } later && later.Item.Guid == item.Guid
                ? Say(SelfEquipKind.Review, later.Why) with { UpgradeGain = later.Gain }
                : Say(SelfEquipKind.None, unmet);
        }

        if (skills.CurrentAttribute(FighterTemplate.Quickness) is not { } quickness || new WeaponScale(state, [find], quickness).Of(find) is null)
        {
            return Say(SelfEquipKind.None, "not judged: the character's numbers or the weapon's are not read yet");
        }

        if (Choose(state, NoneRefused, pins: false).Weapon is not { } held)
        {
            return Say(SelfEquipKind.Swap, "no weapon is held");
        }

        var scale = new WeaponScale(state, [held, find], quickness);
        var (found, now) = (scale.Of(find)!.Value, scale.Of(held)!.Value);
        if (!ComesFirst(state, held) || found.Score > now.Score)
        {
            return Say(SelfEquipKind.Swap, $"{found.Text}; '{held.Name}': {now.Text}");
        }

        return ForHunts(state, held, Wieldable(state).Append(find)).FirstOrDefault(h => h.Item.Guid == item.Guid) is { Item: not null } hunt
            ? Say(SelfEquipKind.Review, hunt.Why) with { UpgradeGain = hunt.Gain }
            : Say(SelfEquipKind.None, $"{found.Text}; '{held.Name}': {now.Text}");

        SelfEquipChoice Say(SelfEquipKind kind, string why) => new(kind, item.Guid, item.Name, IsShield(find) ? ShieldSlot : OneHanded, 0, why);

        SelfEquipChoice ShieldFound()
        {
            var by = ShieldScale(state);
            return SelfEquipJudge.WieldUnmet(appraisal, skills) is { } unmet ? Say(SelfEquipKind.None, unmet)
                : by(find) is not { } found ? Say(SelfEquipKind.None, "not judged: it shows no armour level")
                : Choose(state, NoneRefused, pins: false).Shield is not { } held ? Say(SelfEquipKind.Swap, "no shield is held")
                : by(held) is var now && now is { } on && found.Score > on.Score ? Say(SelfEquipKind.Swap, $"{found.Text}; '{held.Name}': {on.Text}")
                : Say(SelfEquipKind.None, $"{found.Text}; '{held.Name}': {now?.Text}");
        }
    }

    private static HandsPick Choose(GameState state, IReadOnlyDictionary<uint, string> refused, bool pins, uint against = 0)
    {
        var skills = new QualitiesSkills(state.Self.Qualities);
        if (skills.CurrentAttribute(FighterTemplate.Quickness) is not { } quickness)
        {
            const string Unknown = "the character's numbers are not read yet";
            return new HandsPick(null, Unknown, null, Unknown);
        }

        var skill = state.Policy.Role.WeaponSkill;
        var candidates = Candidates(state);
        var weapons = candidates.Where(c => IsWeapon(c) && MayBeOf(c, skill)).ToList();
        var worth = new WeaponScale(state, weapons, quickness, against);
        var weapon = Best(
            weapons,
            string.Create(CultureInfo.InvariantCulture, $"no one-handed weapon of skill {skill} is held"),
            worth.Of,
            c => ComesFirst(state, c));
        var shield = Best(
            [.. candidates.Where(IsShield)],
            "no shield is held",
            ShieldScale(state),
            static _ => true);
        return new HandsPick(weapon.Item, weapon.Why, shield.Item, shield.Why);

        (GearCandidate? Item, string Why) Best(List<GearCandidate> held, string none, Func<GearCandidate, (double Score, string Text)?> judge, Func<GearCandidate, bool> first)
        {
            var usable = new List<(GearCandidate Item, bool First, double Score, string Text)>();
            var passed = new List<string>();
            foreach (var c in held)
            {
                var name = string.Create(CultureInfo.InvariantCulture, $"'{c.Name}' 0x{c.Guid:X8}");
                if (pins && Wardrobe.For(state).IsPinned(c.Guid) && InHand(state, c.Guid))
                {
                    return (c, name + " is pinned in the hand");
                }

                if (refused.TryGetValue(c.Guid, out var answer))
                {
                    passed.Add($"{name} {answer}");
                }
                else if (c.Appraisal is not { IsNotFound: false } appraisal)
                {
                    passed.Add($"{name} is not read yet (TODO(hands-unread-item): the server has not appraised it)");
                }
                else if (SelfEquipJudge.WieldUnmet(appraisal, skills) is { } unmet)
                {
                    passed.Add($"{name} {unmet}");
                }
                else if (judge(c) is { } score)
                {
                    var ahead = first(c);
                    usable.Add((c, ahead, score.Score, $"{name} ({score.Text}{(ahead ? string.Empty : ", no sword")})"));
                }
                else
                {
                    passed.Add($"{name} is not read yet (TODO(hands-unread-item): its appraisal lacks the numbers)");
                }
            }

            var order = usable.OrderByDescending(u => u.First).ThenByDescending(u => u.Score).ThenBy(u => u.Item.Burden).ThenBy(u => u.Item.Guid).ToList();
            var rest = order.Skip(1).Select(u => "before " + u.Text).Concat(passed.Select(p => "passed over: " + p));
            return (order.Count == 0 ? null : order[0].Item, string.Join("; ", rest.Prepend(order.Count == 0 ? none + (passed.Count == 0 ? string.Empty : " that it can wield") : order[0].Text)));
        }
    }

    /// <summary>
    /// The shields set against each other: the least of a blow lets through on the ground (<see cref="WeaponWorth.Passes"/>), then the most lines cast on him. ACE counts no more of a shield than his skill, so two that both reach it are
    /// alike.
    /// </summary>
    private static Func<GearCandidate, (double Score, string Text)?> ShieldScale(GameState state)
    {
        var here = WeaponWorth.For(state);
        return c =>
        {
            if (here.Passes(c) is not { } passes)
            {
                return null;
            }

            var lines = here.LinesOf(c);
            return (Math.Round(1 - passes, 4) + (lines * 1e-6), string.Create(CultureInfo.InvariantCulture, $"armour level {c.Appraisal!.ArmorLevel}, burden {c.Burden}, {passes * 100:0.#}% of a blow passes it here{(lines > 0 ? $", {lines} line(s) of its own" : string.Empty)}"));
        };
    }

    /// <summary>
    /// The weapons set against each other by one measure: how fast each fells the creatures of the ground (<see cref="WeaponWorth"/>), or, while that is not known of one that is read, how hard and fast each hits
    /// (<see cref="WeaponJudge"/>). Each is read with what it casts in the hand itself, and not with what the one there now casts.
    /// </summary>
    private sealed class WeaponScale
    {
        private readonly Dictionary<uint, (WeaponJudge Judge, double? Seconds)> _read = [];
        private readonly bool _byGround;
        private readonly string _where;

        public WeaponScale(GameState state, IEnumerable<GearCandidate> weapons, int quickness, uint against = 0)
        {
            _where = against == 0 ? "a kill here" : "a kill of it";
            var here = WeaponWorth.For(state);
            foreach (var c in weapons)
            {
                if (c.Appraisal is { IsNotFound: false } a && WeaponJudge.Of(a, InHand(state, c.Guid), WeaponAuras.Of(here.Wielding(c)), quickness) is { } judge)
                {
                    _read[c.Guid] = (judge, against == 0 ? here.SecondsAKill(c) : here.SecondsAKill(c, against));
                }
            }

            _byGround = _read.Values.All(r => r.Seconds is not null);
        }

        /// <summary>More is better; null for one that is not read.</summary>
        public (double Score, string Text)? Of(GearCandidate c) =>
            !_read.TryGetValue(c.Guid, out var read) ? null
            : _byGround ? (1 / read.Seconds!.Value, string.Create(CultureInfo.InvariantCulture, $"{_where} in {read.Seconds.Value:0.0} s; {read.Judge}"))
            : (read.Judge.Score, read.Judge.ToString());
    }

    /// <summary>The character's numbers for a wield requirement some levels on.</summary>
    /// <param name="now">Its numbers now.</param>
    /// <param name="levels">How many levels on.</param>
    /// <param name="gains">What a skill has gained by then.</param>
    private sealed class LaterSkills(QualitiesSkills now, int levels, Func<uint, int> gains) : IGearSkills
    {
        /// <inheritdoc/>
        public int Level => now.Level + levels;

        /// <inheritdoc/>
        public int Heritage => now.Heritage;

        /// <inheritdoc/>
        public int? Current(uint skill) => now.Current(skill) + gains(skill);

        /// <inheritdoc/>
        public int? Base(uint skill) => now.Base(skill) + gains(skill);

        /// <inheritdoc/>
        public int AdvancementClass(uint skill) => now.AdvancementClass(skill);

        /// <inheritdoc/>
        public int? Attribute(uint attribute) => now.Attribute(attribute);

        /// <inheritdoc/>
        public int? CurrentAttribute(uint attribute) => now.CurrentAttribute(attribute);

        /// <inheritdoc/>
        public int? VitalMax(uint vital) => now.VitalMax(vital);

        /// <inheritdoc/>
        public int? BaseVitalMax(uint vital) => now.BaseVitalMax(vital);
    }

    /// <summary>The SkillTable's formula of a skill of the hands and the class it counts from, or null for any other (<c>RoleHandsDatTests</c> reads both from the dat).</summary>
    /// <param name="skill">The skill.</param>
    internal static (SkillTableFormula Formula, uint MinLevel)? FormulaOf(uint skill) => skill switch
    {
        FighterTemplate.HeavyWeapons => (new SkillTableFormula(0, 1, 1, 3, FighterTemplate.Strength, FighterTemplate.Coordination), SkillRules.UntrainedClass),
        FighterTemplate.Shield => (new SkillTableFormula(0, 1, 1, 2, FighterTemplate.Strength, FighterTemplate.Coordination), SkillRules.UntrainedClass),
        _ => null,
    };
}
