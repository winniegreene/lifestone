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

    /// <summary>His swing at each kind on the dats the sheet was built with (<see cref="Over"/>); null without them, and then no kind is rated.</summary>
    internal SwingBook? Book { get; private init; }

    /// <summary>This on the dats of <paramref name="tables"/>.</summary>
    internal SheetSwing Over(HerTables tables) => this with { Book = Sheet is { } him && tables.Motions is { } motions ? SwingBook.For(him, Margin, motions, tables.Skills) : null };

    /// <summary>His shield's level against a blow of one damage type from in front of him, <paramref name="bare"/> for one that passes the magic on it.</summary>
    public double ShieldLevel(int element, bool bare) => (bare ? RatingElements.Count : 0) + element is var at && at < Shield.Length ? Shield[at] : 0;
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
