using System.Text;
using Lifestone.ServerTools;

namespace Lifestone.ServerMod;

/// <summary>
/// D138, M6 item 17: the stand-in's state file, <see cref="BuffBotLedger.FileName"/> in ACE's runtime folder (the parent of the mods folder). The ledger's text is shared (server/mod/Shared/BuffBotLedger.cs); the file is the mod's,
/// written whole to a side file and moved over the old one, so a crash mid-write leaves the last good copy, and a file it cannot read is never replaced.
/// </summary>
internal static class BuffBotLedgerFile
{
    /// <summary>The ledger in <paramref name="path"/>, or the outfit when there is no file (<paramref name="outfit"/> true); throws <see cref="FormatException"/> or an I/O error when the file cannot be read.</summary>
    /// <param name="path">The state file.</param>
    /// <param name="outfit">True when the file did not exist.</param>
    public static BuffBotLedger Load(string path, out bool outfit)
    {
        outfit = !File.Exists(path);
        return outfit ? BuffBotLedger.Outfit() : BuffBotLedger.FromJson(File.ReadAllText(path, Encoding.UTF8));
    }

    /// <summary>Writes the ledger to <paramref name="path"/>: whole, to a side file first, then moved over the old one.</summary>
    /// <param name="path">The state file.</param>
    /// <param name="utc">The time written.</param>
    /// <param name="ledger">The ledger.</param>
    public static void Save(BuffBotLedger ledger, string path, DateTime utc)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        var side = path + ".writing";
        File.WriteAllText(side, ledger.ToJson(utc), new UTF8Encoding(false));
        File.Move(side, path, overwrite: true);
    }
}
