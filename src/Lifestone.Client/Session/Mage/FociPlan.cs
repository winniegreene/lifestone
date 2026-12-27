using System.Globalization;
using DatReaderWriter.Enums;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Lifestone.ServerTools;

namespace Lifestone.Client.Session.Mage;

/// <summary>One focus the plan buys: the focus, the home vendor who sells it, its price and the numbers behind the answer.</summary>
/// <param name="Focus">The focus (Foci of Enchantment or of Artifice).</param>
/// <param name="Vendor">The home vendor whose stock lists it.</param>
/// <param name="Price">His price in pyreals (ACE's <c>GetSellCost</c>, Vendor.cs 577-585 @95ef426d).</param>
/// <param name="Why">The conditions, read.</param>
public sealed record FocusNeed(ScrivenerFocus Focus, GroundVendor Vendor, int Price, string Why);

/// <summary>
/// Which focus the climber buys next. The owner's ruling (2026-12-10): she buys the focus of each school she casts, before anything else that school's spells need (the gate's scrolls and any component), and never buys the traditional
/// full formula's components. ACE casts a school on the foci formula once the school's focus is in the pack (<c>Player.HasFoci</c>, Player_Spells.cs:451-488 @95ef426d; <c>SpellFormula.GetCurrentFormula</c>, SpellFormula.cs:383-386:
/// the foci formula keeps the scarab and turns the rest into Prismatic Tapers by the spell's power, SpellFormula.cs:340-378). The catalog's order is Enchantment, Artifice, Verdancy, Strife; a starter focus she lost (Life's or War's) comes
/// first. A focus is bought whatever the Burrow gate holds: the gate's conditions do not wait it. The price is the vendor's sell price from the ground's profile (ACE's <c>GetSellCost</c>). Pure: no state is read here, the caller hands
/// in what it holds. The rule is in docs/autopilot-rules.md, "Foci first, and no full-formula components".
/// </summary>
public static class FociPlan
{
    /// <summary>The next focus to buy, or null (with the reason in <paramref name="why"/>).</summary>
    /// <param name="ground">The ground (its home vendors and their prices).</param>
    /// <param name="catalog">The scrivener catalog (its <see cref="ScrivenerCatalog.Foci"/>).</param>
    /// <param name="q">The player's qualities (the school is trained).</param>
    /// <param name="heldOf">How many of a weenie the pack holds, side packs included.</param>
    /// <param name="refused">The foci a vendor refused this session (not tried again).</param>
    /// <param name="why">The decision in words, for the log.</param>
    /// <param name="role">What kind of climber the character is: its starter foci are bought back first; null: the war mage.</param>
    public static FocusNeed? Next(HuntingGround ground, ScrivenerCatalog catalog, PlayerQualities q, Func<uint, int> heldOf, IReadOnlySet<uint> refused, out string why, CharacterRole? role = null)
    {
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(q);
        ArgumentNullException.ThrowIfNull(heldOf);
        ArgumentNullException.ThrowIfNull(refused);
        foreach (var focus in catalog.Foci)
        {
            if ((role ?? CharacterRole.WarMage).StarterFoci.Contains(focus.School) && Buyable(focus, ground, q, heldOf, refused, out _) is { } back)
            {
                why = string.Create(CultureInfo.InvariantCulture, $"{focus.Name} ({focus.Wcid}): a starter focus, not held, {focus.School} trained, sold by {back.Vendor.Name} for {back.Price}: bought back first");
                return back with { Why = why };
            }
        }

        var notes = new List<string>();
        foreach (var focus in catalog.Foci)
        {
            if (Buyable(focus, ground, q, heldOf, refused, out var note) is not { } need)
            {
                notes.Add(note);
                continue;
            }

            why = string.Create(CultureInfo.InvariantCulture, $"{focus.Name} ({focus.Wcid}): {focus.School} trained, not held, sold by {need.Vendor.Name} for {need.Price}: bought before anything else that school's spells need");
            return need with { Why = why };
        }

        why = notes.Count == 0 ? "no focus in the catalog" : string.Join("; ", notes);
        return null;
    }

    /// <summary>True when <paramref name="school"/>'s skill is trained or specialised: a focus or a formula of an untrained school makes nothing castable (ACE refuses an untrained school's cast).</summary>
    public static bool Trained(MagicSchool school, PlayerQualities q)
    {
        var skill = GearCasts.SkillOf(school);
        return skill != 0 && q.TryGetSkill(skill, out var s) && s.AdvancementClass >= SkillRules.TrainedClass;
    }

    /// <summary><paramref name="focus"/> as a buy (its vendor and price, no reason yet) when its school is trained, it is not held, not refused and a home vendor sells it; null with the reason in <paramref name="note"/> otherwise.</summary>
    private static FocusNeed? Buyable(ScrivenerFocus focus, HuntingGround ground, PlayerQualities q, Func<uint, int> heldOf, IReadOnlySet<uint> refused, out string note)
    {
        note = !Trained(focus.School, q) ? focus.Name + ": " + focus.School + " is not trained"
            : heldOf(focus.Wcid) > 0 ? focus.Name + ": held"
            : refused.Contains(focus.Wcid) ? focus.Name + ": refused earlier this session, not tried again"
            : ground.VendorSelling(focus.Wcid) is null || ground.PriceOf(focus.Wcid) is null ? focus.Name + ": no vendor of " + ground.Home.Town + " lists it"
            : string.Empty;
        return note.Length == 0 ? new FocusNeed(focus, ground.VendorSelling(focus.Wcid)!, ground.PriceOf(focus.Wcid)!.Value, string.Empty) : null;
    }

    /// <summary>The foci wcids of the catalog (for a pack scan).</summary>
    /// <param name="catalog">The catalog.</param>
    public static IReadOnlySet<uint> WcidsOf(ScrivenerCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return catalog.Foci.Select(f => f.Wcid).ToHashSet();
    }
}
