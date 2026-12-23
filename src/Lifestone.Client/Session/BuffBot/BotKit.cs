using System.Globalization;
using DatReaderWriter.Enums;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Credentials;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.BuffBot;

/// <summary>What a raise of the bot's kit raises.</summary>
public enum BotRaiseKind
{
    /// <summary>An attribute (Focus, Self, Endurance, Strength).</summary>
    Attribute,

    /// <summary>A vital's maximum (Mana, Stamina).</summary>
    Vital,

    /// <summary>A skill (Creature Enchantment, Life Magic, Mana Conversion).</summary>
    Skill,
}

/// <summary>One raise of the kit: what, its id, its name, the ranks it buys from creation and the experience they cost (the dat's XpTable).</summary>
/// <param name="Kind">What it raises.</param>
/// <param name="Id">The attribute, vital or skill id.</param>
/// <param name="Name">Its name, for the log.</param>
/// <param name="Ranks">The ranks bought: the table's top rank (a raise from creation's rank 0).</param>
/// <param name="Xp">Their experience: the table's cumulative entry at <paramref name="Ranks"/>.</param>
/// <param name="Specialized">True for a specialised skill (its ranks are priced by the specialised list).</param>
public sealed record BotRaise(BotRaiseKind Kind, uint Id, string Name, int Ranks, long Xp, bool Specialized = false);

/// <summary>One item of the kit: its weenie, how many the bot holds, and what it is for.</summary>
/// <param name="Wcid">The weenie class id.</param>
/// <param name="Count">How many (a stack's count for a stackable, else pieces).</param>
/// <param name="What">What it is for, for the log.</param>
/// <param name="Own">True for the bot's own materials, kept in its side pack (never the main pack: the bank, D141).</param>
public sealed record BotGrant(uint Wcid, int Count, string What, bool Own);

/// <summary>A skill the kit trains with the credits the creation left, before its raise.</summary>
/// <param name="Skill">The skill id.</param>
/// <param name="Name">Its name, for the log.</param>
/// <param name="Cost">The credits it costs the Sho (the dat's SkillTable).</param>
public sealed record BotTrain(uint Skill, string Name, int Cost);

/// <summary>The real bot's whole kit (<see cref="BotKit.Plan"/>): the creation, what the experience buys, the spells it learns and the items it holds.</summary>
/// <param name="Intent">The character creation intent.</param>
/// <param name="Picks">The skills the creation credits buy, in order.</param>
/// <param name="CreditsLeft">The creation credits left.</param>
/// <param name="Raises">The raises, in the order bought.</param>
/// <param name="Spells">The full player spellbook, starting with the spells Koji casts.</param>
/// <param name="Items">The items it holds.</param>
public sealed record BotKitPlan(CharacterCreateIntent Intent, IReadOnlyList<MageTemplate.ClimberPick> Picks, int CreditsLeft, IReadOnlyList<BotRaise> Raises, IReadOnlyList<uint> Spells, IReadOnlyList<BotGrant> Items)
{
    /// <summary>The skills it trains after the creation, before the raises.</summary>
    public IReadOnlyList<BotTrain> Trains { get; init; } = [];

    /// <summary>The portals it ties (its settings, <see cref="KojiSettings"/>); none by default.</summary>
    public IReadOnlyList<KojiPortal> Ties { get; init; } = [];

    /// <summary>The summon each side casts (<see cref="BotPortals.Summon"/>), with its spell table entry.</summary>
    public IReadOnlyDictionary<BuffBotPortalSide, SpellInfo> Summons { get; init; } = new Dictionary<BuffBotPortalSide, SpellInfo>();

    /// <summary>The experience the raises cost in all: what the kit grants (<c>xp</c> verb).</summary>
    public long Xp => Raises.Sum(r => r.Xp);

    /// <summary>The plan in one line, for the log.</summary>
    public string Describe() => string.Create(
        CultureInfo.InvariantCulture,
        $"bot kit: {Intent.Name}, heritage {Intent.Heritage}; picks {string.Join(", ", Picks.Select(p => $"{MageTemplate.SkillName(p.Skill)} {(p.Class == HeadlessCharacter.SpecializedSkill ? "specialised" : "trained")} ({p.Cost})"))}, {CreditsLeft} credits left; "
        + $"trains {(Trains.Count == 0 ? "none" : string.Join(", ", Trains.Select(t => $"{t.Name} ({t.Cost})")))}; summons {(Summons.Count == 0 ? "none" : string.Join(", ", Summons.OrderBy(k => k.Key).Select(k => $"{BuffBotPortalWire.SideWord(k.Key)} {k.Value.Name} ({k.Value.Id}, power {k.Value.Power}, {k.Value.PortalLifetime:0} s)")))}; ties {(Ties.Count == 0 ? "none" : string.Join(", ", Ties.Select(t => $"{BuffBotPortalWire.SideWord(t.Side)} {t.Name} ({t.Wcid})")))}; "
        + $"raises {string.Join(", ", Raises.Select(r => $"{r.Name} +{r.Ranks} ({r.Xp:N0} xp)"))}; {Xp:N0} xp in all; {Spells.Count} spells; items {string.Join(", ", Items.Select(i => $"{i.Count} x {i.Wcid} ({i.What})"))}");
}

/// <summary>
/// M6 item 17 (m6-plan.md section 3.3, D142, D143): the real buff bot's kit, every number from the dats or the shared facts. It is the monarchy's bot, not a climber, so its kit is granted (D143): the creation buys its
/// three skills, the mod's <c>xp</c> verb grants the experience the raises cost, its client spends it as a player does, the <c>spell learn</c> verb teaches its spells and the <c>item</c> verb gives its gear.
/// </summary>
/// <remarks>
/// <para><b>Its numbers are a player's.</b> A player raises each attribute, vital and skill only to its XpTable's top rank (the table's
/// counts: <see cref="XpTableData"/>). So the kit raises Focus, Self, Endurance and Strength to the top attribute rank, Mana and Stamina to the top vital rank, Creature Enchantment and Life Magic to the top specialised rank
/// and Mana Conversion and Item Enchantment (trained with the credits the creation leaves, for his portals: <see cref="BotPortals"/>) to the top trained rank: what a player at the cap holds. <c>BotKitDatTests</c> reads the ranks, the experience and the skills they give from the dats.</para>
/// <para><b>Strength is the bank's size.</b> A player carries 150 burden a point of Strength (ACE <c>GetEncumbranceCapacity</c>, Player_Inventory.cs 46-51 @95ef426d) and is refused an item past three times that
/// (<c>HasEnoughBurdenToAddToInventory</c>, 53-57). At creation's Strength 10 that is 4,500: the Koujia Breastplate, Sleeves and Leggings weigh 5,037 together (world weenies 6003, 6005, 6004, PropertyInt 5: a read-only
/// SELECT, 2026-11-22), and the first live kit was refused its sleeves with the starting gear and the breastplate at 3,315 (the run of 2026-11-22 01:29 UTC). Raised to its top, Strength carries 30,000 before the bot slows
/// and 90,000 at most, and every burden point past its own kit is room for the pieces she banks.</para>
/// <para><b>Its creation.</b> A Sho (D126), heritage 3 of the dat's CharGen; the attributes of the traditional mage with Endurance for Coordination, as the model climber's (Strength, Quickness and Coordination 10; Endurance,
/// Focus and Self 100: Endurance is the dance's stamina); the heritage's own skill classes, then Creature Enchantment and Life Magic specialised and Mana Conversion trained, by the heritage's SkillTable costs.</para>
/// <para><b>Its materials</b> (<see cref="BotGrant.Own"/>), and whatever the creation put in its main pack, go in its side packs (its Pack, weenie 136, 24 slots: a read-only SELECT; and the creation's Sack), so its main pack is all bank
/// (<see cref="BotKitSteps"/>). A focus is the one exception: it needs a pack slot (PropertyBool RequiresBackpackSlot, ACE WorldObject.cs 459-460 @95ef426d), so it sits beside the side packs, not in the bank's item
/// slots, and stays. The materials are the foci of the schools it casts (ACE
/// <c>HasFoci</c>, Player_Spells.cs 460-486 @95ef426d: Enchantment 15268, Artifice 15269, Verdancy 15270), the foci formula's components of every spell it casts (<c>GearKit.FociFormulaCounts</c>) at the monarchy's outfit, its purse and its trade notes.</para>
/// </remarks>
public static class BotKit
{
    /// <summary>The dat's CharGen heritage of the Sho (D126).</summary>
    public const uint ShoHeritage = 3;

    /// <summary>The Pack: the side pack its own materials go in.</summary>
    public const uint PackWcid = 136;

    /// <summary>The Pyreal: its purse.</summary>
    public const uint PyrealWcid = WeenieIds.Pyreal;

    /// <summary>
    /// Its caster, the Training Wand (weenie 12748): the one the creation gives it (its saved items, a read-only SELECT, 2026-11-22). ACE refuses the magic combat mode with no caster wielded (Player_Combat.cs 872-882 @95ef426d;
    /// the client's <c>CombatModeGuard</c>), and a cast needs that mode, so the kit wears it in the hand.
    /// </summary>
    public const uint CasterWcid = 12748;

    /// <summary>The Trade Note (250,000), retail's MMD note: his reserve for the tapers once his coin is short (world weenie 20630: MaxStackSize 250; a read-only SELECT, 2026-12-17).</summary>
    public const uint NoteWcid = 20630;

    /// <summary>The notes he holds when the kit is whole (the owner, 2026-12-17).</summary>
    public const int NoteCount = 50;

    /// <summary>The order the creation credits buy its skills in, each with the class it ends in.</summary>
    public static IReadOnlyList<(uint Skill, uint Class)> CreationOrder { get; } =
    [
        (MageTemplate.CreatureEnchantment, HeadlessCharacter.SpecializedSkill),
        (MageTemplate.LifeMagic, HeadlessCharacter.SpecializedSkill),
        (MageTemplate.ManaConversion, HeadlessCharacter.TrainedSkill),
    ];

    /// <summary>The kit read from the dats: the Sho's credits and costs, the XpTable, the spell table's formulas.</summary>
    /// <param name="charGen">The dat's CharGen.</param>
    /// <param name="skills">The dat's SkillTable.</param>
    /// <param name="retailClasses">The Sho's own skill classes (<see cref="HeadlessCharacter.RetailSkillClassesOf"/> for <see cref="ShoHeritage"/>).</param>
    /// <param name="xp">The dat's XpTable.</param>
    /// <param name="spells">The spell table.</param>
    public static BotKitPlan Plan(CharGenData charGen, SkillTableData skills, IReadOnlyList<uint> retailClasses, XpTableData xp, IReadOnlyDictionary<uint, SpellInfo> spells)
    {
        ArgumentNullException.ThrowIfNull(charGen);
        ArgumentNullException.ThrowIfNull(skills);
        var heritage = charGen.GetHeritage(ShoHeritage);
        var (picks, left) = Credits((int)heritage.SkillCredits, id => charGen.GetSkillTrainedCost(id, ShoHeritage, skills), id => charGen.GetSkillSpecializedCost(id, ShoHeritage, skills));
        var train = charGen.GetSkillTrainedCost(MageTemplate.ItemEnchantment, ShoHeritage, skills);
        if (train <= 0 || train > left)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"TODO(m6-koji-portal-train): Item Enchantment costs the Sho {train} credits and the creation leaves {left}"));
        }

        var skill = PortalSkill(skills, xp);
        var summons = new Dictionary<BuffBotPortalSide, SpellInfo>
        {
            [BuffBotPortalSide.Left] = BotPortals.Summon(spells, BuffBotPortalSide.Left, skill),
            [BuffBotPortalSide.Right] = BotPortals.Summon(spells, BuffBotPortalSide.Right, skill),
        };
        IReadOnlyList<uint> rotation = [.. BuffBotWire.AllSpells, BotPortals.PrimaryTie, BotPortals.SecondaryTie, .. summons.OrderBy(k => k.Key).Select(k => k.Value.Id)];
        // Learning a spell doesn't add it to a round or require carrying its reagents.
        return new BotKitPlan(Intent(TestAccounts.BuffBotCharacter, retailClasses, picks), picks, left, Raises(xp),
            BotSpellbook.Complete(rotation, spells.ContainsKey), Items(spells, rotation))
        {
            Trains = [new BotTrain(MageTemplate.ItemEnchantment, MageTemplate.SkillName(MageTemplate.ItemEnchantment), train)],
            Summons = summons,
        };
    }

    /// <summary>
    /// His Item Enchantment once the kit is whole, counted low: the SkillTable formula over Focus and Self at creation's <see cref="MageTemplate.HighAttribute"/> plus the attribute list's top rank, plus the trained list's
    /// top rank, without the trained class's own bonus (ACE's, read live). The summon level is picked against it.
    /// </summary>
    /// <param name="skills">The dat's SkillTable.</param>
    /// <param name="xp">The dat's XpTable.</param>
    public static uint PortalSkill(SkillTableData skills, XpTableData xp)
    {
        ArgumentNullException.ThrowIfNull(skills);
        ArgumentNullException.ThrowIfNull(xp);
        var attribute = MageTemplate.HighAttribute + (uint)(xp.AttributeXpList.Count - 1);
        if (!skills.TryGetSkill(MageTemplate.ItemEnchantment, out var entry) || !entry.Formula.TryCalculate(attribute, attribute, out var part))
        {
            throw new InvalidDataException("TODO(m6-koji-portal-skill): the SkillTable has no Item Enchantment formula");
        }

        return part + (uint)(xp.TrainedSkillXpList.Count - 1);
    }

    /// <summary>What the creation credits buy, in <see cref="CreationOrder"/>; throws by name when one does not fit (the bot needs all three: a gap is a loud fault, never a smaller bot).</summary>
    /// <param name="credits">The heritage's skill credits.</param>
    /// <param name="trainedCost">The credits to train a skill.</param>
    /// <param name="specializedCost">The total credits to specialise one.</param>
    public static (IReadOnlyList<MageTemplate.ClimberPick> Picks, int Left) Credits(int credits, Func<uint, int> trainedCost, Func<uint, int> specializedCost)
    {
        ArgumentNullException.ThrowIfNull(trainedCost);
        ArgumentNullException.ThrowIfNull(specializedCost);
        var left = credits;
        var picks = new List<MageTemplate.ClimberPick>();
        foreach (var (skill, cls) in CreationOrder)
        {
            var cost = cls == HeadlessCharacter.SpecializedSkill ? specializedCost(skill) : trainedCost(skill);
            if (cost <= 0)
            {
                throw new InvalidDataException($"TODO(m6-bot-creation-cost): the SkillTable gives no cost for {MageTemplate.SkillName(skill)} ({skill})");
            }

            if (cost > left)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"TODO(m6-bot-creation-credits): the Sho's {credits} skill credits cannot pay {cost} for {MageTemplate.SkillName(skill)} ({left} left)"));
            }

            left -= cost;
            picks.Add(new MageTemplate.ClimberPick(skill, cls, cost));
        }

        return (picks, left);
    }

    /// <summary>The creation intent: the Sho, its attributes (see the class), its own classes and the picks.</summary>
    /// <param name="name">The bot's name.</param>
    /// <param name="retailClasses">The Sho's own skill classes.</param>
    /// <param name="picks">The skills bought.</param>
    public static CharacterCreateIntent Intent(string name, IReadOnlyList<uint> retailClasses, IReadOnlyList<MageTemplate.ClimberPick> picks)
    {
        ArgumentNullException.ThrowIfNull(retailClasses);
        ArgumentNullException.ThrowIfNull(picks);
        var classes = retailClasses.ToArray();
        foreach (var pick in picks)
        {
            classes[pick.Skill] = pick.Class;
        }

        return HeadlessCharacter.Intent(name, classes) with
        {
            Heritage = ShoHeritage,
            Strength = MageTemplate.LowAttribute,
            Endurance = MageTemplate.HighAttribute,
            Quickness = MageTemplate.LowAttribute,
            Coordination = MageTemplate.LowAttribute,
            Focus = MageTemplate.HighAttribute,
            Self = MageTemplate.HighAttribute,
        };
    }

    /// <summary>The raises (see the class): each to its XpTable list's top rank, the experience its cumulative entry there.</summary>
    /// <param name="xp">The dat's XpTable.</param>
    public static IReadOnlyList<BotRaise> Raises(XpTableData xp)
    {
        ArgumentNullException.ThrowIfNull(xp);
        BotRaise Top(BotRaiseKind kind, uint id, string name, IReadOnlyList<uint> list) => new(kind, id, name, list.Count - 1, list[^1], ReferenceEquals(list, xp.SpecializedSkillXpList));
        return
        [
            Top(BotRaiseKind.Attribute, MageTemplate.Focus, "Focus", xp.AttributeXpList),
            Top(BotRaiseKind.Attribute, MageTemplate.Self, "Self", xp.AttributeXpList),
            Top(BotRaiseKind.Attribute, MageTemplate.Endurance, "Endurance", xp.AttributeXpList),
            Top(BotRaiseKind.Attribute, MageTemplate.Strength, "Strength", xp.AttributeXpList),
            Top(BotRaiseKind.Skill, MageTemplate.CreatureEnchantment, MageTemplate.SkillName(MageTemplate.CreatureEnchantment), xp.SpecializedSkillXpList),
            Top(BotRaiseKind.Skill, MageTemplate.LifeMagic, MageTemplate.SkillName(MageTemplate.LifeMagic), xp.SpecializedSkillXpList),
            Top(BotRaiseKind.Skill, MageTemplate.ManaConversion, MageTemplate.SkillName(MageTemplate.ManaConversion), xp.TrainedSkillXpList),
            Top(BotRaiseKind.Skill, MageTemplate.ItemEnchantment, MageTemplate.SkillName(MageTemplate.ItemEnchantment), xp.TrainedSkillXpList),
            Top(BotRaiseKind.Vital, MageTemplate.MaxMana, "Mana", xp.VitalXpList),
            Top(BotRaiseKind.Vital, MageTemplate.MaxStamina, "Stamina", xp.VitalXpList),
        ];
    }

    /// <summary>
    /// The items (see the class): what it wears, its side pack, the foci of the schools it casts, the foci formula's components of every spell it casts at the monarchy's outfit, its purse and its trade notes. The portal spells' scarabs
    /// (Copper for the ties, the summons' own) are his keep, <see cref="BuffBotWire.ScarabKeep"/> each; any other component of those formulas but the Prismatic Taper and the Platinum Scarab has no outfit count, and throws by name.
    /// </summary>
    /// <param name="spells">The spell table.</param>
    /// <param name="learn">The spells it learns, <see cref="BuffBotWire.AllSpells"/> when null.</param>
    public static IReadOnlyList<BotGrant> Items(IReadOnlyDictionary<uint, SpellInfo> spells, IReadOnlyList<uint>? learn = null)
    {
        ArgumentNullException.ThrowIfNull(spells);
        learn ??= BuffBotWire.AllSpells;
        var portalComponents = new HashSet<uint>();
        var items = new List<BotGrant>();
        items.AddRange(BuffBotWire.Worn.Select(w => new BotGrant(w, 1, "worn", Own: false)));
        items.Add(new BotGrant(CasterWcid, 1, "its caster", Own: false));
        items.Add(new BotGrant(PackWcid, 1, "its side pack", Own: false));

        var schools = new SortedSet<uint>();
        var components = new SortedDictionary<uint, int>();
        foreach (var id in learn)
        {
            var info = spells.TryGetValue(id, out var s) ? s : throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"TODO(m6-bot-kit-spell): the spell table has no spell {id}"));
            schools.Add(info.School switch
            {
                MagicSchool.CreatureEnchantment => 15268u,
                MagicSchool.LifeMagic => 15270u,
                MagicSchool.ItemEnchantment => 15269u,
                _ => throw new InvalidDataException($"TODO(m6-bot-kit-school): {info.Name} ({id}) is of {info.School}, a school the bot holds no focus for"),
            });
            foreach (var (component, n) in GearKit.FociFormulaCounts(info.Formula))
            {
                components[component] = Math.Max(components.GetValueOrDefault(component), n);
                if (info.MetaSpellType is SpellType.PortalLink or SpellType.PortalSummon)
                {
                    portalComponents.Add(component);
                }
            }
        }

        items.AddRange(schools.Select(f => new BotGrant(f, 1, f == 15268 ? "the Foci of Enchantment" : f == 15270 ? "the Foci of Verdancy" : "the Foci of Artifice", Own: true)));
        foreach (var (component, _) in components)
        {
            var weenie = ComponentWeenies.TryGetByComponent(component, out var c) ? c : throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"TODO(m6-bot-kit-component): no weenie for component {component}"));
            var count = weenie.Wcid switch
            {
                BuffBotWire.TaperWcid => BuffBotWire.RestockTo, // a full stack, what a shop trip brings him back to
                BuffBotWire.FeeWcid => BuffBotWire.OutfitScarabs,
                _ when portalComponents.Contains(component) => BuffBotWire.ScarabKeep,
                _ => throw new InvalidDataException($"TODO(m6-bot-kit-component): the foci formula needs {weenie.Name} ({weenie.Wcid}), which has no outfit count"),
            };
            items.Add(new BotGrant(weenie.Wcid, count, weenie.Name, Own: true));
        }

        items.Add(new BotGrant(PyrealWcid, checked((int)BuffBotWire.OutfitPyreals), "its purse", Own: true));
        items.Add(new BotGrant(NoteWcid, NoteCount, "its trade notes", Own: true));
        return items;
    }
}
