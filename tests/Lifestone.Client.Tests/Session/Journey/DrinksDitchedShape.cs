using DatReaderWriter.Enums;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// M6 sprint (<c>m6-drinks-ditched</c>, docs/session.md section 143): the stamina dance covering her mana on any test state, at <see cref="StaminaDanceTests"/>' level-68 shape: its SpellTable rows of Revitalize Self and Stamina to Mana
/// Self I to VI (each level's scarab in its base formula), both lines in her book, Mana Conversion trained at 264 on Focus and Self 100 (or untrained), and the Foci of Verdancy and what one cast of each level burns in her pack, so the
/// level floor pays every level.
/// </summary>
internal static class DrinksDitchedShape
{
    private static readonly uint[] Presses = [.. VitalsMeans.StaminaToManaSelf.Take(6)];
    private static readonly uint[] Revitalizes = [.. VitalsMeans.RevitalizeSelf.Take(6)];

    /// <summary>The dance's SpellTable rows (<see cref="StaminaDanceTests.Table"/>).</summary>
    public static Dictionary<uint, SpellInfo> Table() => StaminaDanceTests.Table();

    /// <summary>The Foci of Verdancy and what one cast of each level of the dance burns on the foci formula, by weenie class id.</summary>
    /// <param name="table">The dance's rows.</param>
    public static Dictionary<uint, int> PackOf(IReadOnlyDictionary<uint, SpellInfo> table)
    {
        var pack = new Dictionary<uint, int> { [LevelFloor.FocusOf(MagicSchool.LifeMagic)] = 1 };
        for (var level = 0; level < 6; level++)
        {
            foreach (var (component, n) in GearKit.FociFormulaCounts(table[Revitalizes[level]].Formula).Concat(GearKit.FociFormulaCounts(table[Presses[level]].Formula)))
            {
                Assert.True(ComponentWeenies.TryGetByComponent(component, out var weenie), "component " + component);
                pack[weenie.Wcid] = Math.Max(pack.GetValueOrDefault(weenie.Wcid), n);
            }
        }

        return pack;
    }

    /// <summary>
    /// Her qualities for the dance: Focus and Self 100 when no description gave them, Mana Conversion trained (264 on Focus and Self 100) or untrained, the stamina and mana maxima of the shape when none is read, and both lines in
    /// her book.
    /// </summary>
    /// <param name="state">The state.</param>
    /// <param name="manaConversion">False: Mana Conversion untrained, so the dance does not cover her.</param>
    public static void Qualities(GameState state, bool manaConversion = true)
    {
        var q = state.Self.Qualities;
        foreach (var id in (uint[])[MageTemplate.Focus, MageTemplate.Self])
        {
            if (!q.Attributes.ContainsKey(id))
            {
                q.Attributes[id] = new AttributeDesc(id, 0, 100, 0);
            }
        }

        var raw = (int)((q.Attributes[MageTemplate.Focus].Start + q.Attributes[MageTemplate.Focus].Ranks + q.Attributes[MageTemplate.Self].Start + q.Attributes[MageTemplate.Self].Ranks) / 6);
        q.Skills[MageTemplate.ManaConversion] = new SkillDesc(MageTemplate.ManaConversion, (ushort)(264 - raw), 1, manaConversion ? 2u : 1u, 0, 0u, 0, 0); // 264 with the attributes read: (Focus + Self) / 6 + the ranks
        if (!q.TryGetVitalLevels(MageTemplate.MaxStamina, out _, out var stamina) || stamina == 0)
        {
            q.Vitals[MageTemplate.MaxStamina] = new VitalDesc(MageTemplate.MaxStamina, 0, 287, 0, 287);
        }

        if (!q.TryGetVitalLevels(MageTemplate.MaxMana, out _, out var mana) || mana == 0)
        {
            q.Vitals[MageTemplate.MaxMana] = new VitalDesc(MageTemplate.MaxMana, 0, 291, 0, 391);
        }

        foreach (var id in Presses.Concat(Revitalizes))
        {
            state.Self.Spellbook.Learn(id);
        }
    }

    /// <summary>The shape's pack for a rig whose pack is described already: each stack an F745 into the main pack and its put, as a buy arrives.</summary>
    /// <param name="r">The rig.</param>
    /// <param name="table">The dance's rows.</param>
    /// <param name="firstGuid">The first guid to use.</param>
    public static void Arrive(WorldActionRig r, IReadOnlyDictionary<uint, SpellInfo> table, uint firstGuid)
    {
        var guid = firstGuid;
        foreach (var (wcid, count) in PackOf(table))
        {
            var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: "Dance stack " + wcid);
            r.H.R.Reducer.OnCreateObject(r.H.R.Context, basis with { Weenie = basis.Weenie with { Header = WeenieHeaderFlags.Container | WeenieHeaderFlags.StackSize, ContainerId = WorldActionRig.Player, WeenieClassId = wcid, ItemType = 0x1000, StackSize = (ushort)count } }, isUpdate: false);
            var put = guid;
            r.Server((p, seq) => AceM3Writers.PutObjInContainer(p, seq, put, WorldActionRig.Player, 0, 0));
            guid++;
        }

        r.Tick();
    }
}
