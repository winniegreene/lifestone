namespace Lifestone.Client.Session.Quests;

/// <summary>Rewards and inputs of the command-only journeys whose individual legs live in code.</summary>
internal static class MageMilestones
{
    internal const string Blue = "blue-aetheria";
    internal const string Yellow = "yellow-aetheria";
    internal const uint YellowSigil = 42637;
    internal const string Oswald = ChasingOswald.Key;
    internal const string Bellas = BellasAugmentation.Key;
    internal const uint Aligned = 42710, Reveal = 42645, BlueSigil = 42635, ManaForgeKey = 38456;
    internal static readonly uint[] BlueItems = [Aligned, Reveal, BlueSigil];
    internal static readonly uint[] YellowItems = [Aligned, Reveal, YellowSigil];
    internal static readonly uint[] OswaldItems = [
        ChasingOswald.AbhorrentJaw, ChasingOswald.RavenousJaw, ChasingOswald.Journal,
        ChasingOswald.Manual, ChasingOswald.AlvirreNote, ChasingOswald.VaretteOrders, ChasingOswald.WardenKey];
    internal static readonly uint[] BellasItems = [BellasAugmentation.Jaw, BellasAugmentation.Gem];

    internal static IReadOnlyList<uint> Materials(string key) => key switch
    {
        Blue => BlueItems,
        Yellow => YellowItems,
        Oswald => OswaldItems,
        Bellas => BellasItems,
        _ => [],
    };

    internal static readonly IReadOnlySet<uint> Reserves = new HashSet<uint>(
        [.. BlueItems, .. YellowItems, .. BellasItems, .. OswaldItems, ManaForgeKey]);
}
