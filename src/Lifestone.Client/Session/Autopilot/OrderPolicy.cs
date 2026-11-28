using System.Globalization;
using Lifestone.Client.Session.Autopilot.Instructions;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>How one claim of a pin ends.</summary>
public enum PinUntilKind
{
    /// <summary>Never: only an unpin or a withdraw ends it.</summary>
    Forever,

    /// <summary>Once she reaches <see cref="PinUntil.Level"/>.</summary>
    Level,

    /// <summary>At <see cref="PinUntil.Utc"/>, real time.</summary>
    Utc,
}

/// <summary>When one claim of a pin ends: never (the default), at a level she reaches, or at a UTC time (docs/instructions.md section 16, "2026-11-26, pin lifetimes").</summary>
/// <param name="Kind">How it ends.</param>
/// <param name="Level">The level that ends it, for <see cref="PinUntilKind.Level"/>; 0 otherwise.</param>
/// <param name="Utc">The time that ends it, for <see cref="PinUntilKind.Utc"/>; the default otherwise.</param>
public readonly record struct PinUntil(PinUntilKind Kind, int Level, DateTimeOffset Utc)
{
    /// <summary>A claim that stands until an unpin.</summary>
    public static PinUntil Forever => default;

    /// <summary>A claim that ends once she reaches <paramref name="level"/>.</summary>
    /// <param name="level">From 1.</param>
    public static PinUntil AtLevel(int level)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 1);
        return new(PinUntilKind.Level, level, default);
    }

    /// <summary>A claim that ends at <paramref name="utc"/>.</summary>
    /// <param name="utc">The end, real time.</param>
    public static PinUntil At(DateTimeOffset utc) => new(PinUntilKind.Utc, 0, utc);

    /// <summary>True while the claim stands: forever; below its level (a level not read yet, 0, stands); before its time.</summary>
    /// <param name="level">Her level now, 0 when not read.</param>
    /// <param name="now">The session's UTC now.</param>
    public bool Stands(int level, DateTimeOffset now) => Kind switch
    {
        PinUntilKind.Level => level < Level,
        PinUntilKind.Utc => now < Utc,
        _ => true,
    };

    /// <summary>The lifetime in words for the logs and the chat lines: <c>forever</c>, <c>until level 60</c>, <c>until 2026-11-26T18:00:00Z</c>.</summary>
    public string Words => Kind switch
    {
        PinUntilKind.Level => string.Create(CultureInfo.InvariantCulture, $"until level {Level}"),
        PinUntilKind.Utc => "until " + Utc.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
        _ => "forever",
    };

    /// <summary>Why the claim ended, for the log: <c>she reached level 60 (60 now)</c>, <c>its time ran out at 2026-11-26T18:00:00Z</c>.</summary>
    /// <param name="level">Her level now.</param>
    public string EndedWords(int level) => Kind switch
    {
        PinUntilKind.Level => string.Create(CultureInfo.InvariantCulture, $"she reached level {Level} ({level} now)"),
        PinUntilKind.Utc => "its time ran out at " + Utc.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
        _ => "it was forever", // never asked: a forever claim does not end by time or level
    };
}

/// <summary>One claimant of a pin and when its claim ends. A bare id reads as a claim that stands forever.</summary>
/// <param name="Id">An order item id, an owner's order id or a chat id (<c>chat-&lt;n&gt;</c>).</param>
/// <param name="Until">When its claim ends.</param>
public sealed record PinClaimant(string Id, PinUntil Until)
{
    /// <summary>A claim by <paramref name="id"/> that stands forever.</summary>
    /// <param name="id">The claimant.</param>
    public static implicit operator PinClaimant(string id) => new(id, PinUntil.Forever);
}

/// <summary>
/// A standing pin: the wear judge and a model's orders never take the piece off (docs/instructions.md section 4, "Pins and keeps"). It stands while any claimant's <see cref="PinClaimant.Until"/> stands (section 16, "2026-11-26,
/// pin lifetimes").
/// </summary>
/// <param name="Guid">The piece's guid.</param>
/// <param name="Claims">The claimants, in the order they claimed, each with its lifetime. The pin ends when the last one is withdrawn or has ended, or at an unpin.</param>
/// <param name="Utc">When the first claimant pinned it (the session's UTC).</param>
public sealed record PolicyPin(uint Guid, IReadOnlyList<PinClaimant> Claims, DateTimeOffset Utc)
{
    /// <summary>The claimants' ids, in order.</summary>
    public IReadOnlyList<string> By => [.. Claims.Select(c => c.Id)];

    /// <summary>True while any claim stands.</summary>
    /// <param name="level">Her level now, 0 when not read.</param>
    /// <param name="now">The session's UTC now.</param>
    public bool Stands(int level, DateTimeOffset now) => Claims.Any(c => c.Until.Stands(level, now));

    /// <summary>
    /// When the pin ends if no claimant joins or leaves: both null while any claim is forever; else the largest level among the level claims and the latest time among the time claims, each null when no claim is of that kind.
    /// With both set, it ends once both have passed.
    /// </summary>
    public (int? Level, DateTimeOffset? Utc) Lifetime()
    {
        if (Claims.Count == 0 || Claims.Any(c => c.Until.Kind == PinUntilKind.Forever))
        {
            return (null, null);
        }

        var levels = Claims.Where(c => c.Until.Kind == PinUntilKind.Level).Select(c => c.Until.Level).ToList();
        var times = Claims.Where(c => c.Until.Kind == PinUntilKind.Utc).Select(c => c.Until.Utc).ToList();
        return (levels.Count == 0 ? null : levels.Max(), times.Count == 0 ? null : times.Max());
    }

    /// <summary>The claimants with their lifetimes in words: <c>o1 (forever), chat-3 (until level 60)</c>.</summary>
    public string ClaimsWords => string.Join(", ", Claims.Select(c => $"{c.Id} ({c.Until.Words})"));

    /// <summary>The claimants for a report: their ids alone while every claim is forever (<c>o1, chat-3</c>), else <see cref="ClaimsWords"/>.</summary>
    public string ByWords => Claims.All(c => c.Until.Kind == PinUntilKind.Forever) ? string.Join(", ", By) : ClaimsWords;
}

/// <summary>A pin that ended by its lifetime (<see cref="OrderPolicy.Expire"/>).</summary>
/// <param name="Pin">The pin as it stood before its claims ended.</param>
/// <param name="Level">Her level when it ended.</param>
public sealed record PinEnd(PolicyPin Pin, int Level)
{
    /// <summary>The newest claim's lifetime, for the HUD's one reason.</summary>
    public PinUntil Last => Pin.Claims[^1].Until;

    /// <summary>Why it ended, each claim's end in words: <c>o1: she reached level 60 (60 now)</c>.</summary>
    public string Reason => string.Join("; ", Pin.Claims.Select(c => $"{c.Id}: {c.Until.EndedWords(Level)}"));
}

/// <summary>A standing keep: no stack of the weenie is sold, dropped for room or banked while it stands.</summary>
/// <param name="Wcid">The weenie class id.</param>
/// <param name="Have">The largest count a claimant named, for the report only: the sale keeps every stack.</param>
/// <param name="By">The claimants, in the order they claimed: order item ids, an owner's order id or a chat id. The keep ends when the last one is withdrawn.</param>
/// <param name="Utc">When the first claimant made it (the session's UTC).</param>
public sealed record PolicyKeep(uint Wcid, int Have, IReadOnlyList<string> By, DateTimeOffset Utc);

/// <summary>A piece on the discard list: the next town trip drops it at home (docs/instructions.md section 4, "The discard list").</summary>
/// <param name="Guid">The piece's guid.</param>
/// <param name="Name">Its name when it was taken out of the chest.</param>
/// <param name="By">The claimants: the discard orders' item ids, or a chat id.</param>
/// <param name="Utc">When it was put on the list (the session's UTC).</param>
public sealed record PolicyDiscard(uint Guid, string Name, IReadOnlyList<string> By, DateTimeOffset Utc);

/// <summary>The pins and keeps as the order book saves them, and the discard list.</summary>
/// <param name="Pins">The pins, in the order they were made.</param>
/// <param name="Keeps">The keeps, in the order they were made.</param>
public sealed record OrderPolicyData(IReadOnlyList<PolicyPin> Pins, IReadOnlyList<PolicyKeep> Keeps)
{
    /// <summary>The discard list, in the order it was made.</summary>
    public IReadOnlyList<PolicyDiscard> Discards { get; init; } = [];
}

/// <summary>What a write to <see cref="OrderPolicy"/> did.</summary>
public enum PolicyChange
{
    /// <summary>The policy changed.</summary>
    Stored,

    /// <summary>Nothing to change: the pin or keep already stands as asked, or what was to end does not stand.</summary>
    Already,

    /// <summary>Refused: the pins or the keeps are at <see cref="InstructionLimits.PolicyCap"/>.</summary>
    Full,

    /// <summary>A new claimant joined a pin that stood: the book saves it, and the caller is answered already, since the pin stood as asked.</summary>
    Joined,
}

/// <summary>
/// The process's pins and keeps for one character's order book (docs/instructions.md section 4, "Pins and keeps"). One object, as <see cref="OrderLeases"/>: every run's options are copies, so it outlives the runs. The command runner
/// writes it; a run reads it at its safe points through <see cref="For"/> and makes one write there, on the frame thread the runner ticks on: <see cref="Expire"/>, whose change the runner saves. Each list is replaced whole at a change, so a reader on another thread sees one list or the other, never half of one.
/// </summary>
public sealed class OrderPolicy
{
    private PolicyPin[] _pins = [];
    private PolicyKeep[] _keeps = [];
    private PolicyDiscard[] _discards = [];

    /// <summary>Rises at every change, a restore, a bind and a clear.</summary>
    public long Revision { get; private set; }

    /// <summary>The book's character guid; 0 while no book is bound or restored.</summary>
    public uint CharacterGuid { get; private set; }

    /// <summary>The pins, in the order they were made.</summary>
    public IReadOnlyList<PolicyPin> Pins => _pins;

    /// <summary>The keeps, in the order they were made.</summary>
    public IReadOnlyList<PolicyKeep> Keeps => _keeps;

    /// <summary>The discard list, in the order it was made.</summary>
    public IReadOnlyList<PolicyDiscard> Discards => _discards;

    /// <summary>The pins, keeps and discards for the character in the world, or null unless <paramref name="selfGuid"/> is the book's guid and not 0.</summary>
    /// <param name="selfGuid">Her guid in the world.</param>
    public OrderPolicyData? For(uint selfGuid) => selfGuid != 0 && selfGuid == CharacterGuid ? new OrderPolicyData(_pins, _keeps) { Discards = _discards } : null;

    /// <summary>
    /// Puts <paramref name="guid"/> on the discard list for <paramref name="by"/>: a new row, <see cref="PolicyChange.Joined"/> when it stands and <paramref name="by"/> joins its claimants, <see cref="PolicyChange.Already"/> when
    /// <paramref name="by"/> claims it already, <see cref="PolicyChange.Full"/> for a new row at the cap.
    /// </summary>
    /// <param name="guid">The piece.</param>
    /// <param name="name">Its name.</param>
    /// <param name="by">Who discards it.</param>
    /// <param name="utc">When.</param>
    internal PolicyChange Discard(uint guid, string name, string by, DateTimeOffset utc)
    {
        ArgumentOutOfRangeException.ThrowIfZero(guid);
        ArgumentException.ThrowIfNullOrEmpty(by);
        var at = Array.FindIndex(_discards, d => d.Guid == guid);
        if (at >= 0)
        {
            var row = _discards[at];
            if (row.By.Contains(by, StringComparer.Ordinal))
            {
                return PolicyChange.Already;
            }

            var next = (PolicyDiscard[])_discards.Clone();
            next[at] = row with { By = [.. row.By, by] };
            _discards = next;
            Revision++;
            return PolicyChange.Joined;
        }

        if (_discards.Length >= InstructionLimits.PolicyCap)
        {
            return PolicyChange.Full;
        }

        _discards = [.. _discards, new PolicyDiscard(guid, name ?? "?", [by], utc)];
        Revision++;
        return PolicyChange.Stored;
    }

    /// <summary>Strikes <paramref name="guid"/> from the discard list (dropped, or struck undropped): <see cref="PolicyChange.Already"/> when it is not on it.</summary>
    /// <param name="guid">The piece.</param>
    internal PolicyChange Strike(uint guid)
    {
        if (!Array.Exists(_discards, d => d.Guid == guid))
        {
            return PolicyChange.Already;
        }

        _discards = Array.FindAll(_discards, d => d.Guid != guid);
        Revision++;
        return PolicyChange.Stored;
    }

    /// <summary>
    /// Pins <paramref name="guid"/> for <paramref name="by"/>: a new pin, or <see cref="PolicyChange.Joined"/> when it is pinned and <paramref name="by"/> joins its claimants, so a withdraw of another claimant leaves it;
    /// <see cref="PolicyChange.Already"/> when <paramref name="by"/> claims it already; <see cref="PolicyChange.Full"/> for a new pin at the cap.
    /// </summary>
    /// <param name="guid">The piece.</param>
    /// <param name="by">Who pins it.</param>
    /// <param name="utc">When.</param>
    /// <param name="until">When this claim ends; forever by default.</param>
    internal PolicyChange Pin(uint guid, string by, DateTimeOffset utc, PinUntil until = default)
    {
        ArgumentOutOfRangeException.ThrowIfZero(guid);
        ArgumentException.ThrowIfNullOrEmpty(by);
        var at = Array.FindIndex(_pins, p => p.Guid == guid);
        if (at >= 0)
        {
            var pin = _pins[at];
            if (pin.Claims.Any(c => string.Equals(c.Id, by, StringComparison.Ordinal)))
            {
                return PolicyChange.Already;
            }

            var next = (PolicyPin[])_pins.Clone();
            next[at] = pin with { Claims = [.. pin.Claims, new PinClaimant(by, until)] };
            _pins = next;
            Revision++;
            return PolicyChange.Joined;
        }

        if (_pins.Length >= InstructionLimits.PolicyCap)
        {
            return PolicyChange.Full;
        }

        _pins = [.. _pins, new PolicyPin(guid, [new PinClaimant(by, until)], utc)];
        Revision++;
        return PolicyChange.Stored;
    }

    /// <summary>
    /// Ends the claims whose lifetime is over at <paramref name="level"/> and <paramref name="now"/>: each such claimant leaves its pin, and a pin with none left ends. Returns the pins that ended and whether anything changed (a
    /// claim ended on a pin that still stands changes the book too).
    /// </summary>
    /// <param name="level">Her live level, 0 when not read (a level claim then stands).</param>
    /// <param name="now">The session's UTC now.</param>
    internal (IReadOnlyList<PinEnd> Ended, bool Changed) Expire(int level, DateTimeOffset now)
    {
        if (!Array.Exists(_pins, p => p.Claims.Any(c => !c.Until.Stands(level, now))))
        {
            return ([], false);
        }

        var ended = new List<PinEnd>();
        var kept = new List<PolicyPin>(_pins.Length);
        foreach (var pin in _pins)
        {
            var standing = pin.Claims.Where(c => c.Until.Stands(level, now)).ToList();
            if (standing.Count == 0)
            {
                ended.Add(new PinEnd(pin, level));
                continue;
            }

            kept.Add(standing.Count == pin.Claims.Count ? pin : pin with { Claims = standing });
        }

        _pins = [.. kept];
        Revision++;
        return (ended, true);
    }

    /// <summary>Ends the pin of <paramref name="guid"/> whole, every claimant: <see cref="PolicyChange.Already"/> when none stands.</summary>
    /// <param name="guid">The piece.</param>
    internal PolicyChange Unpin(uint guid)
    {
        if (!Array.Exists(_pins, p => p.Guid == guid))
        {
            return PolicyChange.Already;
        }

        _pins = Array.FindAll(_pins, p => p.Guid != guid);
        Revision++;
        return PolicyChange.Stored;
    }

    /// <summary>
    /// Keeps <paramref name="wcid"/> for <paramref name="by"/>: a new keep, or a new claimant of a standing one (the count raised to the larger); <see cref="PolicyChange.Already"/> when <paramref name="by"/> claims it already with a
    /// count as large; <see cref="PolicyChange.Full"/> for a new keep at the cap.
    /// </summary>
    /// <param name="wcid">The weenie class id.</param>
    /// <param name="have">The count the claimant names, from 1.</param>
    /// <param name="by">The claimant.</param>
    /// <param name="utc">When.</param>
    internal PolicyChange Keep(uint wcid, int have, string by, DateTimeOffset utc)
    {
        ArgumentOutOfRangeException.ThrowIfZero(wcid);
        ArgumentOutOfRangeException.ThrowIfLessThan(have, 1);
        ArgumentException.ThrowIfNullOrEmpty(by);
        var at = Array.FindIndex(_keeps, k => k.Wcid == wcid);
        if (at < 0)
        {
            if (_keeps.Length >= InstructionLimits.PolicyCap)
            {
                return PolicyChange.Full;
            }

            _keeps = [.. _keeps, new PolicyKeep(wcid, have, [by], utc)];
            Revision++;
            return PolicyChange.Stored;
        }

        var keep = _keeps[at];
        var claims = keep.By.Contains(by, StringComparer.Ordinal);
        if (claims && have <= keep.Have)
        {
            return PolicyChange.Already;
        }

        var next = (PolicyKeep[])_keeps.Clone();
        next[at] = keep with { Have = Math.Max(have, keep.Have), By = claims ? keep.By : [.. keep.By, by] };
        _keeps = next;
        Revision++;
        return PolicyChange.Stored;
    }

    /// <summary>Ends the keep of <paramref name="wcid"/> whole, every claimant: <see cref="PolicyChange.Already"/> when none stands.</summary>
    /// <param name="wcid">The weenie class id.</param>
    internal PolicyChange Unkeep(uint wcid)
    {
        if (!Array.Exists(_keeps, k => k.Wcid == wcid))
        {
            return PolicyChange.Already;
        }

        _keeps = Array.FindAll(_keeps, k => k.Wcid != wcid);
        Revision++;
        return PolicyChange.Stored;
    }

    /// <summary>Withdraws every claim of <paramref name="by"/>: its name from each pin and each keep, a pin or keep with no claimant left ending. Returns the claims withdrawn.</summary>
    /// <param name="by">The claimant.</param>
    internal int Withdraw(string by)
    {
        ArgumentException.ThrowIfNullOrEmpty(by);
        var withdrawn = 0;
        var pins = Without(_pins, by, p => p.Claims, c => c.Id, (p, rest) => p with { Claims = rest }, ref withdrawn);
        var keeps = Without(_keeps, by, k => k.By, id => id, (k, rest) => k with { By = rest }, ref withdrawn);
        if (withdrawn == 0)
        {
            return 0;
        }

        _pins = pins;
        _keeps = keeps;
        Revision++;
        return withdrawn;
    }

    /// <summary>The rows of <paramref name="rows"/> with <paramref name="by"/> taken from their claimants, a row left with none dropped; <paramref name="withdrawn"/> counts the rows it was taken from.</summary>
    private static T[] Without<T, TClaim>(T[] rows, string by, Func<T, IReadOnlyList<TClaim>> claimants, Func<TClaim, string> id, Func<T, IReadOnlyList<TClaim>, T> with, ref int withdrawn)
    {
        var kept = new List<T>(rows.Length);
        foreach (var row in rows)
        {
            var of = claimants(row);
            if (!of.Any(c => string.Equals(id(c), by, StringComparison.Ordinal)))
            {
                kept.Add(row);
                continue;
            }

            withdrawn++;
            if (of.Count > 1)
            {
                kept.Add(with(row, [.. of.Where(c => !string.Equals(id(c), by, StringComparison.Ordinal))]));
            }
        }

        return [.. kept];
    }

    /// <summary>Replaces every pin and keep with the book's (none for null) and takes the book's guid.</summary>
    /// <param name="data">The book's pins and keeps, or null.</param>
    /// <param name="guid">The book's character guid; 0 before her first login.</param>
    internal void Restore(OrderPolicyData? data, uint guid)
    {
        _pins = data is null ? [] : [.. data.Pins.Select(p => p with { Claims = [.. p.Claims] })];
        _keeps = data is null ? [] : [.. data.Keeps.Select(k => k with { By = [.. k.By] })];
        _discards = data is null ? [] : [.. data.Discards.Select(d => d with { By = [.. d.By] })];
        CharacterGuid = guid;
        Revision++;
    }

    /// <summary>Binds the policy to the book's character once her guid is read.</summary>
    /// <param name="guid">Her guid.</param>
    internal void Bind(uint guid)
    {
        CharacterGuid = guid;
        Revision++;
    }

    /// <summary>Ends every pin and keep and unbinds the guid: the book they were saved in was set aside.</summary>
    internal void Clear()
    {
        _pins = [];
        _keeps = [];
        _discards = [];
        CharacterGuid = 0;
        Revision++;
    }

    /// <summary>The pins, keeps and discards to save, or null when there are none.</summary>
    public OrderPolicyData? Snapshot() => _pins.Length == 0 && _keeps.Length == 0 && _discards.Length == 0 ? null : new OrderPolicyData(_pins, _keeps) { Discards = _discards };
}
