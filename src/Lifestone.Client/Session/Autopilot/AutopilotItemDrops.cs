using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>One item she holds, as the drop rule reads it.</summary>
/// <param name="Guid">The item's guid.</param>
/// <param name="Wcid">Its weenie class.</param>
/// <param name="Name">Its name, matched exactly against the file's <c>[Items]</c>.</param>
/// <param name="Stack">Its stack size (1 for an item that does not stack).</param>
/// <param name="Worn">True while she wears or wields it.</param>
public sealed record PackThing(uint Guid, uint Wcid, string Name, int Stack, bool Worn);

/// <summary>
/// What the drop rule needs besides the file: the foci, the ground's stock lines, and the components a school without its focus still burns.
/// </summary>
/// <param name="Foci">The focus weenies (<see cref="GearKit.MageFociWcids"/>).</param>
/// <param name="Stock">The weenies of the ground's stock and town stock lines.</param>
/// <param name="Ground">The ground's name, for the log.</param>
/// <param name="KeptFor">Each component a school she casts without its focus burns, by weenie, with the school's name.</param>
/// <param name="AllComponentsKept">Set when every component is kept and why (the pack's foci or her spellbook not read, or the account's formula unreadable); null otherwise.</param>
/// <param name="OwnerHold">The owner's hold on a guid: <see cref="AutopilotItemDropRule.Pinned"/> for a pinned piece, <see cref="AutopilotItemDropRule.Kept"/> for a kept weenie, else null; null when nothing is pinned or kept.</param>
public sealed record ItemDropFacts(IReadOnlySet<uint> Foci, IReadOnlySet<uint> Stock, string Ground, IReadOnlyDictionary<uint, string> KeptFor, string? AllComponentsKept, Func<uint, string?>? OwnerHold = null)
{
    public bool TempleHerbsPending { get; init; }
}

/// <summary>The rule's answer for one item the file marks DROP.</summary>
/// <param name="Drop">True when it is dropped.</param>
/// <param name="Token">Why it is kept: one of the <see cref="AutopilotItemDropRule"/> tokens; null for a drop.</param>
/// <param name="Why">The reason in words, for the log.</param>
public readonly record struct ItemDropVerdict(bool Drop, string? Token, string Why);

/// <summary>
/// The settings file's <c>DROP</c> word (docs/session.md section 220, "Items in play"): an item the file marks DROP is dropped, unless one of the guards keeps it. The guards keep a piece the owner pinned, a weenie the owner kept
/// (docs/instructions.md section 4, "Pins and keeps"), what she wears or wields, a focus, a scarab, a
/// Prismatic Taper and a stock line of the ground she hunts (a DROP word on one is refused by name); and a spell component while a school she casts lacks its focus and the account's formula of that school's spells burns it (ACE casts
/// the foci formula only with the school's focus, <c>SpellFormula.GetCurrentFormula</c>, SpellFormula.cs:385 @95ef426d). Pure.
/// </summary>
public static class AutopilotItemDropRule
{
    /// <summary>The guard: the owner pinned the piece (the steer desk's or the MCP's pin).</summary>
    public const string Pinned = "pinned";

    /// <summary>The guard: the owner kept the item's weenie (the steer desk's or the MCP's keep).</summary>
    public const string Kept = "kept";

    /// <summary>The guard: she wears or wields it.</summary>
    public const string Worn = "worn";

    /// <summary>The guard: a focus (<see cref="GearKit.MageFociWcids"/>).</summary>
    public const string Focus = "focus";

    /// <summary>The guard: a scarab, which every foci formula burns (<c>SpellFormula.GetFociFormula</c>).</summary>
    public const string Scarab = "scarab";

    /// <summary>The guard: a Prismatic Taper, which every foci formula burns.</summary>
    public const string PrismaticTaper = "prismatic-taper";

    /// <summary>The guard: a stock line of the ground she hunts.</summary>
    public const string StockLine = "stock-line";

    /// <summary>A component kept while a school she casts lacks its focus.</summary>
    public const string FocusMissing = "focus-missing";

    /// <summary>A component kept while what the schools burn cannot be read.</summary>
    public const string ComponentsUnread = "components-unread";

    /// <summary>The tokens of the guards a DROP word is refused by (the others keep a component for now).</summary>
    public static IReadOnlySet<string> Refusals { get; } = new HashSet<string>(StringComparer.Ordinal) { Pinned, Kept, Worn, Focus, Scarab, PrismaticTaper, StockLine };

    /// <summary>The verdict on <paramref name="thing"/>, or null when the file does not mark it DROP (KEEP, or no entry).</summary>
    /// <param name="thing">The item.</param>
    /// <param name="settings">Her settings file's values.</param>
    /// <param name="facts">The foci, the stock lines and the components still burned.</param>
    public static ItemDropVerdict? Judge(PackThing thing, AutopilotSettings settings, ItemDropFacts facts)
    {
        ArgumentNullException.ThrowIfNull(thing);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(facts);
        if (settings.ItemKeep(thing.Name) != AutopilotItemKeep.Drop)
        {
            return null;
        }

        if (facts.OwnerHold?.Invoke(thing.Guid) is { } hold)
        {
            return Keep(hold, hold == Pinned ? "the owner pinned it, and a pinned piece is never dropped" : "the owner kept its kind, and a kept item is never dropped");
        }

        if (facts.TempleHerbsPending && DowngradeSkills.Way.Herbs.Any(h => h.Herb.Wcid == thing.Wcid))
        {
            return Keep("temple-herb", "the Temple of Forgetfulness may ask for it on the next attempt");
        }

        if (thing.Worn)
        {
            return Keep(Worn, "she wears or wields it");
        }

        if (facts.Foci.Contains(thing.Wcid))
        {
            return Keep(Focus, "a focus: without it ACE casts its school on the account's full formula (SpellFormula.cs:385)");
        }

        if (thing.Name.Contains("Scarab", StringComparison.Ordinal))
        {
            return Keep(Scarab, "a scarab: every foci formula burns the level's scarab (SpellFormula.GetFociFormula)");
        }

        if (thing.Wcid == FociComponents.PrismaticTaperWcid || thing.Name.StartsWith("Prismatic Taper", StringComparison.Ordinal))
        {
            return Keep(PrismaticTaper, "a Prismatic Taper: every foci formula burns 1 to 4 (SpellFormula.GetFociFormula)");
        }

        if (facts.Stock.Contains(thing.Wcid))
        {
            return Keep(StockLine, $"a stock line of {facts.Ground}, which the town trip buys back");
        }

        if (IsComponent(thing))
        {
            if (facts.AllComponentsKept is { } all)
            {
                return Keep(ComponentsUnread, all);
            }

            if (facts.KeptFor.TryGetValue(thing.Wcid, out var school))
            {
                return Keep(FocusMissing, $"she holds no {school} focus, so ACE casts that school on the account's full formula, which burns it (SpellFormula.cs:385): kept until the focus is in her pack");
            }
        }

        return new ItemDropVerdict(true, null, "her settings file marks it DROP");
    }

    /// <summary>True for a spell component: a weenie of the component map, or a name of the component list (<see cref="AutopilotComponentDrops"/>).</summary>
    public static bool IsComponent(PackThing thing) =>
        Lifestone.Data.Magic.ComponentWeenies.TryGetByWcid((thing ?? throw new ArgumentNullException(nameof(thing))).Wcid, out _) || AutopilotComponentDrops.Names.Contains(thing.Name, StringComparer.Ordinal);

    private static ItemDropVerdict Keep(string token, string why) => new(false, token, why);
}

/// <summary>Where one drop of an <see cref="ItemDropRun"/> stands.</summary>
public enum ItemDropState
{
    /// <summary>Not sent yet.</summary>
    Ready,

    /// <summary>A drop is out and the item is still held.</summary>
    Waiting,

    /// <summary>Every item was dropped or left.</summary>
    Done,
}

/// <summary>
/// The drops of one safe point, one item at a time, check, act, check: the item is read in her packs, the drop is sent (GameAction 0x001B DropItem, <see cref="IActionApi.Drop"/>), and the item is read gone. A drop refused, failed
/// or still held <see cref="HeldSeconds"/> after its answer gets one recovery, the drop sent again; a second leaves the item in her packs by name (<see cref="Refused"/>), and the next item goes on. Pure: the caller passes the clock,
/// the read and the act.
/// </summary>
public sealed class ItemDropRun
{
    /// <summary>The token of an item still held after the drop and its recovery.</summary>
    public const string Refused = "drop-refused";

    /// <summary>The token of an item gone from her packs before its drop was sent.</summary>
    public const string NotHeld = "not-held";

    /// <summary>The wait for a dropped item to leave her packs after the drop's answer, as the town trip's discard drop waits (<see cref="Quartermaster.CarriedDrop.DropSeconds"/>).</summary>
    public const double HeldSeconds = 2;

    /// <summary>The longest wait for the drop's own answer (the drop's own timeout is 5 s, <see cref="IActionApi.Drop"/>; Lifestone's own bound above it).</summary>
    public const double AnswerSeconds = 10;

    private readonly IReadOnlyList<PackThing> _things;
    private readonly List<PackThing> _gone = [];
    private readonly List<(PackThing Thing, string Token)> _left = [];
    private int _next;
    private int _sends;
    private ActionHandle? _handle;
    private double _sentAt;
    private double _answeredAt = double.NaN;

    /// <summary>A run over <paramref name="things"/>, in order.</summary>
    public ItemDropRun(IReadOnlyList<PackThing> things) => _things = things ?? throw new ArgumentNullException(nameof(things));

    /// <summary>The items dropped and read gone, in order.</summary>
    public IReadOnlyList<PackThing> Gone => _gone;

    /// <summary>The items left in her packs, each with its token.</summary>
    public IReadOnlyList<(PackThing Thing, string Token)> Left => _left;

    /// <summary>Where it stands.</summary>
    public ItemDropState State => _next >= _things.Count ? ItemDropState.Done : _handle is null ? ItemDropState.Ready : ItemDropState.Waiting;

    /// <summary>One step: reads the item in hand through <paramref name="held"/>, sends its drop through <paramref name="drop"/> when one is due, and returns the lines to log for what changed.</summary>
    /// <param name="now">The session clock, in seconds.</param>
    /// <param name="held">True while she holds the guid.</param>
    /// <param name="drop">Sends the drop of a guid and returns its handle.</param>
    /// <param name="ownerHold">The owner's hold on a guid, read again at the check before (a pin or a keep may have come since the plan): its token leaves the item; null for none.</param>
    public IReadOnlyList<string> Step(double now, Func<uint, bool> held, Func<uint, ActionHandle> drop, Func<uint, string?>? ownerHold = null)
    {
        ArgumentNullException.ThrowIfNull(held);
        ArgumentNullException.ThrowIfNull(drop);
        var lines = new List<string>();
        while (_next < _things.Count)
        {
            var thing = _things[_next];
            if (_handle is null)
            {
                if (!held(thing.Guid))
                {
                    Leave(thing, NotHeld, "check before: it is no longer in her packs", lines);
                    continue;
                }

                if (ownerHold?.Invoke(thing.Guid) is { } hold)
                {
                    Leave(thing, hold, "check before: the owner's word holds it now", lines);
                    continue;
                }

                Send(thing, now, drop, lines, recovery: false);
                return lines;
            }

            if (!held(thing.Guid))
            {
                lines.Add(Text($"items: '{thing.Name}' x{thing.Stack} 0x{thing.Guid:X8}: check after: gone from her packs"));
                _gone.Add(thing);
                Advance();
                continue;
            }

            if (_handle.Outcome is null && now - _sentAt < AnswerSeconds)
            {
                return lines;
            }

            if (_handle.Outcome is { Succeeded: true } && double.IsNaN(_answeredAt))
            {
                _answeredAt = now;
            }

            if (_handle.Outcome is { Succeeded: true } && now - _answeredAt < HeldSeconds)
            {
                return lines;
            }

            var what = _handle.Outcome is { } o
                ? o.Succeeded ? Text($"still held {HeldSeconds:0} s after the drop's answer ({o.Kind})") : $"the drop ended {o.Kind}{(o.Detail is { } d ? ": " + d : string.Empty)}"
                : Text($"no answer {AnswerSeconds:0} s after the drop");
            if (_sends < 2)
            {
                lines.Add(Text($"items: '{thing.Name}' x{thing.Stack} 0x{thing.Guid:X8}: recovery: {what}: the drop is sent once more"));
                Send(thing, now, drop, lines, recovery: true);
                return lines;
            }

            Leave(thing, Refused, $"check after: {what} after the recovery: it stays in her packs", lines);
        }

        return lines;
    }

    private void Send(PackThing thing, double now, Func<uint, ActionHandle> drop, List<string> lines, bool recovery)
    {
        _handle = drop(thing.Guid);
        _sentAt = now;
        _answeredAt = double.NaN;
        _sends++;
        if (!recovery)
        {
            lines.Add(Text($"items: '{thing.Name}' x{thing.Stack} 0x{thing.Guid:X8}: check before: in her packs: dropped where she stands ({_handle.Summary})"));
        }
    }

    private void Leave(PackThing thing, string token, string why, List<string> lines)
    {
        lines.Add(Text($"items: '{thing.Name}' x{thing.Stack} 0x{thing.Guid:X8}: not dropped: {token}: {why}"));
        _left.Add((thing, token));
        Advance();
    }

    private void Advance()
    {
        _next++;
        _sends = 0;
        _handle = null;
    }

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
