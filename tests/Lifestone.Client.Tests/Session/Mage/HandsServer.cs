using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Data.Magic;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>What keeps a weapon and a shield out of the hands (<see cref="HandsServer.StayEmpty"/>).</summary>
public enum EmptyHands
{
    /// <summary>The server refuses each wield.</summary>
    Refused,

    /// <summary>The server answers each appraisal with "no such object".</summary>
    Unread,

    /// <summary>A pinned wand is in the hand.</summary>
    PinnedWand,
}

/// <summary>An item of the hands as the world database has it.</summary>
/// <param name="Damage">PropertyInt 44, or null for no weapon profile.</param>
/// <param name="Time">PropertyInt 49.</param>
/// <param name="ArmorLevel">PropertyInt 28, or null.</param>
internal sealed record HandItem(string Name, uint Wcid, uint ItemType, EquipMask Valid, uint Burden, uint? Damage = null, uint Time = 0, uint Skill = 0, int? ArmorLevel = null)
{
    // SELECT object_Id, type, value FROM ace_world.weenie_properties_int WHERE object_Id IN (93, 12739, 12748, 12750, 12759); both dirks have a DamageVariance (float 22) of 0.5. No row of 158-160 (wield requirements) on any of them.
    public static readonly HandItem TrainingDirk = new("Training Dirk", 12739, 0x1, EquipMask.MeleeWeapon, 50, Damage: 10, Time: 25, Skill: 44) { Value = 25 };
    public static readonly HandItem AcademyDirk = new("Academy Dirk", 12750, 0x1, EquipMask.MeleeWeapon, 50, Damage: 18, Time: 15, Skill: 44) { Value = 200 };
    public static readonly HandItem RoundShield = new("Round Shield", 93, 0x2, EquipMask.Shield, 690, ArmorLevel: 20) { Value = 1300 };
    public static readonly HandItem TrainingWand = new("Training Wand", 12748, 0x8000, EquipMask.Held, 50) { Value = 25 };
    public static readonly HandItem AcademyWand = new("Academy Wand", 12759, 0x8000, EquipMask.Held, 50) { Value = 200 };

    /// <summary>
    /// What the sword quest makes, bonded and attuned: base Heavy Weapons 325 to wield. SELECT type, value FROM ace_world.weenie_properties_int WHERE object_Id = 46094 (1, 5, 9, 33, 44 to 49, 51, 109, 114 and 158 to 160), and the
    /// floats 22, 29 and 62 of weenie_properties_float. It has no WeaponType (353).
    /// </summary>
    public static readonly HandItem MadeAtlanSword = new("Minor Smoldering Atlan Sword", 46094, 0x1, EquipMask.MeleeWeapon, 600, Damage: 52, Time: 35, Skill: 44)
    {
        DamageType = 0x10,
        Ints = new Dictionary<uint, int> { [33] = 1, [46] = 2, [47] = 6, [51] = 1, [109] = 100, [114] = 1, [158] = 2, [159] = 44, [160] = 325 },
        Floats = new Dictionary<uint, double> { [22] = 0.43, [29] = 1.08, [62] = 1.08 },
    };

    /// <summary>More PropertyInts of its appraisal (a wield requirement).</summary>
    public IReadOnlyDictionary<uint, int> Ints { get; init; } = new Dictionary<uint, int>();

    /// <summary>PropertyFloats of its appraisal (a caster's mana conversion, 144).</summary>
    public IReadOnlyDictionary<uint, double> Floats { get; init; } = new Dictionary<uint, double>();

    /// <summary>The stack's size; <see cref="Burden"/> and <see cref="Value"/> are the whole stack's.</summary>
    public ushort Stack { get; init; } = 1;

    public uint Value { get; init; }

    /// <summary>The damage a weapon deals (PropertyInt 45): slash and pierce, or another.</summary>
    public uint DamageType { get; init; } = 3;

    /// <summary>What it covers when worn (ClothingPriority), 0 for no piece of clothing.</summary>
    public uint Coverage { get; init; }

    /// <summary>Its protections against slash, pierce, bludgeon, cold, fire, acid, nether and lightning (PropertyFloat 13 to 18, 165 and 19), or null for no armour profile.</summary>
    public float[]? Protections { get; init; }

    /// <summary>The item's own spells (weenie_properties_spell_book).</summary>
    public IReadOnlyList<uint> Spells { get; init; } = [];

    /// <summary>What the server says it is (ObjectDescriptionFlag): a healing kit, a drink.</summary>
    public uint Flags { get; init; }
}

/// <summary>
/// ACE's side of a character's hands over any test world: <see cref="Pump"/> answers each wield, move to a pack, mode change and appraisal the Action API sent, by its rules (Player_Inventory.cs <c>CheckWeaponCollision</c> 1878-2056 and
/// <c>TryShuffleStance</c> 252-295, Player_Combat.cs <c>HandleActionChangeCombatMode_Inner</c> 778-884, WeaponProfile.cs: the wielder's auras on a wielded weapon alone; @95ef426d).
/// </summary>
internal sealed class HandsServer
{
    private const uint MainHand = (uint)(EquipMask.MeleeWeapon | EquipMask.MissileWeapon | EquipMask.Held | EquipMask.TwoHanded);

    private readonly WorldActionRig _r;
    private static readonly uint[] ProtectionKeys = [13, 14, 15, 16, 17, 18, 165, 19]; // as HandItem.Protections orders them

    private readonly Dictionary<uint, (HandItem Item, uint Location)> _items = [];
    private readonly List<(uint Guid, uint Spell, ushort Layer, uint Key, double Value)> _cast = [];
    private uint _guid;
    private int _seen;

    public HandsServer(WorldActionRig rig, uint firstGuid = 0x8000A000)
    {
        (_r, _guid) = (rig, firstGuid);
        _seen = rig.H.Net.Sends.Count;
    }

    /// <summary>What the server was asked, in order: <c>read:</c>, <c>wield:</c>, <c>refused:</c>, <c>pack:</c> and <c>mode:</c>.</summary>
    public List<string> Ops { get; } = [];

    /// <summary>The auras the bot or he himself cast on the character, folded into the appraisal of a wielded weapon.</summary>
    public (int Damage, int Time) Auras { get; set; }

    /// <summary>The SpellTable: a piece put on casts its spells on its wearer (Player_Inventory.cs <c>TryActivateSpells</c> 324 @95ef426d), and they end when it comes off. Null: no piece casts any.</summary>
    public IReadOnlyDictionary<uint, SpellInfo>? SpellTable { get; set; }

    /// <summary>The items whose wield the server refuses.</summary>
    public HashSet<string> Refuses { get; } = [];

    /// <summary>The items the server refuses to move to a pack.</summary>
    public HashSet<string> RefusesPack { get; } = [];

    /// <summary>The combat modes the server answers with peace.</summary>
    public HashSet<int> RefusesMode { get; } = [];

    /// <summary>The items the server answers an appraisal of with "no such object".</summary>
    public HashSet<string> Unknown { get; } = [];

    /// <summary>False: nothing is answered.</summary>
    public bool Answers { get; set; } = true;

    /// <summary>What the server has in the hands.</summary>
    public string Hands => string.Join(" + ", _items.Values.Where(i => (i.Location & (MainHand | (uint)EquipMask.Shield)) != 0).OrderBy(i => i.Location).Select(i => i.Item.Name));

    /// <summary>Everything it holds, worn or carried, by name.</summary>
    public string Held => string.Join(", ", _items.Values.Select(i => i.Item.Name).Order(StringComparer.Ordinal));

    /// <summary>Nothing it holds now goes into the hands. The pinned wand's guid, or 0.</summary>
    public uint StayEmpty(EmptyHands why, GameState state)
    {
        if (why == EmptyHands.PinnedWand)
        {
            var wand = Wear(HandItem.TrainingWand);
            Wardrobe.For(state).StatePins(new HashSet<uint> { wand }, 1);
            return wand;
        }

        (why == EmptyHands.Refused ? Refuses : Unknown).UnionWith(_items.Values.Select(i => i.Item.Name));
        return 0;
    }

    /// <summary>The guid of the next item given.</summary>
    public uint Next => _guid + 1;

    /// <summary>An item in the pack, or in <paramref name="container"/>.</summary>
    public uint Give(HandItem item, uint? container = null)
    {
        var guid = ++_guid;
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: item.Name, itemType: item.ItemType);
        _r.H.R.Reducer.OnCreateObject(
            _r.H.R.Context,
            basis with
            {
                Weenie = basis.Weenie with
                {
                    Header = WeenieHeaderFlags.Container | WeenieHeaderFlags.ValidLocations | WeenieHeaderFlags.Burden | WeenieHeaderFlags.StackSize | WeenieHeaderFlags.Value | (item.Coverage == 0 ? 0 : WeenieHeaderFlags.Priority),
                    WeenieClassId = item.Wcid,
                    ObjectDescriptionFlags = item.Flags,
                    ContainerId = container ?? WorldActionRig.Player,
                    ValidLocations = (uint)item.Valid,
                    Burden = (ushort)item.Burden,
                    StackSize = item.Stack,
                    Value = item.Value,
                    Priority = item.Coverage,
                },
            },
            isUpdate: false);
        _items[guid] = (item, 0);
        _r.Server((p, s) => AceM3Writers.PutObjInContainer(p, s, guid, container ?? p, 0, 0));
        return guid;
    }

    /// <summary>An item in the hands.</summary>
    public uint Wear(HandItem item)
    {
        var guid = Give(item);
        Wield(guid, (uint)item.Valid);
        return guid;
    }

    /// <summary>An item that is in the world already went into the pack: this server answers for it from now on.</summary>
    public void Takes(uint guid, HandItem item) => _items[guid] = (item, 0);

    /// <summary>True for an item this server answers for.</summary>
    public bool Owns(uint guid) => _items.ContainsKey(guid);

    /// <summary>A death moved the item to the corpse: it is in no hand, and it may come back.</summary>
    public void Dropped(uint guid)
    {
        if (_items.TryGetValue(guid, out var i))
        {
            _items[guid] = (i.Item, 0);
        }
    }

    /// <summary>The item leaves the hand for the pack with no action of the client's.</summary>
    public void Unwield(HandItem item)
    {
        var guid = _items.First(i => i.Value.Item.Name == item.Name && i.Value.Location != 0).Key;
        Dispel(guid);
        Dropped(guid);
        _r.Server((p, s) => AceM3Writers.PutObjInContainer(p, s, guid, p, 0, 0));
    }

    /// <summary>The guid leaves the character for good.</summary>
    public void Lose(uint guid)
    {
        _items.Remove(guid);
        _r.Raw(AceM3Writers.InventoryRemoveObject(guid));
    }

    /// <summary>Answers what was sent since the last call.</summary>
    public void Pump()
    {
        var sends = _r.H.Net.Sends;
        for (; Answers && _seen < sends.Count; _seen++)
        {
            var send = sends[_seen];
            switch (send.Kind)
            {
                case FakeSendKind.Identify when _items.TryGetValue(send.Guid, out var read):
                    Ops.Add("read:" + read.Item.Name);
                    _r.Server((p, s) => AceVendorWriters.IdentifyResponse(p, s, send.Guid, Unknown.Contains(read.Item.Name) ? new AceAppraisal() : Appraise(read.Item, read.Location)));
                    break;
                case FakeSendKind.ChangeCombatMode:
                    var asked = (int)send.Amount;
                    var caster = Holds(EquipMask.Held);
                    var mode = (asked == CombatModes.Magic && !caster) || (asked == CombatModes.Melee && caster) || RefusesMode.Contains(asked) ? CombatModes.NonCombat : asked;
                    Ops.Add(string.Create(CultureInfo.InvariantCulture, $"mode:{mode}"));
                    _r.CombatModeIs(mode);
                    break;
                case FakeSendKind.GetAndWieldItem when _items.TryGetValue(send.Guid, out var wield):
                    var refused = Refuses.Contains(wield.Item.Name) || (send.Amount switch
                    {
                        (uint)EquipMask.Shield => Holds(EquipMask.Shield) || Holds(EquipMask.Held) || Holds(EquipMask.MissileWeapon) || Holds(EquipMask.TwoHanded),
                        (uint)EquipMask.Held => Holds((EquipMask)MainHand) || Holds(EquipMask.Shield),
                        var at when (at & MainHand) != 0 => Holds((EquipMask)MainHand),
                        // clothing and armour by what they cover, not by their places (Creature_Equipment.cs GetEquippedItems)
                        _ when wield.Item.Coverage != 0 => _items.Values.Any(i => i.Location != 0 && (i.Item.Coverage & wield.Item.Coverage) != 0),
                        var at => Holds((EquipMask)at),
                    });
                    Ops.Add((refused ? "refused:" : "wield:") + wield.Item.Name);
                    if (refused)
                    {
                        _r.Server((p, s) => AceM3Writers.InventoryServerSaysFailed(p, s, send.Guid, 0));
                        break;
                    }

                    Wield(send.Guid, send.Amount);
                    Shuffle(send.Amount == (uint)EquipMask.Held ? CombatModes.Magic : CombatModes.Melee);
                    break;
                case FakeSendKind.PutItemInContainer when _items.TryGetValue(send.Guid, out var stays) && RefusesPack.Contains(stays.Item.Name):
                    Ops.Add("kept:" + stays.Item.Name);
                    _r.Server((p, s) => AceM3Writers.InventoryServerSaysFailed(p, s, send.Guid, 0));
                    break;
                case FakeSendKind.PutItemInContainer when _items.TryGetValue(send.Guid, out var put):
                    Ops.Add("pack:" + put.Item.Name);
                    _items[send.Guid] = (put.Item, 0);
                    Dispel(send.Guid);
                    var into = uint.Parse(send.Target!, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    _r.Server((p, s) => AceM3Writers.PutObjInContainer(p, s, send.Guid, into, 0, 0));
                    Shuffle(CombatModes.Melee);
                    break;
            }
        }
    }

    private bool Holds(EquipMask slots) => _items.Values.Any(i => (i.Location & (uint)slots) != 0);

    private void Wield(uint guid, uint location)
    {
        _items[guid] = (_items[guid].Item, location);
        _r.Server((p, s) => AceM3Writers.WieldObject(p, s, guid, (int)location));
        Cast(guid);
    }

    /// <summary>Its spells are on while it is worn: it has mana, and its wearer the skill and the lore it asks (WorldObject.cs <c>CheckUseRequirements</c>).</summary>
    private bool IsLit(HandItem item)
    {
        var skills = new QualitiesSkills(_r.H.State.Self.Qualities);
        return item.Ints.GetValueOrDefault(107u) > 0
            && (!item.Ints.TryGetValue(115, out var asks) || skills.Current((uint)item.Ints[176]) >= asks)
            && (!item.Ints.TryGetValue(109, out var lore) || skills.Current(MageTemplate.ArcaneLore) >= lore);
    }

    private void Cast(uint guid)
    {
        var item = _items[guid].Item;
        if (SpellTable is not { } table || !IsLit(item))
        {
            return;
        }

        foreach (var id in item.Spells)
        {
            (uint Type, uint Key, double Value)? row = AceCantripStatMods.Of(id) is { } cantrip ? (cantrip.Type, cantrip.Key, cantrip.Value) : SwingItemSpells.Of(id) is { } own ? (own.Type, own.Key, own.Value) : null;
            if (row is not var (type, key, value) || !table.TryGetValue(id, out var spell))
            {
                continue;
            }

            var layer = (ushort)(1 + _cast.Count(c => c.Spell == id));
            _cast.Add((guid, id, layer, key, value));
            _r.Server((p, s) => AceM3Writers.MagicUpdateEnchantment(p, s, new AceEnchantment((ushort)id, layer, (ushort)spell.Category, 0, spell.Power, 0, -1, guid, 0f, 0f, 0.0, type, key, (float)value, 0)));
        }
    }

    private void Dispel(uint guid)
    {
        foreach (var c in _cast.Where(c => c.Guid == guid).ToList())
        {
            _cast.Remove(c);
            _r.Server((p, s) => AceM3Writers.MagicDispelEnchantment(p, s, (ushort)c.Spell, c.Layer));
        }
    }

    /// <summary>In a combat mode ACE changes the mode with each weapon that comes or goes.</summary>
    private void Shuffle(int mode)
    {
        if (_r.H.State.Self.Qualities.CombatMode is not (0 or CombatModes.NonCombat) && _r.H.State.Self.Qualities.CombatMode != mode)
        {
            _r.CombatModeIs(mode);
        }
    }

    /// <summary>What an appraisal of the item shows, at <paramref name="location"/> on the character or, at 0, in no hand of its own.</summary>
    internal AceAppraisal Appraise(HandItem item, uint location = 0)
    {
        var ints = new Dictionary<uint, int>(item.Ints);
        if (item.ArmorLevel is { } level)
        {
            ints[28] = level;
        }

        // a worn piece whose spells are on holds its own armour spells: the server lists them as enchantments too, and names the armour level and the protections with them
        // (AppraiseInfo.cs AddEnchantments 408, ArmorProfile.cs 39-58 @95ef426d)
        uint[] on = location == 0 || !IsLit(item) ? [] : [.. item.Spells.Where(ArmourSpellRows.ById.ContainsKey)];
        float[]? protections = item.Protections is { } own ? [.. own] : null;
        foreach (var row in on.Select(id => ArmourSpellRows.ById[id]))
        {
            if (row.Key == ArmourSpellRows.ArmorLevelKey)
            {
                ints[28] += (int)row.Value;
            }
            else if (protections is not null && Array.IndexOf(ProtectionKeys, row.Key) is >= 0 and var at)
            {
                protections[at] = Math.Clamp(protections[at] + (float)row.Value, -2f, 2f);
            }
        }

        var (damage, time) = location == 0 ? (0, 0) : (Auras.Damage + Aura(360), Auras.Time + Aura(361));
        return new AceAppraisal
        {
            Success = true,
            Ints = ints,
            Floats = item.Floats,
            Armor = protections,
            SpellBook = [.. item.Spells, .. on.Select(id => id | 0x80000000)],
            Weapon = item.Damage is { } d ? new AceWeaponProfile(item.DamageType, (uint)Math.Max(0, (int)item.Time + time), item.Skill, (uint)Math.Max(0, (int)d + damage), 0.5, 1, 1, 0, 1, 0) : null,
        };
    }

    private int Aura(uint key) => (int)_cast.Where(c => c.Key == key).Sum(c => c.Value);
}
