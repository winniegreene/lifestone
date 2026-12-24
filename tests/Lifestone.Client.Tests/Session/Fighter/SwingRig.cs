using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.Dat;
using Lifestone.Data.Magic;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>The swordsman in the live state as the server's messages put him there: his qualities, what is on him, what he holds and what an appraisal of it said.</summary>
internal sealed class SwingRig
{
    public const uint Sword = 0x80000010, Shield = 0x80000011, Helm = 0x80000012;

    /// <summary>The spells on him: the creature lines and the weapon auras of the buff bot's sword round, and those his plate and the Sword of Lost Light cast on him.</summary>
    public static readonly uint[] Round = [2086, 2058, 2080, 2308, 5996, 6013, 6030], Plate = [1328, 1350, 1374, 1398], SwordOwn = [1614, 1590, 1624], RoundAuras = [5996, 6013, 6030];

    // SELECT id, stat_Mod_Type, stat_Mod_Key, stat_Mod_Val FROM spell
    private static readonly Dictionary<uint, (uint Type, uint Key, float Value)> Mods = new()
    {
        [1328] = (0x9001, 1, 15), // Strength Self II
        [1350] = (0x9001, 2, 15), // Endurance Self II
        [1374] = (0x9001, 4, 15), // Coordination Self II
        [1398] = (0x9001, 3, 15), // Quickness Self II
        [2086] = (0x9001, 1, 40), // Might of the 5 Mules
        [2058] = (0x9001, 4, 40), // Boon of Refinement
        [2080] = (0x9001, 3, 40), // Ogfoot
        [2308] = (0x9010, 44, 40), // Heavy Weapon Mastery Other VII
        [1614] = (0x2009004, 360, 12), // Aura of Blood Drinker Self IV
        [1590] = (0x2009008, 168, 0.1f), // Aura of Heart Seeker Self IV
        [1624] = (0x2009004, 361, -30), // Aura of Swift Killer Self III
        [5996] = (0x2009004, 360, 22), // Aura of Blood Drinker Other VII
        [6013] = (0x2009008, 168, 0.17f), // Aura of Heart Seeker Other VII
        [6030] = (0x2009004, 361, -70), // Aura of Swift Killer Other VII
    };

    private readonly ReducerHarness _h = new(track: false);
    private readonly IReadOnlyDictionary<uint, SpellInfo> _spells;
    private uint _sequence;

    public SwingRig(DatSet dats)
    {
        _spells = SpellTableData.Load(dats).Spells;
        _h.EnterWorld();
    }

    public GameState State => _h.State;

    /// <summary>The stamina <see cref="Is"/> sends him with: his own Endurance unless a test says otherwise, and none at all when <see cref="SendsStamina"/> is false.</summary>
    public uint? Stamina { get; set; }

    public bool SendsStamina { get; set; } = true;

    /// <summary>The spell the next appraisals say the item casts on a strike.</summary>
    public uint? Casts { get; set; }

    /// <summary>His qualities, sent whole: his attributes and Heavy Weapons without enchantments, the +5 to every skill he was created with (Jack of All Trades), and the spells on him.</summary>
    public void Is(int strength, int coordination, int quickness, int endurance, int heavy, IEnumerable<uint> on, params (uint Id, int Value)[] ints)
    {
        var points = heavy - (int)Math.Round((strength + coordination) / 3.0); // the skill's formula in the dats: a third of the two together
        _h.Reducer.OnPlayerDescription(_h.Context, Header(GameEventTypes.PlayerDescription), new PlayerDescriptionMsg
        {
            Attributes = [Of(1, strength), Of(2, endurance), Of(3, quickness), Of(4, coordination), Of(5, 100), Of(6, 10)],
            Vitals = SendsStamina ? [new VitalDesc(3, 0, 0, 0, Stamina ?? (uint)endurance)] : [],
            Skills = [new SkillDesc(44, (ushort)(points - 10), 0, 3, 0, 10, 0, 0)],
            IntProperties = ints.Append((Id: SkillRules.JackOfAllTradesProperty, Value: 1)).ToImmutableDictionary(i => i.Id, i => i.Value),
            Enchantments = [.. on.Select(Standing)],
            EnchantmentMask = (uint)EnchantmentBucket.Additive,
            Equipped = [.. State.Self.Inventory.Equipped.Select(e => new EquippedDesc(e.Guid, e.Location, e.Priority))],
        });
        static AttributeDesc Of(uint id, int value) => new(id, 0, (uint)value, 0);
    }

    /// <summary>An item the server describes: a melee weapon, or a piece of armour, which a shield is.</summary>
    public void Has(uint guid, string name, int burden, bool armour = false)
    {
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: name, itemType: armour ? 0x2u : 0x1);
        _h.Reducer.OnCreateObject(_h.Context, basis with { Weenie = basis.Weenie with { Burden = (ushort)burden, Header = basis.Weenie.Header | WeenieHeaderFlags.Burden } }, isUpdate: false);
    }

    public void Wields(uint guid, EquipMask at) =>
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(_h.Context, AceM3Writers.WieldObject(ReducerHarness.PlayerGuid, ++_sequence, guid, (int)at), _h.Reducer).Outcome);

    /// <summary>The server's answer to an appraisal of <paramref name="guid"/>.</summary>
    public void Shows(uint guid, AppraisalWeaponProfile? weapon, string description = "", params (uint Id, double Value)[] numbers) =>
        _h.Reducer.OnIdentifyResponse(_h.Context, Header(GameEventTypes.IdentifyObjectResponse), new IdentifyResponseMsg(
            guid,
            IdentifyResponseFlags.IntStatsTable | IdentifyResponseFlags.FloatStatsTable | IdentifyResponseFlags.StringStatsTable | (weapon is null ? 0 : IdentifyResponseFlags.WeaponProfile),
            true,
            numbers.Where(n => !Floats.Contains(n.Id)).ToImmutableDictionary(n => n.Id, n => (int)n.Value),
            ImmutableDictionary<uint, long>.Empty,
            ImmutableDictionary<uint, bool>.Empty,
            numbers.Where(n => Floats.Contains(n.Id)).ToImmutableDictionary(n => n.Id, n => n.Value),
            ImmutableDictionary<uint, string>.Empty.Add(AppraisalIds.LongDescription, description),
            Casts is { } spell ? ImmutableDictionary<uint, uint>.Empty.Add(55, spell) : ImmutableDictionary<uint, uint>.Empty, // ProcSpell
            [],
            null,
            null,
            weapon,
            null,
            null,
            null,
            null,
            null));

    /// <summary>A Heavy Weapons sword as ACE's WeaponProfile shows it.</summary>
    public static AppraisalWeaponProfile Profile(double damage, uint time, double offence, uint type = 0x3, double variance = 0.5, uint skill = 44) => new(type, time, skill, (uint)damage, variance, 1, 0, 0, offence, 0);

    private static readonly uint[] Floats = [136, 147, 155, 157]; // CriticalMultiplier, CriticalFrequency, IgnoreArmor, ResistanceModifier

    private static GameEventHeader Header(uint type) => new(ReducerHarness.PlayerGuid, 1, type);

    private EnchantmentDesc Standing(uint id)
    {
        var (type, key, value) = Mods[id];
        return new EnchantmentDesc((ushort)id, 1, (ushort)_spells[id].Category, 0, _spells[id].Power, 0, 3600, 0x50000777, 0f, 0f, 0, type, key, value, 0, EnchantmentBucket.Additive);
    }
}
