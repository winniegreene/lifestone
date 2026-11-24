using Lifestone.Client.Session.Mage;

namespace Lifestone.Headless;

/// <summary>The ground loot tables in the checkout's <c>cache/loot-table</c> (docs/loot-table.md): the host reads them, as the client does no file I/O.</summary>
/// <param name="directory">The folder.</param>
internal sealed class LootTableFolder(string directory) : ILootTableFiles
{
    /// <inheritdoc/>
    public string? ReadText(string ground)
    {
        var path = Path.Combine(directory, ground + ".json");
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    /// <inheritdoc/>
    public string Where(string ground) => LootTableStore.Directory + "/" + ground + ".json";
}
