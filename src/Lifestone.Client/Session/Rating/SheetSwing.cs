using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.CharacterCreation;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Rating;

/// <summary>
/// What a sheet holds of one who swings, beside the figures every sheet has (<see cref="HerSheet.Swing"/>): him with the weapon in his hand, his shield, and what he heals and rests by. Read from the live state
/// (<see cref="HerSheetLive"/>) or a saved sheet (<see cref="HerSheetFile"/>). docs/rating.md, "A swing".
/// </summary>
/// <param name="Sheet">Him as a swing reads him, or null when a figure every swing needs is not known: the sheet's TODOs say which.</param>
public sealed record SheetSwing(SwingSheet? Sheet)
{
    /// <summary>His settings file's margin (<see cref="SwingFigures.Margin"/>).</summary>
    public double Margin { get; init; } = SwingFigures.Defaults.Margin;

    /// <summary>How far off a creature may stand for him to walk to it (<see cref="SwingFigures.SearchMetres"/>).</summary>
    public double SearchMetres { get; init; } = SwingFigures.Defaults.SearchMetres;

    /// <summary>Whether he is rated by the pulls he survives, and his hunt keeps to them (<see cref="SwingFigures.KeepsToRatedPulls"/>).</summary>
    public bool KeepsToRatedPulls { get; init; } = SwingFigures.Defaults.KeepsToRatedPulls;

    /// <summary>His shield's level by damage type (<see cref="SwingDefence.ShieldLevel"/>): as it stands, then without the magic on it. Empty with none in his hand.</summary>
    public ImmutableArray<double> Shield { get; init; } = [];

    /// <summary>The chance that a strike, and a missile, he evades takes no stamina (<see cref="SwingDefence.Spared(int, bool)"/>).</summary>
    public double SparedMelee { get; init; }

    public double SparedMissile { get; init; }

    /// <summary>His Healing now; 0 when he can use no kit.</summary>
    public int Healing { get; init; }

    public bool HealingSpecialised { get; init; }

    /// <summary>The kits and the drinks for his health that he carries.</summary>
    public ImmutableArray<Remedy> Remedies { get; init; } = [];

    /// <summary>His rest before a pull (<see cref="CharacterPolicy.PullRest"/>).</summary>
    public RoleRest? Rest { get; init; }

    /// <summary>The seconds his way home takes (<see cref="RecallWayOut.SecondsOf"/>).</summary>
    public double WayHomeSeconds { get; init; } = RecallWayOut.SecondsOf(CharacterRole.Fighter);

    public const string NoSwingTodo = "TODO(rating-no-swing-sheet): what his swings read, or the dats, is not known";

    /// <summary>He faces the creature he strikes, and his shield covers 90 degrees to either side of that (<c>GetShieldMod</c>, Creature_Combat.cs:643-719 @95ef426d). Where the others of a pack stand is not known.</summary>
    public const string BehindTodo = "TODO(rating-shield-behind): every creature on him is read as in front of his shield; one behind him passes it";

    /// <summary>His swing at each kind on the dats the sheet was built with (<see cref="Over"/>); null without them, and then no kind is rated.</summary>
    internal SwingBook? Book { get; private init; }

    /// <summary>What he heals with at each health (<see cref="Over"/>); null when he carries nothing that heals.</summary>
    internal SwingHeals? Heals { get; private init; }

    /// <summary>
    /// His heal in a fight that takes so much a second in hits of at most <paramref name="largest"/>, where a kit's chance and what it gives are read: at the line he heals at there (<see cref="FightEmergency.LineFor"/>), less what
    /// the hit that takes him under it takes beyond it. That is half the hits' mean square over their mean, the mean overshoot of a level by a sum of hits.
    /// </summary>
    internal HealLine HealAgainst(double perSecond, double variancePerSecond, double largest, uint healthMax)
    {
        if (Heals is not { } heals)
        {
            return default;
        }

        var line = GroupRating.LineOf(perSecond, heals.At(healthMax * Scenarios.FightOptions.DefaultEmergencyFloorPercent / 100.0).CastSeconds, healthMax, largest);
        return heals.At(line - (perSecond > 0 ? variancePerSecond / (2 * perSecond) : 0));
    }

    /// <summary>
    /// What comes back to him between two fights, after one that took so much a second: his health a second, by what he carries or else by his own regeneration, the stamina a point of it takes, and his stamina a second. His
    /// regeneration is the sheet's, a combat stance's, at the factor of the posture he rests in (<see cref="RestPolicy.NoCaster"/>) over that stance's: lying down, six times as fast (<c>GetStanceMod</c>, Creature_Vitals.cs:210-236
    /// @95ef426d).
    /// </summary>
    internal (double HealthPerSecond, double StaminaPerHealth, double StaminaPerSecond) RestRates(HerSheet him, double perSecond, double variancePerSecond, double largest)
    {
        var resting = PullRestRule.HealthStance(RestPolicy.NoCaster) / VitalsPolicy.CombatStance;
        var heal = HealAgainst(perSecond, variancePerSecond, largest, him.HealthMax);
        return (heal.Heal > 0 ? heal.PerSecond : him.HealthRegen * resting, heal.Heal > 0 ? FieldHeal.StaminaShare : 0, him.StaminaRegen * resting);
    }

    /// <summary>
    /// What he holds as a fight of a session on a ground starts. He rests under his rest's lines and up to its end, and heals under the line his fight heals at and up to its safe line, so a pull finds him anywhere between: the
    /// middle is read.
    /// </summary>
    internal FightStart AtPull(HerSheet him, double retreatShare)
    {
        var (low, high) = (Rest?.HealthPercent ?? 0, Rest?.UntilPercent ?? 100);
        (low, high) = Heals is null ? (low, high) : (Math.Max(low, Scenarios.FightOptions.DefaultEmergencyFloorPercent), Math.Max(high, Scenarios.FightOptions.DefaultEmergencySafePercent));
        return new FightStart(him.HealthMax * (low + high) / 200.0, him.ManaMax, retreatShare) { StaminaShare = ((Rest?.StaminaPercent ?? 0) + (Rest?.UntilPercent ?? 100)) / 200.0 };
    }

    /// <summary>This on the dats of <paramref name="tables"/>, for one of <paramref name="healthMax"/> and <paramref name="staminaMax"/>.</summary>
    internal SheetSwing Over(HerTables tables, uint healthMax, uint staminaMax) => this with { Heals = SwingHeals.Of(this, healthMax, staminaMax), Book = Sheet is { } him && tables.Motions is { } motions ? SwingBook.For(him, Margin, motions, tables.Skills) : null };

    /// <summary>This with each creature holding the most its build may (<see cref="SwingBook.Armed"/>).</summary>
    internal SheetSwing Armed() => this with { Book = Book?.Armed() };

    /// <summary>His shield's level against a blow of one damage type from in front of him, <paramref name="bare"/> for one that passes the magic on it.</summary>
    public double ShieldLevel(int element, bool bare) => (bare ? RatingElements.Count : 0) + element is var at && at < Shield.Length ? Shield[at] : 0;
}

/// <summary>What he heals with at each health he may have: the kit or the drink his fight would use there (<see cref="FieldHeal.Choose"/>), its chance and what it gives. A kit's chance falls with the health missing.</summary>
internal sealed class SwingHeals
{
    /// <summary>The healths it is worked out at, as shares of the whole: the cells a fight is played on.</summary>
    public const int Cells = HealedFight.Cells;

    private readonly HealLine[] _at = new HealLine[Cells + 1];

    private SwingHeals(uint healthMax) => HealthMax = healthMax;

    public uint HealthMax { get; }

    /// <summary>The chance that the heal at each cell works, and the cells it gives.</summary>
    public double[] Lands { get; } = new double[Cells + 1];

    public double[] Gain { get; } = new double[Cells + 1];

    /// <summary>How many he carries.</summary>
    public int Uses { get; private init; }

    /// <summary>The heal at <paramref name="health"/>.</summary>
    public ref readonly HealLine At(double health) => ref _at[(int)Math.Clamp(Math.Ceiling(health * Cells / HealthMax), 1, Cells - 1)]; // at full health there is nothing to heal

    public static SwingHeals? Of(SheetSwing his, uint healthMax, uint staminaMax)
    {
        if (his.Remedies.IsDefaultOrEmpty || healthMax == 0)
        {
            return null;
        }

        IReadOnlyList<Remedy> held = his.Remedies;
        var heals = new SwingHeals(healthMax) { Uses = held.Sum(r => r.Left) };
        var any = false;
        for (var i = 1; i < Cells; i++)
        {
            var input = new FieldHealInput((uint)Math.Round(healthMax * (double)i / Cells), healthMax, staminaMax, his.Healing, his.HealingSpecialised, CombatModes.Melee, default, RecoveryOptions.DefaultChance, RecoveryOptions.DefaultFloorChance);
            var pick = FieldHeal.Choose(held, in input);
            if (pick.Use is not { } use)
            {
                continue;
            }

            var candidate = use.IsKit ? pick.Kit : pick.Drink;
            heals._at[i] = new HealLine(candidate.Name, 0, candidate.Heal, candidate.Chance, 0, candidate.CastSeconds);
            (heals.Lands[i], heals.Gain[i], any) = (Math.Clamp(candidate.Chance, 0, 1), candidate.Heal * Cells / healthMax, true);
        }

        return any ? heals : null;
    }
}

/// <summary>What a role that swings holds and carries, read on the game thread (<see cref="HerFrame"/>). Null for a role that casts its attack.</summary>
/// <param name="Weapon">The weapon in his hand.</param>
/// <param name="Figures">His settings file's figures of a swing.</param>
/// <param name="Rest">His rest before a pull.</param>
/// <param name="WayHomeSeconds">The seconds his way home takes.</param>
/// <param name="Remedies">The kits and the drinks for his health that he carries.</param>
internal sealed record HisHands(WeaponRead Weapon, SwingFigures Figures, RoleRest? Rest, double WayHomeSeconds, ImmutableArray<Remedy> Remedies)
{
    public static HisHands? Of(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Policy.Role is not { Attack: RoleAttack.Swing } role)
        {
            return null;
        }

        var held = new List<Remedy>();
        Vitals.Remedies.Held(state, [], Vitals.Remedies.Health, held, out _);
        return new HisHands(SwingSheetLive.WeaponOf(state), state.Policy.Swings, state.Policy.PullRest, RecallWayOut.SecondsOf(role), [.. held]);
    }

    /// <summary>The sheet's part of him wearing <paramref name="worn"/> with <paramref name="on"/> on him. What is not known goes to <paramref name="todos"/>.</summary>
    /// <param name="q">His qualities.</param>
    /// <param name="on">The registry on him.</param>
    /// <param name="worn">What he wears and wields.</param>
    /// <param name="lines">What is cast on a piece.</param>
    /// <param name="skills">The dats' SkillTable.</param>
    /// <param name="todos">Where what is not known goes.</param>
    public SheetSwing With(PlayerQualities q, ImmutableArray<EnchantmentDesc> on, IReadOnlyList<WornPiece> worn, ArmourSheet.PieceLines lines, SkillTableData? skills, ImmutableArray<string>.Builder todos)
    {
        var read = SwingSheetLive.Of(Weapon, q, on, worn, skills);
        todos.AddRange(read.Unknown);
        var shield = worn.FirstOrDefault(w => (w.Location & (uint)EquipMask.Shield) != 0 && w.Appraisal is { IsNotFound: false });
        var most = SwingDefence.Most(q, on);
        double Level(int element, bool bare) => SwingDefence.LevelOf(shield!.Appraisal!, RatingElements.BitOf(element), bare ? (0, 0) : lines(shield.Guid, RatingElements.BitOf(element)), bare, most);
        var elements = Enumerable.Range(0, RatingElements.Count);
        _ = RecoveryRules.ReadHealingSkillOver(q, on, out var healing, out var specialised);
        return new SheetSwing(read.Sheet)
        {
            Margin = Figures.Margin,
            SearchMetres = Figures.SearchMetres,
            KeepsToRatedPulls = Figures.KeepsToRatedPulls,
            Shield = shield is null ? [] : [.. elements.Select(e => Level(e, bare: false)), .. elements.Select(e => Level(e, bare: true))],
            SparedMelee = SwingDefence.Spared(q, missile: false),
            SparedMissile = SwingDefence.Spared(q, missile: true),
            Healing = healing,
            HealingSpecialised = specialised,
            Remedies = Remedies,
            Rest = Rest,
            WayHomeSeconds = WayHomeSeconds,
        };
    }
}
