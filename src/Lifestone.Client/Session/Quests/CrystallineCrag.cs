namespace Lifestone.Client.Session.Quests;

/// <summary>Oorjit and Tokashi Ando share the upper landing. ACE World v0.9.296, 40099 and 40103.</summary>
internal static class CrystallineCrag
{
    internal const string Quest = "oorjit-crystalline-wisp-kill-task";
    internal const string Dungeon = "crystalline-portal-70";
    internal const uint Ordinary = 40100, Aggregate = 40101, Rare = 40102, Large = 40432;
    internal static IReadOnlyList<uint> Shards { get; } = [Large, Aggregate, Rare, Ordinary];

    internal static bool OnCrag(string ground) => ground is "crystalline-crag" or Dungeon;
    internal static bool InDungeon(uint cell) => cell >> 16 == 0x00C7;
    internal static int Limit(uint wcid) => wcid switch
    {
        Ordinary => 20,
        Rare => 10,
        Aggregate or Large => 1,
        _ => 0,
    };

    // 57690 is a Refuse emote. Offering one starts the check, then 57703 removes all ten itself.
    internal static int Units(uint wcid) => wcid == Rare ? 10 : 1;
    internal static bool CanRedeem(uint wcid, int held) => Limit(wcid) > 0 && held >= Units(wcid);
    internal static bool PaidReply(uint wcid, string text) => wcid switch
    {
        Ordinary => text.StartsWith("This crystal contains the remaining essence", StringComparison.Ordinal),
        Rare => text.StartsWith("You have discovered ten of these crystals.", StringComparison.Ordinal),
        Aggregate or Large => text.StartsWith("This is a very unique crystal indeed.", StringComparison.Ordinal),
        _ => false,
    };
}
