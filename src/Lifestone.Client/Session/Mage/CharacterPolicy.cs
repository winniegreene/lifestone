using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Session.Mage;

/// <summary>How many kits and drinks a settings file says a character carries (<c>healing_kits_to_carry</c>, <c>stamina_drinks_to_carry</c>, <c>health_drinks_to_carry</c>); null: as many as it uses.</summary>
public readonly record struct RemedyCounts(int? Kits, int? StaminaDrinks, int? HealthDrinks)
{
    /// <summary>The counts of <paramref name="settings"/>.</summary>
    public static RemedyCounts Of(AutopilotSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new(settings.HealingKitsToCarry, settings.StaminaDrinksToCarry, settings.HealthDrinksToCarry);
    }

    /// <summary>The count for <paramref name="kind"/>.</summary>
    public int? For(RemedyKind kind) => kind switch { RemedyKind.Kit => Kits, RemedyKind.Stamina => StaminaDrinks, _ => HealthDrinks };
}

/// <summary>
/// How a character plays, as named policies on one small object, made from the character's own settings file (<see cref="Of"/>; <c>plays_as</c>, <c>cheat_free</c>, <c>banks_with_buff_bot</c> and the creation keys, docs/session.md section 220) and
/// carried on the session's state (<see cref="Contracts.GameState.Policy"/>). A site asks the policy it means and never compares the character's name, so a policy has one definition
/// and any character whose file says so plays as Qwinnie does, under any name. <see cref="Other"/> is every character with no such file (BSD Mage, the fighters, a test character); it is static, so a per-frame caller allocates nothing.
/// </summary>
public sealed class CharacterPolicy
{
    private CharacterPolicy(AutopilotPlaysAs playsAs, bool enduranceForCoordination, ClimberLooks.ClimberLook? look, bool cheatFree, bool banksWithBuffBot, LootFloors? lootFloors = null, BuffBotProfile? buffBotWord = null, bool ownBuffs = true)
    {
        var ladder = playsAs != AutopilotPlaysAs.Other;
        var mage = playsAs == AutopilotPlaysAs.Climber;
        PlaysAs = playsAs;
        Role = CharacterRole.Of(playsAs);
        BuffBotRound = buffBotWord ?? Role.BuffBotRound;
        NoOwnBuffs = ownBuffs ? null : $"no buff pass of its own: the settings file says {AutopilotSettingsFile.OwnBuffsKey} = off";
        LootFloors = lootFloors;
        BanksWithBuffBot = ladder && banksWithBuffBot;
        EnduranceForCoordination = enduranceForCoordination;
        Look = look;
        // Every policy below follows the one file key plays_as; each is named for the decision it answers so a later key can split one from the others.
        PlaysLadder = ladder;
        ManaBySum = mage;
        WarLadder = mage;
        StarterFoci = ladder;
        BuffsByPlay = ladder;
        SuppliesScrolls = ladder;
        CheatFree = ladder && cheatFree;
        ScenarioMage = mage;
        KeepAsideDefault = ladder ? Role.KeepAside : null;
    }

    /// <summary>Any character whose file does not say it plays the ladder, and a character with no file (BSD Mage, the fighters, a test character): every policy off.</summary>
    public static CharacterPolicy Other { get; } = new(AutopilotPlaysAs.Other, false, null, false, false);

    /// <summary>The policy a character's settings file gives it.</summary>
    /// <param name="settings">The file's values (<see cref="AutopilotSettings.PlaysAs"/> and the keys beside it).</param>
    public static CharacterPolicy Of(AutopilotSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new CharacterPolicy(settings.PlaysAs, settings.EnduranceForCoordination, settings.Look, settings.CheatFree, settings.BanksWithBuffBot, settings.LootFloorsOf(), settings.BuffBotWord, settings.OwnBuffs) { Swings = Fighter.SwingFigures.Of(settings), PullRest = RestOf(settings), Remedies = RemedyCounts.Of(settings), RollsToWorth = settings.RollsToWorth };
    }

    private static RoleRest? RestOf(AutopilotSettings settings)
    {
        if (CharacterRole.Of(settings.PlaysAs).PullRest is not { } own)
        {
            return null;
        }

        var (stamina, health) = (settings.PullRestStaminaPercent ?? own.StaminaPercent, settings.PullRestHealthPercent ?? own.HealthPercent);
        return new RoleRest(stamina, health, Math.Max(settings.PullRestUntilPercent ?? own.UntilPercent, Math.Max(stamina, health))); // a rest that stopped under the line it begins at would begin again at once
    }

    /// <summary>The lines of the rest before a pull: the role's with the file's figures over them, or null for a role that has none (<see cref="CharacterRole.PullRest"/>).</summary>
    public RoleRest? PullRest { get; private init; }

    /// <summary>How many kits and drinks its file says it carries; a role that carries none (<see cref="CharacterRole.Remedies"/>) reads none of it.</summary>
    public RemedyCounts Remedies { get; private init; }

    /// <summary>The file's word the policy was made from, for a line that quotes the file. A decision asks the policy it means.</summary>
    public AutopilotPlaysAs PlaysAs { get; }

    /// <summary>What kind of climber the character is (<see cref="CharacterRole"/>); the war mage for a character that climbs no ladder.</summary>
    public CharacterRole Role { get; }

    /// <summary>The character climbs its role's ladder by itself (<see cref="Grounds.LadderLoader.For(CharacterRole)"/>), whatever the role: the level up job plays only such a character.</summary>
    public bool PlaysLadder { get; }

    /// <summary>
    /// The character is created with its role's Endurance and Coordination swapped (<see cref="MageTemplate.ClimberCreationValue"/>), when its file says <c>endurance_for_coordination = on</c>: for the mage, Endurance 100 and Coordination 10.
    /// </summary>
    public bool EnduranceForCoordination { get; }

    /// <summary>Her file's <c>[Loot]</c> section (<see cref="Mage.LootFloors"/>): the owner's loot floors, laid on the journey's fights (<c>FightOptions.LootFloors</c>); null for a character with no file.</summary>
    public LootFloors? LootFloors { get; }

    /// <summary>Her gender and face at creation (<see cref="ClimberLooks"/>), the file's <c>look</c>; null: the intent's gender and the face character creation rolls.</summary>
    public ClimberLooks.ClimberLook? Look { get; }

    /// <summary>
    /// Every press picks its level by the net (<see cref="Vitals.ManaOrder.PressLevelOf"/>) and the mana choices follow the sum of what a press nets, at any Mana Conversion (the owner's ruling, 2026-11-08: pick by the sum); the others keep
    /// the highest level that lands. <c>BSD Mage</c> and M5's pins are unchanged.
    /// </summary>
    public bool ManaBySum { get; }

    /// <summary>
    /// She is built by the war mage's ladder (<see cref="Grounds.LadderLoader.WarMage"/>): the experience spend follows it level by level (health first, <see cref="ClimberHealthRule"/>), the corpse run reads it for the level's gear, and the
    /// trip's spend counts the Strength that stands beside her ranks, the held caster's points and her Arcane Lore. Any other character spends by the plan it was given, with no ladder and no floor.
    /// </summary>
    public bool WarLadder { get; }

    /// <summary>
    /// Her starter pack holds her role's foci (<see cref="CharacterRole.StarterFoci"/>), so the foci audit looks for them without a worn kit, a lost one is replaced (<c>AutopilotScenario.Foci.cs</c>), the
    /// floors and the war pick read her foci from the pack, and the foci plan (the trip's, the counters' due check) buys the rest. Any other character holds the foci its ground's kit lists, and the fighters cast no foci formula.
    /// </summary>
    public bool StarterFoci { get; }

    /// <summary>
    /// Her buff profile is her role's (<see cref="CharacterRole.Buffs"/>): every line learned by play (her book holds only the levels she has earned), the armour banes among them. The buff cycle given no profile takes it, and the rebuff host's profile
    /// lookup returns it. Any other character has the profile its own table gives it (BSD Mage's arena profile, a fighter's) or the arena profile as before.
    /// </summary>
    public bool BuffsByPlay { get; }

    /// <summary>The learn trip buys the components of the scrolls she learns (the shopping list, the kits): BSD Mage's kit carries its own and the fighters learn no scrolls by trip.</summary>
    public bool SuppliesScrolls { get; }

    /// <summary>The keep-aside a ground without a block of its own gives her (<see cref="CharacterRole.KeepAside"/>); null for any other character, whose ground states its own or none.</summary>
    public GroundKeepAside? KeepAsideDefault { get; }

    /// <summary>
    /// She is cheat-free (M6 D10, D34): the server mod never grants her an item, experience or a place (the one send path refuses a counted verb for her, unless the session opted in), a failed way home is a loud stop and never a recovery
    /// place, and a journey with no place in its budget reaches an outdoor ground on foot. Any other character may be granted and placed as its scenario says.
    /// </summary>
    public bool CheatFree { get; }

    /// <summary>
    /// She gives the buff bot pieces to hold and asks them back (the file's <c>banks_with_buff_bot</c>). The live test character's file says no (the owner, 2026-12-10): a copy of a climber asks the bot for buffs as its source does, but the bot's reset drops only the climber's pieces
    /// (tools\koji-reset.ps1), so nothing of hers may sit in his bank.
    /// </summary>
    public bool BanksWithBuffBot { get; }

    /// <summary>The round the character asks the buff bot for: its file's <c>buff_bot_word</c>, else its role's (<see cref="CharacterRole.BuffBotRound"/>). <c>--autopilot-buff-bot-word</c> overrides both (<see cref="AutopilotOptions.BuffBotProfile"/>).</summary>
    public BuffBotProfile BuffBotRound { get; }

    private bool RollsToWorth { get; init; } = true;

    /// <summary>Whether it raises the skill of a roll to the roll's worth: its role does (<see cref="CharacterRole.RaisesRollsToWorth"/>) and its file does not say otherwise.</summary>
    internal bool RaisesRollsToWorth => RollsToWorth && Role.RaisesRollsToWorth;

    /// <summary>How the character swings where its file has a say (<see cref="Fighter.SwingFigures"/>); a role that casts reads none of it.</summary>
    public Fighter.SwingFigures Swings { get; private init; } = Fighter.SwingFigures.Defaults;

    /// <summary>Null for a character that casts buffs of its own: what the bot's round does not hold, and every line without him. Else why it casts none, for the log (its file's <c>own_buffs</c>), and each place that begins a pass passes it over.</summary>
    public string? NoOwnBuffs { get; }

    /// <summary>
    /// The scenarios that act for a mage (the gear and cast-facts character check, the recall-home host) act for her as they do for BSD Mage, with the caster swap left out where she holds no swap kit; any other character (the fighters have their own
    /// hosts) is refused by name.
    /// </summary>
    public bool ScenarioMage { get; }
}
