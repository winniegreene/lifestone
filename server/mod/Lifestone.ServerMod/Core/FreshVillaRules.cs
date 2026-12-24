namespace Lifestone.ServerMod;

/// <summary>The old owner must have been seen with this house before ACE cleared its ownership on deletion.</summary>
internal readonly record struct FormerVilla(uint Owner, uint House, uint Instance)
{
    internal bool MayClear(uint pending, uint fresh, uint root, uint? houseId, uint? owner, bool villa) =>
        Owner == pending && pending != 0 && fresh != 0 && fresh != pending &&
        Instance != 0 && Instance == root && House != 0 && House == houseId && villa && owner is null or 0;

    internal static bool Applies(string caller, string account, AccountCharacter target) =>
        caller == "Qwinnie" && string.Equals(account, "qwinnie", StringComparison.OrdinalIgnoreCase) &&
        target is { Name: "Qwinnie", PendingDeletion: true, IsOnline: false };
}
