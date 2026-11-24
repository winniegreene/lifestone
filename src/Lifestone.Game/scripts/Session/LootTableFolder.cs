using Lifestone.Client.Session.Mage;

namespace Lifestone.Game.Sessions;

/// <summary>The ground loot tables in the repository's <c>cache/loot-table</c> (docs/loot-table.md): the host reads them, as the client does no file I/O.</summary>
/// <param name="directory">The folder.</param>
internal sealed class LootTableFolder(string directory) : ILootTableFiles
{
    /// <inheritdoc/>
    public string? ReadText(string ground)
    {
        var path = System.IO.Path.Combine(directory, ground + ".json");
        return System.IO.File.Exists(path) ? System.IO.File.ReadAllText(path) : null;
    }

    /// <inheritdoc/>
    public string Where(string ground) => LootTableStore.Directory + "/" + ground + ".json";
}
