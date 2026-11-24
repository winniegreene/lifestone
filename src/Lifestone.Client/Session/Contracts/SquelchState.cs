using System.Collections.Immutable;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Contracts;

/// <summary>One squelched character of the SquelchDB (S05 chat-commands): its id, name, type mask words and account flag, in the wire's order.</summary>
/// <param name="Guid">The character's id.</param>
/// <param name="Name">The character's name.</param>
/// <param name="Masks">The mask words (retail's 128-bit <c>vlong</c>: word 0 holds types 0-31).</param>
/// <param name="Account">True for an account squelch (ACE's <c>SquelchDB.CharactersPlus</c>).</param>
public readonly record struct SquelchEntry(uint Guid, string Name, ImmutableArray<uint> Masks, bool Account)
{
    /// <summary>True when no mask bit is set (retail's <c>NextSquelchIteration</c> stops at such an entry).</summary>
    public bool IsEmpty => Masks.All(static m => m == 0);
}

/// <summary>
/// The squelch database the server sent (GameEvent 0x01F4 SetSquelchDB; S05 chat-commands, docs/retail-ui.md section 21.2), kept as <c>gmCCommunicationSystem::SetSquelchDB</c> (11.6096 0x0058A050)
/// keeps it and cleared at each world entry as <c>CPlayerSystem::LogOnCharacter</c> (11.6096 0x00560600) clears it (<c>ClearSquelchDB</c>, 11.6096 0x0058A070).
/// </summary>
public sealed class SquelchState
{
    /// <summary>The empty database.</summary>
    public static SquelchState Empty { get; } = new([], [], []);

    private SquelchState(ImmutableArray<SquelchEntry> characters, ImmutableArray<string> accounts, ImmutableArray<uint> globals)
    {
        Characters = characters;
        Accounts = accounts;
        Globals = globals;
    }

    /// <summary>The database of a SetSquelchDB.</summary>
    public static SquelchState From(SquelchDbEvent db)
    {
        ArgumentNullException.ThrowIfNull(db);
        return new SquelchState(
            [.. db.Characters.Select(static c => new SquelchEntry(c.Guid, c.Info.Name, c.Info.Masks, c.Info.Account))],
            [.. db.Accounts.Select(static a => a.Name)],
            db.Globals.Masks);
    }

    /// <summary>The squelched characters, in the wire's order.</summary>
    public ImmutableArray<SquelchEntry> Characters { get; }

    /// <summary>The account hash's names (ACE always sends none).</summary>
    public ImmutableArray<string> Accounts { get; }

    /// <summary>The global filter's mask words.</summary>
    public ImmutableArray<uint> Globals { get; }

    /// <summary>
    /// True when <paramref name="textType"/> is a type the client tests (<c>gmCCommunicationSystem::IsSquelched</c>, 11.6096 0x0058A000: type 1, "all", or a legal type of
    /// <c>LogTextTypeEnumMapper::IsLegalChannel</c>, 11.4186 0x006B0E10: 2, 3, 6, 7, 12, 16 to 19, 21 to 25).
    /// </summary>
    public static bool IsLegalType(uint textType) => textType is 2 or 3 or 6 or 7 or 12 or 16 or 17 or 18 or 19 or 21 or 22 or 23 or 24 or 25;

    /// <summary>
    /// <c>SquelchDB::IsSquelched</c> (11.6096 0x006B2360) behind <c>gmCCommunicationSystem::IsSquelched</c>: a type that is neither 1 nor legal is never squelched; the globals squelch the type; type 17
    /// (spellcasting) is then never squelched by a person; an account name in the account hash squelches; else the character's mask has the type's bit (type 1: every bit of the 128).
    /// </summary>
    /// <param name="guid">The speaker's id, or 0 for none (a channel line).</param>
    /// <param name="accountName">The speaker's account name, or empty (the client never knows one; kept for the rule's shape).</param>
    /// <param name="textType">The chat text type.</param>
    public bool IsSquelched(uint guid, string accountName, uint textType)
    {
        if (textType != 1 && !IsLegalType(textType))
        {
            return false;
        }

        if (HasType(Globals, textType))
        {
            return true;
        }

        if (textType == 17)
        {
            return false;
        }

        if (!string.IsNullOrEmpty(accountName) && Accounts.Contains(accountName, StringComparer.Ordinal))
        {
            return true;
        }

        if (guid == 0)
        {
            return false;
        }

        foreach (var entry in Characters)
        {
            if (entry.Guid == guid)
            {
                return HasType(entry.Masks, textType);
            }
        }

        return false;
    }

    /// <summary>
    /// The by-name test the combat lines use (<c>gmCCommunicationSystem::IsSquelched</c> with the other party's name; S05 closes TODO(m3-squelch-combat)): the globals, or the entry whose name matches
    /// (case-blind) holding the type.
    /// </summary>
    public bool IsNameSquelched(string? name, uint textType)
    {
        if (textType != 1 && !IsLegalType(textType))
        {
            return false;
        }

        if (HasType(Globals, textType))
        {
            return true;
        }

        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        foreach (var entry in Characters)
        {
            if (string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return HasType(entry.Masks, textType);
            }
        }

        return false;
    }

    /// <summary>The character entry of <paramref name="guid"/>, if squelched.</summary>
    public bool TryGet(uint guid, out SquelchEntry entry)
    {
        foreach (var e in Characters)
        {
            if (e.Guid == guid)
            {
                entry = e;
                return true;
            }
        }

        entry = default;
        return false;
    }

    /// <summary>True when the mask words hold <paramref name="textType"/> (type 1: all 128 bits set, <c>SquelchInfo::IsSquelched</c>, 11.4186 0x006B0D80).</summary>
    public static bool HasType(ImmutableArray<uint> masks, uint textType)
    {
        if (masks.IsDefaultOrEmpty)
        {
            return false;
        }

        if (textType == 1)
        {
            // Retail's vlong is four words; ACE sends four copies of AllChannels (0xFFFFFFFF) for "all", which is what this reads.
            return masks.Length >= 4 && masks.Take(4).All(static m => m == uint.MaxValue);
        }

        var word = (int)(textType / 32);
        return word < masks.Length && (masks[word] & (1u << (int)(textType % 32))) != 0;
    }

    /// <summary>The text types a mask holds, in type order (the names come from <see cref="SquelchCategories"/>).</summary>
    public static IEnumerable<uint> TypesOf(ImmutableArray<uint> masks)
    {
        if (masks.IsDefaultOrEmpty)
        {
            yield break;
        }

        for (uint t = 0; t < 32 * Math.Min(masks.Length, 4); t++)
        {
            if (IsLegalType(t) && HasType(masks, t))
            {
                yield return t;
            }
        }
    }
}

/// <summary>
/// The squelch categories, the names <c>LogTextTypeEnumMapper::LogTextTypeToString</c> and <c>LogTextTypeFromString</c> (11.4186 0x006AFF90, 11.6096 0x006B1460) map to the text types (matched
/// case-blind, as <c>__stricmp</c> does).
/// </summary>
public static class SquelchCategories
{
    private static readonly (string Name, uint Type)[] Rows =
    [
        ("Default", 0), ("Speech", 2), ("Tell", 3), ("Speech_Direct_Send", 4), ("System", 5), ("Combat", 6), ("Magic", 7), ("Channel", 8), ("Channel_Send", 9), ("Social", 10),
        ("Social_Send", 11), ("Emote", 12), ("Advancement", 13), ("Abuse", 14), ("Help", 15), ("Appraisal", 16), ("Spellcasting", 17), ("Allegiance", 18), ("Fellowship", 19),
        ("World_Broadcast", 20), ("Combat_Enemy", 21), ("Combat_Self", 22), ("Recall", 23), ("Craft", 24), ("Salvaging", 25), ("Admin_Tell", 31),
    ];

    // LogTextTypeFromString also takes "All" (type 1) and "Assessment" (a second name of type 16); LogTextTypeToString never gives them.
    private static readonly (string Name, uint Type)[] ParseOnly = [("All", 1), ("Assessment", 16)];

    /// <summary>Every category, in text type order.</summary>
    public static IReadOnlyList<(string Name, uint Type)> All { get; } = [.. Rows.OrderBy(static r => r.Type)];

    /// <summary>The text type a category names (<c>LogTextTypeFromString</c>), or false.</summary>
    public static bool TryParse(string name, out uint type)
    {
        foreach (var (n, t) in Rows.Concat(ParseOnly))
        {
            if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase))
            {
                type = t;
                return true;
            }
        }

        type = 0;
        return false;
    }

    /// <summary>The name of a text type (<c>LogTextTypeToString</c>), "Unknown" for one it lacks.</summary>
    public static string NameOf(uint type)
    {
        foreach (var (n, t) in Rows)
        {
            if (t == type)
            {
                return n;
            }
        }

        return "Unknown";
    }
}
