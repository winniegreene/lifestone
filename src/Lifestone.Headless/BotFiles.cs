using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.BuffBot;

namespace Lifestone.Headless;

/// <summary>
/// M6 item 17 R3c: the real bot's two files on disk for <see cref="BotBrainScenario"/> (the client does no file I/O). They live in the backend's runtime folder, beside the database whose items they describe (gitignored), under
/// <see cref="FolderName"/>: its ledger (<see cref="LedgerFileName"/>: credits, and the pack it last read), its bank's notebook (<see cref="BotBank.FileName"/>) and its settings (<see cref="KojiSettings.FileName"/>, read only). Each write goes to a side file first and then replaces the file,
/// so a stopped run never leaves half a file.
/// </summary>
/// <param name="folder">The folder (created on the first write).</param>
/// <param name="log">Where a failed write is logged (the run goes on: the next change writes again).</param>
internal sealed class BotFiles(string folder, ILogSink log) : IBotFiles
{
    /// <summary>The folder's name in the runtime folder.</summary>
    public const string FolderName = "buffbot";

    /// <summary>The ledger's file name (the stand-in's is <c>lifestone-buff-bot.json</c> beside the mods folder: the two bots keep their own credits until R6).</summary>
    public const string LedgerFileName = "koji-ledger.json";

    /// <inheritdoc/>
    public string? LoadLedger() => Load(LedgerFileName);

    /// <inheritdoc/>
    public void SaveLedger(string json) => Save(LedgerFileName, json);

    /// <inheritdoc/>
    public string? LoadSettings() => Load(KojiSettings.FileName);

    /// <inheritdoc/>
    public string? LoadBank() => Load(BotBank.FileName);

    /// <inheritdoc/>
    public void SaveBank(string json) => Save(BotBank.FileName, json);

    private string? Load(string name)
    {
        var path = Path.Combine(folder, name);
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    private void Save(string name, string json)
    {
        var path = Path.Combine(folder, name);
        try
        {
            Directory.CreateDirectory(folder);
            var side = path + ".writing";
            File.WriteAllText(side, json);
            File.Move(side, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log.Error(BotBrainScenario.LogCategory, $"the file {name} was not written: {e.Message}");
        }
    }
}
