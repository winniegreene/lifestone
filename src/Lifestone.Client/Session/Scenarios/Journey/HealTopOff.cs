using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The health part of the walk's top-off in a lull (the owner, 2026-11-24: after a fight on a travel leg she heals to full before she walks on; docs/autopilot-rules.md, "Moving"). Pure: which Heal Self she casts next, or why none.
/// The levels are those her book holds and her pack pays, up to the heal she would cast (<see cref="VitalsMeans.Pick"/> at the ladder's plan chance, the reserve's own pick), each with its roll from the world database
/// (<see cref="BuffStatMods.HealSelf"/>). She casts the highest level whose least roll fits in the health she is missing, so no cast is wasted on its floor; she is full when the missing health is under the least roll of her lowest level.
/// A heal is paid only above the way out's reserve, so the reserve rule stands: under it, the mana comes first.
/// </summary>
internal static class HealTopOff
{
    /// <summary>The Heal Self levels she may cast for the top-off, lowest first (see the class), or empty with <paramref name="why"/>.</summary>
    /// <param name="state">The game state.</param>
    /// <param name="spells">The spell table.</param>
    /// <param name="why">The reading in words.</param>
    public static HealLevel[] Levels(GameState state, IReadOnlyDictionary<uint, SpellInfo> spells, out string why)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(spells);
        var book = state.Self.Spellbook;
        var held = LevelFloor.HeldFor(state, DatReaderWriter.Enums.MagicSchool.LifeMagic);
        var cap = VitalsMeans.Pick(state.Self.Qualities, book, spells, VitalsLine.HealSelf, LadderLoader.WarMage.PlanCastChance, out var pickWhy, held) is { } pick ? pick.Id : 0u;
        var levels = new List<HealLevel>();
        for (var i = 0; i < VitalsMeans.HealSelf.Count; i++)
        {
            var id = VitalsMeans.HealSelf[i];
            if (!book.Knows(id) || !spells.TryGetValue(id, out var info) || BuffStatMods.HealOf(id) is not { } row || (held is not null && LevelFloor.ShortOf(held, info, out _)))
            {
                continue;
            }

            levels.Add(new HealLevel(i, info.Name, GearCasts.ManaCeiling(info, 0), row.Boost, row.Max));
            if (id == cap)
            {
                break; // the heal she would cast is the top
            }

            if (cap == 0)
            {
                break; // no level at the plan chance: the lowest she holds, as the reserve prices it
            }
        }

        why = levels.Count == 0
            ? "her book holds no Heal Self her pack pays: no heal"
            : string.Create(CultureInfo.InvariantCulture, $"Heal Self up to {levels[^1].Name} ({(cap == 0 ? "no level at the plan chance: the lowest she holds; " + pickWhy : "the heal she would cast")})");
        return [.. levels];
    }

    /// <summary>The next heal toward her maximum health (see the class).</summary>
    /// <param name="health">Her health.</param>
    /// <param name="healthMax">Her maximum health.</param>
    /// <param name="mana">Her mana.</param>
    /// <param name="reserve">The way out's reserve (0: none).</param>
    /// <param name="levels">The levels (<see cref="Levels"/>), lowest first.</param>
    public static HealStep Next(uint health, uint healthMax, uint mana, uint reserve, ReadOnlySpan<HealLevel> levels)
    {
        var c = CultureInfo.InvariantCulture;
        var missing = healthMax > health ? healthMax - health : 0u;
        if (levels.Length == 0)
        {
            return new HealStep(HealMove.Full, -1, string.Create(c, $"health {health} of {healthMax}: no Heal Self to cast"));
        }

        if (missing < levels[0].Least)
        {
            return new HealStep(HealMove.Full, -1, string.Create(c, $"health {health} of {healthMax}: full (the {missing} missing is under the least {levels[0].Least} {levels[0].Name} heals)"));
        }

        var pick = 0;
        for (var i = levels.Length - 1; i >= 0; i--)
        {
            if (levels[i].Least <= missing)
            {
                pick = i;
                break;
            }
        }

        var level = levels[pick];
        if (mana < (ulong)level.Ceiling + reserve)
        {
            return new HealStep(HealMove.ManaFirst, pick, string.Create(c, $"health {health} of {healthMax}: {level.Name} costs up to {level.Ceiling}, and mana {mana} would go under the way out's reserve {reserve}: the mana first"));
        }

        return new HealStep(HealMove.Heal, pick, string.Create(c, $"health {health} of {healthMax}: {level.Name} ({level.Least} to {level.Most}) for the {missing} missing, up to {level.Ceiling} mana of {mana} over the reserve {reserve}"));
    }
}

/// <summary>A Heal Self level for the top-off (<see cref="HealTopOff.Levels"/>).</summary>
/// <param name="Index">Its index in <see cref="VitalsMeans.HealSelf"/>.</param>
/// <param name="Name">Its name.</param>
/// <param name="Ceiling">The most it costs (<see cref="GearCasts.ManaCeiling"/>).</param>
/// <param name="Least">The least it heals (the world database's <c>boost</c>).</param>
/// <param name="Most">The most it heals (<c>boost</c> plus <c>boost_variance</c>).</param>
internal readonly record struct HealLevel(int Index, string Name, uint Ceiling, int Least, int Most);

/// <summary>The top-off's next heal move (<see cref="HealTopOff.Next"/>).</summary>
internal enum HealMove : byte
{
    /// <summary>Her health is full (or no Heal Self is held): no heal.</summary>
    Full,

    /// <summary>Heal Self at <see cref="HealStep.Level"/>.</summary>
    Heal,

    /// <summary>A heal is due, but it would take her mana under the way out's reserve: the mana dance first.</summary>
    ManaFirst,
}

/// <summary>A heal step: the move, the level's index in the levels given, and why.</summary>
/// <param name="Move">The move.</param>
/// <param name="Level">The index in the levels, or -1.</param>
/// <param name="Why">The reason with its numbers.</param>
internal readonly record struct HealStep(HealMove Move, int Level, string Why);
