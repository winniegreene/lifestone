using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.State;
using Lifestone.Data.CharacterCreation;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.StandIn;

/// <summary>One weenie the stand-in's salvage serves, as ACE's world database holds it.</summary>
/// <param name="Wcid">The weenie class id.</param>
/// <param name="Name">The weenie's name.</param>
/// <param name="ItemType">PropertyInt 1 ItemType.</param>
/// <param name="Material">PropertyInt 131 MaterialType, or null.</param>
/// <param name="Workmanship">PropertyInt 105 ItemWorkmanship, or null.</param>
/// <param name="Value">PropertyInt 19 Value.</param>
/// <param name="Burden">PropertyInt 5 EncumbranceVal.</param>
internal sealed record StandInSalvageWeenie(uint Wcid, string Name, uint ItemType, uint? Material, int? Workmanship, uint Value, ushort Burden)
{
    /// <summary><paramref name="weenie"/> with this weenie's ItemType, MaterialType (header flag 0x80000000), Value, Burden and Workmanship (header flag 0x01000000) as ACE's CreateObject carries them.</summary>
    internal WeenieDesc Apply(WeenieDesc weenie)
    {
        ArgumentNullException.ThrowIfNull(weenie);
        var header = weenie.Header | WeenieHeaderFlags.Value | WeenieHeaderFlags.Burden;
        if (Material is not null)
        {
            header |= WeenieHeaderFlags.MaterialType;
        }

        if (Workmanship is not null)
        {
            header |= WeenieHeaderFlags.Workmanship;
        }

        return weenie with
        {
            Header = header,
            ItemType = ItemType,
            MaterialType = Material,
            Value = Value,
            Burden = Burden,
            Workmanship = Workmanship is { } w ? w : null,
        };
    }
}

/// <summary>
/// The stand-in's salvage (docs/retail-ui.md section 23.20): ACE's <c>Player.HandleSalvaging</c> (<c>WorldObjects/Player_Crafting.cs</c> 124-345) re-expressed over the stand-in's pack and the session's skills, so
/// the salvage window works offline. Placeholder: six weenies of the world database, no trade, no squelch, no bag combining (logged as <c>TODO(salvage-standin-model)</c>).
/// </summary>
internal sealed partial class StandInWorld
{
    /// <summary>The Ust's class id (ACE <c>WeenieClassName.W_TINKERINGTOOL_CLASS</c>, which <c>ToolIsValidUst</c> requires).</summary>
    internal const uint UstWcid = SalvageMaterials.UstWcid;

    /// <summary>ACE's skill ids the salvage reads: Salvaging and the four tinkering skills (<c>Player_Crafting.TinkeringSkills</c>).</summary>
    internal const uint SalvagingSkill = 40, ItemTinkeringSkill = 18, WeaponTinkeringSkill = 28, ArmorTinkeringSkill = 29, MagicItemTinkeringSkill = 30;

    /// <summary>PropertyInt 235 AugmentationBonusSalvage (ACE).</summary>
    internal const uint AugmentationBonusSalvageProperty = 235;

    /// <summary>A salvage bag's MaxStructure (ACE <c>TryAddSalvage</c>'s default; the bag weenies' PropertyInt 91 is 100: SELECT of 20981 and 20989).</summary>
    internal const int BagMaxStructure = 100;

    /// <summary>ACE's cap on a bag's Value (<c>AddSalvage</c>).</summary>
    internal const int BagValueCap = 75000;

    /// <summary>
    /// The weenies the stand-in serves for the salvage window: the read-only SELECT of <c>ace_world</c> (<c>weenie_properties_int</c> types 1 ItemType, 131 MaterialType, 105 ItemWorkmanship, 19 Value, 5 EncumbranceVal;
    /// names from <c>weenie_properties_string</c> type 1). None has a Structure or Retained.
    /// </summary>
    internal static readonly FrozenDictionary<uint, StandInSalvageWeenie> SalvageWeenies = new StandInSalvageWeenie[]
    {
        new(UstWcid, "Ust", SalvageRules.TinkeringToolType, null, null, 10, 10),
        new(53308, "Stormwood Axe", 1, 75, 8, 900, 800),
        new(53312, "Stormwood Mace", 1, 75, 8, 255, 275),
        new(24173, "Jaleh's Leggings", 2, 53, 8, 8500, 975),
        new(20989, "Salvaged Oak", SalvageRules.TinkeringMaterialType, 75, null, 10, 100),
        new(20981, "Salvaged Armoredillo Hide", SalvageRules.TinkeringMaterialType, 53, null, 10, 100),
    }.ToFrozenDictionary(static w => w.Wcid);

    /// <summary>ACE's <c>MaterialSalvage</c> rows for the stand-in's two materials (<c>Player_Crafting.cs</c> 20-100: 53 to 20981, 75 to 20989).</summary>
    internal static readonly FrozenDictionary<uint, uint> BagWcidOf = new Dictionary<uint, uint> { [53] = 20981, [75] = 20989 }.ToFrozenDictionary();

    /// <summary>
    /// The SkillTable's formulas of the five skills (the user's dats, pinned by <c>StandInSalvageTests.The_salvage_skill_formulas_are_the_dats</c>): Salvaging 40 has no attribute part; Item Tinkering 18 is (Focus + Coordination) / 2,
    /// Weapon 28 (Focus + Strength) / 2, Armor 29 (Focus + Endurance) / 2 and Magic Item 30 Focus. The stand-in has no SkillTable of its own (as <c>ManaConversionFormula</c>).
    /// </summary>
    internal static readonly FrozenDictionary<uint, SkillTableFormula> SalvageFormulas = new Dictionary<uint, SkillTableFormula>
    {
        [SalvagingSkill] = SalvageMaterials.Formula,
        [ItemTinkeringSkill] = new(AdditiveBonus: 0, Attribute1Multiplier: 1, Attribute2Multiplier: 1, Divisor: 2, Attribute1: 5, Attribute2: 4),
        [WeaponTinkeringSkill] = new(AdditiveBonus: 0, Attribute1Multiplier: 1, Attribute2Multiplier: 1, Divisor: 2, Attribute1: 5, Attribute2: 1),
        [ArmorTinkeringSkill] = new(AdditiveBonus: 0, Attribute1Multiplier: 1, Attribute2Multiplier: 1, Divisor: 2, Attribute1: 5, Attribute2: 2),
        [MagicItemTinkeringSkill] = new(AdditiveBonus: 0, Attribute1Multiplier: 1, Attribute2Multiplier: 0, Divisor: 1, Attribute1: 5, Attribute2: 0),
    }.ToFrozenDictionary();

    /// <summary>ACE's <c>Player_Crafting.TinkeringSkills</c> in its order (<c>Player_Crafting.cs</c> 116-122); <c>GetMaxSkill</c> starts from the first entry and keeps it on a tie, even at 0.</summary>
    internal static readonly uint[] TinkeringSkillOrder = [ArmorTinkeringSkill, WeaponTinkeringSkill, ItemTinkeringSkill, MagicItemTinkeringSkill];

    /// <summary>How many CreateTinkeringTool the stand-in answered (tests and checks read it).</summary>
    internal int Salvages { get; private set; }

    /// <summary>ACE's units: the client's own reading of <c>CalcNumUnits</c> (<see cref="SalvageMaterials.CalcNumUnits"/>).</summary>
    internal static int CalcNumUnits(int skill, float workmanship, int augs) => SalvageMaterials.CalcNumUnits(skill, workmanship, augs);

    /// <summary>The session's current value of a skill the salvage reads, by <see cref="SkillRules.TryCurrent"/> over the pinned formula (0 when the read model cannot say).</summary>
    internal uint SalvageSkillValue(uint skill) =>
        SalvageFormulas.TryGetValue(skill, out var formula) && SkillRules.TryCurrent(_reducer.State.Self.Qualities, skill, formula, SkillRules.UntrainedClass, out var value) ? value : 0;

    /// <summary>
    /// GameAction 0x027D CreateTinkeringTool (ACE <c>HandleSalvaging</c>): the tool must be the Ust in the stand-in's pack (else WeenieError 0x052A NotASalvageTool; the stand-in has no foreign tools, so 0x04BD
    /// YouDoNotOwnThatSalvageTool needs a Ust it put on the ground, which it does not track); each item in order that the pack holds with a material and a workmanship is salvaged into bags of its material (a new bag per 100 units),
    /// removed (0x0024) and the burden told (0x02CD); then each bag goes in (0x0022, 0x02CD), then one GameEvent 0x02B4 per skill. The bags' CreateObjects arrive after all of that: ACE writes them on its Smartbox queue,
    /// which a tick sends after its UI queue (<c>NetworkSession</c>, <c>GameMessageGroup</c>).
    /// </summary>
    internal OutboundTicket Salvage(uint tool, IReadOnlyList<uint> items)
    {
        Placeholder("salvage-standin-model", "the stand-in's salvage serves six weenies of the world database (a read-only SELECT) and ACE's formula over the session's skills; no trade, no squelch, no bag combining");
        Salvages++;
        var toolEntry = _pack.FirstOrDefault(e => e.Guid == tool);
        if (toolEntry.Guid == 0 || toolEntry.Wcid != UstWcid)
        {
            Later(sink => SalvageError(sink, 0x052A)); // ToolIsValidUst: NotASalvageTool
            return Ticket();
        }

        var q = _reducer.State.Self.Qualities;
        var salvaging = (int)SalvageSkillValue(SalvagingSkill);
        var augs = q.Ints.TryGetValue(AugmentationBonusSalvageProperty, out var a) ? a : 0;
        uint maxTinker = 0;
        var maxTinkerSkill = TinkeringSkillOrder[0];
        var maxTinkerTrained = false;
        foreach (var s in TinkeringSkillOrder)
        {
            var v = SalvageSkillValue(s);
            if (v > maxTinker)
            {
                maxTinker = v;
                maxTinkerSkill = s;
            }
        }

        maxTinkerTrained = q.TryGetSkill(maxTinkerSkill, out var tinkerDesc) && tinkerDesc.AdvancementClass >= SkillRules.TrainedClass;

        var consumed = new List<uint>();
        var bags = new List<(uint Material, int Structure, int Value, float Workmanship, int Items)>();
        var results = new List<(uint Material, uint Skill, uint Amount, float Workmanship, int Items)>();
        foreach (var guid in items)
        {
            var index = _pack.FindIndex(e => e.Guid == guid);
            if (index < 0 || !SalvageWeenies.TryGetValue(_pack[index].Wcid, out var weenie))
            {
                continue; // GetInventoryItem found nothing (or the stand-in knows no row): skipped silently
            }

            if (weenie.Material is not { } material)
            {
                Log?.Warn(SessionLog.Category, "stand-in salvage: " + weenie.Name + " has no material type (ACE logs and skips it)");
                continue;
            }

            if (weenie.ItemType == SalvageRules.TinkeringMaterialType)
            {
                Placeholder("salvage-standin-bags", "a salvage bag sent to the salvage is skipped: the stand-in does not combine bags (ACE adds its Structure)");
                continue;
            }

            if (weenie.Workmanship is not { } work)
            {
                continue; // ACE: no Workmanship, skipped silently
            }

            var stack = Math.Max(1, _pack[index].Stack);
            var workmanship = (float)work; // ACE's Workmanship getter: ItemWorkmanship / NumItemsInMaterial (1 for an item)
            var salvageAmount = CalcNumUnits(salvaging, workmanship, augs) * stack;
            var tinkeringAmount = Math.Min(CalcNumUnits(maxTinkerTrained ? (int)maxTinker : 0, workmanship, 0), (int)Math.Round(workmanship)) * stack;
            var amount = Math.Max(salvageAmount, tinkeringAmount);
            var skill = salvageAmount > tinkeringAmount ? SalvagingSkill : maxTinkerSkill;
            var r = results.FindIndex(x => x.Material == material && x.Skill == skill);
            if (r < 0)
            {
                results.Add((material, skill, 0, 0f, 0));
                r = results.Count - 1;
            }

            results[r] = results[r] with { Amount = results[r].Amount + (uint)amount };
            var remaining = amount;
            while (remaining > 0)
            {
                var b = bags.FindIndex(x => x.Material == material && x.Structure < BagMaxStructure);
                if (b < 0)
                {
                    bags.Add((material, 0, BagBaseValue(material), 0f, 0)); // ACE's new bag starts from its weenie's Value
                    b = bags.Count - 1;
                }

                var added = Math.Min(remaining, BagMaxStructure - bags[b].Structure);
                remaining -= added;
                var valueFactor = (float)added / amount * (salvaging / 387.0f) * (1.0f + (0.25f * augs));
                var addedValue = (int)Math.Round(weenie.Value * valueFactor);
                bags[b] = bags[b] with
                {
                    Structure = bags[b].Structure + added,
                    Value = Math.Min(bags[b].Value + addedValue, BagValueCap), // ACE caps the bag's whole Value, its base included
                    Workmanship = bags[b].Workmanship + (work * stack),
                    Items = bags[b].Items + stack,
                };
                results[r] = results[r] with { Workmanship = results[r].Workmanship + work, Items = results[r].Items + 1 }; // ACE counts the item once per bag it fills
            }

            consumed.Add(guid);
            _pack.RemoveAt(index);
        }

        var owner = _reducer.State.Self.Guid;
        var created = new List<(uint Guid, CreateObjectMsg Message)>();
        foreach (var bag in bags)
        {
            var wcid = BagWcidOf.TryGetValue(bag.Material, out var w) ? w : 0;
            if (wcid == 0 || !SalvageWeenies.TryGetValue(wcid, out var bagWeenie))
            {
                Log?.Warn(SessionLog.Category, "TODO(salvage-standin-bag-row): the stand-in has no salvage bag weenie for material " + bag.Material.ToString(CultureInfo.InvariantCulture) + "; no bag is made");
                continue;
            }

            var guid = _nextItemGuid++;
            var name = "Salvage (" + bag.Structure.ToString(CultureInfo.InvariantCulture) + ")";
            var desc = StandInWeenieArt.Apply(
                bagWeenie.Apply(new WeenieDesc
                {
                    Header = WeenieHeaderFlags.Container | WeenieHeaderFlags.Structure | WeenieHeaderFlags.MaxStructure,
                    Name = name,
                    WeenieClassId = wcid,
                    IconId = StandInWeenieArt.PlaceholderIcon,
                    ItemType = bagWeenie.ItemType,
                    ObjectDescriptionFlags = 0,
                    ContainerId = owner,
                    Structure = (ushort)bag.Structure,
                    MaxStructure = BagMaxStructure,
                }) with { Value = (uint)bag.Value },
                Log);
            _pack.Add(new StandInPackEntry(guid, wcid, name, 1));
            created.Add((guid, new CreateObjectMsg(
                guid,
                ModelData.Empty,
                new PhysicsDesc { Flags = PhysicsDescFlags.CSetup, State = PhysicsState.IgnoreCollisions | PhysicsState.Ethereal, SetupId = StandInWeenieArt.SetupOr(wcid, PlaceholderItemSetup), Timestamps = new PhysicsTimestamps(1, 1, 1, 1, 1, 1, 1, 1, 1) },
                desc)));
        }

        Later(sink =>
        {
            foreach (var guid in consumed)
            {
                AnswerLog.Add("0024");
                sink.OnInventoryRemoveObject(Context(sink), new InventoryRemoveObjectMsg(guid));
                BurdenNow(sink, 0);
            }

            var placement = (uint)Math.Max(0, _pack.Count - created.Count);
            foreach (var (guid, _) in created)
            {
                AnswerLog.Add("0022");
                sink.OnInventoryPutObjInContainer(Context(sink), Header(0x0022), new InventoryPutObjInContainerEvent(guid, owner, placement++, 0));
                BurdenNow(sink, 0);
            }

            foreach (var skill in results.Select(static x => x.Skill).Distinct())
            {
                var lines = results.Where(x => x.Skill == skill).Select(static x => new SalvageResultEntry(x.Material, x.Workmanship / x.Items, x.Amount)).ToImmutableArray();
                AnswerLog.Add("02B4");
                sink.OnSalvageResults(Context(sink), Header(GameEventTypes.SalvageOperationsResult), new SalvageResultsMsg(skill, [], lines, skill == SalvagingSkill ? augs * 25 : 0));
            }

            Later(later =>
            {
                foreach (var (_, message) in created)
                {
                    AnswerLog.Add("F745");
                    later.OnCreateObject(Context(later), message, isUpdate: false);
                }
            });
        });
        return Ticket();
    }

    private static int BagBaseValue(uint material) => BagWcidOf.TryGetValue(material, out var wcid) && SalvageWeenies.TryGetValue(wcid, out var bag) ? (int)bag.Value : 0;

    private void SalvageError(IAcSessionSink sink, uint code)
    {
        AnswerLog.Add("028A");
        sink.OnWeenieError(Context(sink), Header(0x028A), new WeenieErrorEvent(code, null));
    }
}
