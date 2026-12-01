using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Rating;

/// <summary>
/// The seven elements the rating indexes by, in the order of ACE's DamageType bits (ACE.Entity/Enum/DamageType.cs @95ef426d): index i is bit <c>1 &lt;&lt; i</c>. The names are the keys of
/// <see cref="WarSpellData.BoltLineIds"/> and of the bestiary's resistances. See docs/rating.md.
/// </summary>
public static class RatingElements
{
    public const int Count = 7;

    public static IReadOnlyList<string> Names { get; } = ["slash", "pierce", "bludgeon", "cold", "fire", "acid", "electric"];

    public static uint BitOf(int element) => 1u << element;

    /// <summary>The index of an element's name, or -1.</summary>
    public static int IndexOf(string element) => IndexIn(Names, element);

    /// <summary>The index of the lowest DamageType bit of <paramref name="bits"/> among the seven, or -1 (nether, health and the others are not rated).</summary>
    public static int IndexOfBits(uint bits)
    {
        for (var i = 0; i < Count; i++)
        {
            if ((bits & (1u << i)) != 0)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>A kind's resistance to an element (<see cref="Bestiary.ResistOf"/>: the world database's, ACE's 1 where it records none, Creature_Properties.cs:185-205).</summary>
    public static double ResistOf(uint wcid, int element) => Bestiary.ResistOf(wcid, Names[element]);

    private static int IndexIn(IReadOnlyList<string> names, string name)
    {
        for (var i = 0; i < names.Count; i++)
        {
            if (string.Equals(names[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }
}
