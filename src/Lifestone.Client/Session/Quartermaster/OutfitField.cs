using System.Globalization;
using System.Runtime.CompilerServices;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Quartermaster;

/// <summary>What the fight reads of the moment for the field re-check's quiet rule (<see cref="OutfitField.Unquiet"/>).</summary>
/// <param name="Attackers">The creatures attacking her.</param>
/// <param name="Hostile">A hostile in reach or a hit taken lately, named by the fight's own reach and quiet reads, or null.</param>
/// <param name="HealthUnderFloor">True while her health is under the fight's drain or heal line.</param>
/// <param name="Busy">True while a corpse's loot, a kill notice or a splash claim is in flight.</param>
/// <param name="Leaving">True while she is asked to leave the ground (a trip, a retreat, a recall) or a stuck spot asks the recall.</param>
/// <param name="SinceLootSeconds">The seconds since the loot step's last work.</param>
/// <param name="SettleSeconds">The seconds a pick-up keeps her busy after it lands (the fight's own settle).</param>
public readonly record struct OutfitFieldMoment(int Attackers, string? Hostile, bool HealthUnderFloor, bool Busy, bool Leaving, double SinceLootSeconds, double SettleSeconds);

/// <summary>
/// The outfit's re-check in the field (<c>--outfit-field</c>; docs/session.md section 65, "The re-check in the field"): a piece she loots that the outfit search could weigh marks her outfit as due, and the hunt's next quiet
/// moment runs the wear pick alone (<c>ResupplyOptions.Wear</c>). One mark a session; the outfit search's plan made at any visit clears it.
/// </summary>
public sealed class OutfitField
{
    private static readonly ConditionalWeakTable<GameState, OutfitField> PerSession = new();
    private readonly List<(uint Guid, string Name)> _due = [];

    /// <summary>The field re-check's mark of a session, made on first use.</summary>
    /// <param name="state">The session's read model.</param>
    public static OutfitField For(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return PerSession.GetValue(state, static _ => new OutfitField());
    }

    /// <summary>The looted pieces that marked the outfit due, oldest first; empty when it is not due.</summary>
    public IReadOnlyList<(uint Guid, string Name)> Due => _due;

    /// <summary>The quiet moments that passed while the outfit search still thought, for this mark.</summary>
    public int Postponed { get; private set; }

    internal double RecheckAt { get; set; }

    /// <summary>Marks the outfit due for a looted piece. False when the piece marked it already.</summary>
    /// <param name="guid">The piece.</param>
    /// <param name="name">Its name, for the log and the HUD.</param>
    public bool Mark(uint guid, string name)
    {
        if (_due.Exists(d => d.Guid == guid))
        {
            return false;
        }

        RecheckAt = 0;
        _due.Add((guid, name));
        return true;
    }

    /// <summary>Keeps in the mark only the pieces <paramref name="keep"/> holds to (a piece worn already, or no longer in her packs, leaves it).</summary>
    /// <param name="keep">True for a piece's guid that stays.</param>
    public void Retain(Predicate<uint> keep)
    {
        ArgumentNullException.ThrowIfNull(keep);
        _due.RemoveAll(d => !keep(d.Guid));
    }

    /// <summary>One more quiet moment passed while the search still thought. True when the mark is spent by it (<see cref="MaxPostponed"/>).</summary>
    public bool Postpone() => ++Postponed >= MaxPostponed;

    /// <summary>Clears the mark: the re-check ran, or a visit's outfit search planned over everything she owns.</summary>
    public void Clear()
    {
        RecheckAt = 0;
        _due.Clear();
        Postponed = 0;
    }

    /// <summary>The quiet moments a mark waits through while the search still thinks before it is spent (Lifestone's own bound, not a game fact).</summary>
    public const int MaxPostponed = 3;

    /// <summary>The longest a field re-check runs before the fight takes her back (Lifestone's own: the search's own wait, <see cref="OutfitSearch.WaitSeconds"/>, and as long again for the wields).</summary>
    public const double RunSeconds = OutfitSearch.WaitSeconds * 2;

    public const string LogCategory = "gear";

    /// <summary>A mark spent by quiet moments that all passed while the search still thought.</summary>
    public const string NoQuietTodo = "TODO(outfit-field-no-quiet): the outfit search was still thinking at each of the quiet moments the mark waits for; the piece waits for the next town visit";

    /// <summary>A field re-check that did not end within <see cref="RunSeconds"/>.</summary>
    public const string LateTodo = "TODO(outfit-field-late): the wear pick in the field did not end within its bound; the fight takes her back and the piece waits for the next town visit";

    /// <summary>
    /// Whether a looted piece marks the outfit due: an appraised armour, clothing or jewellery piece (no caster), every wield requirement met (<c>CheckWieldRequirement</c>, Player_Inventory.cs:2126-2229 @95ef426d) and every
    /// activation requirement met, so its spells light at the wield (<c>CheckUseRequirements</c>, WorldObject_Use.cs:191-324 @95ef426d). The outfit search weighs exactly the appraised armour, clothing and jewellery
    /// (<see cref="ArmourStore.ViewAll(GameState, out int)"/>).
    /// </summary>
    /// <param name="piece">The looted piece.</param>
    /// <param name="skills">Her numbers now.</param>
    /// <param name="why">Why, for the log.</param>
    public static bool Weighs(GearCandidate piece, IGearSkills skills, out string why)
    {
        ArgumentNullException.ThrowIfNull(piece);
        ArgumentNullException.ThrowIfNull(skills);
        if ((piece.ItemType & SelfEquipJudge.CasterType) != 0 || GearScore.SlotOf(piece.ItemType, piece.Coverage, piece.ValidLocations) is not (GearSlot.Armour or GearSlot.Jewellery))
        {
            why = "not armour, clothing or jewellery";
            return false;
        }

        if (piece.Appraisal is not { IsNotFound: false } appraisal)
        {
            why = "not appraised";
            return false;
        }

        if (SelfEquipJudge.WieldUnmet(appraisal, skills) is { } wield)
        {
            why = "she cannot wield it: " + wield;
            return false;
        }

        if (SelfEquipJudge.ActivationUnmet(appraisal, skills) is { } dark)
        {
            why = "its spells would stay off: " + dark;
            return false;
        }

        why = "an appraised piece she can wield and light now";
        return true;
    }

    /// <summary>
    /// Why the moment is not quiet for the wear pick, or null when it is: the fight's own rules for a move between kills (the combines' and the buff refresh's): no attacker on her, no hostile in reach and no hit taken lately,
    /// her health over the heal line, no loot, kill notice or claim in flight, not leaving the ground, and the last pick-up settled. The fight asks it only at its choice, so no cast is in flight.
    /// </summary>
    /// <param name="m">The moment.</param>
    public static string? Unquiet(in OutfitFieldMoment m) =>
        m.Attackers > 0 ? string.Create(CultureInfo.InvariantCulture, $"{m.Attackers} attacker(s) on her")
        : m.Hostile is { } hostile ? hostile
        : m.HealthUnderFloor ? "her health is under the heal line"
        : m.Busy ? "a loot, a kill notice or a claim is in flight"
        : m.Leaving ? "she is leaving the ground"
        : m.SinceLootSeconds < m.SettleSeconds ? string.Create(CultureInfo.InvariantCulture, $"the last pick-up {m.SinceLootSeconds:0.0} s ago is still settling ({m.SettleSeconds:0.#} s)")
        : null;

    /// <summary>The report's line for a looted piece that would mark the outfit due.</summary>
    /// <param name="piece">The piece's name.</param>
    public static string WouldLine(string piece) => $"outfit field (report): would re-check: {piece} looted";

    /// <summary>The names of the due pieces, quoted, for a log line.</summary>
    /// <param name="due">The due pieces.</param>
    public static string Names(IEnumerable<(uint Guid, string Name)> due) =>
        string.Join(", ", due.Select(d => string.Create(CultureInfo.InvariantCulture, $"'{d.Name}' 0x{d.Guid:X8}")));
}
