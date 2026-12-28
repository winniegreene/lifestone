using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Dat;
using Lifestone.Data.Magic;
using Lifestone.Data.Motion;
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

    /// <summary>The rest of that round: his other attributes, his defences and Shield, Armor, the seven protections, Regeneration, Rejuvenation and the aura on his weapon's defence.</summary>
    private static readonly uint[] RestOfRound = [2060, 2066, 2090, 2242, 2244, 2280, 5849, 2052, 2148, 2150, 2152, 2154, 2156, 2158, 2160, 2184, 2186, 6005];

    // SELECT id, stat_Mod_Type, stat_Mod_Key, stat_Mod_Val FROM spell
    internal static readonly Dictionary<uint, (uint Type, uint Key, float Value)> Mods = new()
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
        [2060] = (0x9001, 2, 40), // Endurance
        [2066] = (0x9001, 5, 40), // Focus
        [2090] = (0x9001, 6, 40), // Self
        [2242] = (0x9010, 7, 40), // Missile Defense
        [2244] = (0x9010, 6, 40), // Melee Defense
        [2280] = (0x9010, 15, 40), // Magic Defense
        [5849] = (0x9010, 48, 40), // Shield
        [2052] = (0xA080, 0, 225), // Armor
        [2148] = (0x5008, 69, 0.35f), // the seven protections, 64 to 70
        [2150] = (0x5008, 64, 0.35f),
        [2152] = (0x5008, 66, 0.35f),
        [2154] = (0x5008, 68, 0.35f),
        [2156] = (0x5008, 67, 0.35f),
        [2158] = (0x5008, 70, 0.35f),
        [2160] = (0x5008, 65, 0.35f),
        [2184] = (0x5008, 3, 2.15f), // Regeneration
        [2186] = (0x5008, 4, 2.15f), // Rejuvenation
        [6005] = (0x2009008, 169, 0.17f), // Aura of Defender
    };

    private readonly ReducerHarness _h = new(track: false);
    private readonly IReadOnlyDictionary<uint, SpellInfo> _spells;
    private readonly SkillTableData _skills;
    private uint _sequence;

    public SwingRig(DatSet dats, uint cell = 0x860201AD)
    {
        _spells = SpellTableData.Load(dats).Spells;
        _skills = SkillTableData.Load(dats);
        _h.EnterWorld(cell);
    }

    /// <summary>What <see cref="Is"/> sends of him besides: his Focus and Self, his health and the ranks in it, the ranks in his stamina, and his other skills by class and value without enchantments.</summary>
    private (int Focus, int Self, uint Health, uint Ranks, uint StaminaRanks, (uint Id, uint Class, int Base)[] Skills) _more = (100, 10, 0, 0, 0, []);

    public GameState State => _h.State;

    public IEventBus Events => _h.Bus;

    public SessionClock Clock => _h.Clock;

    /// <summary>The stamina <see cref="Is"/> sends him with: his own Endurance unless a test says otherwise, and none at all when <see cref="SendsStamina"/> is false.</summary>
    public uint? Stamina { get; set; }

    public bool SendsStamina { get; set; } = true;

    /// <summary>His Life Magic, his Healing, his mana and the spells of his book, for the next <see cref="Is"/>; nothing of it unless a test says so.</summary>
    public (int LifeMagic, int Healing, uint Mana, uint[] Spells) Magic { get; set; } = (0, 0, 0, []);

    /// <summary>What he carries, in percent of what he can; null while the server has not said it.</summary>
    public int? Load { get; set; }

    /// <summary>The spell the next appraisals say the item casts on a strike.</summary>
    public uint? Casts { get; set; }

    /// <summary>His qualities, sent whole: his attributes and Heavy Weapons without enchantments, the +5 to every skill he was created with (Jack of All Trades), and the spells on him.</summary>
    public void Is(int strength, int coordination, int quickness, int endurance, int heavy, IEnumerable<uint> on, params (uint Id, int Value)[] ints)
    {
        var points = heavy - (int)Math.Round((strength + coordination) / 3.0); // the skill's formula in the dats: a third of the two together
        int[] attributes = [strength, endurance, quickness, coordination, _more.Focus, _more.Self];
        _h.Reducer.OnPlayerDescription(_h.Context, Header(GameEventTypes.PlayerDescription), new PlayerDescriptionMsg
        {
            Attributes = [.. attributes.Select((value, i) => new AttributeDesc((uint)i + 1, 0, (uint)value, 0))],
            Vitals = [.. Magic.Mana > 0 ? [new VitalDesc(5, Magic.Mana - (uint)_more.Self, 0, 0, Magic.Mana)] : Array.Empty<VitalDesc>(), .. _more.Health > 0 ? [new VitalDesc(1, _more.Ranks, 0, 0, _more.Health)] : Array.Empty<VitalDesc>(), .. SendsStamina ? [new VitalDesc(3, _more.StaminaRanks, 0, 0, Stamina ?? (uint)endurance)] : Array.Empty<VitalDesc>()],
            Spells = Magic.Spells.ToImmutableDictionary(id => id, _ => 2f),
            Skills = [.. new[] { (Id: 33u, Value: Magic.LifeMagic), (Id: 21u, Value: Magic.Healing) }.Where(s => s.Value > 0).Select(s => new SkillDesc(s.Id, (ushort)(s.Value - Part(s.Id)), 0, 2, 0, 0, 0, 0)), new SkillDesc(44, (ushort)(points - 10), 0, 3, 0, 10, 0, 0), .. _more.Skills.Select(s => new SkillDesc(s.Id, (ushort)(s.Base - Part(s.Id)), 0, s.Class, 0, 0, 0, 0))],
            IntProperties = ints.Append((Id: SkillRules.JackOfAllTradesProperty, Value: 1)).Concat(Burden()).ToImmutableDictionary(i => i.Id, i => i.Value),
            Enchantments = [.. on.Select(Standing)],
            EnchantmentMask = (uint)(EnchantmentBucket.Additive | EnchantmentBucket.Multiplicative),
            Equipped = [.. State.Self.Inventory.Equipped.Select(e => new EquippedDesc(e.Guid, e.Location, e.Priority))],
        });

        IEnumerable<(uint Id, int Value)> Burden() => Load is { } load ? [(AppraisalIds.Burden, EncumbranceSystem.EncumbranceCapacity((int)EnchantmentRules.EnchantAttribute([.. on.Select(Standing)], FighterTemplate.Strength, (uint)strength), 0) * load / 100)] : [];
        int Part(uint skill) => _skills.TryGetSkill(skill, out var entry) && entry.Formula.TryCalculate((uint)attributes[(int)entry.Formula.Attribute1 - 1], (uint)attributes[(int)entry.Formula.Attribute2 - 1], out var part) ? (int)part : 0;
    }

    /// <summary>
    /// Him whole at level 12 or 35, as <c>tools/fight-sim.ps1 her</c> prints him under the buff bot's round: what a fight reads of his sheet, the round on him, full health and stamina (or what a test leaves him), and his weapon, shield and plate on, each
    /// appraised under it. Without the ranks he buys in Max Stamina he is the sheet before them: a bar that ends at his Endurance, and a point more of the skills that experience went to.
    /// </summary>
    public void IsWhole(int level, uint? stamina = null, bool staminaRanks = true)
    {
        State.Policy = Policies.Swordsman();
        var low = level == 12;
        uint[] on = [.. Plate, .. low ? [] : SwordOwn, .. Round, .. RestOfRound];
        _more = (low, staminaRanks) switch
        {
            (true, true) => (110, 20, 61, 25, 11, [(6, 3, 116), (7, 1, 29), (15, 2, 26), (21, 2, 89), (48, 2, 129)]),
            (true, false) => (110, 20, 61, 25, 0, [(6, 3, 117), (7, 1, 29), (15, 2, 26), (21, 2, 89), (48, 2, 129)]),
            (false, true) => (164, 74, 159, 91, 66, [(6, 3, 223), (7, 1, 55), (15, 2, 86), (21, 2, 188), (48, 2, 243)]),
            _ => (164, 74, 159, 91, 0, [(6, 3, 224), (7, 1, 55), (15, 2, 86), (21, 2, 188), (48, 2, 243)]),
        };
        var most = (low ? 71u : 135) + _more.StaminaRanks;
        Stamina = stamina ?? most;
        void Sheet()
        {
            if (low)
            {
                Is(121, 119, 28, 31, 148, on);
            }
            else
            {
                Is(185, 183, 90, 95, staminaRanks ? 255 : 256, on);
            }
        }

        Sheet();
        Has(Sword, "a sword", low ? 50 : 450);
        Has(Shield, "a shield", low ? 690 : 450, armour: true);
        Wields(Sword, EquipMask.MeleeWeapon);
        Wields(Shield, EquipMask.Shield);
        var (top, offence, time) = SwingSimulatorTests.WeaponOf(level, "bot");
        (uint, double)[] sword = [(47, 0x6), (GearScore.WeaponDefenseFloat, low ? 1.2 : 1.22), .. low ? Array.Empty<(uint, double)>() : [(147, 0.25)]];
        Shows(Sword, Profile(top, time, offence), string.Empty, sword);

        // SELECT type, value FROM weenie_properties_int (28) and _float (13 to 19), and spell FROM weenie_properties_spell_book, of 93, 1457 and 33597 to 33607
        ShowsArmour(Shield, low ? 20 : 120, low ? new(1, 0.8f, 1.2f, 0.6f, 0.6f, 1, 0, 0.6f) : new(1.3f, 1.2f, 1.2f, 0.7f, 0.7f, 0.7f, 0, 0.7f));
        (uint Coverage, uint At)[] plate = [(15360, 7680), (768, 24576), (65536, 256), (32768, 32), (16384, 1)];
        foreach (var (i, (coverage, at)) in plate.Index())
        {
            var guid = Helm + (uint)i;
            Has(guid, "a piece of plate", 200, armour: true, coverage);
            Wields(guid, (EquipMask)at);
            ShowsArmour(guid, 120, new(1.3f, 1, 1, 0.4f, 0.4f, 0.6f, 0, 0.4f), 1482);
        }

        Sheet(); // the server says again what he wears
        Assert.True(State.Self.Qualities.TryGetVitalLevels(FighterTemplate.MaxHealth, out var health, out var whole) && health == whole);
        Assert.True(State.Self.Qualities.TryGetVitalLevels(FighterTemplate.MaxStamina, out var has, out whole) && has == Stamina && whole == most);
    }

    /// <summary>A creature of a class, so many metres before him.</summary>
    public void Meets(uint guid, uint wcid, string name, float metres)
    {
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), ReducerHarness.Position(State.Self.Position!.Value.CellId, State.Self.Position.Value.Frame.Origin.X + metres), name: name, itemType: 0x10);
        _h.Reducer.OnCreateObject(_h.Context, basis with { Weenie = basis.Weenie with { WeenieClassId = wcid, ObjectDescriptionFlags = WorldObjectTable.AttackableFlag } }, isUpdate: false);
    }

    /// <summary>The creature runs at him, or at another (ACE's <c>Monster_Navigation.StartTurn</c>).</summary>
    public void RunsAt(uint guid, uint who = ReducerHarness.PlayerGuid)
    {
        var at = State.Self.Position!.Value;
        var motion = new ServerMotionState { MovementType = MovementType.MoveToObject, MoveTo = new MoveToData(who, at.CellId, at.Frame.Origin, default, 1f) };
        _h.Reducer.OnUpdateMotion(_h.Context, new UpdateMotionMsg(guid, 1, 2, 1, false, motion));
    }

    /// <summary>One of the name lands a blow on him; the server names no more of it than that.</summary>
    public void Struck(string name, uint damage) =>
        _h.Reducer.OnDefenderNotification(_h.Context, Header(GameEventTypes.DefenderNotification), new DefenderNotificationEvent(name, 0x4, 0.1, damage, 1, false, 0));

    /// <summary>The server's notice to the killer. It names no more of the dead one than <see cref="Struck"/> does.</summary>
    public void Kills(string name) => _h.Reducer.OnKillerNotification(_h.Context, Header(GameEventTypes.KillerNotification), new KillerNotificationEvent($"You slay {name}!"));

    public void Passes(double seconds) => _h.Time.Advance(TimeSpan.FromSeconds(seconds));

    /// <summary>A blow of his lands.</summary>
    public void Lands(string on, uint damage) => _h.Bus.Publish(new CombatEvent(CombatEventKind.AttackLanded, on, 1, damage, 0.1, false, 0, false, 0, string.Empty));

    /// <summary>An item the server describes: a melee weapon, or a piece of armour, which a shield is, by the parts it covers.</summary>
    public void Has(uint guid, string name, int burden, bool armour = false, uint covers = 0)
    {
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: name, itemType: armour ? 0x2u : 0x1);
        _h.Reducer.OnCreateObject(_h.Context, basis with { Weenie = basis.Weenie with { Burden = (ushort)burden, Priority = covers == 0 ? basis.Weenie.Priority : covers, Header = basis.Weenie.Header | WeenieHeaderFlags.Burden | (covers == 0 ? 0 : WeenieHeaderFlags.Priority) } }, isUpdate: false);
    }

    public void Wields(uint guid, EquipMask at) =>
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(_h.Context, AceM3Writers.WieldObject(ReducerHarness.PlayerGuid, ++_sequence, guid, (int)at), _h.Reducer).Outcome);

    /// <summary>Stamina drinks in his pack, as the server describes and appraises them.</summary>
    public void HoldsStaminaDrinks(uint guid, int count, int gives) => Holds(guid, "Stamina Potion", Remedies.FoodFlag, count, Remedies.Stamina, gives);

    /// <summary>A Handy Healing Kit (628, boost 50) in his pack, appraised, with so many uses left; with none, no kit.</summary>
    public void HoldsKit(uint guid, int uses)
    {
        if (uses > 0)
        {
            Holds(guid, "Handy Healing Kit", Remedies.HealerFlag, uses, Remedies.Health, 50);
        }
    }

    private void Holds(uint guid, string name, uint flag, int left, int vital, int gives)
    {
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: name);
        var kit = flag == Remedies.HealerFlag;
        var weenie = basis.Weenie with { Header = WeenieHeaderFlags.Container, ContainerId = ReducerHarness.PlayerGuid, ObjectDescriptionFlags = flag, StackSize = kit ? null : (ushort)left, Structure = kit ? (ushort)left : null };
        _h.Reducer.OnCreateObject(_h.Context, basis with { Weenie = weenie }, isUpdate: false);
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(_h.Context, AceM3Writers.PutObjInContainer(ReducerHarness.PlayerGuid, ++_sequence, guid, ReducerHarness.PlayerGuid, 0, 0), _h.Reducer).Outcome);
        Shows(guid, null, string.Empty, (89, vital), (90, gives)); // BoosterEnum, BoostValue
    }

    /// <summary>The server says what health he has now.</summary>
    public void HealthIs(uint value) =>
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(_h.Context, AceWireWriters.PrivateUpdateAttribute2ndLevel((byte)++_sequence, MageTemplate.MaxHealth + 1, value), _h.Reducer).Outcome);

    /// <summary>A wand in his pack.</summary>
    public void HoldsAWand(uint guid)
    {
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: "Training Wand", itemType: 0x8000);
        _h.Reducer.OnCreateObject(_h.Context, basis with { Weenie = basis.Weenie with { Header = basis.Weenie.Header | WeenieHeaderFlags.Container | WeenieHeaderFlags.ValidLocations, ContainerId = ReducerHarness.PlayerGuid, ValidLocations = (uint)EquipMask.Held } }, isUpdate: false);
        Leaves(guid);
    }

    /// <summary>An item goes from his hands or his body into his pack.</summary>
    public void Leaves(uint guid) =>
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(_h.Context, AceM3Writers.PutObjInContainer(ReducerHarness.PlayerGuid, ++_sequence, guid, ReducerHarness.PlayerGuid, 0, 0), _h.Reducer).Outcome);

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

    /// <summary>The server's answer to an appraisal of armour with no enchantment on it: its level, its protections and the spells it casts.</summary>
    /// <summary>His shield is one of this armour level, the same against every blow.</summary>
    public void ShowsShield(int level) => ShowsArmour(Shield, level, new(1, 1, 1, 1, 1, 1, 0, 1));

    private void ShowsArmour(uint guid, int level, AppraisalArmorProfile protections, params uint[] casts) =>
        _h.Reducer.OnIdentifyResponse(_h.Context, Header(GameEventTypes.IdentifyObjectResponse), new IdentifyResponseMsg(
            guid,
            IdentifyResponseFlags.IntStatsTable | IdentifyResponseFlags.ArmorProfile | IdentifyResponseFlags.SpellBook,
            true,
            ImmutableDictionary<uint, int>.Empty.Add(28, level),
            ImmutableDictionary<uint, long>.Empty,
            ImmutableDictionary<uint, bool>.Empty,
            ImmutableDictionary<uint, double>.Empty,
            ImmutableDictionary<uint, string>.Empty,
            ImmutableDictionary<uint, uint>.Empty,
            [.. casts],
            protections,
            null,
            null,
            null,
            null,
            null,
            null,
            null));

    /// <summary>A Heavy Weapons sword as ACE's WeaponProfile shows it.</summary>
    public static AppraisalWeaponProfile Profile(double damage, uint time, double offence, uint type = 0x3, double variance = 0.5, uint skill = 44) => new(type, time, skill, (uint)damage, variance, 1, 0, 0, offence, 0);

    private static readonly uint[] Floats = [GearScore.WeaponDefenseFloat, 136, 147, 155, 157]; // the last four: CriticalMultiplier, CriticalFrequency, IgnoreArmor, ResistanceModifier

    private static GameEventHeader Header(uint type) => new(ReducerHarness.PlayerGuid, 1, type);

    private EnchantmentDesc Standing(uint id)
    {
        var (type, key, value) = Mods[id];
        return new EnchantmentDesc((ushort)id, 1, (ushort)_spells[id].Category, 0, _spells[id].Power, 0, 3600, 0x50000777, 0f, 0f, 0, type, key, value, 0, (type & 0x4000) != 0 ? EnchantmentBucket.Multiplicative : EnchantmentBucket.Additive);
    }
}
