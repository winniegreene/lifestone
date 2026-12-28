using System.Globalization;
using DatReaderWriter.Enums;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Session.Mage;

/// <summary>What a character attacks with, and so what its hands hold.</summary>
public enum RoleAttack
{
    /// <summary>War spells, with a caster in hand.</summary>
    WarBolt,

    /// <summary>Melee swings, with a weapon and a shield in hand.</summary>
    Swing,
}

/// <summary>A rest before a pull, in percent of the maximum: it begins with the stamina or the health under its line, and stops with both at <paramref name="UntilPercent"/>.</summary>
/// <param name="StaminaPercent">The stamina it begins under.</param>
/// <param name="HealthPercent">The health it begins under.</param>
/// <param name="UntilPercent">Where it stops.</param>
public sealed record RoleRest(int StaminaPercent, int HealthPercent, int UntilPercent);

/// <summary>
/// The kits and the drinks a role carries beside what its ground's casts burn (<see cref="RemedyLines"/>). The two rates size a stock before its own use is measured, and are only the simulator's: <c>TODO(fighter-supply-floor)</c>.
/// </summary>
/// <param name="HealthFills">How many times its full health an hour of fighting takes from it, less what comes back meanwhile.</param>
/// <param name="StaminaFills">The same of its stamina, by its own swings alone: what the attacks on it take besides, a rest gives back.</param>
/// <param name="DrinkHeals">The health drinks fill it from its heal line to the top this many times: they stand behind the kits.</param>
public sealed record RoleRemedies(double HealthFills, double StaminaFills, int DrinkHeals)
{
    /// <summary>The open figures in words, for the log.</summary>
    public string FloorTodo => string.Create(CultureInfo.InvariantCulture, $"TODO(fighter-supply-floor): however little a visit measured, the kits and the drinks are never fewer than a model's hour takes (tools/fight-sim.ps1 matchup 1627 at level 12): the full health {HealthFills} times with three on him at a time, and the full stamina {StaminaFills} times by his swings");
}

/// <summary>
/// The kind of climber a character is, as data: its ladder, what its credits and its experience buy, its attack, its buffs and its foci. One engine plays every role and asks <see cref="CharacterPolicy.Role"/> where two kinds differ
/// (docs/hazzard.md). The settings word <c>plays_as</c> picks the role. Nothing here follows the character's gender or name.
/// </summary>
public sealed record CharacterRole
{
    private readonly Func<IBuffProfile> _buffs;

    private CharacterRole(Func<IBuffProfile> buffs) => _buffs = buffs;

    /// <summary>The war mage (<c>plays_as = climber</c>). Also what a character that climbs no ladder carries, since the engine's plans were written for it.</summary>
    public static CharacterRole WarMage { get; } = new(static () => BuffProfiles.Climber)
    {
        Title = "the war mage",
        LadderKey = LadderLoader.WarMageKey,
        Attack = RoleAttack.WarBolt,
        CreationAttributes = new FighterCreation(
            Strength: MageTemplate.CreationValue(MageTemplate.Strength),
            Endurance: MageTemplate.CreationValue(MageTemplate.Endurance),
            Quickness: MageTemplate.CreationValue(MageTemplate.Quickness),
            Coordination: MageTemplate.CreationValue(MageTemplate.Coordination),
            Focus: MageTemplate.CreationValue(MageTemplate.Focus),
            Self: MageTemplate.CreationValue(MageTemplate.Self)),
        SpecializedAtCreation = [MageTemplate.WarMagic],
        SpecializedIfItFits = MageTemplate.TraditionalSpecializedAtCreation,
        CreditOrder = MageTemplate.ClimberCreationOrder,
        CreditOrderWithBot = MageTemplate.ClimberCreationOrderWithBot,
        CreditOrderWhy = "--autopilot-buff-bot=off: she casts her own creature lines, so Creature Enchantment comes first after Life Magic (the order of before item 14, D43)",
        CreditOrderWithBotWhy = "--autopilot-buff-bot is on (the default): the buff bot casts her creature lines at level VII, so Item Enchantment (her armour lines and Lifestone Recall) and Mana Conversion come before Creature Enchantment, which comes after them",
        SpecializedByGem = [],
        UntrainedAtCreation = [MageTemplate.MeleeDefense],
        TrainedAtCreation = [],
        WeaponSkill = null,
        TakesSwords = false,
        CastersWanted = GearFloor.CastersWanted,
        CastsInTheField = true,
        AsksAgainWithoutGround = false,
        HomeByCommand = false,
        RaisesRollsToWorth = false,
        JumpsSills = false,
        CrossesBesideFurniture = false,
        PullRest = null,
        Remedies = null,
        OilCrafts = [OilCraft.Wand],
        OilsOnFirstJourney = false,
        ArmourBlock = ArmourSet.Block,
        BuysLeatherSet = true,
        StarterFoci = [MagicSchool.WarMagic, MagicSchool.LifeMagic],
        KeepAside = KeepAsideRule.ClimberDefault,
        BuffBotRound = BuffBotWire.All,
        Split = SpendSplit.Climber,
    };

    /// <summary>The swordsman (<c>plays_as = fighter</c>): Melee Defense and Heavy Weapons, a shield, and Item, Life and Creature magic for his own buffs.</summary>
    public static CharacterRole Fighter { get; } = new(static () => BuffProfiles.Swordsman)
    {
        Title = "the swordsman",
        LadderKey = LadderLoader.FighterKey,
        Attack = RoleAttack.Swing,
        CreationAttributes = new FighterCreation(
            Strength: MageTemplate.HighAttribute,
            Endurance: MageTemplate.LowAttribute,
            Quickness: MageTemplate.LowAttribute,
            Coordination: MageTemplate.HighAttribute,
            Focus: MageTemplate.HighAttribute,
            Self: MageTemplate.LowAttribute),
        SpecializedAtCreation = [FighterTemplate.MeleeDefense, FighterTemplate.HeavyWeapons],
        SpecializedIfItFits = [],
        CreditOrder = FighterCreditOrder,
        CreditOrderWithBot = FighterCreditOrder,
        CreditOrderWhy = FighterCreditOrderWhy,
        CreditOrderWithBotWhy = FighterCreditOrderWhy,
        SpecializedByGem = [FighterTemplate.Shield], // a shield's armour counts up to half a trained Shield and up to the whole of a specialized one (Creature_Combat.cs, GetShieldMod @95ef426d)
        UntrainedAtCreation = [],
        TrainedAtCreation = [FighterTemplate.Shield, FighterTemplate.Healing, FighterTemplate.ItemEnchantment],
        WeaponSkill = FighterTemplate.HeavyWeapons,
        TakesSwords = true,
        CastersWanted = 1,
        CastsInTheField = false,
        AsksAgainWithoutGround = true,
        HomeByCommand = true,
        RaisesRollsToWorth = true,
        JumpsSills = true,
        CrossesBesideFurniture = true,
        PullRest = new RoleRest(StaminaPercent: 30, HealthPercent: 50, UntilPercent: 75), // docs/hazzard.md, "How he stays alive"
        // fight-sim matchup 1627 at level 12, with 61 health and 82 stamina: three on him take 9.0 health in 19.0 s and 0.32 come back every 5 s, 1,384 an hour; a kill takes 4.6 stamina in 5.6 s and 3.23 come back every 5 s, 157 an hour.
        // Both hours are of fight after fight: the report's 1.07 s from a kill to his next swing are added to each time
        Remedies = new RoleRemedies(HealthFills: 23, StaminaFills: 2, DrinkHeals: 2),
        OilCrafts = [OilCraft.Dirk, OilCraft.Wand with { Next = "it stays in the pack" }],
        OilsOnFirstJourney = true,
        ArmourBlock = ArmourSet.PlateOffBlock,
        BuysLeatherSet = false,
        StarterFoci = [MagicSchool.ItemEnchantment],
        KeepAside = KeepAsideRule.FighterDefault,
        BuffBotRound = BuffBotWire.Sword,
        Split = SpendSplit.Swordsman,
    };

    /// <summary>Every role, for what is made for some role and looked up by all: the quests of <see cref="SpecializedByGem"/>.</summary>
    public static IReadOnlyList<CharacterRole> All => [WarMage, Fighter];

    private const string FighterCreditOrderWhy = "a swordsman's order, with the buff bot or without: the shield and the healing kits come in the starter pack of a character created with those skills, Item Enchantment casts on the armour and the shield, which the buff bot does not, and the bot casts the creature lines until the credits reach Creature Enchantment";

    /// <summary>What a sentence calls the role.</summary>
    public required string Title { get; init; }

    /// <summary>The embedded ladder the character climbs (<see cref="LadderLoader.For(CharacterRole)"/>). The key, never the ladder: <see cref="CharacterPolicy.Other"/> is static, and a ladder held here would load every ground with the first session's state.</summary>
    public required string LadderKey { get; init; }

    /// <summary>What it attacks with.</summary>
    public required RoleAttack Attack { get; init; }

    /// <summary>The six attributes it is created with, before its file's <c>endurance_for_coordination</c>.</summary>
    public required FighterCreation CreationAttributes { get; init; }

    /// <summary>The skills the creation's credits buy first, specialised, in this order.</summary>
    public required IReadOnlyList<uint> SpecializedAtCreation { get; init; }

    /// <summary>The skills of the credit order that are specialised at creation when the credits cover it, and trained when they do not.</summary>
    public required IReadOnlyList<uint> SpecializedIfItFits { get; init; }

    /// <summary>The skills the credits train after <see cref="SpecializedAtCreation"/>, in order, with <c>--autopilot-buff-bot=off</c>: at creation as far as they go, then at each level-up.</summary>
    public required IReadOnlyList<uint> CreditOrder { get; init; }

    /// <summary>The same with the buff bot's option on.</summary>
    public required IReadOnlyList<uint> CreditOrderWithBot { get; init; }

    /// <summary>Why <see cref="CreditOrder"/> is the order, for the log.</summary>
    public required string CreditOrderWhy { get; init; }

    /// <summary>Why <see cref="CreditOrderWithBot"/> is the order, for the log.</summary>
    public required string CreditOrderWithBotWhy { get; init; }

    /// <summary>
    /// The trained skills the credits specialize once the credit order is trained, in this order, each by its warden's gem (<see cref="Quests.SpecializeSkills"/>). They come before a skill that is trained only when
    /// a job needs it. Empty: the credits only train.
    /// </summary>
    public required IReadOnlyList<uint> SpecializedByGem { get; init; }

    /// <summary>The skills it is created without, whatever the heritage gives.</summary>
    public required IReadOnlyList<uint> UntrainedAtCreation { get; init; }

    /// <summary>The skills a creation must train beside <see cref="SpecializedAtCreation"/>, or it is refused (<see cref="CreationRefusal"/>): the starter pack follows them, and no later level gives it. Empty: none is asked.</summary>
    public required IReadOnlyList<uint> TrainedAtCreation { get; init; }

    /// <summary>
    /// True for a skill the role has or can get: one the server trains for everyone (<see cref="MageTemplate.CreationTrained"/>), one of its creation or its credit order, or one its credits train only when a job or an ordered
    /// quest asks for it (<see cref="MageTemplate.ClimberCreditsOnNeed"/>, <see cref="MageTemplate.OrderedQuestOnly"/>).
    /// </summary>
    public bool MayTrain(uint skill) =>
        !UntrainedAtCreation.Contains(skill)
        && new[] { SpecializedAtCreation, TrainedAtCreation, CreditOrder, CreditOrderWithBot, MageTemplate.CreationTrained, MageTemplate.ClimberCreditsOnNeed, MageTemplate.OrderedQuestOnly }.Any(s => s.Contains(skill));

    /// <summary>The skill of the weapon its hands hold (<see cref="RoleHands"/>), or null for a role that fights with a caster.</summary>
    public required uint? WeaponSkill { get; init; }

    /// <summary>True for a role that takes a sword, or the weapon its Academy made it, before any other of its <see cref="WeaponSkill"/> (<see cref="RoleHands"/>).</summary>
    public required bool TakesSwords { get; init; }

    /// <summary>The casters it holds from the gear floor's level (<see cref="GearFloor"/>): the one in the hand and a spare for a war mage; for a swordsman the one in the pack that his own buffs are cast with.</summary>
    public required int CastersWanted { get; init; }

    /// <summary>
    /// True when it can cast as it stands in the field: a heal, a bolt, a recall. False for a swordsman: ACE refuses the magic mode without a caster in hand, and a caster beside a weapon or a shield (Player_Inventory.cs
    /// <c>CheckWeaponCollision</c> 1878-2055 @95ef426d). For a buff pass his hands swap (<see cref="Fighter.CasterSwap"/>), where nothing can reach him.
    /// </summary>
    public required bool CastsInTheField { get; init; }

    /// <summary>
    /// True when a wait at home with no safe ground asks the bot and its own lines again from time to time. A swordsman's safe grounds hang on lines that run out while he waits, so without them
    /// no later assessment finds him one. A war mage only waits for the next assessment.
    /// </summary>
    public required bool AsksAgainWithoutGround { get; init; }

    /// <summary>
    /// True when its way home is the /lifestone command, which asks for no skill, no mana and no component (<c>Player.HandleActionTeleToLifestone</c>, Player_Location.cs:135-195 @95ef426d); false when it casts Lifestone Recall.
    /// </summary>
    public required bool HomeByCommand { get; init; }

    /// <summary>
    /// True when its level-up spend raises the skill of an errand's roll to where the next rank costs more than the lost rolls it saves (<see cref="Quests.RollWorth"/>); false when it stops at the errand's floor
    /// (<see cref="Quests.RecipeChance.RollFloor"/>). Its settings file may turn it off (<see cref="CharacterPolicy.RaisesRollsToWorth"/>).
    /// </summary>
    public required bool RaisesRollsToWorth { get; init; }


    /// <summary>
    /// True when a quest's walk that no other way takes to its goal may also jump from sill to sill over a shaft (<see cref="Grounds.Maps.DatSpotWorld.SillJumps"/>). False for the mage: her stones' dungeon 0x0153 would gain three
    /// ways by it, and her walks there are made without them.
    /// </summary>
    public required bool JumpsSills { get; init; }

    /// <summary>
    /// True when a journey's walk crosses a wide doorway beside the table or the bed that stands across its middle (<see cref="Movement.Routes.CellRoutePlanner.CrossesBesideFurniture"/>). False for the mage: 1,312 crossings of
    /// the world's 1,114,039 would move, some of them in halls and dungeons she walks, and there her walks go for the middle and round the furniture by the steps of a stalled walk.
    /// </summary>
    public required bool CrossesBesideFurniture { get; init; }

    /// <summary>The lines of its rest before a pull, as its settings file may change them (<see cref="CharacterPolicy.PullRest"/>); null for a role whose rests follow its ground and its mana.</summary>
    public required RoleRest? PullRest { get; init; }

    /// <summary>The kits and the drinks it buys and carries, as its settings file may change them (<see cref="CharacterPolicy.Remedies"/>); null for a role that heals itself with a spell.</summary>
    public required RoleRemedies? Remedies { get; init; }

    /// <summary>What the Academy's Oils of Rendering are used on, in this order.</summary>
    public required IReadOnlyList<OilCraft> OilCrafts { get; init; }

    /// <summary>True when the oils are used at the end of the first journey, before the first fight; else a town trip's gear phase uses them.</summary>
    public required bool OilsOnFirstJourney { get; init; }

    /// <summary>The block of the Pathwarden quest's file that names its first armour (<see cref="ArmourSet"/>). The file has no <see cref="ArmourSet.Block"/>, so a role that names it wears the quest's own pieces: the robe.</summary>
    public required string ArmourBlock { get; init; }

    /// <summary>True when a town trip buys the leather set and wears it in the robe's place (<see cref="LeatherSet"/>).</summary>
    public required bool BuysLeatherSet { get; init; }

    /// <summary>The schools whose focus is in its starter pack (<c>starterGear.json</c>, ACE PlayerFactory.cs 225-300 @95ef426d).</summary>
    public required IReadOnlyList<MagicSchool> StarterFoci { get; init; }

    /// <summary>The great cantrips and weapon bonus it keeps aside on a ground with no <c>keep_aside</c> of its own.</summary>
    public required GroundKeepAside KeepAside { get; init; }

    /// <summary>Where its experience goes: the shares, and the stats it may be raised in.</summary>
    public required SpendSplit Split { get; init; }

    /// <summary>The lines it casts on itself, each learned by play.</summary>
    public IBuffProfile Buffs => _buffs();

    /// <summary>The round it asks the buff bot for. Its settings file may name another (<see cref="CharacterPolicy.BuffBotRound"/>).</summary>
    public required BuffBotProfile BuffBotRound { get; init; }

    /// <summary>
    /// True when the plans count ACE's innate points on every skill (<see cref="Contracts.SkillRules.AugBonusCurrent"/>) and what the worn pieces cast where they read what its buffs land, as a cast rolls them. So it is for a role that
    /// buys its buffs' ranks first (<see cref="SpendSplit.OwnBuffs"/>): the scroll of a level is bought when its ranks are. The war mage's plans leave both out.
    /// </summary>
    public bool PlansCountInnate => Split.OwnBuffs is not null;

    /// <summary>
    /// True when <see cref="Buffs"/> holds one of <paramref name="spells"/> and the role casts it. Every profile holds the two mana lines, and the pass of a role that casts nothing in the field uses neither. Asked by the spells, since a
    /// few lines have another name in the shops ("Mana Conversion Mastery Self" for the profile's "Mana Mastery Self").
    /// </summary>
    /// <param name="spells">The levels of a line, by spell id.</param>
    public bool Casts(IEnumerable<uint> spells) => spells.Any(id => Buffs.Spell(id) is not null && (CastsInTheField || !Buffs.Lines.Any(l => l.IsManaLine && l.Spells.Any(s => s.Id == id))));

    /// <summary><see cref="StarterFoci"/> as <see cref="AccountFormula.FociHeld"/>'s bits.</summary>
    internal int StarterFociMask => StarterFoci.Aggregate(0, static (mask, school) => mask | AccountFormula.Bit(school));

    /// <summary>The role a settings file's <c>plays_as</c> names.</summary>
    /// <param name="playsAs">The word.</param>
    public static CharacterRole Of(AutopilotPlaysAs playsAs) => playsAs == AutopilotPlaysAs.Fighter ? Fighter : WarMage;

    /// <summary>The credit order for the buff bot's option.</summary>
    /// <param name="buffBot">The option (<c>--autopilot-buff-bot</c>).</param>
    public IReadOnlyList<uint> CreditOrderFor(bool buffBot) => buffBot ? CreditOrderWithBot : CreditOrder;

    /// <summary>Why <paramref name="plan"/> is not a creation of this role, or null when it is one: a character is re-created only by deleting it, so a wrong build is refused before anything is sent.</summary>
    /// <param name="plan">What the creation's credits pay for.</param>
    public string? CreationRefusal(MageTemplate.ClimberCreationPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (TrainedAtCreation.Count == 0)
        {
            return null;
        }

        var wrong = SpecializedAtCreation.Where(s => plan.ClassOf(s) != HeadlessCharacter.SpecializedSkill).Select(s => MageTemplate.SkillName(s) + " specialised")
            .Concat(TrainedAtCreation.Where(s => plan.ClassOf(s) != HeadlessCharacter.TrainedSkill).Select(s => MageTemplate.SkillName(s) + " trained"))
            .ToList();
        return wrong.Count == 0 ? null : $"the creation's credits do not buy what '{LadderKey}' is created with: {string.Join(", ", wrong)}";
    }

    /// <summary>Shield and Healing come first because their gear is in the starter pack of the creation alone (<see cref="FighterCreditOrderWhy"/>).</summary>
    private static IReadOnlyList<uint> FighterCreditOrder => [FighterTemplate.Shield, FighterTemplate.Healing, FighterTemplate.ItemEnchantment, FighterTemplate.LifeMagic, FighterTemplate.CreatureEnchantment];
}
