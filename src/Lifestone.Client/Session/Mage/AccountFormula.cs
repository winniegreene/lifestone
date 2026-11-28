using DatReaderWriter.Enums;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// The components a spell line burns for THIS character, pure. ACE casts a school on the foci formula when the character has the school's focus
/// (<c>Player.HasFoci</c>, Player_Spells.cs:458-488 @95ef426d: the school's infusion augmentation above 0, or the focus item in the inventory, <c>FociWCIDs</c> 451-457); otherwise it casts the account's full formula
/// (<c>SpellFormula.GetPlayerFormula</c>, SpellFormula.cs:224, over <c>SpellTable.GetSpellFormula</c>: the base formula with its taper slots rewritten from the hash of the account name, <see cref="SpellFormulaRules.CustomizeForAccount"/>).
/// The starter foci exist only for the schools trained at creation (War 15271 and Life 15270, docs/session.md section 64), so a school trained later from the credits (Creature and Item Enchantment, M6 item 1) has no focus and its casts
/// burn the account's scarab, herbs, powders, potions and talisman. This is the mage's counterpart of the fighter's pattern (<see cref="Fighter.FighterComponents"/>, which plans on the account formula alone).
/// The infusion augmentations are not read (no test character has one; a character with one holds the focus formula without the item: <c>TODO(m6-foci-augmentation)</c>, the answer would be a wrong "short of" for that school).
/// </summary>
internal static class AccountFormula
{
    /// <summary>
    /// What a cast of <paramref name="info"/> burns, by component id (the slots of each; ACE needs as many of a component in the pack as the formula has slots of it, <c>HasComponentsForSpell</c>, Player_Magic.cs:1227-1248):
    /// the foci formula (<see cref="GearKit.FociFormulaCounts"/>) when <paramref name="holdsFocus"/>, else the account's full formula.
    /// </summary>
    /// <param name="info">The spell (its base formula and formula version).</param>
    /// <param name="holdsFocus">True when the character holds the spell's school's focus (see <see cref="HoldsFocus"/>).</param>
    /// <param name="accountName">The account's name as the server stores it (ACE creates it in lower case, AuthenticationHandler.cs:83); lower-cased here, hashed and never stored or logged. Read only without the focus.</param>
    /// <exception cref="ArgumentException">There is no focus and no account name: the full formula cannot be named (a loud stop, never a guess).</exception>
    public static Dictionary<uint, int> Counts(SpellInfo info, bool holdsFocus, string? accountName)
    {
        ArgumentNullException.ThrowIfNull(info);
        if (holdsFocus)
        {
            return GearKit.FociFormulaCounts(info.Formula);
        }

        if (string.IsNullOrEmpty(accountName))
        {
            throw new ArgumentException($"spell {info.Id} ({info.Name}) is cast on the account's full formula (no {info.School} focus is held) and no account name was given", nameof(accountName));
        }

        var counts = new Dictionary<uint, int>();
        foreach (var id in SpellFormulaRules.CustomizeForAccount(info.Formula, info.FormulaVersion, accountName.ToLowerInvariant()))
        {
            if (id != 0)
            {
                counts[id] = counts.GetValueOrDefault(id) + 1;
            }
        }

        return counts;
    }

    /// <summary><see cref="Counts(SpellInfo, bool, string)"/> for a pack: the focus is held when the pack holds the school's focus item (<see cref="LevelFloor.FocusOf"/>).</summary>
    /// <param name="info">The spell.</param>
    /// <param name="held">What the pack holds, by weenie class.</param>
    /// <param name="accountName">The account's name (read only without the focus).</param>
    public static Dictionary<uint, int> Counts(SpellInfo info, IReadOnlyDictionary<uint, int> held, string? accountName)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(held);
        return Counts(info, HoldsFocus(held, info.School), accountName);
    }

    /// <summary>True when <paramref name="held"/> holds the focus item of <paramref name="school"/> (a school with no focus item, or an unknown one, has none).</summary>
    /// <param name="held">What the pack holds, by weenie class.</param>
    /// <param name="school">The spell's school.</param>
    public static bool HoldsFocus(IReadOnlyDictionary<uint, int> held, MagicSchool school)
    {
        ArgumentNullException.ThrowIfNull(held);
        var focus = LevelFloor.FocusOf(school);
        return focus != 0 && held.GetValueOrDefault(focus) > 0;
    }

    /// <summary>The four schools a mage casts that have a focus item, in the order of the bits of <see cref="FociHeld"/>.</summary>
    internal static IReadOnlyList<MagicSchool> FociSchools { get; } = [MagicSchool.CreatureEnchantment, MagicSchool.ItemEnchantment, MagicSchool.LifeMagic, MagicSchool.WarMagic];

    /// <summary>The bits of <see cref="FociHeld"/> for the climber's starter foci, War and Life (<c>starterGear.json</c>, ACE's PlayerFactory.cs 225-300 @95ef426d).</summary>
    internal static int StarterFoci { get; } = Bit(MagicSchool.LifeMagic) | Bit(MagicSchool.WarMagic);

    /// <summary>
    /// A bit for each school of <see cref="FociSchools"/> whose focus item the player holds now (<see cref="GearInventory.CountOf"/>: worn, the main pack, the side packs and beside them, where ACE lists a focus), or null while the pack's
    /// lists are not in. Allocation-free over <paramref name="scratch"/>.
    /// </summary>
    /// <param name="state">The read model.</param>
    /// <param name="scratch">A list the read reuses.</param>
    internal static int? FociHeld(GameState state, List<uint> scratch)
    {
        ArgumentNullException.ThrowIfNull(state);
        var inventory = state.Self.Inventory;
        if (!inventory.IsKnown || !inventory.ListsComplete)
        {
            return null;
        }

        var mask = 0;
        foreach (var school in FociSchools)
        {
            mask |= GearInventory.CountOf(state, scratch, LevelFloor.FocusOf(school)) > 0 ? Bit(school) : 0;
        }

        return mask;
    }

    /// <summary>True when <paramref name="mask"/> (<see cref="FociHeld"/>) holds the focus of <paramref name="school"/>.</summary>
    /// <param name="mask">The foci held.</param>
    /// <param name="school">The spell's school.</param>
    internal static bool MaskHolds(int mask, MagicSchool school) => (mask & Bit(school)) != 0;

    /// <summary>The names of the foci <paramref name="before"/> held and <paramref name="after"/> does not (<paramref name="lost"/>), and the other way round (<paramref name="gained"/>), as <see cref="GearKit.FociName"/> gives them.</summary>
    internal static void Changed(int before, int after, out List<string> lost, out List<string> gained)
    {
        (lost, gained) = ([], []);
        foreach (var school in FociSchools)
        {
            var (was, now) = (MaskHolds(before, school), MaskHolds(after, school));
            if (was != now)
            {
                (was ? lost : gained).Add(GearKit.FociName(LevelFloor.FocusOf(school)));
            }
        }
    }

    /// <summary>The starter foci (<see cref="StarterFoci"/>) that <paramref name="held"/> (<see cref="FociHeld"/>) lacks, each by the focus item's name and its school in words, for the player's line.</summary>
    /// <param name="held">The foci held.</param>
    internal static List<(string Focus, string School)> StarterFociLost(int held)
    {
        var lost = new List<(string Focus, string School)>();
        foreach (var school in FociSchools)
        {
            if (MaskHolds(StarterFoci, school) && !MaskHolds(held, school))
            {
                var wcid = LevelFloor.FocusOf(school);
                lost.Add((Grounds.ScrivenerCatalog.Default.Foci.FirstOrDefault(f => f.Wcid == wcid)?.Name ?? "focus", school switch
                {
                    MagicSchool.LifeMagic => "Life Magic",
                    MagicSchool.WarMagic => "War Magic",
                    _ => school.ToString(),
                }));
            }
        }

        return lost;
    }

    /// <summary>The bit of <paramref name="school"/> in <see cref="FociHeld"/>'s mask; 0 for a school with no focus item.</summary>
    internal static int Bit(MagicSchool school)
    {
        for (var i = 0; i < FociSchools.Count; i++)
        {
            if (FociSchools[i] == school)
            {
                return 1 << i;
            }
        }

        return 0;
    }
}
