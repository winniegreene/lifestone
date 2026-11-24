using Lifestone.Client.Session.BuffBot;

namespace Lifestone.Headless;

/// <summary>
/// M7: the real bot's order desk on disk for <see cref="BotOrderDesk"/> (the client does no file I/O; docs/bot-orders.md section 2). It lives in his files' folder under the backend's runtime folder (gitignored), as
/// <see cref="FolderName"/>: <c>status.json</c> and <c>inventory.json</c> (his picture), <c>inbox/</c> (orders the MCP's bot tools write), <c>taken/</c> (answered orders) and <c>outbox/</c> (one report an order).
/// Each write goes to a side file first and then replaces the file, so a reader never sees half a file.
/// </summary>
internal sealed class BotDeskFiles : IBotDeskFiles
{
    /// <summary>The desk's folder name inside his files' folder (<see cref="BotFiles.FolderName"/>).</summary>
    public const string FolderName = "desk";

    private readonly string _root;
    private readonly string _inbox;
    private readonly string _taken;
    private readonly string _outbox;

    /// <summary>Opens the desk's folder, making its folders when absent.</summary>
    /// <param name="root">The desk's folder.</param>
    public BotDeskFiles(string root)
    {
        _root = root;
        _inbox = Path.Combine(root, "inbox");
        _taken = Path.Combine(root, "taken");
        _outbox = Path.Combine(root, "outbox");
        Directory.CreateDirectory(_inbox);
        Directory.CreateDirectory(_taken);
        Directory.CreateDirectory(_outbox);
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> InboxNames() => [.. Directory.EnumerateFiles(_inbox, "*.json").Select(p => Path.GetFileName(p)!)];

    /// <inheritdoc/>
    public long InboxSize(string name) => new FileInfo(Path.Combine(_inbox, name)).Length;

    /// <inheritdoc/>
    public DateTimeOffset InboxWritten(string name) => new(File.GetLastWriteTimeUtc(Path.Combine(_inbox, name)), TimeSpan.Zero);

    /// <inheritdoc/>
    public byte[] ReadInbox(string name)
    {
        using var stream = new FileStream(Path.Combine(_inbox, name), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    /// <inheritdoc/>
    public void TakeInbox(string name) => File.Move(Path.Combine(_inbox, name), Path.Combine(_taken, name), overwrite: true);

    /// <inheritdoc/>
    public IReadOnlyList<string> ReportIds() => [.. Directory.EnumerateFiles(_outbox, "*.json").Select(p => Path.GetFileNameWithoutExtension(p)!)];

    /// <inheritdoc/>
    public string ReadReport(string id) => File.ReadAllText(Path.Combine(_outbox, id + ".json"));

    /// <inheritdoc/>
    public void Replace(string path, string text)
    {
        var target = Path.Combine(_root, path);
        var side = target + ".tmp";
        File.WriteAllText(side, text);
        File.Move(side, target, overwrite: true);
    }
}
