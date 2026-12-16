namespace Lifestone.Client.Session.Quartermaster;

/// <summary>Where a host keeps the gear keep's discard lists: a file beside the session's log (docs/rating.md, "The gear keep").</summary>
public interface IGearDiscardFiles
{
    /// <summary>Adds one stop's discard list to the session's file and says where it is.</summary>
    /// <param name="text">The list (<see cref="GearKeep.DiscardList"/>).</param>
    /// <returns>The file's full path.</returns>
    string Append(string text);

    /// <summary>Writes the full record of her pieces (<see cref="GearLedger.Json"/>) over the last one and says where it is; null for a host that keeps none.</summary>
    /// <param name="json">The record.</param>
    string? WriteLedger(string json) => null;
}

/// <summary>The host's discard-list file, set once at start as <see cref="Mage.LootTableStore"/> is. A host that sets none writes no list, and the stop's log line says so.</summary>
public static class GearDiscardStore
{
    private static IGearDiscardFiles? _files;

    /// <summary>The host's file, or null for none.</summary>
    /// <param name="files">The file.</param>
    public static void Use(IGearDiscardFiles? files) => _files = files;

    /// <summary>Adds <paramref name="text"/> to the host's file; null when the host keeps none.</summary>
    /// <param name="text">The list.</param>
    public static string? Append(string text) => _files?.Append(text);

    /// <summary>Writes the full record of her pieces, or returns null when the host keeps no files.</summary>
    /// <param name="json">The record (<see cref="GearLedger.Json"/>).</param>
    public static string? WriteLedger(string json) => _files?.WriteLedger(json);
}
