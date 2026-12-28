using DatReaderWriter.Enums;
using Lifestone.Client.Session.Scenarios;
using System.Globalization;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// The owner's scarab ruling (docs/autopilot-rules.md, "Scarabs"): she tops every scarab her book burns up to her settings file's count at any shop, and until she can cast with a Gold, Pyreal or Platinum Scarab a visit
/// buys only a share of it. This is the rule's one home: which wares it covers (<see cref="Covers"/>), the keep it gives a line (<see cref="KeepOf"/>) and the visit's ceiling (<see cref="VisitCeiling"/>). It is read only where
/// she shops, so being under the keep never calls a trip. docs/session.md section 194 holds the design.
/// </summary>
public sealed class ScarabStock
{
    /// <summary>The rule's tag in the log.</summary>
    public const string Tag = "scarab-stock";

    /// <summary>
    /// Chorizite's component id (<see cref="ComponentWeenies"/>: component 111, weenie 7581). Retail's scarab-only formula keeps it beside the scarabs (<see cref="SpellFormulaRules.IsScarabOnlyComponent"/>), but it is no scarab: its
    /// own stock line rules it.
    /// </summary>
    public const uint ChoriziteComponentId = 111;

    private readonly HashSet<uint> _wcids;
    private readonly HashSet<uint> _castable;
    private readonly ScarabFigures _figures;
    private readonly Dictionary<uint, int>? _visitStart;

    private ScarabStock(HashSet<uint> wcids, HashSet<uint> castable, ScarabFigures figures, bool early, Dictionary<uint, int>? visitStart = null)
    {
        _wcids = wcids;
        _castable = castable;
        _figures = figures;
        Early = early;
        _visitStart = visitStart;
    }

    /// <summary>The rule over no ware: her book is not read, or no spell table was given (never a keep raised on a guess).</summary>
    public static ScarabStock None { get; } = new([], [], ScarabFigures.Defaults, early: false);

    /// <summary>The scarabs the rule covers, by weenie class id.</summary>
    public IReadOnlyCollection<uint> Wcids => _wcids;

    /// <summary>The spare money (her coin and trade notes above the coin floor and every reserve) a buy of scarabs over the stock she needs may spend; no limit while it is not read.</summary>
    public long Spare { get; private init; } = long.MaxValue;

    /// <summary>The same rule with <paramref name="spare"/> as the money the excess may spend.</summary>
    /// <param name="spare">Her spare money now.</param>
    public ScarabStock WithSpare(long spare) => new(_wcids, _castable, _figures, Early, _visitStart) { Spare = Math.Max(0, spare) };

    /// <summary>True until she can cast a spell that burns a Gold, Pyreal or Platinum Scarab: a visit then buys only <see cref="ScarabFigures.EarlyVisitPercent"/> of a count.</summary>
    public bool Early { get; }

    /// <summary>True when she can cast, now, a spell of her book that burns <paramref name="wcid"/>.</summary>
    /// <param name="wcid">The weenie class id.</param>
    public bool CanCastWith(uint wcid) => _castable.Contains(wcid);

    /// <summary>The most of <paramref name="wcid"/> she may hold after this visit's buys: no limit once she casts with Gold or above, else what she held as the visit began and one early share.</summary>
    /// <param name="wcid">The weenie class id.</param>
    /// <param name="held">The count she holds now.</param>
    public int VisitCeiling(uint wcid, int held)
    {
        if (!Early || !IsScarab(wcid))
        {
            return int.MaxValue;
        }

        var start = _visitStart is null ? held : _visitStart.TryGetValue(wcid, out var began) ? began : _visitStart[wcid] = held;
        return start + _figures.EarlyVisitCap(wcid);
    }

    /// <summary>
    /// True for a scarab: a component of the scarab-only formula (<see cref="SpellFormulaRules.IsScarabOnlyComponent"/>) that is not chorizite. The Prismatic Taper is a foci slot but no scarab, so it is false.
    /// </summary>
    /// <param name="wcid">The weenie class id.</param>
    public static bool IsScarab(uint wcid) =>
        ComponentWeenies.TryGetByWcid(wcid, out var c) && SpellFormulaRules.IsScarabOnlyComponent(c.ComponentId) && c.ComponentId != ChoriziteComponentId;

    /// <summary>
    /// The rule over what the book burns (<see cref="FociComponents.BookBurns(IEnumerable{IReadOnlyList{uint}})"/>): every scarab it names, with no casting read (every count is bought at once). The buff bot's fee scarab
    /// (<see cref="BuffBotWire.FeeWcid"/>) is not covered: it is the fee's own rule's (<see cref="Grounds.BuffBotFee"/>).
    /// </summary>
    /// <param name="burns">What the book burns, by weenie class id.</param>
    /// <param name="figures">Her settings file's scarab counts; the defaults when null.</param>
    public static ScarabStock Of(IReadOnlyDictionary<uint, int> burns, ScarabFigures? figures = null)
    {
        ArgumentNullException.ThrowIfNull(burns);
        HashSet<uint> wcids = [.. burns.Keys.Where(w => IsScarab(w) && w != BuffBotWire.FeeWcid && w != ScarabFigures.DiamondWcid)];
        return new(wcids, [.. burns.Keys.Where(IsScarab)], figures ?? ScarabFigures.Defaults, early: false);
    }

    /// <summary>
    /// The rule over her as she stands: what her book burns, what she can cast now (her current skill against the spell's power at her file's <c>plan_cast_chance</c>) and her file's counts. <see cref="None"/> while the book
    /// is not read or no spell table is given, and for a role that casts its own buffs alone: their components keep the buff plan's count (<see cref="SupplyLines"/>).
    /// </summary>
    /// <param name="state">The read model.</param>
    /// <param name="spells">The spell table, or null.</param>
    /// <param name="visitStart">What she held as the visit began, by wcid, filled at the first read of each; null: each read starts from the count held.</param>
    public static ScarabStock Of(GameState state, IReadOnlyDictionary<uint, SpellInfo>? spells, Dictionary<uint, int>? visitStart = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        var book = state.Self.Spellbook;
        if (!book.IsKnown || spells is null || !state.Policy.Role.CastsInTheField)
        {
            return None;
        }

        var chance = state.OwnerFigures.PlanCastChance;
        var skills = new Dictionary<MagicSchool, uint>();
        var castable = book.Spells.Keys.Where(id =>
        {
            if (!spells.TryGetValue(id, out var info))
            {
                return false;
            }

            if (!skills.TryGetValue(info.School, out var skill))
            {
                skills[info.School] = skill = GearCasts.TryCurrentSkill(state.Self.Qualities, GearCasts.SkillOf(info.School), out var value, out _) ? value : 0;
            }

            return GearCasts.Chance(skill, info.Power) >= chance;
        });
        var canCast = FociComponents.BookBurns(castable, spells, out _).Keys.Where(IsScarab).ToHashSet();
        var burns = FociComponents.BookBurns(book.Spells.Keys, spells, out _);
        var gold = canCast.Contains(GoldWcid) || canCast.Contains(PyrealWcid) || canCast.Contains(BuffBotWire.FeeWcid);
        return new([.. burns.Keys.Where(w => IsScarab(w) && w != BuffBotWire.FeeWcid && w != ScarabFigures.DiamondWcid)], canCast, state.OwnerFigures.Scarabs, early: !gold, visitStart);
    }

    /// <summary>The Gold Scarab's weenie class id (the level V component).</summary>
    public const uint GoldWcid = 687;

    /// <summary>The Pyreal Scarab's weenie class id (the level VI component).</summary>
    public const uint PyrealWcid = 690;

    /// <summary>True when the rule covers <paramref name="wcid"/>: a scarab her book burns.</summary>
    /// <param name="wcid">The weenie class id.</param>
    public bool Covers(uint wcid) => _wcids.Contains(wcid);

    /// <summary>The keep of a line of <paramref name="wcid"/> whose own keep is <paramref name="keep"/>: at least her file's count for a ware the rule covers (and for the fee's Platinum, its own), never lowered; any other ware's keep as it is.</summary>
    /// <param name="wcid">The weenie class id.</param>
    /// <param name="keep">The line's own keep.</param>
    public int KeepOf(uint wcid, int keep) => Covers(wcid) || (_castable.Count > 0 && wcid == BuffBotWire.FeeWcid) ? Math.Max(keep, _figures.KeepOf(wcid)) : keep;

    /// <summary>The rule's words for one line, for the log: <c>scarab-stock: 50 of each scarab her book burns (the line keeps 20)</c>.</summary>
    /// <param name="wcid">The scarab.</param>
    /// <param name="keep">The line's own keep.</param>
    public string Why(uint wcid, int keep) =>
        string.Create(CultureInfo.InvariantCulture, $"{Tag}: {_figures.KeepOf(wcid)} of each scarab her book burns, topped up at every shop (the line's own keep {keep}){(Early ? string.Create(CultureInfo.InvariantCulture, $"; at most {_figures.EarlyVisitCap(wcid)} a visit until she casts with Gold or above") : string.Empty)}");
}
