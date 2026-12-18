using System.Globalization;
using DatReaderWriter.Enums;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Mage;

/// <summary>What a school order asks: the school, and the word the person or the instruction named it by.</summary>
/// <param name="School">The ordered school.</param>
/// <param name="Word">The short word (<see cref="SchoolLearnPlan.WordOf"/>), for the log and the order's name.</param>
public sealed record SchoolAsk(MagicSchool School, string Word);

/// <summary>What the school order says of one spell (<see cref="SchoolLearnPlan"/>).</summary>
public enum SchoolVerdict
{
    /// <summary>A home scrivener sells it: its scroll is bought on a trip and read.</summary>
    Buy,

    /// <summary>A scroll of it is in the pack: read, nothing bought.</summary>
    ReadHeld,

    /// <summary>The book holds it.</summary>
    Known,

    /// <summary>The trip reads it already (the ground's list or the spell plan's): not planned twice.</summary>
    OnTrip,

    /// <summary>
    /// Sold only off home, and the Town Network admits no trip to a town that sells it (<see cref="SchoolFarChoice.Stop"/>): named in the order's report and left, never counted in its price.
    /// </summary>
    OffHome,

    /// <summary>Sold only off home: its scroll is bought in the town the Town Network takes her to (<see cref="SchoolPick.Far"/>), one town a trip, and read there.</summary>
    Far,

    /// <summary>ACE would refuse the read now (<c>Player.CanReadScroll</c>: the school's skill is under the power less 50): not bought, named in the report.</summary>
    Unreadable,

    /// <summary>A read of it was refused earlier this session (ACE's answer): its scroll is kept and never bought again.</summary>
    RefusedBefore,

    /// <summary>No catalog scrivener sells it.</summary>
    Unsold,

    /// <summary>Waits for the next trip: the pack's room or the burden line of this trip is spent, or (a far scroll) its town is not the trip's one town. It is part of the order's price.</summary>
    Room,
}

/// <summary>The town the Town Network takes the order to for one spell no home scrivener sells.</summary>
/// <param name="Plan">The trip (<see cref="TownNetworkTrip.Choose"/>): the town, the scrivener, the portals out and the way home.</param>
/// <param name="Price">The scrivener's price for the scroll (<see cref="Scrivener.PriceOf"/>).</param>
public sealed record SchoolFar(TownTripPlan Plan, int Price)
{
    /// <summary>The town.</summary>
    public string Town => Plan.Candidate.Town;

    /// <summary>The scrivener's weenie class.</summary>
    public uint VendorWcid => Plan.Candidate.Wcid;
}

/// <summary>The Town Network's answer for one spell no home scrivener sells.</summary>
/// <param name="Far">The town and the price, or null when no trip is admitted.</param>
/// <param name="Why">The choice and every refusal in one line (<see cref="TownTripChoice.Why"/>).</param>
/// <param name="Stop">The named stop when no trip is admitted (<c>town-network:no-town</c>, <c>TODO(door-lever)</c>), else null.</param>
public sealed record SchoolFarChoice(SchoolFar? Far, string Why, string? Stop);

/// <summary>One spell of the school and what the order does with it.</summary>
/// <param name="Spell">The stock spell (name, line, level, scroll, Value).</param>
/// <param name="Power">The SpellTable's power.</param>
/// <param name="Verdict">What the order says.</param>
/// <param name="VendorWcid">The home scrivener's weenie class (0 when none sells it at home).</param>
/// <param name="Price">The price at the scrivener (<see cref="Scrivener.PriceOf"/>), at home or in the town; 0 for a scroll held or a spell not bought.</param>
/// <param name="Why">The numbers.</param>
/// <param name="Far">The town the Town Network takes her to, for a far scroll (<see cref="SchoolVerdict.Far"/>, or a <see cref="SchoolVerdict.Room"/> one that waits); else null.</param>
public sealed record SchoolPick(ScrivenerStockSpell Spell, uint Power, SchoolVerdict Verdict, uint VendorWcid, int Price, string Why, SchoolFar? Far = null)
{
    /// <summary>The verdict as the log's token (kebab case).</summary>
    public string Token => SchoolLearnPlan.Token(Verdict);
}

/// <summary>The school order's answer for every spell of the school the scriveners sell, with the purse's numbers.</summary>
/// <param name="School">The school.</param>
/// <param name="Trained">False when the school is not trained: nothing is planned, the order is refused <c>untrained</c>.</param>
/// <param name="Picks">Every spell of the school the stock holds, in the stock's line order and each line's levels low to high.</param>
/// <param name="Purse">Her coin and the faces of her trade notes.</param>
public sealed record SchoolLearnResult(MagicSchool School, bool Trained, IReadOnlyList<SchoolPick> Picks, long Purse)
{
    /// <summary>The scrolls this trip buys at home, in order.</summary>
    public IReadOnlyList<SchoolPick> Buys => [.. Picks.Where(p => p.Verdict == SchoolVerdict.Buy)];

    /// <summary>The scrolls this trip buys in a town of the Town Network, in order (one town).</summary>
    public IReadOnlyList<SchoolPick> Fars => [.. Picks.Where(p => p.Verdict == SchoolVerdict.Far)];

    /// <summary>The scrolls held, read on this trip.</summary>
    public IReadOnlyList<SchoolPick> Held => [.. Picks.Where(p => p.Verdict == SchoolVerdict.ReadHeld)];

    /// <summary>The spells the order still has to learn: bought now, held, waiting for room, or read by the trip already.</summary>
    public int ToLearn => Picks.Count(p => p.Verdict is SchoolVerdict.Buy or SchoolVerdict.Far or SchoolVerdict.ReadHeld or SchoolVerdict.Room or SchoolVerdict.OnTrip);

    /// <summary>The school's spells the book holds.</summary>
    public int Known => Picks.Count(p => p.Verdict == SchoolVerdict.Known);

    /// <summary>
    /// What the order costs in all: every scroll still to buy, at home or in a town of the Town Network, this trip's and the ones that wait. A scroll held costs nothing; a spell no town admitted a trip for or one ACE will not let her read is no part of it.
    /// </summary>
    public long Cost => Picks.Where(p => p.Verdict is SchoolVerdict.Buy or SchoolVerdict.Far or SchoolVerdict.Room).Sum(p => (long)p.Price);

    /// <summary>True when the purse pays <see cref="Cost"/> (the order's all-or-nothing question).</summary>
    public bool Affordable => Purse >= Cost;

    /// <summary>The count of one verdict.</summary>
    /// <param name="verdict">The verdict.</param>
    public int Count(SchoolVerdict verdict) => Picks.Count(p => p.Verdict == verdict);

    /// <summary>The summary line's fields.</summary>
    public string Summary => string.Create(
        CultureInfo.InvariantCulture,
        $"{SchoolLearnPlan.NameOf(School)}: {Picks.Count} spell(s) sold, known {Known}, to learn {ToLearn} (buy {Count(SchoolVerdict.Buy)} at home now, {Count(SchoolVerdict.Far)} in a town now, wait {Count(SchoolVerdict.Room)}, held {Count(SchoolVerdict.ReadHeld)}, the trip's own {Count(SchoolVerdict.OnTrip)}), left: off home with no trip admitted {Count(SchoolVerdict.OffHome)}, unreadable {Count(SchoolVerdict.Unreadable)}, refused earlier {Count(SchoolVerdict.RefusedBefore)}, unsold {Count(SchoolVerdict.Unsold)}; the order costs {Cost} against the purse {Purse}");
}

/// <summary>
/// The school order (the owner, 2026-12-18: an order to buy every unknown spell of one school, or refuse when she cannot pay for all of it): <c>/learn school &lt;school&gt;</c> and the instruction kind <c>learn</c> with <c>school</c>. Every spell of
/// the school that a catalog scrivener sells and her book lacks is learned, every level, not the one level the every-spell rule (<see cref="EverySpellPlan"/>) buys of a line. Pure: the order's check before, the trip's step and the check after each
/// read their inputs live and ask this one rule, so the three agree.
/// <list type="bullet">
/// <item><b>Which.</b> Each spell of the stock (<see cref="ScrivenerStock"/>: levels I to VI; the stock holds no VII, which is the loot's) whose SpellTable school is the ordered one. A weakening spell is included: the order asks for every spell, and the every-spell rule's
/// omission of the lines that only weaken is that rule's own.</item>
/// <item><b>What it buys.</b> A home scrivener's scroll, at his price; a spell sold only off home (levels V and VI) is bought in the town the Town Network takes her to (<see cref="TownScrollChoice"/>), at that scrivener's price, one town a trip.
/// A spell no town admits a trip for, and a spell ACE will not let her read yet, are named and left; a spell the trip reads already is not planned twice, a scroll held is read.</item>
/// <item><b>What she pays.</b> All or nothing: <see cref="SchoolLearnResult.Affordable"/> asks the purse (coin and the faces of the trade notes) against <see cref="SchoolLearnResult.Cost"/>, the whole of it, home and towns together. The trip's own room and
/// burden line, and the one town a trip, split the buying over trips, never the question.</item>
/// </list>
/// </summary>
public static class SchoolLearnPlan
{
    /// <summary>The schools the order knows, by the word the chat and the instruction take, in the help's order. A school with no skill in the character's template (Void) is not here.</summary>
    public static IReadOnlyList<(string Word, MagicSchool School)> Schools { get; } =
    [
        ("war", MagicSchool.WarMagic),
        ("life", MagicSchool.LifeMagic),
        ("item", MagicSchool.ItemEnchantment),
        ("creature", MagicSchool.CreatureEnchantment),
    ];

    /// <summary>The words as the instruction's choice lists them.</summary>
    public static IReadOnlyList<string> Words { get; } = [.. Schools.Select(s => s.Word)];

    /// <summary>
    /// The school a word names: the short word (<c>war</c>), the school's name with its hyphen or underscore (<c>war-magic</c>, <c>item_enchantment</c>) or run together (<c>warmagic</c>); case is ignored.
    /// </summary>
    /// <param name="word">The word.</param>
    /// <param name="school">The school.</param>
    public static bool TryParse(string? word, out MagicSchool school)
    {
        school = default;
        if (string.IsNullOrWhiteSpace(word))
        {
            return false;
        }

        var key = word.Trim().ToLowerInvariant().Replace("-", string.Empty, StringComparison.Ordinal).Replace("_", string.Empty, StringComparison.Ordinal);
        foreach (var (w, s) in Schools)
        {
            if (key == w || key == NameOf(s).ToLowerInvariant().Replace(" ", string.Empty, StringComparison.Ordinal))
            {
                school = s;
                return true;
            }
        }

        return false;
    }

    /// <summary>The short word of a school (<c>war</c>), or its enum name for a school the order does not know.</summary>
    /// <param name="school">The school.</param>
    public static string WordOf(MagicSchool school) => Schools.FirstOrDefault(s => s.School == school).Word ?? school.ToString().ToLowerInvariant();

    /// <summary>The school's name as the game shows it.</summary>
    /// <param name="school">The school.</param>
    public static string NameOf(MagicSchool school) => school switch
    {
        MagicSchool.WarMagic => "War Magic",
        MagicSchool.LifeMagic => "Life Magic",
        MagicSchool.ItemEnchantment => "Item Enchantment",
        MagicSchool.CreatureEnchantment => "Creature Enchantment",
        _ => school.ToString(),
    };

    /// <summary>The rule's answer for every spell of <paramref name="school"/> the stock sells (see the class). Allocates: once a check.</summary>
    /// <param name="input">The inputs (the every-spell rule's, read live: the book, the SpellTable's facts, the standing skill, the catalog, the home vendors, the purse, the room).</param>
    /// <param name="school">The ordered school.</param>
    /// <param name="readRefusal">Why ACE would refuse the read of a spell of this power now (<c>ResupplyRun.CanRead</c> over her current skill), or null when it lets her read it.</param>
    /// <param name="far">The Town Network's town for a spell no home scrivener sells (<see cref="TownScrollChoice.SchoolFar"/>).</param>
    public static SchoolLearnResult Plan(EverySpellInput input, MagicSchool school, Func<uint, string?> readRefusal, Func<ScrivenerStockSpell, SchoolFarChoice> far)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(readRefusal);
        ArgumentNullException.ThrowIfNull(far);
        if (input.Skill(school) is null)
        {
            return new SchoolLearnResult(school, false, [], input.Purse);
        }

        var c = CultureInfo.InvariantCulture;
        var stock = input.Catalog.Stock;
        var picks = new List<SchoolPick>();
        var homeCount = 0;
        long homeBurden = 0;
        foreach (var line in stock.LineNames)
        {
            foreach (var spell in stock.LineSpells(line))
            {
                if (input.Fact(spell.SpellId) is not { } fact)
                {
                    continue; // the SpellTable given to the trip lacks it: its school is unknown, so it is not this school's by any reading
                }

                if (fact.School != school)
                {
                    continue;
                }

                var pick = Judge(input, spell, fact, readRefusal, far);
                if (pick.Verdict == SchoolVerdict.Buy)
                {
                    var burden = spell.Burden;
                    if (homeCount + 1 > input.Room || homeBurden + burden > input.BurdenRoom)
                    {
                        pick = pick with { Verdict = SchoolVerdict.Room, Why = pick.Why + string.Create(c, $"; waits for the next trip: the walk takes {homeCount} scroll(s) already, the room is {(input.Room == int.MaxValue ? "open" : input.Room.ToString(c))} and the burden {homeBurden} + {burden} against {(input.BurdenRoom == long.MaxValue ? "no line" : input.BurdenRoom.ToString(c))}") };
                    }
                    else
                    {
                        (homeCount, homeBurden) = (homeCount + 1, homeBurden + burden);
                    }
                }

                picks.Add(pick);
            }
        }

        return new SchoolLearnResult(school, true, OneTown(picks, input), input.Purse);
    }

    /// <summary>
    /// A trip goes to one town (<c>ResupplyRun.TownLearnTrip</c>): the far scrolls of the first town in name order are the trip's, as many as the room and the burden line take, and the other towns' wait. They all stay in the price.
    /// </summary>
    private static List<SchoolPick> OneTown(List<SchoolPick> picks, EverySpellInput input)
    {
        var c = CultureInfo.InvariantCulture;
        var town = picks.Where(p => p.Verdict == SchoolVerdict.Far).Select(p => p.Far!.Town).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).FirstOrDefault();
        var count = 0;
        long burden = 0;
        for (var i = 0; i < picks.Count; i++)
        {
            var pick = picks[i];
            if (pick.Verdict != SchoolVerdict.Far)
            {
                continue;
            }

            if (pick.Far!.Town != town)
            {
                picks[i] = pick with { Verdict = SchoolVerdict.Room, Why = pick.Why + "; waits for a later trip: a trip goes to one town and this one's is " + town };
            }
            else if (count + 1 > input.Room || burden + pick.Spell.Burden > input.BurdenRoom)
            {
                picks[i] = pick with { Verdict = SchoolVerdict.Room, Why = pick.Why + string.Create(c, $"; waits for the next trip: the town trip takes {count} scroll(s) already, the room is {(input.Room == int.MaxValue ? "open" : input.Room.ToString(c))} and the burden {burden} + {pick.Spell.Burden} against {(input.BurdenRoom == long.MaxValue ? "no line" : input.BurdenRoom.ToString(c))}") };
            }
            else
            {
                (count, burden) = (count + 1, burden + pick.Spell.Burden);
            }
        }

        return picks;
    }

    private static SchoolPick Judge(EverySpellInput input, ScrivenerStockSpell spell, EverySpellFact fact, Func<uint, string?> readRefusal, Func<ScrivenerStockSpell, SchoolFarChoice> farOf)
    {
        var c = CultureInfo.InvariantCulture;
        var name = string.Create(c, $"{spell.Name} ({spell.SpellId}, power {fact.Power})");
        SchoolPick Say(SchoolVerdict verdict, string why, uint vendor = 0, int price = 0) => new(spell, fact.Power, verdict, vendor, price, name + ": " + why);
        if (input.Knows(spell.SpellId))
        {
            return Say(SchoolVerdict.Known, "the book holds it");
        }

        if (input.OnTrip.Contains(spell.SpellId))
        {
            return Say(SchoolVerdict.OnTrip, "the trip reads it already (the ground's list or the spell plan)");
        }

        if (input.RefusedBefore(spell.SpellId))
        {
            return Say(SchoolVerdict.RefusedBefore, "its read was refused earlier this session: the scroll is kept, never bought again");
        }

        if (readRefusal(fact.Power) is { } refused)
        {
            return Say(SchoolVerdict.Unreadable, "ACE would refuse the read (" + refused + "): left");
        }

        var sellers = spell.Sellers.Where(s => input.Catalog.ScrivenerOf(s.VendorWcid) is not null).ToList();
        if (sellers.Count == 0)
        {
            return Say(SchoolVerdict.Unsold, "no scrivener of the catalog sells it");
        }

        var home = sellers.FirstOrDefault(s => input.AtHome(s.VendorWcid));
        if (input.Held(spell.ScrollWcid))
        {
            return Say(SchoolVerdict.ReadHeld, string.Create(c, $"a scroll (weenie {spell.ScrollWcid}) is in the pack: read, nothing bought"), home?.VendorWcid ?? 0);
        }

        if (home is null)
        {
            var towns = string.Join(", ", input.Catalog.Scriveners.Where(s => sellers.Any(x => x.VendorWcid == s.Wcid)).SelectMany(s => s.Places).Select(p => p.Town).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
            var answer = farOf(spell);
            if (answer.Far is not { } far)
            {
                return Say(SchoolVerdict.OffHome, $"sold only off home ({towns}) and no trip by the Town Network is admitted ({answer.Stop ?? "no town"}: {answer.Why}): left");
            }

            return new SchoolPick(spell, fact.Power, SchoolVerdict.Far, far.VendorWcid, far.Price, string.Create(c, $"{name}: {far.Price} pyreals at {far.Plan.Candidate.Name} (0x{far.Plan.Candidate.Vendor.Guid:X8}) in {far.Town}, sold only off home ({towns}): by the Town Network (hops {far.Plan.HopKeys}, home by {far.Plan.Home})"), far);
        }

        var scrivener = input.Catalog.ScrivenerOf(home.VendorWcid)!;
        var price = scrivener.PriceOf(spell.ScrollValue);
        return Say(SchoolVerdict.Buy, string.Create(c, $"{price} pyreals at {scrivener.Name} ({home.VendorWcid}, create-list row {home.CreateListId}) at home"), home.VendorWcid, price);
    }

    /// <summary>The verdict as the log's token (kebab case).</summary>
    /// <param name="verdict">The verdict.</param>
    public static string Token(SchoolVerdict verdict) => verdict switch
    {
        SchoolVerdict.Buy => "buy",
        SchoolVerdict.ReadHeld => "read-held",
        SchoolVerdict.Known => "known",
        SchoolVerdict.OnTrip => "on-trip",
        SchoolVerdict.OffHome => "off-home",
        SchoolVerdict.Far => "far",
        SchoolVerdict.Unreadable => "unreadable",
        SchoolVerdict.RefusedBefore => "refused-before",
        SchoolVerdict.Unsold => "unsold",
        SchoolVerdict.Room => "room",
        _ => "other",
    };
}
