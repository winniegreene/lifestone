using System.Text;
using Lifestone.Client.Diagnostics;

namespace Lifestone.Client.RetailUi.Chat;

/// <summary>
/// The folder <c>/log</c> writes and <c>/loadfile</c> reads (docs/retail-ui.md section 21.2): the Godot host's <c>user://chatlogs/</c>, a test's memory. Every name reaching a store is a bare file name
/// (<see cref="ChatFiles.IsBareName"/>); a store refuses any other with a <see cref="ChatFileException"/>. A host's own I/O failure may be any exception: <see cref="ChatFiles"/> logs it.
/// </summary>
public interface IChatFileStore
{
    /// <summary>Appends <paramref name="text"/> to the file <paramref name="name"/>, making it when it is missing.</summary>
    /// <exception cref="ChatFileException">The name is not a bare file name.</exception>
    void Append(string name, string text);

    /// <summary>The file's text, or null when there is no such file.</summary>
    /// <exception cref="ChatFileException">The name is not a bare file name.</exception>
    string? Read(string name);

    /// <summary>The file's size in bytes, or -1 when there is no such file.</summary>
    long SizeOf(string name);

    /// <summary>The copy to <paramref name="name"/> is closed: a store that keeps the file open between appends closes it (<c>CloseLogFile</c>'s <c>fclose</c>).</summary>
    void Close(string name);
}

/// <summary>A store in memory (the tests').</summary>
public sealed class MemoryChatFileStore : IChatFileStore
{
    private readonly Dictionary<string, StringBuilder> _files = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A file a test puts in place.</summary>
    public void Put(string name, string text) => _files[name] = new StringBuilder(text);

    /// <summary>The file's text, or null.</summary>
    public string? TextOf(string name) => _files.TryGetValue(name, out var text) ? text.ToString() : null;

    /// <inheritdoc/>
    public void Append(string name, string text)
    {
        ChatFiles.RequireBareName(name);
        if (!_files.TryGetValue(name, out var file))
        {
            file = new StringBuilder();
            _files[name] = file;
        }

        file.Append(text);
    }

    /// <inheritdoc/>
    public string? Read(string name)
    {
        ChatFiles.RequireBareName(name);
        return TextOf(name);
    }

    /// <inheritdoc/>
    public long SizeOf(string name) => _files.TryGetValue(name, out var text) ? Encoding.UTF8.GetByteCount(text.ToString()) : -1;

    /// <inheritdoc/>
    public void Close(string name)
    {
    }
}

/// <summary>
/// The chat's files for the whole process: the chat copy <c>/log</c> opens (retail's <c>ClientSystem::s_pLogFile</c> and <c>m_strLogName</c> are the process's, so a copy stays open across world
/// entries until <c>/log</c> closes it) and the reads of <c>/loadfile</c>. The host makes one over its <see cref="IChatFileStore"/> (<see cref="Core.UiServices.ChatFiles"/>).
/// </summary>
/// <remarks>
/// Retail opens any path the player types (<c>StartCopyOutputToFile</c>, 11.6096 0x0057D670, <c>fopen(name, "a+")</c>; <c>LoadFile</c> 0x00582590, <c>fopen(name, "rt")</c>). Lifestone takes only a bare
/// file name and keeps both commands to the store's folder, and reads at most <see cref="MaxReadBytes"/> of a file: Lifestone's machine-safety guards, with no retail flag.
/// </remarks>
public sealed class ChatFiles(IChatFileStore store, ILogSink log)
{
    /// <summary>The folder under the user data the Godot host keeps the files in.</summary>
    public const string Folder = "chatlogs";

    /// <summary>The largest file <c>/loadfile</c> reads (Lifestone's guard; retail reads to the end).</summary>
    public const long MaxReadBytes = 1 << 20;

    private bool _copyWarned;

    /// <summary>The file the chat is copied to, or null while no copy is open (retail's <c>s_pLogFile</c> is null).</summary>
    public string? CopyName { get; private set; }

    /// <summary>How many lines were copied this process.</summary>
    public int LinesCopied { get; private set; }

    /// <summary>
    /// The chat of the world now entered, or null: it shows <see cref="ClosedLine"/> with its time stamp, which copies it, then closes the copy (its <c>CloseLogFile</c>). <see cref="Shutdown"/> uses it.
    /// </summary>
    public Func<bool>? ChatCloser { get; set; }

    /// <summary>The line <c>CloseLogFile</c> (11.6096 0x0057BA90) writes while the copy is still open, so the copy's last line says it.</summary>
    public static string ClosedLine(string name) => "Chat log " + name + " closed.";

    /// <summary>
    /// True for a name a store may take: not empty, no folder separator, no drive or stream colon, no "..", no control character, and not a dot or a space at its end (Windows drops those, so
    /// two names would reach one file).
    /// </summary>
    public static bool IsBareName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Contains("..", StringComparison.Ordinal) || name[^1] is '.' or ' ')
        {
            return false;
        }

        foreach (var c in name)
        {
            if (c is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|' || char.IsControl(c))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Throws when <paramref name="name"/> is not a bare file name (<see cref="IsBareName"/>).</summary>
    /// <exception cref="ChatFileException">The name holds a folder, a drive, "..", or a character a file name cannot hold.</exception>
    public static void RequireBareName(string? name)
    {
        if (!IsBareName(name))
        {
            throw new ChatFileException($"the chat file name '{name}' is not a bare file name");
        }
    }

    /// <summary>
    /// <c>StartCopyOutputToFile</c>: the copy goes to <paramref name="name"/> from now on (the caller closed the last one first); false, with no copy open, when the file cannot be made or written.
    /// </summary>
    public bool StartCopy(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        CopyName = null;
        try
        {
            store.Append(name, string.Empty); // fopen "a+": makes the file, writes nothing
        }
        catch (Exception e) when (e is not OutOfMemoryException) // the host's file I/O: a warning, never a crash of the chat
        {
            log.Warn("chat", $"/log: the chat copy {name} could not be opened: {e.Message}");
            return false;
        }

        CopyName = name;
        log.Info("chat", $"/log: the chat is copied to {Folder}/{name}");
        return true;
    }

    /// <summary><c>CloseLogFile</c>'s close: false when no copy was open.</summary>
    public bool CloseCopy()
    {
        if (CopyName is null)
        {
            return false;
        }

        var name = CopyName;
        CopyName = null;
        try
        {
            store.Close(name);
        }
        catch (Exception e) when (e is not OutOfMemoryException) // the host's file I/O: a warning, never a crash of the chat
        {
            log.Warn("chat", $"/log: the chat copy {name} could not be closed: {e.Message}");
        }

        log.Info("chat", $"/log: the chat copy {Folder}/{name} was closed after {LinesCopied} line(s) this process");
        return true;
    }

    /// <summary>
    /// The process ends (<c>ClientCommunicationSystem::OnShutdown</c>, 11.6096 0x0057BBA0, runs <c>CloseLogFile</c>): an open copy gets <see cref="ClosedLine"/> as its last line and is closed, through
    /// the chat when a world is entered (<see cref="ChatCloser"/>), else written here with no time stamp. False when no copy was open.
    /// </summary>
    public bool Shutdown()
    {
        if (CopyName is not { } name)
        {
            return false;
        }

        if (ChatCloser is { } close && close())
        {
            return true;
        }

        Copy(ClosedLine(name));
        return CloseCopy();
    }

    /// <summary>Writes one line of the chat to the copy (<c>AddTextToScroll</c>'s <c>fprintf("%ls%ls\n")</c>); a failed write is logged once and the copy stays open, as retail's unchecked write.</summary>
    public void Copy(string line)
    {
        if (CopyName is not { } name)
        {
            return;
        }

        try
        {
            store.Append(name, line + "\n");
            LinesCopied++;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            if (!_copyWarned)
            {
                _copyWarned = true;
                log.Warn("chat", $"/log: a line could not be written to {name}: {e.Message} (said once)");
            }
        }
    }

    /// <summary>The file's text for <c>/loadfile</c>, or null when it is missing, unreadable or larger than <see cref="MaxReadBytes"/> (<paramref name="tooLarge"/>; each logged).</summary>
    public string? Read(string name, out bool tooLarge)
    {
        ArgumentNullException.ThrowIfNull(name);
        tooLarge = false;
        try
        {
            var size = store.SizeOf(name);
            if (size < 0)
            {
                return null;
            }

            if (size > MaxReadBytes)
            {
                tooLarge = true;
                log.Warn("chat", $"/loadfile: {Folder}/{name} holds {size} bytes, over Lifestone's {MaxReadBytes}; it was not read");
                return null;
            }

            return store.Read(name);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            log.Warn("chat", $"/loadfile: {Folder}/{name} could not be read: {e.Message}");
            return null;
        }
    }
}

/// <summary>A chat file name a store refuses (not a bare file name).</summary>
public sealed class ChatFileException(string message) : Exception(message);
