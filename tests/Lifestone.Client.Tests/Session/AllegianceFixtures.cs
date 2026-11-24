using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session;

/// <summary>Made-up allegiance profiles for the allegiance tests (retail-gap S07): the records in ACE's order (monarch, patron, player, vassals), names Lifestone-authored.</summary>
internal static class AllegianceFixtures
{
    public const uint Player = ReducerHarness.PlayerGuid;
    public const uint MonarchId = 0x50000010;
    public const uint PatronId = 0x50000011;
    public const uint VassalA = 0x50000020;
    public const uint VassalB = 0x50000021;
    public const uint Stranger = 0x50000099;

    public static AllegianceRecord Record(uint id, string name, ushort rank = 1, bool online = true, uint tithed = 0, byte heritage = 1, byte gender = 2) =>
        new(id, 0, tithed, AllegianceRecord.HasAllegianceAgeBit | AllegianceRecord.HasPackedLevelBit | (online ? AllegianceRecord.LoggedInBit : 0), gender, heritage, rank, 10, 0, 0, 0, 0, name);

    public static AllegianceHierarchyMsg Hierarchy(string name, params AllegianceNodeRecord[] nodes) =>
        new(0x000B, [], 256, [], 0, 0, 0, 0, string.Empty, string.Empty, nodes.Length == 0 ? 0 : 0x7E000001u, default, name, 0, 0, 0, [.. nodes]);

    /// <summary>Monarch (online), patron (offline) between, the player (pass-up 1234), and two vassals A (online, 55) and B (offline, 66) in the wire's order.</summary>
    public static AllegianceProfileMsg Full(bool patronOnline = false) => new(6, 2, Hierarchy(
        "The Order",
        new AllegianceNodeRecord(0, Record(MonarchId, "Monarch One", 3)),
        new AllegianceNodeRecord(MonarchId, Record(PatronId, "Patron Two", 2, patronOnline)),
        new AllegianceNodeRecord(PatronId, Record(Player, "Self Three", 2, true, 1234)),
        new AllegianceNodeRecord(Player, Record(VassalA, "Vassal A", 1, true, 55)),
        new AllegianceNodeRecord(Player, Record(VassalB, "Vassal B", 1, false, 66))));

    /// <summary>The player sworn straight to the monarch (the patron is the monarch).</summary>
    public static AllegianceProfileMsg UnderMonarch() => new(2, 0, Hierarchy(
        "The Order",
        new AllegianceNodeRecord(0, Record(MonarchId, "Monarch One", 2)),
        new AllegianceNodeRecord(MonarchId, Record(Player, "Self Three", 1, true, 77))));

    /// <summary>The player is the monarch with vassal A.</summary>
    public static AllegianceProfileMsg AsMonarch() => new(2, 1, Hierarchy(
        "Self Three",
        new AllegianceNodeRecord(0, Record(Player, "Self Three", 2)),
        new AllegianceNodeRecord(Player, Record(VassalA, "Vassal A", 1, true, 55))));

    /// <summary>ACE's no-allegiance form.</summary>
    public static AllegianceProfileMsg None() => new(0, 0, Hierarchy(string.Empty));

    public static AllegianceProfile Profile(AllegianceProfileMsg message, uint rank = 0) => AllegianceProfile.From(rank, message, 1, DateTimeOffset.UnixEpoch);
}
