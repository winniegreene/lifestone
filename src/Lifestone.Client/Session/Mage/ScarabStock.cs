using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Magic;
using Lifestone.ServerTools;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// The owner's ruling (docs/autopilot-rules.md, its line Fifty of every scarab): she carries <see cref="Keep"/> of every scarab her book burns, as the purse allows, and every shop tops them back up. This is the rule's one
/// home: which wares it covers (<see cref="Covers"/>) and the keep it gives a line (<see cref="KeepOf"/>). It is read only where she shops (the home walk's buy list, the pack budget, the town stock's stop), so being under it never
/// calls a trip. docs/session.md section 194 holds the design.
/// </summary>
public sealed class ScarabStock
{
    /// <summary>The owner's number: the count of each scarab her book burns that she keeps (docs/autopilot-rules.md, its line Fifty of every scarab).</summary>
    public const int Keep = 50;

    /// <summary>The rule's tag in the log.</summary>
    public const string Tag = "scarab-stock";

    /// <summary>
    /// Chorizite's component id (<see cref="ComponentWeenies"/>: component 111, weenie 7581). Retail's scarab-only formula keeps it beside the scarabs (<see cref="SpellFormulaRules.IsScarabOnlyComponent"/>), but it is no scarab: its
    /// own stock line rules it.
    /// </summary>
    public const uint ChoriziteComponentId = 111;

    private readonly HashSet<uint> _wcids;

    private ScarabStock(HashSet<uint> wcids) => _wcids = wcids;

    /// <summary>The rule over no ware: her book is not read, or no spell table was given (never a keep raised on a guess).</summary>
    public static ScarabStock None { get; } = new([]);

    /// <summary>The scarabs the rule covers, by weenie class id.</summary>
    public IReadOnlyCollection<uint> Wcids => _wcids;

    /// <summary>
    /// True for a scarab: a component of the scarab-only formula (<see cref="SpellFormulaRules.IsScarabOnlyComponent"/>) that is not chorizite. The Prismatic Taper is a foci slot but no scarab, so it is false.
    /// </summary>
    /// <param name="wcid">The weenie class id.</param>
    public static bool IsScarab(uint wcid) =>
        ComponentWeenies.TryGetByWcid(wcid, out var c) && SpellFormulaRules.IsScarabOnlyComponent(c.ComponentId) && c.ComponentId != ChoriziteComponentId;

    /// <summary>
    /// The rule over what the book burns (<see cref="FociComponents.BookBurns(IEnumerable{IReadOnlyList{uint}})"/>): every scarab it names. The buff bot's fee scarab (<see cref="BuffBotWire.FeeWcid"/>) is left out: its keep is the
    /// fee's own rule (<see cref="Grounds.BuffBotFee"/>), which keeps 100 or more.
    /// </summary>
    /// <param name="burns">What the book burns, by weenie class id.</param>
    public static ScarabStock Of(IReadOnlyDictionary<uint, int> burns)
    {
        ArgumentNullException.ThrowIfNull(burns);
        return new([.. burns.Keys.Where(w => IsScarab(w) && w != BuffBotWire.FeeWcid)]);
    }

    /// <summary>The rule over her book: <see cref="None"/> while the book is not read or no spell table is given.</summary>
    /// <param name="book">Her spellbook.</param>
    /// <param name="spells">The spell table, or null.</param>
    public static ScarabStock Of(Spellbook book, IReadOnlyDictionary<uint, SpellInfo>? spells)
    {
        ArgumentNullException.ThrowIfNull(book);
        return !book.IsKnown || spells is null ? None : Of(FociComponents.BookBurns(book.Spells.Keys, spells, out _));
    }

    /// <summary>True when the rule covers <paramref name="wcid"/>: a scarab her book burns.</summary>
    /// <param name="wcid">The weenie class id.</param>
    public bool Covers(uint wcid) => _wcids.Contains(wcid);

    /// <summary>The keep of a line of <paramref name="wcid"/> whose own keep is <paramref name="keep"/>: at least <see cref="Keep"/> for a ware the rule covers, never lowered; any other ware's keep as it is.</summary>
    /// <param name="wcid">The weenie class id.</param>
    /// <param name="keep">The line's own keep.</param>
    public int KeepOf(uint wcid, int keep) => Covers(wcid) ? Math.Max(keep, Keep) : keep;

    /// <summary>The rule's words for one line, for the log: <c>scarab-stock: 50 of each scarab her book burns (the line keeps 20)</c>.</summary>
    /// <param name="keep">The line's own keep.</param>
    public static string Why(int keep) =>
        string.Create(CultureInfo.InvariantCulture, $"{Tag}: {Keep} of each scarab her book burns, topped up at every shop (the line's own keep {keep})");
}
