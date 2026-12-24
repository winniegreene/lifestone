using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Vitals;

/// <summary>A healing kit or a drink in the pack, as the server describes it.</summary>
/// <param name="Guid">Its guid.</param>
/// <param name="Name">Its name.</param>
/// <param name="IsKit">True for a healing kit, false for a drink or a food.</param>
/// <param name="Vital">The vital it gives back, one of <see cref="Remedies"/>' three.</param>
/// <param name="Boost">Its BoostValue: what a drink gives back, and what a kit adds to his Healing.</param>
/// <param name="Mod">A kit's HealkitMod, 1 where it states none.</param>
/// <param name="Left">A kit's uses, or the drinks in the stack.</param>
public readonly record struct Remedy(uint Guid, string Name, bool IsKit, int Vital, int Boost, double Mod, int Left);

/// <summary>
/// The kits and the drinks he holds, found by what the server says of them and never by a list of ids. The object's description says that it is a kit or a food; its appraisal says which vital it gives back and how much
/// (docs/hazzard.md, "How he stays alive").
/// </summary>
public static class Remedies
{
    /// <summary>ACE's <c>PropertyAttribute2nd</c> of a BoosterEnum.</summary>
    public const int Health = 2, Stamina = 4, Mana = 6;

    /// <summary>ACE's <c>ObjectDescriptionFlag</c>: Food (set by <c>Food.SetEphemeralValues</c>, Food.cs:35) and Healer (Healer.cs:46 @95ef426d).</summary>
    public const uint FoodFlag = 0x8000, HealerFlag = 0x10000;

    /// <summary>HealkitMod, a PropertyFloat.</summary>
    private const uint HealkitMod = 100;

    /// <summary>True when <paramref name="o"/> is a kit or a food.</summary>
    public static bool Is(WorldObject o) => (o.DescriptionFlags & (FoodFlag | HealerFlag)) != 0;

    /// <summary>What the server says of <paramref name="o"/>, or null: it is no kit and no food, nothing is left of it, it gives no vital back, or it was not appraised yet.</summary>
    public static Remedy? Of(GameState state, WorldObject o)
    {
        if (!Is(o) || !state.Appraisals.TryGet(o.Guid, out var a) || a.IsNotFound || a.BoostedVital is not (Health or Stamina or Mana) || a.HealingBoost is not { } boost)
        {
            return null;
        }

        var kit = (o.DescriptionFlags & HealerFlag) != 0;
        var inventory = state.Self.Inventory;
        var left = !kit ? inventory.TryGetStack(o.Guid, out var size, out _) ? (int)Math.Min(size, int.MaxValue) : o.Weenie.StackSize ?? 1
            : inventory.TryGetInt(o.Guid, AppraisalIds.Structure, out var uses) ? uses : o.Weenie.Structure ?? a.UsesLeft ?? 1;
        return left > 0 && (kit || boost > 0) ? new Remedy(o.Guid, o.Name ?? (kit ? "healing kit" : "drink"), kit, a.BoostedVital.Value, boost, kit ? a.Float(HealkitMod) ?? 1 : 1, left) : null;
    }

    /// <summary>The uses his kits of health have left, and those of a full one: the largest of them, where he holds more than one kind.</summary>
    /// <param name="state">The read model.</param>
    /// <param name="scratch">A reusable list.</param>
    /// <param name="held">Another; the health kits and drinks he holds after it.</param>
    public static (int Left, int Full) KitUses(GameState state, List<uint> scratch, List<Remedy> held)
    {
        Held(state, scratch, Health, held, out _);
        var (left, full) = (0, 0);
        foreach (var it in held)
        {
            if (it.IsKit)
            {
                var most = state.Objects.TryGet(it.Guid, out var o) && o.Weenie.MaxStructure is { } uses ? uses : state.Appraisals.TryGet(it.Guid, out var a) ? a.MaxUses ?? it.Left : it.Left;
                (left, full) = (left + it.Left, Math.Max(full, most));
            }
        }

        return (left, full);
    }

    /// <summary>The stamina drinks he holds, for a race that counts on them (<see cref="RaceStamina"/>): a kit is none of them, as it can fail.</summary>
    /// <param name="state">The read model.</param>
    /// <param name="scratch">A reusable list.</param>
    /// <param name="held">Another.</param>
    public static StaminaDrinks StaminaDrinksOf(GameState state, List<uint> scratch, List<Remedy> held)
    {
        Held(state, scratch, Stamina, held, out _);
        var (count, gift) = (0, 0.0);
        foreach (var it in held)
        {
            (count, gift) = it.IsKit ? (count, gift) : (count + it.Left, gift + ((double)it.Left * it.Boost));
        }

        return count == 0 ? default : new StaminaDrinks(count, gift / count, RemedyTimes.Drink(state.Self.Qualities.CombatMode).Whole);
    }

    /// <summary>Fills <paramref name="held"/> with the remedies of <paramref name="vital"/> in the pack and the side packs. <paramref name="unread"/> is one that was never appraised, or 0.</summary>
    /// <param name="state">The read model.</param>
    /// <param name="scratch">A reusable list.</param>
    /// <param name="vital">The vital to give back.</param>
    /// <param name="held">What is held of it.</param>
    /// <param name="unread">A kit or a food whose appraisal the client does not hold.</param>
    /// <param name="skip">What is not worth asking about again.</param>
    public static void Held(GameState state, List<uint> scratch, int vital, List<Remedy> held, out uint unread, IReadOnlySet<uint>? skip = null)
    {
        held.Clear();
        unread = 0;
        GearInventory.Collect(state, scratch);
        for (var i = 0; i < scratch.Count; i++)
        {
            if (!state.Objects.TryGet(scratch[i], out var o) || !Is(o))
            {
                continue;
            }

            if (!state.Appraisals.TryGet(o.Guid, out _))
            {
                unread = unread == 0 && skip?.Contains(o.Guid) != true ? o.Guid : unread;
            }
            else if (Of(state, o) is { } remedy && remedy.Vital == vital)
            {
                held.Add(remedy);
            }
        }
    }
}
